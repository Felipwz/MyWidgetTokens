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

    def test_error_tolerates_corrupted_provider_entry(self):
        for corrupted in ("x", [1], 5):
            with self.subTest(corrupted=corrupted):
                previous = {"schema_version": 1, "providers": {"claude": corrupted}}
                entry = merge(previous, "claude", ProviderResult.failure("schema"), "t")["providers"]["claude"]
                self.assertIsNone(entry["five_hour"])
                self.assertEqual(entry["extra"], [])
                self.assertEqual(entry["error"], "schema")

    def test_error_copies_extra_instead_of_aliasing(self):
        first = merge(None, "claude", OK, "t1")
        second = merge(first, "claude", ProviderResult.failure("rate_limited"), "t2")
        self.assertEqual(second["providers"]["claude"]["extra"], first["providers"]["claude"]["extra"])
        self.assertIsNot(second["providers"]["claude"]["extra"], first["providers"]["claude"]["extra"])
        second["providers"]["claude"]["extra"][0]["label"] = "changed"
        self.assertEqual(first["providers"]["claude"]["extra"][0]["label"], "Claude/GPT")

    def test_recovers_after_error(self):
        first = merge(None, "claude", OK, "t1")
        failed = merge(first, "claude", ProviderResult.failure("rate_limited"), "t2")
        recovered = merge(failed, "claude", OK, "t3")
        entry = recovered["providers"]["claude"]
        self.assertIsNone(entry["error"])
        self.assertEqual(entry["fetched_at"], "t3")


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
