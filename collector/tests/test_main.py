import contextlib
import io
import os
import signal
import subprocess
import sys
import tempfile
import threading
import time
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


class ProviderIsolationTest(unittest.TestCase):
    def test_fingerprint_failure_does_not_stop_other_providers(self):
        def bad_fingerprint():
            raise RuntimeError("secret-detail")
        logs = []
        providers = [Provider("a", lambda: ProviderResult(five_hour=1, weekly=2), bad_fingerprint, Schedule()),
                     make("b", ProviderResult(five_hour=5, weekly=6))]
        status, changed = run_cycle(providers, None, 0.0, False, logs.append)
        self.assertTrue(changed)
        self.assertEqual(status["providers"]["b"]["weekly"], 6)
        joined = "\n".join(logs)
        self.assertIn("RuntimeError", joined)
        self.assertNotIn("secret-detail", joined)

    def test_merge_failure_does_not_stop_other_providers(self):
        real_merge = main.merge

        def flaky_merge(previous, name, result, now_iso):
            if name == "a":
                raise RuntimeError("secret-detail")
            return real_merge(previous, name, result, now_iso)

        logs = []
        providers = [make("a", ProviderResult(five_hour=1, weekly=2)),
                     make("b", ProviderResult(five_hour=5, weekly=6))]
        with mock.patch("main.merge", side_effect=flaky_merge):
            status, _ = run_cycle(providers, None, 0.0, False, logs.append)
        self.assertEqual(status["providers"]["b"]["weekly"], 6)
        self.assertNotIn("a", status["providers"])
        joined = "\n".join(logs)
        self.assertIn("RuntimeError", joined)
        self.assertNotIn("secret-detail", joined)


class MainOnceWriteFailureTest(unittest.TestCase):
    def test_once_returns_1_when_write_fails(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "status.json"
            with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": str(path)}), \
                 mock.patch("main.build_providers",
                            return_value=[make("a", ProviderResult(five_hour=10, weekly=20))]), \
                 mock.patch("main.write_atomic", side_effect=OSError("disk full")), \
                 mock.patch("main.log") as log:
                self.assertEqual(main.main(["--once"]), 1)
            self.assertFalse(path.exists())
            log.assert_any_call("write failed OSError")


class MainOnceNonOSErrorWriteTest(unittest.TestCase):
    def test_once_returns_1_for_non_oserror_write_failures(self):
        for exc in (TypeError("bad"), ValueError("bad")):
            with self.subTest(exc=type(exc).__name__):
                with tempfile.TemporaryDirectory() as d:
                    path = Path(d) / "status.json"
                    with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": str(path)}), \
                         mock.patch("main.build_providers",
                                    return_value=[make("a", ProviderResult(five_hour=10, weekly=20))]), \
                         mock.patch("main.write_atomic", side_effect=exc), \
                         mock.patch("main.log") as log:
                        self.assertEqual(main.main(["--once"]), 1)
                    self.assertFalse(path.exists())
                    log.assert_any_call(f"write failed {type(exc).__name__}")


class SignalHandlerTest(unittest.TestCase):
    def test_once_restores_signal_handlers(self):
        watched = (signal.SIGINT, signal.SIGTERM)
        before = {sig: signal.getsignal(sig) for sig in watched}
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "status.json"
            with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": str(path)}), \
                 mock.patch("main.build_providers",
                            return_value=[make("a", ProviderResult(five_hour=10, weekly=20))]), \
                 mock.patch("main.log"):
                self.assertEqual(main.main(["--once"]), 0)
        self.assertEqual({sig: signal.getsignal(sig) for sig in watched}, before)


class _LoopHang(Exception):
    pass


@contextlib.contextmanager
def watchdog(seconds=10):
    """Safety net: if the loop never stops, SIGALRM raises instead of hanging the suite."""
    def on_alarm(*_):
        raise _LoopHang("collector loop did not stop")
    previous = signal.getsignal(signal.SIGALRM)
    signal.signal(signal.SIGALRM, on_alarm)
    signal.alarm(seconds)
    try:
        yield
    finally:
        signal.alarm(0)
        signal.signal(signal.SIGALRM, previous)


def run_main_loop(tmpdir, providers, argv=None):
    """Run main.main() (no --once) in a temp dir with fast ticks. Returns (rc, log mock)."""
    with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": str(Path(tmpdir) / "status.json")}), \
         mock.patch("main.build_providers", return_value=providers), \
         mock.patch("main.TICK_S", 0.01), \
         mock.patch("main.log") as log, \
         watchdog():
        rc = main.main(argv or [])
    return rc, log


class MainLoopTest(unittest.TestCase):
    def test_sigterm_stops_loop_cleanly_and_restores_handlers(self):
        watched = (signal.SIGINT, signal.SIGTERM)
        before = {sig: signal.getsignal(sig) for sig in watched}
        calls = []

        def fetch():
            calls.append(1)
            if len(calls) == 1:
                signal.raise_signal(signal.SIGTERM)
            return ProviderResult(five_hour=10, weekly=20)

        with tempfile.TemporaryDirectory() as d:
            rc, log = run_main_loop(d, [Provider("a", fetch, lambda: None, Schedule())])
            self.assertEqual(rc, 0)
            self.assertEqual(len(calls), 1)
            self.assertEqual(load(Path(d) / "status.json")["providers"]["a"]["weekly"], 20)
            log.assert_any_call("collector stopped")
        self.assertEqual({sig: signal.getsignal(sig) for sig in watched}, before)

    def test_refresh_request_forces_second_cycle(self):
        with tempfile.TemporaryDirectory() as d:
            refresh = Path(d) / "refresh.request"
            calls = []

            def fetch():
                calls.append(1)
                if len(calls) == 1:
                    refresh.touch()  # the pill asks for a refresh while the schedule says "not due"
                else:
                    signal.raise_signal(signal.SIGTERM)
                return ProviderResult(five_hour=1, weekly=2)

            rc, _ = run_main_loop(d, [Provider("a", fetch, lambda: None, Schedule())])
            self.assertEqual(rc, 0)
            self.assertEqual(len(calls), 2)
            self.assertFalse(refresh.exists())

    def test_pending_write_is_retried_on_a_later_tick(self):
        real_write = main.write_atomic
        writes = []

        def flaky_write(path, data):
            writes.append(1)
            if len(writes) == 1:
                raise OSError("pill holds the file")
            real_write(path, data)
            signal.raise_signal(signal.SIGTERM)

        with tempfile.TemporaryDirectory() as d:
            providers = [Provider("a", lambda: ProviderResult(five_hour=10, weekly=20),
                                  lambda: None, Schedule())]
            with mock.patch("main.write_atomic", side_effect=flaky_write):
                rc, log = run_main_loop(d, providers)
            self.assertEqual(rc, 0)
            self.assertEqual(len(writes), 2)
            self.assertEqual(load(Path(d) / "status.json")["providers"]["a"]["weekly"], 20)
            log.assert_any_call("write failed OSError; retrying")


class _BrokenStderr:
    """Stands in for a stderr whose reader went away (BrokenPipeError) or was closed (ValueError)."""

    def __init__(self, exc):
        self.exc = exc

    def write(self, _text):
        raise self.exc

    def flush(self):
        raise self.exc


class StdinEofTest(unittest.TestCase):
    def test_watch_sets_stop_at_eof(self):
        stop = threading.Event()
        main.watch_stdin_eof(io.BytesIO(b"ignored data"), stop)
        self.assertTrue(stop.is_set())

    def test_watch_sets_stop_on_read_error(self):
        class Broken:
            def read(self, n):
                raise OSError("closed")
        stop = threading.Event()
        main.watch_stdin_eof(Broken(), stop)
        self.assertTrue(stop.is_set())

    def test_loop_exits_when_stdin_closes(self):
        calls = []

        def fetch():
            calls.append(1)
            return ProviderResult(five_hour=1, weekly=2)

        providers = [Provider("a", fetch, lambda: None, Schedule())]
        read_fd, write_fd = os.pipe()
        os.close(write_fd)  # nobody holds the write end: stdin is at EOF
        with os.fdopen(read_fd, "r") as fake_stdin, \
             tempfile.TemporaryDirectory() as d, mock.patch("main.sys.stdin", fake_stdin):
            rc, log = run_main_loop(d, providers, ["--exit-on-stdin-eof"])
        self.assertEqual(rc, 0)
        self.assertGreaterEqual(len(calls), 1)
        log.assert_any_call("collector stopped")


# Runs the real main() with one fake provider, so no network and no real credentials are touched.
STDIN_SCRIPT = """
import sys
sys.path.insert(0, sys.argv[1])
import main
from model import ProviderResult
from schedule import Schedule
main.build_providers = lambda: [main.Provider(
    "fake", lambda: ProviderResult(five_hour=1, weekly=2), lambda: None, Schedule())]
sys.exit(main.main(["--exit-on-stdin-eof"]))
"""
COLLECTOR_DIR = Path(__file__).resolve().parents[1]


class StdinEofProcessTest(unittest.TestCase):
    """Real interpreter, real stdin pipe. Guards against interpreter-shutdown aborts (SIGABRT)."""

    def _start(self, d):
        env = dict(os.environ, MWT_STATUS_PATH=str(Path(d) / "status.json"))
        return subprocess.Popen([sys.executable, "-c", STDIN_SCRIPT, str(COLLECTOR_DIR)],
                                stdin=subprocess.PIPE, stderr=subprocess.PIPE, env=env)

    def _wait_for_first_cycle(self, d, proc):
        """Status file appears after the first cycle, i.e. after the signal handlers are installed."""
        deadline = time.monotonic() + 20
        while not (Path(d) / "status.json").exists():
            if proc.poll() is not None or time.monotonic() > deadline:
                proc.kill()
                self.fail("collector never completed a cycle")
            time.sleep(0.05)

    def _finish(self, proc, what):
        """Wait for exit (never hang), return stderr bytes. Always reaps the child."""
        try:
            proc.wait(timeout=20)
        except subprocess.TimeoutExpired:
            self.fail(f"collector did not stop on {what}")
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
        err = proc.stderr.read()
        proc.stderr.close()
        return err

    def test_sigterm_with_stdin_open_exits_cleanly(self):
        with tempfile.TemporaryDirectory() as d:
            proc = self._start(d)
            try:
                self._wait_for_first_cycle(d, proc)
                proc.send_signal(signal.SIGTERM)  # stdin still open: the pill is alive
                err = self._finish(proc, "SIGTERM")
            finally:
                proc.stdin.close()
        self.assertEqual(proc.returncode, 0, err.decode(errors="replace"))
        self.assertNotIn(b"Fatal Python error", err)
        self.assertIn(b"collector stopped", err)

    def test_closing_stdin_exits_cleanly(self):
        with tempfile.TemporaryDirectory() as d:
            proc = self._start(d)
            try:
                self._wait_for_first_cycle(d, proc)
                proc.stdin.close()  # the pill is gone: EOF on our stdin
                err = self._finish(proc, "stdin EOF")
            finally:
                proc.stdin.close()
        self.assertEqual(proc.returncode, 0, err.decode(errors="replace"))
        self.assertNotIn(b"Fatal Python error", err)


class LogGuardTest(unittest.TestCase):
    def test_log_never_raises_when_stderr_is_broken(self):
        for exc in (BrokenPipeError(), ValueError("I/O operation on closed file")):
            with self.subTest(exc=type(exc).__name__), \
                 mock.patch("sys.stderr", _BrokenStderr(exc)):
                main.log("x")  # must not raise

    def test_run_cycle_survives_broken_stderr_when_provider_raises(self):
        def boom():
            raise RuntimeError("x")
        with mock.patch("sys.stderr", _BrokenStderr(BrokenPipeError())):
            status, changed = run_cycle([Provider("a", boom, lambda: None, Schedule())],
                                        None, 0.0, False)
        self.assertTrue(changed)
        self.assertEqual(status["providers"]["a"]["error"], "internal")


class BuildProvidersTest(unittest.TestCase):
    def test_antigravity_only_when_agy_found(self):
        with mock.patch("main.antigravity.find_agy", return_value=None):
            self.assertEqual([p.name for p in main.build_providers()], ["claude"])
        with mock.patch("main.antigravity.find_agy", return_value="/usr/bin/agy"):
            self.assertEqual([p.name for p in main.build_providers()], ["claude", "antigravity"])


class StatusPathRequiredTest(unittest.TestCase):
    def test_missing_env_returns_2_and_writes_nothing(self):
        env = {k: v for k, v in os.environ.items() if k != "MWT_STATUS_PATH"}
        with mock.patch.dict(os.environ, env, clear=True), \
             mock.patch("main.build_providers") as build:
            self.assertEqual(main.main(["--once"]), 2)
            build.assert_not_called()

    def test_empty_env_returns_2(self):
        with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": ""}):
            self.assertEqual(main.main(["--once"]), 2)


if __name__ == "__main__":
    unittest.main()
