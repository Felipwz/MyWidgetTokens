"""Antigravity usage provider.

SECURITY: never reads any token file. Authentication is delegated entirely
to the official `agy` CLI (`agy usage --output-format json`).
"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
from pathlib import Path
from typing import Callable

from model import (ERR_CLI_MISSING, ERR_MISSING_CREDENTIALS, ERR_SCHEMA, ERR_TIMEOUT,
                   ProviderResult, SchemaError, pct, to_utc_iso)

TIMEOUT_S = 30
LOGIN_HINTS = ("sign in", "log in", "login", "not authenticated", "unauthenticated")

Runner = Callable[[list[str], dict, float], tuple[int, str, str]]


def _windows(group: dict) -> tuple[int, int, str | None, str | None]:
    buckets = group.get("buckets")
    if not isinstance(buckets, list):
        raise SchemaError("buckets")
    found: dict = {}
    for bucket in buckets:
        if not isinstance(bucket, dict):
            raise SchemaError("bucket")
        fraction = bucket.get("remaining_fraction")
        if isinstance(fraction, bool) or not isinstance(fraction, (int, float)):
            raise SchemaError("remaining_fraction")
        window = bucket.get("window")
        if not isinstance(window, str):  # unhashable values (list/dict) would crash the dict key below
            raise SchemaError("window")
        found[window] = (pct((1 - fraction) * 100), to_utc_iso(bucket.get("reset_time")))
    if "5h" not in found or "weekly" not in found:
        raise SchemaError("windows")
    (five, five_reset), (week, week_reset) = found["5h"], found["weekly"]
    return five, week, five_reset, week_reset


def _label(name: str) -> str:
    return name.removesuffix(" models").removesuffix(" Models").replace(" and ", "/")


def parse(raw) -> ProviderResult:
    try:
        groups = raw["command"]["data"]["groups"]
    except (TypeError, KeyError):
        raise SchemaError("groups") from None
    if not isinstance(groups, list):
        raise SchemaError("groups")
    main = None
    extra = []
    for group in groups:
        if not isinstance(group, dict) or not isinstance(group.get("name"), str):
            raise SchemaError("group")
        five, week, five_reset, week_reset = _windows(group)
        if main is None and group["name"].startswith("Gemini"):
            main = (five, week, five_reset, week_reset)
        else:
            extra.append({"label": _label(group["name"]), "five_hour": five, "weekly": week,
                          "five_hour_resets_at": five_reset, "weekly_resets_at": week_reset})
    if main is None:
        raise SchemaError("no Gemini group")
    return ProviderResult(five_hour=main[0], weekly=main[1],
                          five_hour_resets_at=main[2], weekly_resets_at=main[3], extra=extra)


def find_agy() -> str | None:
    """`wsl.exe --exec` skips the shell profile, so ~/.local/bin may be missing from PATH."""
    found = shutil.which("agy")
    if found:
        return found
    fallback = Path.home() / ".local" / "bin" / "agy"
    if fallback.is_file() and os.access(fallback, os.X_OK):
        return str(fallback)
    return None


def default_run(cmd: list[str], env: dict, timeout: float) -> tuple[int, str, str]:
    # stdin closed: an unauthenticated agy must not wait for input. Explicit UTF-8: not the locale.
    proc = subprocess.run(cmd, env=env, timeout=timeout, capture_output=True, text=True,
                          encoding="utf-8", errors="replace", stdin=subprocess.DEVNULL)
    return proc.returncode, proc.stdout, proc.stderr


def fetch(run: Runner = default_run, find: Callable[[], str | None] = find_agy) -> ProviderResult:
    agy = find()
    if agy is None:
        return ProviderResult.failure(ERR_CLI_MISSING)
    env = {**os.environ, "AGY_CLI_DISABLE_AUTO_UPDATE": "true"}
    try:
        _code, out, err = run([agy, "usage", "--output-format", "json"], env, TIMEOUT_S)
    except subprocess.TimeoutExpired:
        return ProviderResult.failure(ERR_TIMEOUT)
    except OSError:  # missing, not executable, or otherwise unlaunchable
        return ProviderResult.failure(ERR_CLI_MISSING)
    except UnicodeDecodeError:  # agy wrote bytes that are not UTF-8
        return ProviderResult.failure(ERR_SCHEMA)

    try:
        raw = json.loads(out)
    except ValueError:
        raw = None
    if isinstance(raw, dict) and raw.get("status") == "SUCCESS":
        try:
            return parse(raw)
        except SchemaError:
            return ProviderResult.failure(ERR_SCHEMA)

    text = f"{out}\n{err}".lower()
    if any(hint in text for hint in LOGIN_HINTS):
        return ProviderResult.failure(ERR_MISSING_CREDENTIALS)
    return ProviderResult.failure(ERR_SCHEMA)
