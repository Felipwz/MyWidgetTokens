"""Shared types and helpers for the collector."""
from __future__ import annotations

import math
import re
from dataclasses import dataclass, field
from datetime import datetime, timezone

ERR_TOKEN_EXPIRED = "token_expired"
ERR_MISSING_CREDENTIALS = "missing_credentials"
ERR_RATE_LIMITED = "rate_limited"
ERR_TIMEOUT = "timeout"
ERR_NETWORK = "network"
ERR_SCHEMA = "schema"
ERR_CLI_MISSING = "cli_missing"
ERR_INTERNAL = "internal"


def http_error(status: int) -> str:
    return f"http_{status}"


class SchemaError(ValueError):
    """Raised by parse() when a provider response has an unexpected shape."""


@dataclass(frozen=True)
class ProviderResult:
    five_hour: int | None = None
    weekly: int | None = None
    five_hour_resets_at: str | None = None
    weekly_resets_at: str | None = None
    extra: list[dict] = field(default_factory=list)
    error: str | None = None

    @classmethod
    def failure(cls, error: str) -> "ProviderResult":
        return cls(error=error)


def pct(value: float) -> int:
    """Round half up and clamp to 0..100. NaN/inf is a schema violation, not a crash."""
    try:
        if not math.isfinite(value):
            raise SchemaError("non-finite percentage")
        return max(0, min(100, math.floor(value + 0.5)))
    except OverflowError:  # huge int (e.g. 10**400) cannot be converted to float
        raise SchemaError("out-of-range percentage") from None


def to_utc_iso(value) -> str | None:
    """Normalize an ISO-8601 timestamp to 'YYYY-MM-DDTHH:MM:SSZ'. Empty/None/invalid -> None."""
    if not isinstance(value, str) or not value:
        return None
    # Python 3.10's fromisoformat rejects a 'Z' suffix and fractions that are
    # not exactly 3 or 6 digits; normalize both so 3.10 and 3.12 behave alike.
    value = re.sub(r"[Zz]$", "+00:00", value)
    value = re.sub(r"(\.\d+)", lambda m: (m.group(1) + "000000")[:7], value, count=1)
    try:
        # Python 3.10's fromisoformat rejects a trailing 'Z' (3.11+ accepts it).
        dt = datetime.fromisoformat(value[:-1] + "+00:00" if value.endswith(("Z", "z")) else value)
    except ValueError:
        return None
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=timezone.utc)
    try:
        utc = dt.astimezone(timezone.utc)
    except OverflowError:  # e.g. year 1 with a positive offset: outside datetime's range in UTC
        return None
    if utc.year <= 1970:  # agy sends the Unix epoch (or a zero time) for "no reset"
        return None
    return utc.strftime("%Y-%m-%dT%H:%M:%SZ")


def epoch_to_iso(ts: float) -> str:
    return datetime.fromtimestamp(ts, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
