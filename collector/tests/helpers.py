"""Shared test helpers. Never put a real token in this file."""
from __future__ import annotations

import json
from pathlib import Path

FIXTURES = Path(__file__).parent / "fixtures"

SENTINEL_TOKEN = "sk-ant-oat01-SENTINEL-must-never-leak"
DECOY_MCP_TOKEN = "mcp-DECOY-must-never-be-read"
FAR_FUTURE_MS = 4102444800000  # 2100-01-01T00:00:00Z


def load_fixture(name: str) -> dict:
    return json.loads((FIXTURES / name).read_text(encoding="utf-8"))


def fixture_bytes(name: str) -> bytes:
    return (FIXTURES / name).read_bytes()


def fixture_text(name: str) -> str:
    return (FIXTURES / name).read_text(encoding="utf-8")


def write_credentials(directory: Path, token: str = SENTINEL_TOKEN,
                      expires_ms: int = FAR_FUTURE_MS, include_oauth: bool = True) -> Path:
    """Write a fake ~/.claude/.credentials.json shaped like the real one."""
    data: dict = {"mcpOAuth": {"plugin:x|1": {"accessToken": DECOY_MCP_TOKEN}}}
    if include_oauth:
        data["claudeAiOauth"] = {
            "accessToken": token,
            "refreshToken": "REFRESH-must-never-be-used",
            "expiresAt": expires_ms,
            "scopes": ["user:inference"],
        }
    path = directory / ".credentials.json"
    path.write_text(json.dumps(data), encoding="utf-8")
    return path
