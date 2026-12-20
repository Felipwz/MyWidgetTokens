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
