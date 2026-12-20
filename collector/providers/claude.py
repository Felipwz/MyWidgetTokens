"""Claude usage provider.

SECURITY: reads only claudeAiOauth.accessToken and claudeAiOauth.expiresAt.
Never uses the refresh token, never refreshes, never logs the token,
never places it in a ProviderResult.
"""
from __future__ import annotations

import http.client
import json
import time
import urllib.error
import urllib.request
from pathlib import Path
from typing import Callable

from model import (ERR_MISSING_CREDENTIALS, ERR_NETWORK, ERR_RATE_LIMITED, ERR_SCHEMA,
                   ERR_TIMEOUT, ERR_TOKEN_EXPIRED, ProviderResult, SchemaError,
                   http_error, pct, to_utc_iso)

USAGE_URL = "https://api.anthropic.com/api/oauth/usage"
USER_AGENT = "MyWidgetTokens/0.1"
TIMEOUT_S = 10
CREDENTIALS_PATH = Path.home() / ".claude" / ".credentials.json"

HttpGet = Callable[[str, dict, float], tuple[int, bytes]]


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


def read_access_token(path: Path = CREDENTIALS_PATH) -> tuple[str, int] | None:
    """Return (accessToken, expiresAt_ms) or None. Everything else in the file is discarded."""
    try:
        with open(path, encoding="utf-8") as f:
            oauth = json.load(f).get("claudeAiOauth")
    except (OSError, ValueError, AttributeError):
        return None
    if not isinstance(oauth, dict):
        return None
    token, expires = oauth.get("accessToken"), oauth.get("expiresAt")
    if not isinstance(token, str) or not token or not isinstance(expires, int):
        return None
    return token, expires


def credentials_fingerprint(path: Path = CREDENTIALS_PATH) -> int | None:
    """mtime of the credentials file; changes when Claude Code refreshes the token."""
    try:
        return path.stat().st_mtime_ns
    except OSError:
        return None


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    """Never follow redirects: the Bearer token must not reach any other host."""

    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


_OPENER = urllib.request.build_opener(_NoRedirect)


def default_http_get(url: str, headers: dict, timeout: float) -> tuple[int, bytes]:
    request = urllib.request.Request(url, headers=headers)
    try:
        with _OPENER.open(request, timeout=timeout) as response:
            return response.status, response.read()
    except urllib.error.HTTPError as exc:
        return exc.code, b""


def fetch(http_get: HttpGet = default_http_get,
          now: Callable[[], float] = time.time,
          cred_path: Path = CREDENTIALS_PATH) -> ProviderResult:
    creds = read_access_token(cred_path)
    if creds is None:
        return ProviderResult.failure(ERR_MISSING_CREDENTIALS)
    token, expires_ms = creds
    if expires_ms / 1000 <= now():
        return ProviderResult.failure(ERR_TOKEN_EXPIRED)

    headers = {"Authorization": f"Bearer {token}", "User-Agent": USER_AGENT}
    try:
        status, body = http_get(USAGE_URL, headers, TIMEOUT_S)
    except TimeoutError:
        return ProviderResult.failure(ERR_TIMEOUT)
    except urllib.error.URLError as exc:
        if isinstance(exc.reason, TimeoutError):
            return ProviderResult.failure(ERR_TIMEOUT)
        return ProviderResult.failure(ERR_NETWORK)
    except (OSError, http.client.HTTPException):  # HTTPException (IncompleteRead, BadStatusLine) is not an OSError
        return ProviderResult.failure(ERR_NETWORK)

    if status == 401:
        return ProviderResult.failure(ERR_TOKEN_EXPIRED)
    if status == 429:
        return ProviderResult.failure(ERR_RATE_LIMITED)
    if status != 200:
        return ProviderResult.failure(http_error(status))
    try:
        return parse(json.loads(body))
    except ValueError:  # JSONDecodeError and SchemaError are both ValueError
        return ProviderResult.failure(ERR_SCHEMA)
