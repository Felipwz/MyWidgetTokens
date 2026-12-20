import copy
import http.client
import http.server
import os
import tempfile
import threading
import unittest
import urllib.error
from pathlib import Path
from unittest import mock

from model import SchemaError
from providers import claude
from tests.helpers import load_fixture
from tests.helpers import (DECOY_MCP_TOKEN, FAR_FUTURE_MS, SENTINEL_TOKEN,
                           fixture_bytes, write_credentials)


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

    def test_non_finite_utilization_is_schema_error(self):
        for bad in (float("nan"), float("inf")):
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

    def test_truncated_or_malformed_http_response_is_network(self):
        for exc in (http.client.IncompleteRead(b""), http.client.BadStatusLine("x")):
            with self.subTest(exc=type(exc).__name__):
                r = claude.fetch(http_get=self.http(exc=exc), cred_path=self.cred)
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


class NoRedirectTest(unittest.TestCase):
    """The Bearer token must never be forwarded to a redirect target."""

    def setUp(self):
        # Local server must bypass any http_proxy in the environment (urllib reads no_proxy per request).
        patcher = mock.patch.dict(os.environ, {"no_proxy": "127.0.0.1", "NO_PROXY": "127.0.0.1"})
        patcher.start()
        self.addCleanup(patcher.stop)

    def _serve(self, handler_cls):
        server = http.server.HTTPServer(("127.0.0.1", 0), handler_cls)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        self.addCleanup(thread.join)
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        return server.server_address[1]

    def test_redirect_is_not_followed_and_token_not_forwarded(self):
        received_b = []

        class TargetHandler(http.server.BaseHTTPRequestHandler):
            def do_GET(self):
                received_b.append(dict(self.headers))
                self.send_response(200)
                self.send_header("Content-Length", "0")
                self.end_headers()

            def log_message(self, *args):
                pass

        port_b = self._serve(TargetHandler)

        class RedirectHandler(http.server.BaseHTTPRequestHandler):
            def do_GET(self):
                self.send_response(302)
                self.send_header("Location", f"http://127.0.0.1:{port_b}/")
                self.send_header("Content-Length", "0")
                self.end_headers()

            def log_message(self, *args):
                pass

        port_a = self._serve(RedirectHandler)

        result = claude.default_http_get(f"http://127.0.0.1:{port_a}/",
                                         {"Authorization": "Bearer X"}, 5)
        self.assertEqual(result, (302, b""))
        self.assertEqual(received_b, [])


if __name__ == "__main__":
    unittest.main()
