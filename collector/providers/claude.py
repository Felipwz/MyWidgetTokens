"""Claude usage provider.

SECURITY: reads only claudeAiOauth.accessToken and claudeAiOauth.expiresAt.
Never uses the refresh token, never refreshes, never logs the token,
never places it in a ProviderResult.
"""
from __future__ import annotations

from model import ProviderResult, SchemaError, pct, to_utc_iso


def _window(raw: dict, key: str) -> tuple[int, str | None]:
    window = raw.get(key)
    if not isinstance(window, dict):
        raise SchemaError(key)
    used = window.get("utilization")
    if isinstance(used, bool) or not isinstance(used, (int, float)):
        raise SchemaError(f"{key}.utilization")
    return pct(used), to_utc_iso(window.get("resets_at"))


def parse(raw) -> ProviderResult:
    if not isinstance(raw, dict):
        raise SchemaError("root")
    five, five_reset = _window(raw, "five_hour")
    week, week_reset = _window(raw, "seven_day")
    return ProviderResult(five_hour=five, weekly=week,
                          five_hour_resets_at=five_reset, weekly_resets_at=week_reset)
