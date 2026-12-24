"""Тесты баланса и дневного изменения (без сети и GUI)."""
import json
import os
import sys
import tempfile
import unittest
from datetime import date, datetime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import balance


class BalanceDailyTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self._old_env = os.environ.get("DEEPSEEK_WIDGET_BALANCE_CACHE")
        os.environ["DEEPSEEK_WIDGET_BALANCE_CACHE"] = os.path.join(self._tmp.name, "balance.json")
        self.addCleanup(self._restore_env)

    def _restore_env(self):
        if self._old_env is None:
            os.environ.pop("DEEPSEEK_WIDGET_BALANCE_CACHE", None)
        else:
            os.environ["DEEPSEEK_WIDGET_BALANCE_CACHE"] = self._old_env

    @staticmethod
    def result(cny, usd=0.0, text=None, ok=True):
        if text is None:
            text = f"¥ {cny:.2f} · $ {usd:.2f}"
        return balance.BalanceResult(
            ok=ok,
            status="ok" if ok else "error",
            text=text if ok else "",
            is_available=True,
            fetched_at=1.0,
            balances={"CNY": cny, "USD": usd} if ok else {},
        )

    def test_parse_balance_data_collects_balances(self):
        text, available, balances = balance.parse_balance_data({
            "is_available": True,
            "balance_infos": [
                {"currency": "CNY", "total_balance": "32.55"},
                {"currency": "USD", "total_balance": "0.00"},
            ],
        })
        self.assertEqual(text, "¥ 32.55 · $ 0.00")
        self.assertTrue(available)
        self.assertEqual(balances, {"CNY": 32.55, "USD": 0.0})

    def test_format_daily_change(self):
        self.assertEqual(
            balance.format_daily_change({"CNY": 33.55, "USD": 0.0}, {"CNY": 32.55, "USD": 0.0}),
            "+¥ 1.00",
        )
        self.assertEqual(
            balance.format_daily_change({"CNY": 31.99, "USD": 0.0}, {"CNY": 32.55, "USD": 0.0}),
            "−¥ 0.56",
        )
        self.assertEqual(
            balance.format_daily_change(
                {"CNY": 31.99, "USD": 5.5}, {"CNY": 32.55, "USD": 5.0}),
            "−¥ 0.56, +$ 0.50",
        )
        self.assertEqual(balance.format_daily_change({"CNY": 32.55}, {"CNY": 32.55}), "0.00")

    def test_display_adds_daily_change_and_stale_zero(self):
        day1 = datetime(2026, 12, 23, 10, 0)
        r = self.result(32.55, 0.0)
        balance.apply_daily_change(r, "key", now=day1)
        self.assertEqual(r.display(today=date(2026, 12, 23)),
                         "Баланс DeepSeek: ¥ 32.55 · $ 0.00 · за сутки 0.00")
        r2 = self.result(31.99, 0.0)
        balance.save_cache(r, "key")
        balance.apply_daily_change(r2, "key", now=day1)
        self.assertEqual(r2.display(today=date(2026, 12, 24)),
                         "Баланс DeepSeek: ¥ 31.99 · $ 0.00 · за сутки 0.00")

    def test_daily_baseline_sequence_and_errors(self):
        day1 = datetime(2026, 12, 23, 10, 0)
        r1 = balance.apply_daily_change(self.result(32.55, 0.0), "key", now=day1)
        balance.save_cache(r1, "key")
        self.assertEqual(r1.daily_date, "2026-12-23")

        r2 = balance.apply_daily_change(self.result(31.95, 1.0), "key", now=day1)
        self.assertEqual(r2.daily_baseline, {"CNY": 32.55, "USD": 0.0})
        balance.save_cache(r2, "key")
        self.assertEqual(r2.display(today=date(2026, 12, 23)),
                         "Баланс DeepSeek: ¥ 31.95 · $ 1.00 · за сутки −¥ 0.60, +$ 1.00")
        self.assertEqual(r2.daily_change_text(date(2026, 12, 23)), "−¥ 0.60, +$ 1.00")

        err = balance.BalanceResult(ok=False, status="error", error="нет связи")
        balance.save_cache(err, "key")
        saved = balance.load_cache()
        self.assertEqual(saved["daily_date"], "2026-12-23")
        self.assertEqual(saved["daily_baseline"], {"CNY": 32.55, "USD": 0.0})
        self.assertEqual(saved["last_balances"], {"CNY": 31.95, "USD": 1.0})
        loaded = balance.load_cached_result("key")
        self.assertFalse(loaded.ok)
        self.assertEqual(loaded.daily_date, "2026-12-23")
        with open(os.path.join(self._tmp.name, "balance.json"), encoding="utf-8") as fh:
            raw = fh.read()
        self.assertNotIn("api_key", raw)
        self.assertNotIn("sk-", raw)

        same_day = balance.apply_daily_change(self.result(30.0, 1.0), "key", now=day1)
        self.assertEqual(same_day.daily_baseline, {"CNY": 32.55, "USD": 0.0})

        day2 = datetime(2026, 12, 24, 9, 0)
        next_day = balance.apply_daily_change(self.result(40.0, 2.0), "key", now=day2)
        self.assertEqual(next_day.daily_baseline, {"CNY": 31.95, "USD": 1.0})
        balance.save_cache(next_day, "key")
        self.assertEqual(next_day.daily_change_text(date(2026, 12, 24)), "+¥ 8.05, +$ 1.00")

        gap_day = datetime(2026, 12, 26, 9, 0)
        after_gap = balance.apply_daily_change(self.result(50.0, 2.0), "key", now=gap_day)
        self.assertEqual(after_gap.daily_baseline, {"CNY": 50.0, "USD": 2.0})
        self.assertEqual(after_gap.daily_change_text(date(2026, 12, 26)), "0.00")

        other_key = balance.apply_daily_change(self.result(10.0, 0.0), "other", now=day1)
        self.assertEqual(other_key.daily_baseline, {"CNY": 10.0, "USD": 0.0})


if __name__ == "__main__":
    unittest.main(verbosity=2)
