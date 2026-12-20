# Coletor (Plano 1 de 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Processo Python no WSL que consulta o uso de limites do Claude e do Antigravity a cada 3 min e grava `status.json` (só números, sem segredos) para a pílula do Windows ler.

**Architecture:** Um módulo por provedor com `parse()` puro (testado com fixtures reais) e `fetch()` com E/S injetável (testado com fakes, sem rede). Um `Schedule` por provedor controla intervalo, backoff e bloqueio por token expirado. `status_writer` mescla resultados mantendo o último dado bom e grava atomicamente. `main.py` amarra tudo num loop de 5 s.

**Tech Stack:** Python 3.12, somente biblioteca padrão (`urllib`, `json`, `subprocess`, `unittest`). Sem `pip`.

**Spec:** `docs/superpowers/specs/2026-12-18-token-usage-pill-design.md` (seções 2, 4, 6, 7, 9 — Fases 1 e 2). O Plano 2 (pílula C#) virá depois que este estiver rodando.

## Global Constraints

- Python 3.12, **somente stdlib**. Nenhum `pip install`, nenhum `requirements.txt`.
- Claude: lê **apenas** `claudeAiOauth.accessToken` e `claudeAiOauth.expiresAt` (ms) de `~/.claude/.credentials.json`. Nunca usa `refreshToken`. Nunca renova token.
- Claude: `GET https://api.anthropic.com/api/oauth/usage`, cabeçalhos exatamente `Authorization: Bearer <token>` e `User-Agent: MyWidgetTokens/0.1`, timeout 10 s. Nenhum outro host.
- Antigravity: **não lê arquivo de token**. Executa `agy usage --output-format json`, timeout 30 s, com `AGY_CLI_DISABLE_AUTO_UPDATE=true` no ambiente.
- Token nunca aparece em `status.json`, logs, mensagens de erro. Logs: só nome do provedor, código de erro, duração, próximo intervalo. **Nunca** logar `str(exception)`, só `type(exc).__name__`.
- Intervalo: `min(180 * 2**k, 1800)` s, `k` = 429 consecutivos. Sucesso ou outro erro zera `k`.
- Códigos de erro: `token_expired`, `missing_credentials`, `rate_limited`, `http_<código>`, `timeout`, `network`, `schema`, `cli_missing`, `internal`.
- Percentual: arredonda meia-unidade para cima e limita a 0–100. Horários: ISO-8601 UTC no formato `YYYY-MM-DDTHH:MM:SSZ`.
- `status.json` padrão: `/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json`; sobrescrevível por env `MWT_STATUS_PATH`. Escrita atômica (`.tmp` + `os.replace`). `schema_version: 1`.
- Rodar testes sempre da raiz do repo: `python3 -m unittest discover -s collector/tests -t collector -v`
- Toda mensagem de commit termina com a linha `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Fatos confirmados (2026-12-20, chamadas reais)

- Claude responde 200 com o `User-Agent` honesto e **sem** cabeçalho `anthropic-beta`. Campos usados: `five_hour.utilization` (float 0–100), `five_hour.resets_at` (`2026-12-20T18:30:00+00:00`), `seven_day.utilization`, `seven_day.resets_at`. Há dezenas de outros campos (nulos ou irrelevantes) — ignorar.
- `agy` 1.5.31 em `~/.local/bin/agy`. JSON: `status: "SUCCESS"`, `command.data.groups[]` com `name` e `buckets[]`; bucket tem `window` (`"5h"`/`"weekly"`), `remaining_fraction`, e `reset_time` **só quando a janela foi usada** (chave ausente caso contrário).
- `wsl.exe --exec` não carrega o perfil do shell, então `~/.local/bin` pode não estar no `PATH` → procurar `agy` também em `~/.local/bin/agy`.

## Estrutura de arquivos

```
.gitignore                          ignora __pycache__ e *.tmp
collector/
  main.py                           loop, run_cycle, refresh.request, CLI --once
  model.py                          ProviderResult, códigos de erro, pct(), to_utc_iso(), epoch_to_iso()
  schedule.py                       Schedule: intervalo, backoff 429, bloqueio por token expirado
  status_writer.py                  merge(), load(), write_atomic()
  providers/__init__.py             vazio
  providers/claude.py               parse(), read_access_token(), credentials_fingerprint(), fetch()
  providers/antigravity.py          parse(), find_agy(), fetch()
  README.md                         como rodar e testar
  tests/__init__.py                 vazio
  tests/helpers.py                  fixtures, token-sentinela, credenciais falsas
  tests/fixtures/claude_usage_ok.json
  tests/fixtures/agy_usage_ok.json
  tests/test_model.py
  tests/test_claude.py
  tests/test_antigravity.py
  tests/test_schedule.py
  tests/test_status_writer.py
  tests/test_main.py
  tests/test_no_token_leak.py
```

---

### Task 1: Base do coletor (`model.py`) + infraestrutura de teste

**Files:**
- Create: `.gitignore`
- Create: `collector/model.py`
- Create: `collector/providers/__init__.py` (vazio)
- Create: `collector/tests/__init__.py` (vazio)
- Create: `collector/tests/helpers.py`
- Create: `collector/tests/fixtures/claude_usage_ok.json`
- Create: `collector/tests/fixtures/agy_usage_ok.json`
- Test: `collector/tests/test_model.py`

**Interfaces:**
- Consumes: nada.
- Produces:
  - `model.ProviderResult(five_hour: int|None, weekly: int|None, five_hour_resets_at: str|None, weekly_resets_at: str|None, extra: list[dict], error: str|None)` — dataclass frozen; `ProviderResult.failure(error: str) -> ProviderResult`.
  - Constantes `model.ERR_TOKEN_EXPIRED, ERR_MISSING_CREDENTIALS, ERR_RATE_LIMITED, ERR_TIMEOUT, ERR_NETWORK, ERR_SCHEMA, ERR_CLI_MISSING, ERR_INTERNAL`; `model.http_error(status: int) -> str`.
  - `model.SchemaError(ValueError)`.
  - `model.pct(value: float) -> int`, `model.to_utc_iso(value) -> str|None`, `model.epoch_to_iso(ts: float) -> str`.
  - `tests.helpers`: `SENTINEL_TOKEN`, `DECOY_MCP_TOKEN`, `FAR_FUTURE_MS`, `load_fixture(name) -> dict`, `fixture_bytes(name) -> bytes`, `fixture_text(name) -> str`, `write_credentials(directory: Path, token=..., expires_ms=..., include_oauth=True) -> Path`.

- [ ] **Step 1: Criar `.gitignore`, pacotes vazios e fixtures**

`.gitignore`:
```
__pycache__/
*.pyc
*.tmp
```

`collector/providers/__init__.py` e `collector/tests/__init__.py`: arquivos vazios.

`collector/tests/fixtures/claude_usage_ok.json` (recorte da resposta real de 2026-12-20):
```json
{
  "five_hour": {
    "utilization": 5.0,
    "utilization_precise": 4.5,
    "resets_at": "2026-12-20T18:30:00+00:00",
    "limit_dollars": null,
    "used_dollars": null,
    "remaining_dollars": null,
    "locked_reason": null
  },
  "seven_day": {
    "utilization": 39.0,
    "utilization_precise": 38.2,
    "resets_at": "2026-12-22T10:00:00+00:00",
    "limit_dollars": null,
    "used_dollars": null,
    "remaining_dollars": null,
    "locked_reason": null
  },
  "seven_day_opus": null,
  "extra_usage": {"is_enabled": false},
  "limits": [
    {"kind": "session", "group": "session", "percent": 5, "resets_at": "2026-12-20T18:30:00+00:00"},
    {"kind": "weekly_all", "group": "weekly", "percent": 39, "resets_at": "2026-12-22T10:00:00+00:00"}
  ]
}
```

`collector/tests/fixtures/agy_usage_ok.json` (resposta real de `agy` 1.5.31, descrições encurtadas):
```json
{
  "conversation_id": "",
  "status": "SUCCESS",
  "response": "Gemini Models\tWeekly Limit Remaining\t97%\t2026-12-22T22:48:26Z\n",
  "duration_seconds": 0,
  "num_turns": 0,
  "usage": {"input_tokens": 0, "output_tokens": 0, "thinking_tokens": 0, "cache_read_tokens": 0, "total_tokens": 0},
  "command": {
    "name": "usage",
    "data": {
      "description": "Within each group, models share a weekly limit and a 5-hour limit.",
      "groups": [
        {
          "name": "Gemini Models",
          "description": "Models within this group: Gemini 4 Neon, Gemini 4 Carbon",
          "buckets": [
            {"id": "gemini-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 0.9703330397605896, "reset_time": "2026-12-22T22:48:26Z"},
            {"id": "gemini-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 1, "reset_time": "2026-12-20T18:49:59Z"}
          ]
        },
        {
          "name": "Claude and GPT models",
          "description": "Models within this group: Claude, GPT",
          "buckets": [
            {"id": "3p-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 1},
            {"id": "3p-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 1}
          ]
        }
      ]
    }
  }
}
```

`collector/tests/helpers.py`:
```python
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
```

- [ ] **Step 2: Escrever o teste que falha**

`collector/tests/test_model.py`:
```python
import unittest

from model import ProviderResult, epoch_to_iso, http_error, pct, to_utc_iso


class PctTest(unittest.TestCase):
    def test_rounds_half_up(self):
        self.assertEqual(pct(4.5), 5)
        self.assertEqual(pct(22.4), 22)
        self.assertEqual(pct((1 - 0.9703330397605896) * 100), 3)

    def test_clamps_to_0_100(self):
        self.assertEqual(pct(-3), 0)
        self.assertEqual(pct(140), 100)


class IsoTest(unittest.TestCase):
    def test_offset_becomes_z(self):
        self.assertEqual(to_utc_iso("2026-12-20T18:30:00+00:00"), "2026-12-20T18:30:00Z")

    def test_z_is_kept(self):
        self.assertEqual(to_utc_iso("2026-12-22T22:48:26Z"), "2026-12-22T22:48:26Z")

    def test_other_offset_and_fraction_converted(self):
        self.assertEqual(to_utc_iso("2026-12-20T15:30:00.123-03:00"), "2026-12-20T18:30:00Z")

    def test_invalid_values_return_none(self):
        for value in (None, "", "ontem", 5):
            with self.subTest(value=value):
                self.assertIsNone(to_utc_iso(value))

    def test_epoch_to_iso(self):
        self.assertEqual(epoch_to_iso(1000), "1970-01-01T00:16:40Z")


class ResultTest(unittest.TestCase):
    def test_failure_has_only_error(self):
        r = ProviderResult.failure("timeout")
        self.assertEqual(r.error, "timeout")
        self.assertIsNone(r.five_hour)
        self.assertIsNone(r.weekly)
        self.assertEqual(r.extra, [])

    def test_http_error_code(self):
        self.assertEqual(http_error(503), "http_503")


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 3: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_model.py -v`
Expected: FAIL/ERROR com `ModuleNotFoundError: No module named 'model'`

- [ ] **Step 4: Implementar `collector/model.py`**

```python
"""Shared types and helpers for the collector."""
from __future__ import annotations

import math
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
    """Round half up and clamp to 0..100."""
    return max(0, min(100, math.floor(value + 0.5)))


def to_utc_iso(value) -> str | None:
    """Normalize an ISO-8601 timestamp to 'YYYY-MM-DDTHH:MM:SSZ'. Empty/None/invalid -> None."""
    if not isinstance(value, str) or not value:
        return None
    try:
        dt = datetime.fromisoformat(value)
    except ValueError:
        return None
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=timezone.utc)
    return dt.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def epoch_to_iso(ts: float) -> str:
    return datetime.fromtimestamp(ts, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
```

- [ ] **Step 5: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_model.py -v`
Expected: 9 testes, `OK`

- [ ] **Step 6: Commit**

```bash
git add .gitignore collector/
git commit -m "feat(collector): add shared model, helpers and real-response fixtures

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Provedor Claude — `parse()`

**Files:**
- Create: `collector/providers/claude.py`
- Test: `collector/tests/test_claude.py`

**Interfaces:**
- Consumes: `model.ProviderResult`, `model.SchemaError`, `model.pct`, `model.to_utc_iso`; `tests.helpers.load_fixture`.
- Produces: `providers.claude.parse(raw) -> ProviderResult` (levanta `SchemaError` se `five_hour`/`seven_day` ou `utilization` faltarem/forem inválidos).

- [ ] **Step 1: Escrever o teste que falha**

`collector/tests/test_claude.py`:
```python
import copy
import unittest

from model import SchemaError
from providers import claude
from tests.helpers import load_fixture


class ParseTest(unittest.TestCase):
    def setUp(self):
        self.raw = load_fixture("claude_usage_ok.json")

    def test_parses_real_fixture(self):
        r = claude.parse(self.raw)
        self.assertEqual(r.five_hour, 5)
        self.assertEqual(r.weekly, 39)
        self.assertEqual(r.five_hour_resets_at, "2026-12-20T18:30:00Z")
        self.assertEqual(r.weekly_resets_at, "2026-12-22T10:00:00Z")
        self.assertEqual(r.extra, [])
        self.assertIsNone(r.error)

    def test_missing_window_is_schema_error(self):
        for key in ("five_hour", "seven_day"):
            raw = copy.deepcopy(self.raw)
            del raw[key]
            with self.subTest(key=key), self.assertRaises(SchemaError):
                claude.parse(raw)

    def test_non_numeric_utilization_is_schema_error(self):
        for bad in ("5", None, True):
            raw = copy.deepcopy(self.raw)
            raw["five_hour"]["utilization"] = bad
            with self.subTest(bad=bad), self.assertRaises(SchemaError):
                claude.parse(raw)

    def test_null_reset_becomes_none(self):
        raw = copy.deepcopy(self.raw)
        raw["five_hour"]["resets_at"] = None
        self.assertIsNone(claude.parse(raw).five_hour_resets_at)

    def test_root_not_object_is_schema_error(self):
        with self.assertRaises(SchemaError):
            claude.parse([])


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_claude.py -v`
Expected: ERROR com `ImportError: cannot import name 'claude' from 'providers'`

- [ ] **Step 3: Implementar a parte de parse em `collector/providers/claude.py`**

```python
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
```

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_claude.py -v`
Expected: 5 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/providers/claude.py collector/tests/test_claude.py
git commit -m "feat(collector): parse Claude usage response

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Provedor Claude — leitura do token e `fetch()`

**Files:**
- Modify: `collector/providers/claude.py` (acrescentar imports, constantes e funções abaixo de `parse`)
- Test: `collector/tests/test_claude.py` (acrescentar classes)

**Interfaces:**
- Consumes: `parse` (Task 2); constantes de erro de `model`; `tests.helpers.write_credentials`, `fixture_bytes`, `SENTINEL_TOKEN`, `DECOY_MCP_TOKEN`, `FAR_FUTURE_MS`.
- Produces:
  - `providers.claude.USAGE_URL = "https://api.anthropic.com/api/oauth/usage"`, `USER_AGENT = "MyWidgetTokens/0.1"`, `TIMEOUT_S = 10`, `CREDENTIALS_PATH: Path`.
  - `read_access_token(path: Path = CREDENTIALS_PATH) -> tuple[str, int] | None`
  - `credentials_fingerprint(path: Path = CREDENTIALS_PATH) -> int | None` (mtime em ns)
  - `default_http_get(url: str, headers: dict, timeout: float) -> tuple[int, bytes]`
  - `fetch(http_get=default_http_get, now=time.time, cred_path=CREDENTIALS_PATH) -> ProviderResult` — **nunca levanta** para erros de rede/HTTP/formato; exceções inesperadas propagam (tratadas em `main.run_cycle`).

- [ ] **Step 1: Escrever os testes que falham**

Acrescentar ao **topo** de `collector/tests/test_claude.py` (junto aos imports existentes):
```python
import os
import tempfile
import urllib.error
from pathlib import Path

from tests.helpers import (DECOY_MCP_TOKEN, FAR_FUTURE_MS, SENTINEL_TOKEN,
                           fixture_bytes, write_credentials)
```

Acrescentar antes do bloco `if __name__ == "__main__":`:
```python
class ReadTokenTest(unittest.TestCase):
    def test_reads_only_claude_access_token(self):
        with tempfile.TemporaryDirectory() as d:
            path = write_credentials(Path(d))
            result = claude.read_access_token(path)
        self.assertEqual(result, (SENTINEL_TOKEN, FAR_FUTURE_MS))
        self.assertNotIn(DECOY_MCP_TOKEN, repr(result))
        self.assertNotIn("REFRESH", repr(result))

    def test_missing_file_or_block_returns_none(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertIsNone(claude.read_access_token(Path(d) / "nope.json"))
            path = write_credentials(Path(d), include_oauth=False)
            self.assertIsNone(claude.read_access_token(path))

    def test_fingerprint_is_mtime_ns(self):
        with tempfile.TemporaryDirectory() as d:
            path = write_credentials(Path(d))
            os.utime(path, ns=(1_000_000_000, 2_000_000_000))
            self.assertEqual(claude.credentials_fingerprint(path), 2_000_000_000)
            self.assertIsNone(claude.credentials_fingerprint(Path(d) / "nope.json"))


class FetchTest(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        self.cred = write_credentials(self.dir)
        self.calls = []

    def tearDown(self):
        self._tmp.cleanup()

    def http(self, status=200, body=None, exc=None):
        def get(url, headers, timeout):
            self.calls.append((url, dict(headers), timeout))
            if exc is not None:
                raise exc
            return status, fixture_bytes("claude_usage_ok.json") if body is None else body
        return get

    def test_success_sends_bearer_and_honest_user_agent(self):
        r = claude.fetch(http_get=self.http(), cred_path=self.cred)
        self.assertIsNone(r.error)
        self.assertEqual((r.five_hour, r.weekly), (5, 39))
        url, headers, timeout = self.calls[0]
        self.assertEqual(url, "https://api.anthropic.com/api/oauth/usage")
        self.assertEqual(headers, {"Authorization": f"Bearer {SENTINEL_TOKEN}",
                                   "User-Agent": "MyWidgetTokens/0.1"})
        self.assertEqual(timeout, 10)

    def test_http_status_mapping(self):
        cases = [(401, "token_expired"), (429, "rate_limited"), (503, "http_503"), (403, "http_403")]
        for status, expected in cases:
            with self.subTest(status=status):
                r = claude.fetch(http_get=self.http(status=status, body=b""), cred_path=self.cred)
                self.assertEqual(r.error, expected)
                self.assertIsNone(r.five_hour)

    def test_invalid_body_is_schema(self):
        for body in (b"<html>", b'{"five_hour": {}}'):
            with self.subTest(body=body):
                r = claude.fetch(http_get=self.http(body=body), cred_path=self.cred)
                self.assertEqual(r.error, "schema")

    def test_timeout(self):
        r = claude.fetch(http_get=self.http(exc=TimeoutError()), cred_path=self.cred)
        self.assertEqual(r.error, "timeout")

    def test_urlerror_with_timeout_reason(self):
        r = claude.fetch(http_get=self.http(exc=urllib.error.URLError(TimeoutError())), cred_path=self.cred)
        self.assertEqual(r.error, "timeout")

    def test_network_error(self):
        r = claude.fetch(http_get=self.http(exc=urllib.error.URLError("dns failure")), cred_path=self.cred)
        self.assertEqual(r.error, "network")

    def test_locally_expired_token_skips_request(self):
        cred = write_credentials(self.dir, expires_ms=1_000_000)
        r = claude.fetch(http_get=self.http(), cred_path=cred, now=lambda: 2_000.0)
        self.assertEqual(r.error, "token_expired")
        self.assertEqual(self.calls, [])

    def test_missing_credentials_skips_request(self):
        r = claude.fetch(http_get=self.http(), cred_path=self.dir / "nope.json")
        self.assertEqual(r.error, "missing_credentials")
        cred = write_credentials(self.dir, include_oauth=False)
        r = claude.fetch(http_get=self.http(), cred_path=cred)
        self.assertEqual(r.error, "missing_credentials")
        self.assertEqual(self.calls, [])
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_claude.py -v`
Expected: os 5 de parse passam; os novos falham com `AttributeError: module 'providers.claude' has no attribute 'read_access_token'` (e similares)

- [ ] **Step 3: Implementar**

Substituir o bloco de imports de `collector/providers/claude.py` por:
```python
from __future__ import annotations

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
```

Acrescentar no fim do arquivo:
```python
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


def default_http_get(url: str, headers: dict, timeout: float) -> tuple[int, bytes]:
    request = urllib.request.Request(url, headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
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
    except OSError:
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
```

Nota: `json.loads(b'{"five_hour": {}}')` funciona com bytes; `parse` levanta `SchemaError` → `schema`.

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_claude.py -v`
Expected: 16 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/providers/claude.py collector/tests/test_claude.py
git commit -m "feat(collector): fetch Claude usage with read-only token access

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Provedor Antigravity — `parse()`

**Files:**
- Create: `collector/providers/antigravity.py`
- Test: `collector/tests/test_antigravity.py`

**Interfaces:**
- Consumes: `model.ProviderResult`, `model.SchemaError`, `model.pct`, `model.to_utc_iso`; `tests.helpers.load_fixture`.
- Produces: `providers.antigravity.parse(raw) -> ProviderResult`. Grupo cujo `name` começa com `"Gemini"` → campos principais; demais grupos → `extra` como `{"label", "five_hour", "weekly", "five_hour_resets_at", "weekly_resets_at"}`. Label: remove sufixo `" models"`/`" Models"` e troca `" and "` por `"/"`.

- [ ] **Step 1: Escrever o teste que falha**

`collector/tests/test_antigravity.py`:
```python
import copy
import unittest

from model import SchemaError
from providers import antigravity
from tests.helpers import load_fixture


class ParseTest(unittest.TestCase):
    def setUp(self):
        self.raw = load_fixture("agy_usage_ok.json")

    def groups(self, raw):
        return raw["command"]["data"]["groups"]

    def test_parses_real_fixture(self):
        r = antigravity.parse(self.raw)
        self.assertEqual(r.five_hour, 0)
        self.assertEqual(r.weekly, 3)
        self.assertEqual(r.five_hour_resets_at, "2026-12-20T18:49:59Z")
        self.assertEqual(r.weekly_resets_at, "2026-12-22T22:48:26Z")
        self.assertEqual(r.extra, [{
            "label": "Claude/GPT", "five_hour": 0, "weekly": 0,
            "five_hour_resets_at": None, "weekly_resets_at": None,
        }])
        self.assertIsNone(r.error)

    def test_missing_gemini_group_is_schema_error(self):
        raw = copy.deepcopy(self.raw)
        raw["command"]["data"]["groups"] = self.groups(raw)[1:]
        with self.assertRaises(SchemaError):
            antigravity.parse(raw)

    def test_missing_window_is_schema_error(self):
        raw = copy.deepcopy(self.raw)
        gemini = self.groups(raw)[0]
        gemini["buckets"] = [b for b in gemini["buckets"] if b["window"] != "5h"]
        with self.assertRaises(SchemaError):
            antigravity.parse(raw)

    def test_bad_fraction_is_schema_error(self):
        raw = copy.deepcopy(self.raw)
        self.groups(raw)[0]["buckets"][0]["remaining_fraction"] = "x"
        with self.assertRaises(SchemaError):
            antigravity.parse(raw)

    def test_wrong_root_is_schema_error(self):
        for raw in ([], {}, {"command": {"data": {"groups": "nope"}}}):
            with self.subTest(raw=raw), self.assertRaises(SchemaError):
                antigravity.parse(raw)


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_antigravity.py -v`
Expected: ERROR com `ImportError: cannot import name 'antigravity' from 'providers'`

- [ ] **Step 3: Implementar a parte de parse em `collector/providers/antigravity.py`**

```python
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
```

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_antigravity.py -v`
Expected: 5 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/providers/antigravity.py collector/tests/test_antigravity.py
git commit -m "feat(collector): parse Antigravity usage from agy CLI output

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Provedor Antigravity — `fetch()` via `agy`

**Files:**
- Modify: `collector/providers/antigravity.py` (acrescentar imports, constantes e funções)
- Test: `collector/tests/test_antigravity.py` (acrescentar classes)

**Interfaces:**
- Consumes: `parse` (Task 4); constantes de erro de `model`; `tests.helpers.fixture_text`.
- Produces:
  - `providers.antigravity.TIMEOUT_S = 30`
  - `find_agy() -> str | None` (PATH, depois `~/.local/bin/agy`)
  - `default_run(cmd: list[str], env: dict, timeout: float) -> tuple[int, str, str]`
  - `fetch(run=default_run, find=find_agy) -> ProviderResult` — nunca levanta para timeout/CLI ausente/saída inválida.

- [ ] **Step 1: Escrever os testes que falham**

Acrescentar ao topo de `collector/tests/test_antigravity.py`:
```python
import json
import os
import subprocess
import tempfile
from pathlib import Path
from unittest import mock

from tests.helpers import fixture_text
```

Acrescentar antes de `if __name__ == "__main__":`:
```python
class FetchTest(unittest.TestCase):
    def setUp(self):
        self.calls = []

    def runner(self, code=0, out=None, err="", exc=None):
        def run(cmd, env, timeout):
            self.calls.append((cmd, env, timeout))
            if exc is not None:
                raise exc
            return code, fixture_text("agy_usage_ok.json") if out is None else out, err
        return run

    def fetch(self, **kwargs):
        return antigravity.fetch(run=self.runner(**kwargs), find=lambda: "/opt/agy")

    def test_success_runs_official_cli(self):
        r = self.fetch()
        self.assertIsNone(r.error)
        self.assertEqual((r.five_hour, r.weekly), (0, 3))
        cmd, env, timeout = self.calls[0]
        self.assertEqual(cmd, ["/opt/agy", "usage", "--output-format", "json"])
        self.assertEqual(env["AGY_CLI_DISABLE_AUTO_UPDATE"], "true")
        self.assertEqual(timeout, 30)

    def test_cli_not_found(self):
        r = antigravity.fetch(run=self.runner(), find=lambda: None)
        self.assertEqual(r.error, "cli_missing")
        self.assertEqual(self.calls, [])
        self.assertEqual(self.fetch(exc=FileNotFoundError()).error, "cli_missing")

    def test_timeout(self):
        self.assertEqual(self.fetch(exc=subprocess.TimeoutExpired("agy", 30)).error, "timeout")

    def test_login_required(self):
        out = json.dumps({"status": "ERROR", "response": "Please sign in with agy first"})
        self.assertEqual(self.fetch(code=1, out=out).error, "missing_credentials")

    def test_garbage_output_is_schema(self):
        self.assertEqual(self.fetch(code=1, out="oops").error, "schema")

    def test_success_with_bad_shape_is_schema(self):
        out = json.dumps({"status": "SUCCESS", "command": {}})
        self.assertEqual(self.fetch(out=out).error, "schema")


class FindAgyTest(unittest.TestCase):
    def test_falls_back_to_local_bin(self):
        with tempfile.TemporaryDirectory() as d:
            agy = Path(d) / ".local" / "bin" / "agy"
            agy.parent.mkdir(parents=True)
            agy.write_text("#!/bin/sh\n")
            os.chmod(agy, 0o755)
            with mock.patch("shutil.which", return_value=None), \
                 mock.patch("pathlib.Path.home", return_value=Path(d)):
                self.assertEqual(antigravity.find_agy(), str(agy))

    def test_none_when_absent(self):
        with tempfile.TemporaryDirectory() as d, \
             mock.patch("shutil.which", return_value=None), \
             mock.patch("pathlib.Path.home", return_value=Path(d)):
            self.assertIsNone(antigravity.find_agy())
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_antigravity.py -v`
Expected: parse passa; novos falham com `AttributeError: module 'providers.antigravity' has no attribute 'fetch'` / `'find_agy'`

- [ ] **Step 3: Implementar**

Substituir o bloco de imports de `collector/providers/antigravity.py` por:
```python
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
```

Acrescentar no fim do arquivo:
```python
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
    proc = subprocess.run(cmd, env=env, timeout=timeout, capture_output=True, text=True)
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
    except FileNotFoundError:
        return ProviderResult.failure(ERR_CLI_MISSING)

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
```

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_antigravity.py -v`
Expected: 13 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/providers/antigravity.py collector/tests/test_antigravity.py
git commit -m "feat(collector): fetch Antigravity usage via official agy CLI

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 6: `Schedule` — intervalo, backoff e bloqueio por token

**Files:**
- Create: `collector/schedule.py`
- Test: `collector/tests/test_schedule.py`

**Interfaces:**
- Consumes: `model.ERR_RATE_LIMITED`, `model.ERR_TOKEN_EXPIRED`.
- Produces: `schedule.Schedule` com `BASE_S = 180`, `CAP_S = 1800`, `interval() -> int`, `is_due(now: float, fingerprint, force: bool = False) -> bool`, `record(error: str | None, now: float, fingerprint) -> None`.
  - Regras: primeira chamada sempre devida; após `record`, próxima em `now + interval()`; `interval = min(180 * 2**k, 1800)`; `force` pula a espera só se `k == 0`; após `token_expired`, fica bloqueado (mesmo com `force`) até `fingerprint` mudar.

- [ ] **Step 1: Escrever o teste que falha**

`collector/tests/test_schedule.py`:
```python
import unittest

from schedule import Schedule


class ScheduleTest(unittest.TestCase):
    def test_first_call_is_due(self):
        self.assertTrue(Schedule().is_due(0.0, None))

    def test_waits_base_interval_after_success(self):
        s = Schedule()
        s.record(None, 1000.0, None)
        self.assertFalse(s.is_due(1179.0, None))
        self.assertTrue(s.is_due(1180.0, None))

    def test_rate_limit_backoff_sequence(self):
        s = Schedule()
        self.assertEqual(s.interval(), 180)
        seen = []
        for _ in range(5):
            s.record("rate_limited", 0.0, None)
            seen.append(s.interval())
        self.assertEqual(seen, [360, 720, 1440, 1800, 1800])

    def test_success_resets_backoff(self):
        s = Schedule()
        s.record("rate_limited", 0.0, None)
        s.record("rate_limited", 0.0, None)
        s.record(None, 0.0, None)
        self.assertEqual(s.interval(), 180)

    def test_other_errors_use_base_interval(self):
        s = Schedule()
        s.record("rate_limited", 0.0, None)
        s.record("http_503", 0.0, None)
        self.assertEqual(s.interval(), 180)

    def test_force_skips_normal_wait(self):
        s = Schedule()
        s.record(None, 1000.0, None)
        self.assertTrue(s.is_due(1001.0, None, force=True))

    def test_force_respects_rate_limit_backoff(self):
        s = Schedule()
        s.record("rate_limited", 1000.0, None)
        self.assertFalse(s.is_due(1001.0, None, force=True))

    def test_token_expired_blocks_until_fingerprint_changes(self):
        s = Schedule()
        s.record("token_expired", 1000.0, 111)
        self.assertFalse(s.is_due(99_999.0, 111))
        self.assertFalse(s.is_due(99_999.0, 111, force=True))
        self.assertTrue(s.is_due(1001.0, 222))

    def test_success_after_block_unblocks(self):
        s = Schedule()
        s.record("token_expired", 1000.0, 111)
        s.record(None, 2000.0, 222)
        self.assertTrue(s.is_due(2180.0, 222))


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_schedule.py -v`
Expected: ERROR com `ModuleNotFoundError: No module named 'schedule'`

- [ ] **Step 3: Implementar `collector/schedule.py`**

```python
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
```

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_schedule.py -v`
Expected: 9 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/schedule.py collector/tests/test_schedule.py
git commit -m "feat(collector): add polling schedule with 429 backoff and token block

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 7: `status_writer` — mesclar, carregar, gravar atômico

**Files:**
- Create: `collector/status_writer.py`
- Test: `collector/tests/test_status_writer.py`

**Interfaces:**
- Consumes: `model.ProviderResult`.
- Produces:
  - `status_writer.SCHEMA_VERSION = 1`
  - `merge(previous: dict | None, name: str, result: ProviderResult, now_iso: str) -> dict` — retorna **novo** dict (não altera `previous`). Sucesso: grava valores + `fetched_at = now_iso` + `error: None`. Erro: mantém valores e `fetched_at` anteriores do provedor (ou `None`), `extra` anterior (ou `[]`), e grava `error`.
  - `load(path) -> dict | None` — `None` se ausente, JSON inválido, `schema_version != 1` ou `providers` não for dict.
  - `write_atomic(path, data: dict) -> None` — grava `<nome>.tmp` no mesmo diretório e `os.replace`. Pode levantar `OSError` (tratado em `main`).

- [ ] **Step 1: Escrever o teste que falha**

`collector/tests/test_status_writer.py`:
```python
import json
import tempfile
import unittest
from pathlib import Path

from model import ProviderResult
from status_writer import load, merge, write_atomic

OK = ProviderResult(five_hour=22, weekly=27, five_hour_resets_at="2026-12-20T18:30:00Z",
                    weekly_resets_at="2026-12-22T10:00:00Z",
                    extra=[{"label": "Claude/GPT", "five_hour": 0, "weekly": 0}])


class MergeTest(unittest.TestCase):
    def test_success_writes_values(self):
        s = merge(None, "claude", OK, "2026-12-20T12:00:00Z")
        self.assertEqual(s["schema_version"], 1)
        self.assertEqual(s["updated_at"], "2026-12-20T12:00:00Z")
        self.assertEqual(s["providers"]["claude"], {
            "five_hour": 22, "weekly": 27,
            "five_hour_resets_at": "2026-12-20T18:30:00Z",
            "weekly_resets_at": "2026-12-22T10:00:00Z",
            "extra": [{"label": "Claude/GPT", "five_hour": 0, "weekly": 0}],
            "fetched_at": "2026-12-20T12:00:00Z",
            "error": None,
        })

    def test_error_keeps_last_good_values(self):
        first = merge(None, "claude", OK, "2026-12-20T12:00:00Z")
        second = merge(first, "claude", ProviderResult.failure("rate_limited"), "2026-12-20T12:03:00Z")
        entry = second["providers"]["claude"]
        self.assertEqual((entry["five_hour"], entry["weekly"]), (22, 27))
        self.assertEqual(entry["fetched_at"], "2026-12-20T12:00:00Z")
        self.assertEqual(entry["error"], "rate_limited")
        self.assertEqual(second["updated_at"], "2026-12-20T12:03:00Z")
        self.assertIsNone(first["providers"]["claude"]["error"])  # previous not mutated

    def test_error_without_history(self):
        entry = merge(None, "claude", ProviderResult.failure("schema"), "t")["providers"]["claude"]
        self.assertIsNone(entry["five_hour"])
        self.assertIsNone(entry["fetched_at"])
        self.assertEqual(entry["extra"], [])
        self.assertEqual(entry["error"], "schema")

    def test_other_providers_untouched(self):
        s = merge(None, "claude", OK, "t1")
        s = merge(s, "antigravity", ProviderResult(five_hour=0, weekly=3), "t2")
        self.assertEqual(s["providers"]["claude"]["fetched_at"], "t1")
        self.assertEqual(s["providers"]["antigravity"]["weekly"], 3)


class FileTest(unittest.TestCase):
    def test_round_trip_and_no_tmp_left(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "status.json"
            data = merge(None, "claude", OK, "t")
            write_atomic(path, data)
            self.assertEqual(load(path), data)
            self.assertFalse((Path(d) / "status.json.tmp").exists())

    def test_overwrites_existing(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "status.json"
            write_atomic(path, merge(None, "claude", OK, "t1"))
            write_atomic(path, merge(None, "claude", OK, "t2"))
            self.assertEqual(load(path)["updated_at"], "t2")

    def test_load_rejects_bad_files(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "status.json"
            self.assertIsNone(load(path))
            for content in ("{truncated", json.dumps({"schema_version": 2, "providers": {}}),
                            json.dumps({"schema_version": 1, "providers": []}), "[]"):
                path.write_text(content, encoding="utf-8")
                with self.subTest(content=content):
                    self.assertIsNone(load(path))


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_status_writer.py -v`
Expected: ERROR com `ModuleNotFoundError: No module named 'status_writer'`

- [ ] **Step 3: Implementar `collector/status_writer.py`**

```python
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
        old = providers.get(name) or {}
        entry = {key: old.get(key) for key in _KEPT_ON_ERROR}
        entry["extra"] = entry["extra"] or []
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
```

- [ ] **Step 4: Rodar e ver passar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p test_status_writer.py -v`
Expected: 7 testes, `OK`

- [ ] **Step 5: Commit**

```bash
git add collector/status_writer.py collector/tests/test_status_writer.py
git commit -m "feat(collector): add status.json merge, load and atomic write

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 8: `main.py` — ciclo, refresh, CLI e teste de vazamento de token

**Files:**
- Create: `collector/main.py`
- Test: `collector/tests/test_main.py`
- Test: `collector/tests/test_no_token_leak.py`

**Interfaces:**
- Consumes: `providers.claude.fetch`, `providers.claude.credentials_fingerprint`, `providers.antigravity.fetch`, `schedule.Schedule`, `status_writer.load/merge/write_atomic`, `model.ProviderResult`, `model.ERR_INTERNAL`, `model.epoch_to_iso`.
- Produces:
  - `main.DEFAULT_STATUS_PATH = "/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json"`, `main.TICK_S = 5`
  - `main.Provider(name: str, fetch: Callable[[], ProviderResult], fingerprint: Callable[[], object], schedule: Schedule)` (dataclass)
  - `main.build_providers() -> list[Provider]`
  - `main.run_cycle(providers, status: dict | None, now: float, force: bool, log=log) -> tuple[dict | None, bool]`
  - `main.consume_refresh(path: Path) -> bool`
  - `main.main(argv: list[str] | None = None) -> int` — flag `--once` roda um ciclo forçado e sai. Env `MWT_STATUS_PATH` sobrescreve o caminho. `refresh.request` fica no mesmo diretório do `status.json`.
  - Contrato para o Plano 2: a pílula cria `refresh.request` vazio ao lado do `status.json` para pedir atualização.

- [ ] **Step 1: Escrever os testes que falham**

`collector/tests/test_main.py`:
```python
import os
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import main
from main import Provider, consume_refresh, run_cycle
from model import ProviderResult
from schedule import Schedule
from status_writer import load


def make(name, result):
    return Provider(name, lambda: result, lambda: None, Schedule())


class RunCycleTest(unittest.TestCase):
    def test_runs_due_providers_and_merges(self):
        logs = []
        status, changed = run_cycle([make("a", ProviderResult(five_hour=10, weekly=20))],
                                    None, 1000.0, False, logs.append)
        self.assertTrue(changed)
        self.assertEqual(status["providers"]["a"]["five_hour"], 10)
        self.assertEqual(status["updated_at"], "1970-01-01T00:16:40Z")
        self.assertEqual(len(logs), 1)
        self.assertIn("a error=-", logs[0])

    def test_skips_when_not_due(self):
        p = make("a", ProviderResult(five_hour=1, weekly=2))
        status, _ = run_cycle([p], None, 1000.0, False, lambda m: None)
        _, changed = run_cycle([p], status, 1001.0, False, lambda m: None)
        self.assertFalse(changed)

    def test_force_reruns(self):
        p = make("a", ProviderResult(five_hour=1, weekly=2))
        status, _ = run_cycle([p], None, 1000.0, False, lambda m: None)
        _, changed = run_cycle([p], status, 1001.0, True, lambda m: None)
        self.assertTrue(changed)

    def test_unexpected_exception_is_internal_and_message_not_logged(self):
        def boom():
            raise RuntimeError("secret-detail")
        logs = []
        status, _ = run_cycle([Provider("a", boom, lambda: None, Schedule())],
                              None, 0.0, False, logs.append)
        self.assertEqual(status["providers"]["a"]["error"], "internal")
        joined = "\n".join(logs)
        self.assertIn("RuntimeError", joined)
        self.assertNotIn("secret-detail", joined)

    def test_one_failing_provider_does_not_stop_others(self):
        def boom():
            raise RuntimeError("x")
        providers = [Provider("a", boom, lambda: None, Schedule()),
                     make("b", ProviderResult(five_hour=5, weekly=6))]
        status, _ = run_cycle(providers, None, 0.0, False, lambda m: None)
        self.assertEqual(status["providers"]["b"]["weekly"], 6)


class RefreshTest(unittest.TestCase):
    def test_consume_refresh(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "refresh.request"
            self.assertFalse(consume_refresh(path))
            path.touch()
            self.assertTrue(consume_refresh(path))
            self.assertFalse(path.exists())


class MainOnceTest(unittest.TestCase):
    def test_once_writes_status_file(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "sub" / "status.json"
            with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": str(path)}), \
                 mock.patch("main.build_providers",
                            return_value=[make("a", ProviderResult(five_hour=10, weekly=20))]), \
                 mock.patch("main.log"):
                self.assertEqual(main.main(["--once"]), 0)
            self.assertEqual(load(path)["providers"]["a"]["weekly"], 20)


if __name__ == "__main__":
    unittest.main()
```

`collector/tests/test_no_token_leak.py`:
```python
"""Security regression test: the token must never reach status.json or logs."""
import tempfile
import unittest
import urllib.error
from pathlib import Path

from main import Provider, run_cycle
from providers import claude
from schedule import Schedule
from status_writer import write_atomic
from tests.helpers import DECOY_MCP_TOKEN, SENTINEL_TOKEN, fixture_bytes, write_credentials


def responder(status, body):
    return lambda: (status, body)


def raiser(exc):
    def f():
        raise exc
    return f


SCENARIOS = {
    "ok": responder(200, fixture_bytes("claude_usage_ok.json")),
    "unauthorized": responder(401, b""),
    "rate_limited": responder(429, b""),
    "server_error": responder(503, b""),
    "bad_json": responder(200, b"{not json"),
    "timeout": raiser(TimeoutError()),
    "network": raiser(urllib.error.URLError("dns")),
    # Worst case: an unexpected exception whose message contains the token.
    "unexpected": raiser(RuntimeError(f"boom Bearer {SENTINEL_TOKEN}")),
}


class NoTokenLeakTest(unittest.TestCase):
    def test_token_never_reaches_status_or_logs(self):
        with tempfile.TemporaryDirectory() as d:
            cred = write_credentials(Path(d))
            out = Path(d) / "status.json"
            for name, behaviour in SCENARIOS.items():
                with self.subTest(scenario=name):
                    seen_headers = []
                    logs = []

                    def http_get(url, headers, timeout, behaviour=behaviour):
                        seen_headers.append(dict(headers))
                        return behaviour()

                    provider = Provider(
                        "claude",
                        lambda http_get=http_get: claude.fetch(http_get=http_get, cred_path=cred),
                        lambda: None,
                        Schedule(),
                    )
                    status, _ = run_cycle([provider], None, 1000.0, False, logs.append)
                    write_atomic(out, status)

                    # Sanity: the sentinel really was used, so the test is not vacuous.
                    self.assertEqual(seen_headers[0]["Authorization"], f"Bearer {SENTINEL_TOKEN}")
                    written = out.read_text(encoding="utf-8")
                    logged = "\n".join(logs)
                    for secret in (SENTINEL_TOKEN, DECOY_MCP_TOKEN, "REFRESH-must-never-be-used"):
                        self.assertNotIn(secret, written)
                        self.assertNotIn(secret, logged)


if __name__ == "__main__":
    unittest.main()
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `python3 -m unittest discover -s collector/tests -t collector -p "test_*main*.py" -v && python3 -m unittest discover -s collector/tests -t collector -p test_no_token_leak.py -v`
Expected: ERROR com `ModuleNotFoundError: No module named 'main'`

- [ ] **Step 3: Implementar `collector/main.py`**

```python
#!/usr/bin/env python3
"""MyWidgetTokens collector: polls usage providers and writes status.json for the Windows pill.

Security rules (see spec section 2): no secrets in status.json or logs; logs carry only
provider name, error code, duration and next interval; never log exception messages.
"""
from __future__ import annotations

import argparse
import os
import signal
import sys
import threading
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Callable

from model import ERR_INTERNAL, ProviderResult, epoch_to_iso
from providers import antigravity, claude
from schedule import Schedule
from status_writer import load, merge, write_atomic

DEFAULT_STATUS_PATH = "/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json"
TICK_S = 5


@dataclass
class Provider:
    name: str
    fetch: Callable[[], ProviderResult]
    fingerprint: Callable[[], object]
    schedule: Schedule


def build_providers() -> list[Provider]:
    return [
        Provider("claude", claude.fetch, claude.credentials_fingerprint, Schedule()),
        Provider("antigravity", antigravity.fetch, lambda: None, Schedule()),
    ]


def log(message: str) -> None:
    print(f"{time.strftime('%Y-%m-%d %H:%M:%S')} {message}", file=sys.stderr, flush=True)


def run_cycle(providers: list[Provider], status: dict | None, now: float, force: bool,
              log: Callable[[str], None] = log) -> tuple[dict | None, bool]:
    changed = False
    for provider in providers:
        fingerprint = provider.fingerprint()
        if not provider.schedule.is_due(now, fingerprint, force):
            continue
        started = time.monotonic()
        try:
            result = provider.fetch()
        except Exception as exc:  # message deliberately not logged: it may carry request data
            log(f"{provider.name} unexpected {type(exc).__name__}")
            result = ProviderResult.failure(ERR_INTERNAL)
        provider.schedule.record(result.error, now, fingerprint)
        status = merge(status, provider.name, result, epoch_to_iso(now))
        log(f"{provider.name} error={result.error or '-'} "
            f"took={time.monotonic() - started:.1f}s next_in={provider.schedule.interval()}s")
        changed = True
    return status, changed


def consume_refresh(path: Path) -> bool:
    try:
        path.unlink()
        return True
    except OSError:
        return False


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="MyWidgetTokens usage collector")
    parser.add_argument("--once", action="store_true", help="run one forced cycle and exit")
    args = parser.parse_args(argv)

    status_path = Path(os.environ.get("MWT_STATUS_PATH", DEFAULT_STATUS_PATH))
    status_path.parent.mkdir(parents=True, exist_ok=True)
    refresh_path = status_path.with_name("refresh.request")
    providers = build_providers()
    status = load(status_path)

    stop = threading.Event()
    for sig in (signal.SIGTERM, signal.SIGINT):
        signal.signal(sig, lambda *_: stop.set())

    pending_write = False
    while True:
        force = args.once or consume_refresh(refresh_path)
        status, changed = run_cycle(providers, status, time.time(), force, log)
        if (changed or pending_write) and status is not None:
            try:
                write_atomic(status_path, status)
                pending_write = False
            except OSError as exc:  # e.g. the pill holds the file open; retry next tick
                log(f"write failed {type(exc).__name__}; retrying")
                pending_write = True
        if args.once or stop.wait(TICK_S):
            break
    log("collector stopped")
    return 0


if __name__ == "__main__":
    sys.exit(main())
```

- [ ] **Step 4: Rodar a suíte inteira**

Run: `python3 -m unittest discover -s collector/tests -t collector -v`
Expected: todos os testes (Tasks 1–8, 62 no total) `OK`. Se `test_no_token_leak` falhar, **pare**: é violação de segurança, não ajuste o teste.

- [ ] **Step 5: Commit**

```bash
git add collector/main.py collector/tests/test_main.py collector/tests/test_no_token_leak.py
git commit -m "feat(collector): add main loop, refresh trigger and token-leak regression test

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 9: Verificação real + README

**Files:**
- Create: `collector/README.md`

**Interfaces:**
- Consumes: `collector/main.py` completo.
- Produces: confirmação de que o coletor funciona contra as APIs reais, no caminho do Windows e via `wsl.exe --exec` (como a pílula vai iniciá-lo).

- [ ] **Step 1: Rodada única em caminho temporário**

Run: `MWT_STATUS_PATH=/tmp/mwt/status.json python3 collector/main.py --once && cat /tmp/mwt/status.json`
Expected: stderr com duas linhas `claude error=-` e `antigravity error=-`; JSON com `schema_version: 1`, números em `claude.five_hour/weekly` e `antigravity.five_hour/weekly`, `extra` com `Claude/GPT`.

- [ ] **Step 2: Conferir que nenhum segredo foi gravado**

Run: `python3 -I -c 'import json,os; t=json.load(open(os.path.expanduser("~/.claude/.credentials.json")))["claudeAiOauth"]["accessToken"]; s=open("/tmp/mwt/status.json").read(); print("LEAK" if t in s or "Bearer" in s else "clean")'`
Expected: `clean`

- [ ] **Step 3: Rodada única no caminho do Windows, via `wsl.exe --exec`**

Run: `wsl.exe -d Ubuntu-24.04 --exec python3 "$PWD/collector/main.py" --once && cat /mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json`
Expected: mesmas duas linhas sem erro (em especial `antigravity error=-`, provando que o fallback `~/.local/bin/agy` funciona sem o perfil do shell) e o arquivo existe no lado Windows.

- [ ] **Step 4: Loop + refresh manual**

Run (terminal 1): `python3 collector/main.py`
Run (terminal 2, após a primeira rodada): `touch /mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/refresh.request`
Expected: em até 5 s o terminal 1 mostra nova rodada dos dois provedores e o arquivo `refresh.request` some. `Ctrl+C` no terminal 1 imprime `collector stopped` e encerra sem traceback.

- [ ] **Step 5: Escrever `collector/README.md`**

```markdown
# Coletor MyWidgetTokens

Consulta o uso de limites do Claude e do Antigravity e grava `status.json` para a pílula do Windows.

## Segurança
- Claude: lê só `claudeAiOauth.accessToken`/`expiresAt` de `~/.claude/.credentials.json`; nunca renova token.
- Antigravity: não lê token; usa `agy usage --output-format json`.
- Rede: só `https://api.anthropic.com/api/oauth/usage`.
- `tests/test_no_token_leak.py` garante que o token não vai para o JSON nem para o log.

## Rodar
    python3 collector/main.py            # loop (a cada 3 min; Ctrl+C para sair)
    python3 collector/main.py --once     # uma rodada e sai

Saída padrão: `/mnt/c/Users/lfsouza/AppData/Local/MyWidgetTokens/status.json`
(trocar com a variável `MWT_STATUS_PATH`). Para forçar atualização, crie
`refresh.request` na mesma pasta.

## Testes
    python3 -m unittest discover -s collector/tests -t collector -v
```

- [ ] **Step 6: Commit**

```bash
git add collector/README.md
git commit -m "docs(collector): add run and test instructions

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
