"""status.json contract (schema v1): merge results, load, atomic write."""
from __future__ import annotations

import json
import os
from pathlib import Path

from model import ProviderResult

SCHEMA_VERSION = 1
_KEPT_ON_ERROR = ("five_hour", "weekly", "five_hour_resets_at", "weekly_resets_at", "extra", "fetched_at")


def merge(previous: dict | None, name: str, result: ProviderResult, now_iso: str) -> dict:
    providers = dict((previous or {}).get("providers") or {})
    if result.error is None:
        entry = {
            "five_hour": result.five_hour,
            "weekly": result.weekly,
            "five_hour_resets_at": result.five_hour_resets_at,
            "weekly_resets_at": result.weekly_resets_at,
            "extra": [dict(item) for item in result.extra],
            "fetched_at": now_iso,
            "error": None,
        }
    else:
        old = providers.get(name)
        if not isinstance(old, dict):
            old = {}
        entry = {key: old.get(key) for key in _KEPT_ON_ERROR}
        extra = entry["extra"]
        entry["extra"] = [dict(item) for item in extra if isinstance(item, dict)] if isinstance(extra, list) else []
        entry["error"] = result.error
    providers[name] = entry
    return {"schema_version": SCHEMA_VERSION, "updated_at": now_iso, "providers": providers}


def load(path) -> dict | None:
    try:
        data = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    if (not isinstance(data, dict) or data.get("schema_version") != SCHEMA_VERSION
            or not isinstance(data.get("providers"), dict)):
        return None
    return data


def write_atomic(path, data: dict) -> None:
    path = Path(path)
    tmp = path.with_name(path.name + ".tmp")
    tmp.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")
    os.replace(tmp, path)
