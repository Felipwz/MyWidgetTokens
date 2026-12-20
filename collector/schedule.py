"""Per-provider polling schedule: base interval, 429 backoff, token-expired block."""
from __future__ import annotations

from model import ERR_RATE_LIMITED, ERR_TOKEN_EXPIRED

_UNBLOCKED = object()


class Schedule:
    BASE_S = 180
    CAP_S = 1800

    def __init__(self) -> None:
        self.next_at = 0.0
        self.rate_limit_streak = 0
        self._blocked_fp = _UNBLOCKED

    def interval(self) -> int:
        return min(self.BASE_S * 2 ** self.rate_limit_streak, self.CAP_S)

    def is_due(self, now: float, fingerprint, force: bool = False) -> bool:
        if self._blocked_fp is not _UNBLOCKED:
            # Token expired: retrying with the same token is pointless.
            # Wait until Claude Code rewrites the credentials file.
            return fingerprint != self._blocked_fp
        if force and self.rate_limit_streak == 0:
            return True
        return now >= self.next_at

    def record(self, error: str | None, now: float, fingerprint) -> None:
        self.rate_limit_streak = self.rate_limit_streak + 1 if error == ERR_RATE_LIMITED else 0
        self._blocked_fp = fingerprint if error == ERR_TOKEN_EXPIRED else _UNBLOCKED
        self.next_at = now + self.interval()
