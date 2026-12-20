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
