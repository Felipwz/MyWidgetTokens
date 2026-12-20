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
