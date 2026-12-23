"""Модульные тесты логики виджета (без запуска GUI)."""
import sys
import unittest
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import config
import logic


def msk(y, mo, d, h, mi, s=0):
    return datetime(y, mo, d, h, mi, s, tzinfo=logic.MSK)


class ParseWindowsTests(unittest.TestCase):
    def test_default_parse_and_format(self):
        w = logic.parse_windows(logic.DEFAULT_WINDOWS)
        self.assertEqual([(x.start_text, x.end_text) for x in w],
                         [("04:00", "07:00"), ("09:00", "13:00")])
        self.assertEqual(logic.format_windows(w), "04:00-07:00, 09:00-13:00")

    def test_parse_string_with_various_separators(self):
        w = logic.parse_windows("09:00–13:00, 04:00 - 07:00")
        self.assertEqual([x.label for x in w], ["04:00–07:00", "09:00–13:00"])

    def test_invalid_windows(self):
        for bad in ["", "25:00-26:00", "10:00-09:00", "abc", "04:60-05:00",
                    "04:00-07:00, 06:00-10:00"]:
            if not bad:
                self.assertEqual(logic.parse_windows(bad), [])
            else:
                with self.assertRaises(ValueError):
                    logic.parse_windows(bad)


class DeepSeekScheduleTests(unittest.TestCase):
    cfg = config.DEFAULTS

    def state(self, moment):
        return logic.get_state(moment, self.cfg)

    def test_wednesday_morning_offpeak(self):
        # Ср 23.12.2026 08:00 МСК — между окнами 04–07 и 09–13
        st = self.state(msk(2026, 12, 23, 8, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 3600)
        self.assertEqual(st.boundary_time_text, "09:00")
        self.assertEqual(st.detail_text, "сегодня, 09:00 МСК")

    def test_wednesday_peak(self):
        st = self.state(msk(2026, 12, 23, 5, 0))
        self.assertTrue(st.is_peak)
        self.assertEqual(st.current_window.label, "04:00–07:00")
        self.assertEqual(st.remaining_seconds, 7200)
        self.assertEqual(st.detail_text, "до 07:00 МСК")

    def test_between_windows(self):
        st = self.state(msk(2026, 12, 23, 7, 30))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 5400)
        self.assertEqual(st.detail_text, "сегодня, 09:00 МСК")

    def test_exact_boundaries(self):
        # Ровно 04:00 — уже пик
        st = self.state(msk(2026, 12, 23, 4, 0, 0))
        self.assertTrue(st.is_peak)
        self.assertEqual(st.remaining_seconds, 3 * 3600)

        # Ровно 07:00 — пик закончился, следующее окно в 09:00
        st = self.state(msk(2026, 12, 23, 7, 0, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 2 * 3600)

        # Ровно 13:00 — пик закончился до следующего дня
        st = self.state(msk(2026, 12, 23, 13, 0, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 15 * 3600)
        self.assertEqual(st.detail_text, "завтра, 04:00 МСК")

    def test_last_second_of_peak(self):
        st = self.state(msk(2026, 12, 23, 12, 59, 59))
        self.assertTrue(st.is_peak)
        self.assertEqual(st.remaining_seconds, 1)

    def test_friday_evening_to_monday(self):
        # Пятница 25.12.2026 14:00 МСК -> понедельник 28.12 04:00 МСК = 62 часа
        st = self.state(msk(2026, 12, 25, 14, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 62 * 3600)
        self.assertEqual(st.detail_text, "пн, 28.12, 04:00 МСК")

    def test_weekend_is_offpeak(self):
        # Суббота 26.12.2026 12:00 МСК -> понедельник 04:00 = 40 часов
        st = self.state(msk(2026, 12, 26, 12, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.remaining_seconds, 40 * 3600)
        self.assertFalse(st.today_has_peak)

    def test_weekend_early_morning(self):
        # Суббота 00:30 — не пик, хотя по будням в это время тоже не пик;
        # проверим, что в субботу 05:00 нет пика (в будни был бы пик)
        st = self.state(msk(2026, 12, 26, 5, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.boundary_msk, msk(2026, 12, 28, 4, 0))

    def test_cn_holiday_2027_new_year(self):
        # 1 января 2027 (пятница) — праздник КНР, пика нет весь день
        for hour in (5, 10, 12):
            st = self.state(msk(2027, 1, 1, hour, 0))
            self.assertFalse(st.is_peak, f"hour={hour}")
            self.assertTrue(st.today_is_holiday)
        st = self.state(msk(2027, 1, 1, 10, 0))
        # Следующий пик — понедельник 4 января 04:00 МСК (66 часов)
        self.assertEqual(st.boundary_msk, msk(2027, 1, 4, 4, 0))
        self.assertEqual(st.remaining_seconds, 66 * 3600)
        self.assertEqual(st.detail_text, "пн, 04.01, 04:00 МСК")

    def test_cn_holiday_can_be_disabled(self):
        cfg = dict(self.cfg, honor_cn_holidays=False)
        st = logic.get_state(msk(2027, 1, 1, 5, 0), cfg)
        self.assertTrue(st.is_peak)

    def test_china_time_holiday_boundary(self):
        # 31.12.2026 20:00 МСК = 01.01.2027 01:00 по Пекину (праздник начался).
        # Но 31 декабря 2026 — четверг, вечер не пик; следующий пик 1 января
        # 04:00 МСК уже попадает на праздник и должен быть пропущен.
        st = self.state(msk(2026, 12, 31, 20, 0))
        self.assertFalse(st.is_peak)
        self.assertEqual(st.boundary_msk, msk(2027, 1, 4, 4, 0))

    def test_spring_festival_2027(self):
        # 5–13 февраля 2027 — праздник весны; 4 февраля (чт) 12:00 — пик,
        # 5 февраля (пт) 05:00 — не пик, 15 февраля (пн) 04:00 — пик.
        st_peak = self.state(msk(2027, 2, 4, 12, 0))
        self.assertTrue(st_peak.is_peak)
        st_holiday = self.state(msk(2027, 2, 5, 5, 0))
        self.assertFalse(st_holiday.is_peak)
        self.assertEqual(st_holiday.boundary_msk, msk(2027, 2, 15, 4, 0))
        st_after = self.state(msk(2027, 2, 15, 4, 0))
        self.assertTrue(st_after.is_peak)

    def test_single_day_holiday_2027(self):
        # 9 июня 2027 (среда) — Дуаньу, один выходной день
        self.assertFalse(self.state(msk(2027, 6, 9, 10, 0)).is_peak)
        self.assertTrue(self.state(msk(2027, 6, 8, 10, 0)).is_peak)
        self.assertTrue(self.state(msk(2027, 6, 10, 10, 0)).is_peak)

    def test_custom_days_and_windows(self):
        cfg = dict(self.cfg, windows=["10:00-11:00"], days=[6])  # только воскресенье
        st = logic.get_state(msk(2026, 12, 23, 10, 30), cfg)
        self.assertFalse(st.is_peak)
        self.assertEqual(st.boundary_msk, msk(2026, 12, 27, 10, 0))
        st2 = logic.get_state(msk(2026, 12, 27, 10, 30), cfg)
        self.assertTrue(st2.is_peak)
        self.assertEqual(st2.boundary_msk, msk(2026, 12, 27, 11, 0))

    def test_disabled_schedule(self):
        cfg = dict(self.cfg, windows=[], days=[0, 1])
        st = logic.get_state(msk(2026, 12, 23, 10, 0), cfg)
        self.assertTrue(st.disabled)
        self.assertIsNone(st.boundary)

    def test_countdown_parts(self):
        self.assertEqual(logic.countdown_parts(3661, True),
                         [("ч", "01"), ("мин", "01"), ("сек", "01")])
        self.assertEqual(logic.countdown_parts(63 * 3600 + 5, True),
                         [("ч", "63"), ("мин", "00"), ("сек", "05")])
        self.assertEqual(logic.countdown_parts(61, False), [("ч", "00"), ("мин", "02")])
        self.assertEqual(logic.countdown_parts(60, False), [("ч", "00"), ("мин", "01")])

    def test_describe_days(self):
        self.assertEqual(logic.describe_days([0, 1, 2, 3, 4]), "Пн–Пт")
        self.assertEqual(logic.describe_days([0, 1, 2, 3, 4, 5, 6]), "Ежедневно")
        self.assertEqual(logic.describe_days([0, 2, 4]), "Пн, Ср, Пт")
        self.assertEqual(logic.describe_days([]), "нет дней")

    def test_footer_note(self):
        self.assertEqual(logic.footer_note(self.cfg),
                         "Пн–Пт · выходные и праздники КНР — не пик")
        cfg = dict(self.cfg, honor_cn_holidays=False)
        self.assertEqual(logic.footer_note(cfg), "Пн–Пт · выходные — не пик")

    def test_any_timezone_input(self):
        # Тот же момент, переданный в UTC: 08:00 МСК = 05:00 UTC
        st = logic.get_state(datetime(2026, 12, 23, 5, 0, tzinfo=timezone.utc), self.cfg)
        self.assertFalse(st.is_peak)
        self.assertEqual(st.boundary_time_text, "09:00")
        # 04:00 МСК = 01:00 UTC — пик
        st2 = logic.get_state(datetime(2026, 12, 23, 1, 0, tzinfo=timezone.utc), self.cfg)
        self.assertTrue(st2.is_peak)

    def test_config_normalization(self):
        bad = {"theme": "nope", "scale": "huge", "position": "center",
               "opacity": 500, "margin": -5, "windows": ["bad"], "days": [9, -1]}
        cfg = config.normalize_config(bad)
        self.assertEqual(cfg["theme"], "aurora")
        self.assertEqual(cfg["scale"], "normal")
        self.assertEqual(cfg["position"], "top-right")
        self.assertEqual(cfg["opacity"], 100)
        self.assertEqual(cfg["margin"], 8)
        self.assertEqual(cfg["windows"], logic.DEFAULT_WINDOWS)
        self.assertEqual(cfg["days"], [])
        # Пустой список дней — валидное состояние «расписание отключено»
        st = logic.get_state(msk(2026, 12, 23, 10, 0), cfg)
        self.assertTrue(st.disabled)


if __name__ == "__main__":
    unittest.main(verbosity=2)
