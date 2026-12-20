"""Antigravity usage provider.

SECURITY: never reads any token file. Authentication is delegated entirely
to the official `agy` CLI (`agy usage --output-format json`).
"""
from __future__ import annotations

from model import ProviderResult, SchemaError, pct, to_utc_iso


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
        found[bucket.get("window")] = (pct((1 - fraction) * 100), to_utc_iso(bucket.get("reset_time")))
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
