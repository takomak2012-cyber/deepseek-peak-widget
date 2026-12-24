// Автотесты чистой логики DeepSeek Peak Widget (net8.0, без WinForms).
// Запуск: dotnet run --project tests
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using DeepSeekPeakWidget;

internal static class TestProgram
{
    private static int _passed;
    private static int _failed;

    private static long Msk(int y, int mo, int d, int h, int mi, int s = 0)
        => new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.FromHours(3)).ToUnixTimeMilliseconds();

    private static long Utc(int y, int mo, int d, int h, int mi, int s = 0)
        => new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static void Eq<T>(T actual, T expected, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new Exception($"{message ?? "Значения не равны"}: ожидалось «{expected}», получено «{actual}»");
    }

    private static void True(bool value, string? message = null)
    {
        if (!value) throw new Exception(message ?? "Ожидалось true");
    }

    private static void Close(double actual, double expected, double eps = 1e-4, string? message = null)
    {
        if (Math.Abs(actual - expected) > eps)
            throw new Exception($"{message ?? "Числа не равны"}: ожидалось {expected}, получено {actual}");
    }

    private static void Seq<T>(IEnumerable<T> actual, params T[] expected)
    {
        var a = actual.ToList();
        if (a.Count != expected.Length)
            throw new Exception($"Длина последовательности {a.Count}, ожидалось {expected.Length}: [{string.Join(", ", a)}]");
        for (var i = 0; i < a.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(a[i], expected[i]))
                throw new Exception($"Элемент [{i}]: ожидалось «{expected[i]}», получено «{a[i]}»");
        }
    }

    private static void Throws<T>(Action action, string? message = null) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        catch (Exception ex)
        {
            throw new Exception($"{message ?? "Неверное исключение"}: ожидалось {typeof(T).Name}, получено {ex.GetType().Name}: {ex.Message}");
        }
        throw new Exception($"{message ?? "Исключение не выброшено"}: ожидалось {typeof(T).Name}");
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static AppConfig DefaultCfg() => ConfigStore.Normalize(new AppConfig());

    private static AppConfig Cfg(Action<AppConfig>? mutate = null)
    {
        var cfg = new AppConfig();
        mutate?.Invoke(cfg);
        return ConfigStore.Normalize(cfg);
    }

    private static (PeakState State, DisplayModel Disp, AppConfig Cfg) Display(long nowMs, Action<AppConfig>? mutate = null)
    {
        var cfg = Cfg(mutate);
        var state = Schedule.GetState(nowMs, cfg);
        return (state, TimeZones.BuildDisplay(state, nowMs, cfg), cfg);
    }

    private static void AssertSegments(DisplayModel disp, params (double Start, double End, bool Active)[] expected)
    {
        Eq(disp.Segments.Count, expected.Length, "Число сегментов шкалы");
        for (var i = 0; i < expected.Length; i++)
        {
            var s = disp.Segments[i];
            Close(Math.Round(s.Start, 4), expected[i].Start, 1e-4, $"Сегмент {i}.start");
            Close(Math.Round(s.End, 4), expected[i].End, 1e-4, $"Сегмент {i}.end");
            Eq(s.Active, expected[i].Active, $"Сегмент {i}.active");
        }
    }

    private static void AssertWindows(DisplayModel disp, params string[] labels)
        => Seq(disp.Windows.Select(w => w.Label), labels);

    private static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        // ================= Schedule =================
        Run("parseWindows: значения по умолчанию и форматирование", () =>
        {
            var w = Schedule.ParseWindows(Schedule.DefaultWindows);
            Seq(w.Select(x => $"{x.StartText}/{x.EndText}"), "04:00/07:00", "09:00/13:00");
            Eq(Schedule.FormatWindows(w), "04:00-07:00, 09:00-13:00");
        });

        Run("parseWindows: разные разделители и сортировка", () =>
        {
            var w = Schedule.ParseWindows("09:00–13:00, 04:00 - 07:00");
            Seq(w.Select(x => x.Label), "04:00–07:00", "09:00–13:00");
            Seq(Schedule.ParseWindows("10:00-11:00; 12:00-13:00").Select(w2 => w2.Label), "10:00–11:00", "12:00–13:00");
        });

        Run("parseWindows: некорректные значения", () =>
        {
            Eq(Schedule.ParseWindows("").Count, 0);
            foreach (var bad in new[] { "25:00-26:00", "10:00-09:00", "abc", "04:60-05:00", "04:00-07:00, 06:00-10:00", "24:30-24:40" })
                Throws<FormatException>(() => Schedule.ParseWindows(bad), bad);
        });

        Run("Ср 08:00 МСК — не пик, 1 час до пика 09:00", () =>
        {
            var (st, disp, _) = Display(Msk(2026, 12, 23, 8, 0));
            Eq(st.IsPeak, false);
            Eq(st.RemainingSeconds, 3600);
            Eq(disp.BoundaryTimeText, "09:00");
            Eq(disp.DetailText, "сегодня, 09:00 МСК");
        });

        Run("Ср 05:00 МСК — пик 04:00–07:00, 2 часа до конца", () =>
        {
            var (st, disp, _) = Display(Msk(2026, 12, 23, 5, 0));
            Eq(st.IsPeak, true);
            Eq(st.CurrentWindow?.Label, "04:00–07:00");
            Eq(st.CurrentWindowIndex, 0);
            Eq(st.RemainingSeconds, 7200);
            Eq(disp.DetailText, "до 07:00 МСК");
        });

        Run("между окнами 07:30 — 1.5 часа до 09:00", () =>
        {
            var (st, disp, _) = Display(Msk(2026, 12, 23, 7, 30));
            Eq(st.IsPeak, false);
            Eq(st.RemainingSeconds, 5400);
            Eq(disp.DetailText, "сегодня, 09:00 МСК");
        });

        Run("точные границы окон", () =>
        {
            var r = Display(Msk(2026, 12, 23, 4, 0, 0));
            Eq(r.State.IsPeak, true);
            Eq(r.State.RemainingSeconds, 3 * 3600);
            r = Display(Msk(2026, 12, 23, 7, 0, 0));
            Eq(r.State.IsPeak, false);
            Eq(r.State.RemainingSeconds, 2 * 3600);
            r = Display(Msk(2026, 12, 23, 13, 0, 0));
            Eq(r.State.IsPeak, false);
            Eq(r.State.RemainingSeconds, 15 * 3600);
            Eq(r.Disp.DetailText, "завтра, 04:00 МСК");
        });

        Run("последняя секунда пика", () =>
        {
            var st = Schedule.GetState(Msk(2026, 12, 23, 12, 59, 59), DefaultCfg());
            Eq(st.IsPeak, true);
            Eq(st.RemainingSeconds, 1);
        });

        Run("пятница 14:00 → понедельник 04:00 (62 часа)", () =>
        {
            var (st, disp, _) = Display(Msk(2026, 12, 25, 14, 0));
            Eq(st.IsPeak, false);
            Eq(st.RemainingSeconds, 62 * 3600);
            Eq(disp.DetailText, "пн, 28.12, 04:00 МСК");
        });

        Run("суббота — не пик весь день", () =>
        {
            var (st, _, _) = Display(Msk(2026, 12, 26, 12, 0));
            Eq(st.IsPeak, false);
            Eq(st.RemainingSeconds, 40 * 3600);
            Eq(st.TodayHasPeak, false);
            var st2 = Schedule.GetState(Msk(2026, 12, 26, 5, 0), DefaultCfg());
            Eq(st2.IsPeak, false);
            Eq(st2.BoundaryMs, Msk(2026, 12, 28, 4, 0));
        });

        Run("праздники КНР 1–3 января 2027 — не пик", () =>
        {
            foreach (var day in new[] { 1, 2, 3 })
            {
                foreach (var hour in new[] { 5, 10, 12 })
                {
                    var st = Schedule.GetState(Msk(2027, 1, day, hour, 0), DefaultCfg());
                    Eq(st.IsPeak, false, $"{day}.01 hour={hour}");
                    Eq(st.TodayIsHoliday, true, $"{day}.01");
                }
            }
            var r = Display(Msk(2027, 1, 1, 10, 0));
            Eq(r.State.BoundaryMs, Msk(2027, 1, 4, 4, 0));
            Eq(r.State.RemainingSeconds, 66 * 3600);
            Eq(r.Disp.DetailText, "пн, 04.01, 04:00 МСК");
        });

        Run("праздник КНР можно отключить", () =>
        {
            var st = Schedule.GetState(Msk(2027, 1, 1, 5, 0), Cfg(c => c.HonorCnHolidays = false));
            Eq(st.IsPeak, true);
        });

        Run("граница праздника по пекинскому времени", () =>
        {
            var st = Schedule.GetState(Msk(2026, 12, 31, 20, 0), DefaultCfg());
            Eq(st.IsPeak, false);
            Eq(st.BoundaryMs, Msk(2027, 1, 4, 4, 0));
        });

        Run("праздник весны 5–13 февраля 2027 — не пик", () =>
        {
            for (var day = 5; day <= 13; day++)
            {
                foreach (var hour in new[] { 5, 10 })
                {
                    var st = Schedule.GetState(Msk(2027, 2, day, hour, 0), DefaultCfg());
                    Eq(st.IsPeak, false, $"{day}.02 hour={hour}");
                    Eq(st.TodayIsHoliday, true, $"{day}.02");
                }
            }
            Eq(Schedule.GetState(Msk(2027, 2, 4, 12, 0), DefaultCfg()).IsPeak, true);
            var holiday = Schedule.GetState(Msk(2027, 2, 5, 5, 0), DefaultCfg());
            Eq(holiday.IsPeak, false);
            Eq(holiday.BoundaryMs, Msk(2027, 2, 15, 4, 0));
            Eq(Schedule.GetState(Msk(2027, 2, 15, 4, 0), DefaultCfg()).IsPeak, true);
        });

        Run("однодневный праздник 9 июня 2027 (Дуаньу)", () =>
        {
            Eq(Schedule.GetState(Msk(2027, 6, 9, 10, 0), DefaultCfg()).IsPeak, false);
            Eq(Schedule.GetState(Msk(2027, 6, 8, 10, 0), DefaultCfg()).IsPeak, true);
            Eq(Schedule.GetState(Msk(2027, 6, 10, 10, 0), DefaultCfg()).IsPeak, true);
        });

        Run("свои окна и дни недели", () =>
        {
            var cfg = Cfg(c => { c.Windows = new List<string> { "10:00-11:00" }; c.Days = new List<int> { 6 }; });
            var st = Schedule.GetState(Msk(2026, 12, 23, 10, 30), cfg);
            Eq(st.IsPeak, false);
            Eq(st.BoundaryMs, Msk(2026, 12, 27, 10, 0));
            st = Schedule.GetState(Msk(2026, 12, 27, 10, 30), cfg);
            Eq(st.IsPeak, true);
            Eq(st.BoundaryMs, Msk(2026, 12, 27, 11, 0));
        });

        Run("отключённое расписание (нет окон или дней)", () =>
        {
            var st = Schedule.GetState(Msk(2026, 12, 23, 10, 0), Cfg(c =>
            {
                c.Windows = new List<string>();
                c.Days = new List<int> { 0, 1 };
            }));
            Eq(st.Disabled, true);
            Eq(st.BoundaryMs, null);
            var st2 = Schedule.GetState(Msk(2026, 12, 23, 10, 0), Cfg(c => c.Days = new List<int>()));
            Eq(st2.Disabled, true);
        });

        Run("compute: countdownParts", () =>
        {
            var p = Schedule.CountdownParts(3661, true);
            Seq(p.Select(x => x.Value), "01", "01", "01");
            p = Schedule.CountdownParts(63 * 3600 + 5, true);
            Seq(p.Select(x => x.Value), "63", "00", "05");
            Eq(Schedule.CountdownParts(61, false)[0].Value, "00");
            Eq(Schedule.CountdownParts(61, false)[1].Value, "02");
            Eq(Schedule.CountdownParts(60, false)[1].Value, "01");
        });

        Run("describeDays и footerNote", () =>
        {
            Eq(Schedule.DescribeDays(new[] { 0, 1, 2, 3, 4 }), "Пн–Пт");
            Eq(Schedule.DescribeDays(new[] { 0, 1, 2, 3, 4, 5, 6 }), "Ежедневно");
            Eq(Schedule.DescribeDays(new[] { 0, 2, 4 }), "Пн, Ср, Пт");
            Eq(Schedule.DescribeDays(Array.Empty<int>()), "нет дней");
            Eq(Schedule.FooterNote(DefaultCfg()), "Пн–Пт · выходные и праздники КНР — не пик");
            Eq(Schedule.FooterNote(Cfg(c => c.HonorCnHolidays = false)), "Пн–Пт · выходные — не пик");
            Eq(Schedule.FooterNote(Cfg(c => c.Days = Enumerable.Range(0, 7).ToList())), "Ежедневно · праздники КНР — не пик");
            Eq(Schedule.FooterNote(Cfg(c => { c.Days = Enumerable.Range(0, 7).ToList(); c.HonorCnHolidays = false; })), "Ежедневно");
        });

        Run("момент времени в UTC", () =>
        {
            var st = Schedule.GetState(Utc(2026, 12, 23, 5, 0), DefaultCfg());
            Eq(st.IsPeak, false);
            var disp = TimeZones.BuildDisplay(st, Utc(2026, 12, 23, 5, 0), DefaultCfg());
            Eq(disp.BoundaryTimeText, "09:00");
            Eq(Schedule.GetState(Utc(2026, 12, 23, 1, 0), DefaultCfg()).IsPeak, true);
        });

        // ================= TimeZones =================
        Run("Europe/Moscow: подписи и шкала как раньше", () =>
        {
            var now = Msk(2026, 12, 23, 8, 0, 0);
            var (st, disp, _) = Display(now);
            Eq(st.RemainingSeconds, 3600);
            Eq(disp.Abbr, "МСК");
            Eq(disp.DetailText, "сегодня, 09:00 МСК");
            Eq(disp.TimeText, "08:00:00");
            Eq(disp.BoundaryTimeText, "09:00");
            AssertWindows(disp, "04:00–07:00", "09:00–13:00");
            AssertSegments(disp, (0.1667, 0.2917, false), (0.375, 0.5417, false));
            Close(Math.Round(disp.MarkerFraction, 4), 0.3333);
        });

        Run("Europe/Berlin зимой: МСК 04:00–07:00 = 02:00–05:00 CET", () =>
        {
            var now = Msk(2026, 12, 23, 8, 0, 0);
            var (st, disp, _) = Display(now, c => c.Timezone = "Europe/Berlin");
            Eq(st.RemainingSeconds, 3600);
            Eq(disp.Abbr, "CET");
            Eq(disp.OffsetMinutes, 60);
            Eq(disp.TimeText, "06:00:00");
            Eq(disp.DetailText, "сегодня, 07:00 CET");
            Eq(disp.BoundaryTimeText, "07:00");
            AssertWindows(disp, "02:00–05:00", "07:00–11:00");
            AssertSegments(disp, (0.0833, 0.2083, false), (0.2917, 0.4583, false));
            Close(Math.Round(disp.MarkerFraction, 4), 0.25);
        });

        Run("Europe/Berlin: пик 05:00 МСК → «до 05:00 CET»", () =>
        {
            var (st, disp, _) = Display(Msk(2026, 12, 23, 5, 0, 0), c => c.Timezone = "Europe/Berlin");
            Eq(st.IsPeak, true);
            Eq(disp.DetailText, "до 05:00 CET");
            AssertSegments(disp, (0.0833, 0.2083, true), (0.2917, 0.4583, false));
        });

        Run("Europe/Berlin летом: CEST (UTC+2)", () =>
        {
            var r = Display(Msk(2027, 2, 4, 12, 0), c => c.Timezone = "Europe/Berlin");
            Eq(r.Disp.Abbr, "CET");
            Eq(r.Disp.DetailText, "до 11:00 CET");
            r = Display(Msk(2027, 7, 1, 12, 0), c => c.Timezone = "Europe/Berlin");
            Eq(r.Disp.Abbr, "CEST");
            Eq(r.Disp.OffsetMinutes, 120);
            Eq(r.Disp.TimeText, "11:00:00");
            Eq(r.Disp.DetailText, "до 12:00 CEST");
            AssertWindows(r.Disp, "03:00–06:00", "08:00–12:00");
        });

        Run("Europe/Berlin: день перехода на летнее время (28.03.2027)", () =>
        {
            var now = Msk(2027, 3, 28, 5, 0, 0);
            var (st, disp, _) = Display(now, c =>
            {
                c.Timezone = "Europe/Berlin";
                c.Days = new List<int> { 6 };
                c.Windows = new List<string> { "04:00-07:00" };
            });
            Eq(st.IsPeak, true);
            Eq(disp.Abbr, "CEST");
            Eq(disp.TimeText, "04:00:00");
            Eq(disp.DetailText, "до 06:00 CEST");
            AssertSegments(disp, (0.125, 0.25, true));
            Close(Math.Round(disp.MarkerFraction, 4), Math.Round(4 / 24.0, 4));
            Eq((disp.DayEndMs - disp.DayStartMs) / 3600000.0, 23.0);
        });

        Run("Europe/Berlin: день перехода на зимнее время (25.10.2026) — 25 часов", () =>
        {
            var now = Msk(2026, 10, 25, 8, 0, 0);
            var (_, disp, _) = Display(now, c =>
            {
                c.Timezone = "Europe/Berlin";
                c.Days = new List<int> { 6 };
                c.Windows = new List<string> { "04:00-07:00" };
            });
            Eq((disp.DayEndMs - disp.DayStartMs) / 3600000.0, 25.0);
            Eq(disp.Abbr, "CET");
            Eq(disp.TimeText, "06:00:00");
            Eq(disp.DetailText, "вс, 01.11, 02:00 CET");
            AssertSegments(disp, (Math.Round(2 / 24.0, 4), Math.Round(5 / 24.0, 4), false));
        });

        Run("Asia/Yekaterinburg: +2 часа к МСК", () =>
        {
            var now = Msk(2026, 12, 23, 8, 0, 0);
            var (st, disp, _) = Display(now, c => c.Timezone = "Asia/Yekaterinburg");
            Eq(st.RemainingSeconds, 3600);
            Eq(disp.Abbr, "YEKT");
            Eq(disp.OffsetMinutes, 300);
            Eq(disp.TimeText, "10:00:00");
            Eq(disp.DetailText, "сегодня, 11:00 YEKT");
            AssertWindows(disp, "06:00–09:00", "11:00–15:00");
            AssertSegments(disp, (0.25, 0.375, false), (0.4583, 0.625, false));
            Close(Math.Round(disp.MarkerFraction, 4), Math.Round(10 / 24.0, 4));
        });

        Run("пятница 14:00 МСК в Екатеринбурге: «пн, 28.12, 06:00 YEKT»", () =>
        {
            var r = Display(Msk(2026, 12, 25, 14, 0), c => c.Timezone = "Asia/Yekaterinburg");
            Eq(r.Disp.DetailText, "пн, 28.12, 06:00 YEKT");
        });

        Run("America/Los_Angeles: переход окна через полночь", () =>
        {
            var now = Msk(2026, 12, 23, 10, 0, 0);
            var (st, disp, _) = Display(now, c => c.Timezone = "America/Los_Angeles");
            Eq(disp.Abbr, "PST");
            Eq(disp.TimeText, "23:00:00");
            Eq(disp.NowParts.Day, 22);
            Eq(st.IsPeak, true);
            Eq(disp.DetailText, "до 02:00 PST");
            AssertWindows(disp, "17:00–20:00", "22:00–02:00");
            AssertSegments(disp,
                (0, Math.Round(2 / 24.0, 4), false),
                (Math.Round(17 / 24.0, 4), Math.Round(20 / 24.0, 4), false),
                (Math.Round(22 / 24.0, 4), 1, true));

            var r2 = Display(Msk(2026, 12, 23, 12, 0, 0), c => c.Timezone = "America/Los_Angeles");
            Eq(r2.State.IsPeak, true);
            Eq(r2.Disp.DetailText, "до 02:00 PST");
            AssertWindows(r2.Disp, "17:00–20:00", "22:00–02:00");
            AssertSegments(r2.Disp,
                (0, Math.Round(2 / 24.0, 4), true),
                (Math.Round(17 / 24.0, 4), Math.Round(20 / 24.0, 4), false),
                (Math.Round(22 / 24.0, 4), 1, false));
        });

        Run("UTC: подпись UTC и время на 3 часа меньше МСК", () =>
        {
            var r = Display(Msk(2026, 12, 23, 5, 0, 0), c => c.Timezone = "UTC");
            Eq(r.Disp.Abbr, "UTC");
            Eq(r.Disp.TimeText, "02:00:00");
            Eq(r.Disp.DetailText, "до 04:00 UTC");
            AssertWindows(r.Disp, "01:00–04:00", "06:00–10:00");
        });

        Run("Америка/Нью-Йорк: EST/EDT", () =>
        {
            var r = Display(Msk(2026, 12, 23, 8, 0, 0), c => c.Timezone = "America/New_York");
            Eq(r.Disp.Abbr, "EST");
            Eq(r.Disp.TimeText, "00:00:00");
            Eq(r.Disp.DetailText, "сегодня, 01:00 EST");
            r = Display(Msk(2027, 7, 1, 8, 0, 0), c => c.Timezone = "America/New_York");
            Eq(r.Disp.Abbr, "EDT");
            Eq(r.Disp.TimeText, "01:00:00");
        });

        Run("произвольный IANA-пояс и сокращения", () =>
        {
            Eq(TimeZones.IsValidTimeZone("Europe/Berlin"), true);
            Eq(TimeZones.IsValidTimeZone("Mars/Olympus"), false);
            Eq(TimeZones.IsValidTimeZone(""), false);
            Eq(TimeZones.NormalizeTimeZone("bad/zone"), "Europe/Moscow");
            Eq(TimeZones.CanonicalTimeZone("UTC"), "UTC");
            Eq(TimeZones.CanonicalTimeZone("utc"), "UTC");
            Eq(TimeZones.CanonicalTimeZone("Mars/Olympus"), null);
            var abbr = TimeZones.ZoneAbbr(Msk(2026, 12, 23, 8, 0, 0), "Asia/Kolkata");
            True(abbr == "IST" || abbr == "UTC+5:30", abbr);
            var r = Display(Msk(2026, 12, 23, 8, 0, 0), c => c.Timezone = "Asia/Kolkata");
            Eq(r.Disp.TimeText, "10:30:00");
            Eq(r.Disp.DetailText, "сегодня, 11:30 " + r.Disp.Abbr);
            AssertWindows(r.Disp, "06:30–09:30", "11:30–15:30");
        });

        Run("список популярных зон содержит все требуемые IANA-идентификаторы", () =>
        {
            var required = new[]
            {
                "Europe/Moscow", "Europe/Kaliningrad", "Europe/Samara", "Asia/Yekaterinburg", "Asia/Omsk",
                "Asia/Novosibirsk", "Asia/Krasnoyarsk", "Asia/Irkutsk", "Asia/Yakutsk", "Asia/Vladivostok",
                "Asia/Magadan", "Asia/Kamchatka", "Europe/Minsk", "Europe/Kyiv", "Europe/Berlin",
                "Europe/London", "Europe/Paris", "Europe/Istanbul", "Asia/Dubai", "Asia/Almaty",
                "Asia/Tashkent", "Asia/Tbilisi", "Asia/Yerevan", "Asia/Shanghai", "Asia/Tokyo", "Asia/Seoul",
                "Asia/Singapore", "America/New_York", "America/Chicago", "America/Denver",
                "America/Los_Angeles", "America/Toronto", "America/Sao_Paulo", "Australia/Sydney", "UTC",
            };
            foreach (var z in required)
            {
                True(TimeZones.PopularZoneIds.Contains(z), $"Нет зоны {z}");
                Eq(TimeZones.IsValidTimeZone(z), true, z);
            }
            True(TimeZones.PopularZones.Count(z => z.Id != "UTC") >= 35, $"Городов: {TimeZones.PopularZones.Count}");
            var now = Msk(2026, 12, 23, 8, 0, 0);
            foreach (var z in TimeZones.PopularZoneIds)
            {
                True(TimeZones.IsValidTimeZone(z), z);
                True(TimeZones.ZoneAbbr(now, z).Length > 0, z);
            }
            Eq(TimeZones.FormatUtcOffset(0), "UTC");
            Eq(TimeZones.FormatUtcOffset(180), "UTC+3");
            Eq(TimeZones.FormatUtcOffset(330), "UTC+5:30");
            Eq(TimeZones.FormatUtcOffset(-300), "UTC-5");
            Eq(TimeZones.DescribeZone(now, "Europe/Berlin").Abbr, "CET");
            Eq(TimeZones.DescribeZone(Msk(2027, 7, 1, 12, 0), "Europe/Berlin").Abbr, "CEST");
            Eq(TimeZones.DescribeZone(Msk(2026, 12, 23, 8, 0), "Europe/Berlin").OffsetText, "UTC+1");
        });

        // ================= Balance =================
        Run("formatBalance: состояния строки баланса", () =>
        {
            Eq(Balance.FormatBalance(new BalanceState { Status = "no_key" }).Text, "Баланс: укажите API-ключ");
            Eq(Balance.FormatBalance(null).Text, "Баланс: укажите API-ключ");
            Eq(Balance.FormatBalance(new BalanceState { Status = "loading" }).Text, "Баланс: загрузка…");
            Eq(Balance.FormatBalance(new BalanceState { Status = "error" }).Text, "Баланс: нет связи");
            Eq(Balance.FormatBalance(new BalanceState { Status = "unauthorized" }).Text, "Баланс: неверный API-ключ");
            Eq(Balance.FormatBalance(new BalanceState { Status = "unauthorized" }).Tone, "error");
        });

        Run("formatBalance: успешный ответ в ¥ и $", () =>
        {
            var r = Balance.FormatBalance(new BalanceState
            {
                Status = "ok",
                IsAvailable = true,
                BalanceInfos = { new BalanceInfo { Currency = "CNY", TotalBalance = "12.34" } },
            });
            Eq(r.Text, "Баланс DeepSeek · ¥ 12.34");
            Eq(r.Tone, "normal");

            var both = Balance.FormatBalance(new BalanceState
            {
                Status = "ok",
                IsAvailable = true,
                BalanceInfos =
                {
                    new BalanceInfo { Currency = "CNY", TotalBalance = "12.3" },
                    new BalanceInfo { Currency = "USD", TotalBalance = "5" },
                },
            });
            Eq(both.Text, "Баланс DeepSeek · ¥ 12.30 · $ 5.00");

            var other = Balance.FormatBalance(new BalanceState
            {
                Status = "ok",
                IsAvailable = true,
                BalanceInfos = { new BalanceInfo { Currency = "EUR", TotalBalance = "7.5" } },
            });
            Eq(other.Text, "Баланс DeepSeek · EUR 7.50");
        });

        Run("formatBalance: изменение за сутки", () =>
        {
            var day = new DateTime(2026, 12, 23, 10, 0, 0);
            var st = new BalanceState
            {
                Status = "ok",
                IsAvailable = true,
                BalanceInfos =
                {
                    new BalanceInfo { Currency = "CNY", TotalBalance = "31.99" },
                    new BalanceInfo { Currency = "USD", TotalBalance = "5.5" },
                },
                DailyDate = "2026-12-23",
                DailyBaseline = new Dictionary<string, double> { ["CNY"] = 32.55, ["USD"] = 5.0 },
            };
            Eq(Balance.FormatBalance(st, day).Text,
                "Баланс DeepSeek · ¥ 31.99 · $ 5.50 · за сутки −¥ 0.56, +$ 0.50");
            Eq(Balance.FormatBalance(st, day.AddDays(1)).Text,
                "Баланс DeepSeek · ¥ 31.99 · $ 5.50 · за сутки 0.00");
            var zero = new BalanceState
            {
                Status = "ok",
                IsAvailable = false,
                BalanceInfos = { new BalanceInfo { Currency = "CNY", TotalBalance = "12.34" } },
                DailyDate = "2026-12-23",
                DailyBaseline = new Dictionary<string, double> { ["CNY"] = 12.34 },
            };
            Eq(Balance.FormatBalance(zero, day).Text,
                "Баланс DeepSeek · ¥ 12.34 · за сутки 0.00 · недостаточно средств");
        });

        Run("buildCache: дневная база, смена суток и пропуск дней", () =>
        {
            var day1 = new DateTime(2026, 12, 23, 10, 0, 0);
            BalanceFetchResult Fetch(string cny) => new()
            {
                Ok = true,
                IsAvailable = true,
                BalanceInfos = { new BalanceInfo { Currency = "CNY", TotalBalance = cny } },
            };
            var first = Balance.BuildCache(Fetch("32.55"), null, 1, day1);
            Eq(first.DailyDate, "2026-12-23");
            Eq(first.DailyBaseline["CNY"], 32.55);
            Eq(first.LastBalances["CNY"], 32.55);

            var sameDay = Balance.BuildCache(Fetch("31.99"), first, 2, day1.AddHours(2));
            Eq(sameDay.DailyBaseline["CNY"], 32.55);
            Eq(sameDay.LastBalances["CNY"], 31.99);

            var nextDay = Balance.BuildCache(Fetch("40"), sameDay, 3, day1.AddDays(1));
            Eq(nextDay.DailyDate, "2026-12-24");
            Eq(nextDay.DailyBaseline["CNY"], 31.99);

            var afterGap = Balance.BuildCache(Fetch("50"), nextDay, 4, day1.AddDays(3));
            Eq(afterGap.DailyBaseline["CNY"], 50.0);

            var noPrev = Balance.BuildCache(Fetch("10"), null, 5, day1);
            Eq(noPrev.DailyBaseline["CNY"], 10.0);
        });

        Run("formatBalance: is_available=false и пустой список", () =>
        {
            var r = Balance.FormatBalance(new BalanceState
            {
                Status = "ok",
                IsAvailable = false,
                BalanceInfos = { new BalanceInfo { Currency = "CNY", TotalBalance = "0.00" } },
            });
            Eq(r.Text, "Баланс DeepSeek · ¥ 0.00 · недостаточно средств");
            Eq(r.Tone, "warn");
            var empty = Balance.FormatBalance(new BalanceState { Status = "ok", IsAvailable = true });
            Eq(empty.Text, "Баланс DeepSeek · нет данных");
        });

        Run("parseBalanceResponse: успешный разбор", () =>
        {
            var body = "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"110.00\",\"granted_balance\":\"10.00\",\"topped_up_balance\":\"100.00\"}]}";
            var r = Balance.ParseBalanceResponse(200, body);
            Eq(r.Ok, true);
            Eq(r.IsAvailable, true);
            Eq(r.BalanceInfos.Count, 1);
            Eq(r.BalanceInfos[0].Currency, "CNY");
            Eq(r.BalanceInfos[0].TotalBalance, "110.00");
        });

        Run("parseBalanceResponse: ошибки", () =>
        {
            Eq(Balance.ParseBalanceResponse(401, "{}").Code, "unauthorized");
            Eq(Balance.ParseBalanceResponse(403, "{}").Code, "unauthorized");
            var httpErr = Balance.ParseBalanceResponse(500, "oops");
            Eq(httpErr.Code, "http_error");
            Eq(httpErr.Status, 500);
            Eq(Balance.ParseBalanceResponse(200, "not json").Code, "bad_response");
            Eq(Balance.ParseBalanceResponse(200, "{\"is_available\":true}").Code, "bad_response");
            Eq(Balance.ParseBalanceResponse(200, "[]").Code, "bad_response");
            var num = Balance.ParseBalanceResponse(200, "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"USD\",\"total_balance\":12.5}]}");
            Eq(num.Ok, true);
            Eq(Balance.FormatMoney(num.BalanceInfos[0]), "$ 12.50");
            Eq(Balance.ParseBalanceResponse(200, "{\"balance_infos\":[]}").IsAvailable, false);
            Eq(Balance.FormatAmount("abc"), "abc");
            Eq(Balance.FormatAmount(null), "0.00");
        });

        Run("fetchBalanceAsync: заголовки, 200, ошибки и таймаут (fake HTTP)", () =>
        {
            var body = "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"110.00\"}]}";

            var noKey = Balance.FetchBalanceAsync("  ").GetAwaiter().GetResult();
            Eq(noKey.Code, "no_key");

            string? auth = null, ua = null, accept = null, method = null, url = null;
            var handler = new FakeHandler(req =>
            {
                auth = req.Headers.Authorization?.ToString();
                ua = req.Headers.TryGetValues("User-Agent", out var u) ? string.Join("", u) : null;
                accept = req.Headers.Accept.ToString();
                method = req.Method.Method;
                url = req.RequestUri?.ToString();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            });
            using (var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan })
            {
                var ok = Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult();
                Eq(ok.Ok, true);
                Eq(ok.IsAvailable, true);
                Eq(ok.BalanceInfos.Count, 1);
                Eq(ok.BalanceInfos[0].TotalBalance, "110.00");
                Eq(auth, "Bearer sk-test");
                Eq(method, "GET");
                Eq(url, "https://api.deepseek.com/user/balance");
                Eq(accept, "application/json");
                True(ua is not null && ua.Contains("DeepSeekPeakWidget/1.0.3"), ua ?? "null");
            }

            using (var client = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))))
            {
                var r = Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult();
                Eq(r.Ok, false);
                Eq(r.Code, "unauthorized");
                Eq(r.Status, 401);
            }
            using (var client = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))))
                Eq(Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult().Code, "unauthorized");
            using (var client = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError))))
            {
                var r = Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult();
                Eq(r.Code, "http_error");
                Eq(r.Status, 500);
            }
            using (var client = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("no", Encoding.UTF8) })))
                Eq(Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult().Code, "bad_response");
            using (var client = new HttpClient(new FakeHandler(_ => throw new HttpRequestException("network"))))
                Eq(Balance.FetchBalanceAsync("sk-test", client).GetAwaiter().GetResult().Code, "network");
            using (var client = new HttpClient(new FakeHandler(async (_, ct) =>
            {
                await Task.Delay(500, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            })))
            {
                var r = Balance.FetchBalanceAsync("sk-test", client, timeoutMs: 40).GetAwaiter().GetResult();
                Eq(r.Code, "timeout");
            }
        });

        // ================= Theme =================
        Run("темы и масштабы", () =>
        {
            Eq(ThemeCatalog.Themes.Count, 5);
            Seq(ThemeCatalog.ThemeIds, "aurora", "midnight", "sunset", "forest", "frost");
            Eq(ThemeCatalog.Themes[0].Label, "Aurora · фиолетовая");
            Eq(ThemeCatalog.Scales.Count, 3);
            Seq(ThemeCatalog.ScaleIds, "compact", "normal", "large");
            Eq(ThemeCatalog.GetMetrics("compact").CardW, 336f);
            Eq(ThemeCatalog.GetMetrics("normal").CardW, 392f);
            Eq(ThemeCatalog.GetMetrics("large").CardW, 468f);
            Eq(ThemeCatalog.GetMetrics("unknown").CardW, 392f);
            Eq(ThemeCatalog.GetPalette("frost").Light, true);
            Eq(ThemeCatalog.GetPalette("aurora").Light, false);
            Eq(ThemeCatalog.GetPalette("unknown").Bg1, 0xFF0B1024u);
            Eq(AppInfo.Version, "1.0.3");
            Eq(AppInfo.SiteUrl, "https://takomak2012-cyber.github.io/");
        });

        // ================= Config =================
        Run("нормализация конфигурации (неверные значения)", () =>
        {
            var node = JsonNode.Parse("""
            {
              "theme": "nope", "scale": "huge", "timezone": "Mars/Olympus",
              "opacity": 500, "custom_x": "abc", "windows": ["bad"], "days": [9, -1],
              "api_key": "  sk-test  ", "balance_refresh_min": 0
            }
            """);
            var cfg = ConfigStore.NormalizeJson(node);
            Eq(cfg.Theme, "aurora");
            Eq(cfg.Scale, "normal");
            Eq(cfg.Timezone, "Europe/Moscow");
            Eq(cfg.Opacity, 100);
            Eq(cfg.CustomX, (int?)null);
            Seq(cfg.Windows, Schedule.DefaultWindows);
            Seq(cfg.Days);
            Eq(cfg.ApiKey, "sk-test");
            Eq(cfg.BalanceRefreshMin, 1);
            Eq(Schedule.GetState(Msk(2026, 12, 23, 10, 0), cfg).Disabled, true);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"opacity\":20}")).Opacity, 45);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"timezone\":\"Europe/Berlin\"}")).Timezone, "Europe/Berlin");
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"margin\":500}")).Margin, 96);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"margin\":3}")).Margin, 8);
        });

        Run("значения по умолчанию совместимы с Linux-версией", () =>
        {
            var cfg = ConfigStore.NormalizeJson(JsonNode.Parse("{}"));
            Eq(cfg.Version, 1);
            Eq(cfg.Theme, "aurora");
            Eq(cfg.Position, "top-right");
            Eq(cfg.CustomX, (int?)null);
            Eq(cfg.CustomY, (int?)null);
            Eq(cfg.Margin, 24);
            Eq(cfg.Scale, "normal");
            Eq(cfg.Opacity, 100);
            Eq(cfg.AlwaysOnTop, false);
            Eq(cfg.ShowSeconds, true);
            Eq(cfg.ShowTimeline, true);
            Eq(cfg.Timezone, "Europe/Moscow");
            Eq(cfg.ShowBalance, false);
            Eq(cfg.ApiKey, "");
            Eq(cfg.BalanceRefreshMin, 5);
            Seq(cfg.Windows, "04:00-07:00", "09:00-13:00");
            Seq(cfg.Days, 0, 1, 2, 3, 4);
            Eq(cfg.HonorCnHolidays, true);
            Eq(cfg.Autostart, false);
            Eq(cfg.BalanceCache, null);

            var json = ConfigStore.ToJson(cfg);
            foreach (var key in new[] { "version", "theme", "position", "custom_x", "custom_y", "margin", "scale", "opacity", "always_on_top", "show_seconds", "show_timeline", "timezone", "show_balance", "api_key", "balance_refresh_min", "windows", "days", "honor_cn_holidays" })
                True(json.ContainsKey(key), $"В JSON нет ключа {key}");
            var text = ConfigStore.Serialize(cfg);
            True(text.Contains("Europe/Moscow"), "UTF-8 без экранирования");
            True(text.EndsWith("\n"), "Перевод строки в конце");
        });

        Run("совместимость ключей: координаты, bounds, окна, дни, интервал", () =>
        {
            var cfg = ConfigStore.NormalizeJson(JsonNode.Parse("""
            {"position":"bottom-left","custom_x":"-120","custom_y":45.9,"margin":40,"opacity":73,
             "windows":"09:00–13:00, 04:00 - 07:00","days":[0,6,6,7,"1",true],
             "always_on_top":true,"show_seconds":false,"show_timeline":false,"honor_cn_holidays":false,
             "show_balance":true,"api_key":"sk-key","balance_interval_min":10,"timezone":"Europe/Berlin",
             "autostart":true}
            """));
            Eq(cfg.Position, "bottom-left");
            Eq(cfg.CustomX, -120);
            Eq(cfg.CustomY, 45);
            Eq(cfg.Margin, 40);
            Eq(cfg.Opacity, 73);
            Seq(cfg.Windows, "04:00-07:00", "09:00-13:00");
            Seq(cfg.Days, 0, 6);
            Eq(cfg.AlwaysOnTop, true);
            Eq(cfg.ShowSeconds, false);
            Eq(cfg.ShowTimeline, false);
            Eq(cfg.HonorCnHolidays, false);
            Eq(cfg.ShowBalance, true);
            Eq(cfg.ApiKey, "sk-key");
            Eq(cfg.BalanceRefreshMin, 10);
            Eq(cfg.Timezone, "Europe/Berlin");
            Eq(cfg.Autostart, true);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"balance_refresh_min\":300}")).BalanceRefreshMin, 120);

            var legacy = ConfigStore.NormalizeJson(JsonNode.Parse("{\"bounds\":{\"x\":120,\"y\":-45}}"));
            Eq(legacy.Position, "free");
            Eq(legacy.CustomX, 120);
            Eq(legacy.CustomY, -45);
            var legacyBad = ConfigStore.NormalizeJson(JsonNode.Parse("{\"position\":\"top-left\",\"bounds\":{\"x\":\"abc\",\"y\":0}}"));
            Eq(legacyBad.Position, "top-left");
            Eq(legacyBad.CustomX, (int?)null);
            Eq(legacyBad.CustomY, (int?)null);

            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"custom_x\":true,\"custom_y\":25000}")).CustomX, (int?)null);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"custom_x\":true,\"custom_y\":25000}")).CustomY, (int?)null);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"windows\":\"\"}")).Windows.Count, 0);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"windows\":[]}")).Windows.Count, 0);
            Seq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"windows\":[\"04:00-07:00\",\"bad\"]}")).Windows, Schedule.DefaultWindows);
            Seq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"days\":\"bad\"}")).Days, 0, 1, 2, 3, 4);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"api_key\":123}")).ApiKey, "");
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("null")).Theme, "aurora");
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("[]")).Theme, "aurora");
        });

        Run("кэш баланса не содержит API-ключ и нормализуется", () =>
        {
            var cfg = ConfigStore.NormalizeJson(JsonNode.Parse("""
            {"api_key":"sk-secret","balance_cache":{"ok":true,"is_available":false,"api_key":"sk-leak","key":"secret",
             "balance_infos":[{"currency":"CNY","total_balance":"12.3","api_key":"sk-leak2"}],"fetched_at":123456,
             "daily_date":"2026-12-23","daily_baseline":{"CNY":12.3},"last_date":"2026-12-23","last_balances":{"CNY":12.3}}}
            """));
            True(cfg.BalanceCache is not null && cfg.BalanceCache.Ok);
            Eq(cfg.BalanceCache!.IsAvailable, false);
            Eq(cfg.BalanceCache.BalanceInfos.Count, 1);
            Eq(cfg.BalanceCache.BalanceInfos[0].Currency, "CNY");
            Eq(cfg.BalanceCache.BalanceInfos[0].TotalBalance, "12.3");
            Eq(cfg.BalanceCache.FetchedAt, 123456L);
            Eq(cfg.BalanceCache.DailyDate, "2026-12-23");
            Eq(cfg.BalanceCache.DailyBaseline["CNY"], 12.3);
            Eq(cfg.BalanceCache.LastDate, "2026-12-23");
            Eq(cfg.BalanceCache.LastBalances["CNY"], 12.3);

            var json = ConfigStore.ToJson(cfg);
            var cacheText = json["balance_cache"]!.ToJsonString();
            True(!cacheText.Contains("api_key"), "В кэше не должно быть api_key");
            True(!cacheText.Contains("sk-leak"), "В кэше не должно быть значения ключа");
            True(!cacheText.Contains("\"key\""), "В кэше не должно быть поля key");
            var cacheObj = json["balance_cache"]!.AsObject();
            Seq(cacheObj.Select(kv => kv.Key).OrderBy(k => k), "balance_infos", "daily_baseline", "daily_date",
                "fetched_at", "is_available", "last_balances", "last_date", "ok");
            var infoObj = cacheObj["balance_infos"]!.AsArray()[0]!.AsObject();
            Seq(infoObj.Select(kv => kv.Key).OrderBy(k => k), "currency", "total_balance");

            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"balance_cache\":{\"ok\":false,\"balance_infos\":[]}}")).BalanceCache, null);
            Eq(ConfigStore.NormalizeJson(JsonNode.Parse("{\"balance_cache\":\"bad\"}")).BalanceCache, null);
        });

        Run("сохранение/загрузка config.json (атомарно) и путь по умолчанию", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "dspw-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "nested", "config.json");
                var cfg = Cfg(c =>
                {
                    c.Theme = "frost";
                    c.Position = "free";
                    c.CustomX = 321;
                    c.CustomY = -45;
                    c.Margin = 32;
                    c.Scale = "large";
                    c.Opacity = 73;
                    c.AlwaysOnTop = true;
                    c.ShowSeconds = false;
                    c.ShowTimeline = false;
                    c.Timezone = "Europe/Berlin";
                    c.ShowBalance = true;
                    c.ApiKey = "sk-roundtrip";
                    c.BalanceRefreshMin = 15;
                    c.Windows = new List<string> { "10:00-11:30", "12:00-13:00" };
                    c.Days = new List<int> { 0, 2, 4, 6 };
                    c.HonorCnHolidays = false;
                    c.Autostart = true;
                    c.BalanceCache = new BalanceCache
                    {
                        Ok = true,
                        IsAvailable = true,
                        BalanceInfos = { new BalanceInfo { Currency = "USD", TotalBalance = "5.5" } },
                        FetchedAt = 1700000000000,
                    };
                });
                var saved = ConfigStore.Save(cfg, path);
                True(File.Exists(path), "Файл настроек создан");
                var loaded = ConfigStore.Load(path);
                Eq(loaded.Theme, "frost");
                Eq(loaded.Position, "free");
                Eq(loaded.CustomX, 321);
                Eq(loaded.CustomY, -45);
                Eq(loaded.Margin, 32);
                Eq(loaded.Scale, "large");
                Eq(loaded.Opacity, 73);
                Eq(loaded.AlwaysOnTop, true);
                Eq(loaded.ShowSeconds, false);
                Eq(loaded.ShowTimeline, false);
                Eq(loaded.Timezone, "Europe/Berlin");
                Eq(loaded.ShowBalance, true);
                Eq(loaded.ApiKey, "sk-roundtrip");
                Eq(loaded.BalanceRefreshMin, 15);
                Seq(loaded.Windows, "10:00-11:30", "12:00-13:00");
                Seq(loaded.Days, 0, 2, 4, 6);
                Eq(loaded.HonorCnHolidays, false);
                Eq(loaded.Autostart, true);
                True(loaded.BalanceCache is not null && loaded.BalanceCache.Ok);
                Eq(loaded.BalanceCache!.BalanceInfos[0].TotalBalance, "5.5");
                Eq(loaded.BalanceCache.FetchedAt, 1700000000000L);
                Eq(saved.ApiKey, loaded.ApiKey);

                var files = Directory.GetFiles(Path.GetDirectoryName(path)!);
                Eq(files.Length, 1, "Не должно оставаться временных файлов");

                File.WriteAllText(path, "not a json {{{");
                Eq(ConfigStore.Load(path).Theme, "aurora");
                Eq(ConfigStore.Load(Path.Combine(dir, "missing.json")).Theme, "aurora");

                var oldEnv = Environment.GetEnvironmentVariable("DEEPSEEK_WIDGET_CONFIG");
                try
                {
                    Environment.SetEnvironmentVariable("DEEPSEEK_WIDGET_CONFIG", path);
                    Eq(ConfigStore.ConfigPath(), Path.GetFullPath(path));
                }
                finally
                {
                    Environment.SetEnvironmentVariable("DEEPSEEK_WIDGET_CONFIG", oldEnv);
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        });

        Console.WriteLine();
        Console.WriteLine($"Всего тестов: {_passed + _failed}, успешно: {_passed}, с ошибками: {_failed}");
        Environment.Exit(_failed == 0 ? 0 : 1);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = (req, _) => Task.FromResult(handler(req));
        }

        public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, cancellationToken);
    }
}
