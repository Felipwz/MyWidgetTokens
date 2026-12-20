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
