import copy
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from model import SchemaError
from providers import antigravity
from tests.helpers import fixture_text, load_fixture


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

    def test_unhashable_window_is_schema_error(self):
        for bad in (["5h"], {"name": "5h"}):
            raw = copy.deepcopy(self.raw)
            self.groups(raw)[0]["buckets"][0]["window"] = bad
            with self.subTest(bad=bad), self.assertRaises(SchemaError):
                antigravity.parse(raw)

    def test_wrong_root_is_schema_error(self):
        for raw in ([], {}, {"command": {"data": {"groups": "nope"}}}):
            with self.subTest(raw=raw), self.assertRaises(SchemaError):
                antigravity.parse(raw)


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

    def test_undecodable_output_is_schema(self):
        exc = UnicodeDecodeError("utf-8", b"\xff", 0, 1, "invalid start byte")
        self.assertEqual(self.fetch(exc=exc).error, "schema")

    def test_unexecutable_cli_is_cli_missing(self):
        self.assertEqual(self.fetch(exc=PermissionError(13, "Permission denied")).error, "cli_missing")

    def test_nan_fraction_is_schema(self):
        raw = load_fixture("agy_usage_ok.json")
        for bucket in raw["command"]["data"]["groups"][0]["buckets"]:
            if bucket["window"] == "weekly":
                bucket["remaining_fraction"] = float("nan")
        self.assertEqual(self.fetch(out=json.dumps(raw)).error, "schema")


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


class DefaultRunTest(unittest.TestCase):
    def test_closes_stdin_and_decodes_utf8_with_replacement(self):
        done = subprocess.CompletedProcess(["agy"], 0, stdout="out", stderr="err")
        with mock.patch("subprocess.run", return_value=done) as run:
            result = antigravity.default_run(["agy"], {}, 5)
        self.assertEqual(result, (0, "out", "err"))
        run.assert_called_once_with(["agy"], env={}, timeout=5, capture_output=True,
                                    text=True, encoding="utf-8", errors="replace",
                                    stdin=subprocess.DEVNULL)


if __name__ == "__main__":
    unittest.main()
