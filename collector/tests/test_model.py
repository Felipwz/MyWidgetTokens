import unittest

from model import (ProviderResult, SchemaError, epoch_to_iso, http_error, pct,
                   to_utc_iso)


class PctTest(unittest.TestCase):
    def test_rounds_half_up(self):
        self.assertEqual(pct(4.5), 5)
        self.assertEqual(pct(22.4), 22)
        self.assertEqual(pct((1 - 0.9703330397605896) * 100), 3)

    def test_clamps_to_0_100(self):
        self.assertEqual(pct(-3), 0)
        self.assertEqual(pct(140), 100)

    def test_non_finite_is_schema_error(self):
        for bad in (float("nan"), float("inf"), float("-inf")):
            with self.subTest(bad=bad), self.assertRaises(SchemaError):
                pct(bad)

    def test_int_too_large_for_float_is_schema_error(self):
        with self.assertRaises(SchemaError):
            pct(10 ** 400)


class IsoTest(unittest.TestCase):
    def test_out_of_range_offset_returns_none(self):
        self.assertIsNone(to_utc_iso("0001-01-01T00:00:00+05:00"))

    def test_offset_becomes_z(self):
        self.assertEqual(to_utc_iso("2026-12-20T18:30:00+00:00"), "2026-12-20T18:30:00Z")

    def test_z_is_kept(self):
        self.assertEqual(to_utc_iso("2026-12-22T22:48:26Z"), "2026-12-22T22:48:26Z")

    def test_other_offset_and_fraction_converted(self):
        self.assertEqual(to_utc_iso("2026-12-20T15:30:00.123-03:00"), "2026-12-20T18:30:00Z")

    def test_nanosecond_fraction_with_z(self):
        self.assertEqual(to_utc_iso("2026-12-22T22:48:26.123456789Z"), "2026-12-22T22:48:26Z")

    def test_epoch_means_no_reset(self):
        self.assertIsNone(to_utc_iso("1970-01-01T00:00:00Z"))
        self.assertIsNone(to_utc_iso("0001-01-01T00:00:00Z"))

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
