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
