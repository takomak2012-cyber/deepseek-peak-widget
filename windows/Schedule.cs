// DeepSeek Peak Widget — расчёт пиковых и непиковых окон DeepSeek API.
//
// Пиковые часы DeepSeek (официально, api-docs.deepseek.com/quick_start/pricing):
//     01:00–04:00 и 06:00–10:00 UTC, понедельник–пятница,
//     кроме государственных праздников КНР.
//     Выходные и праздники КНР — непиковое время весь день.
//
// Перевод на московское время (UTC+3, без перехода на летнее время):
//     04:00–07:00 и 09:00–13:00 МСК.
//
// Алгоритм не зависит от системной часовой зоны: все вычисления идут
// в фиксированных UTC+3 (Москва) и UTC+8 (Пекин, для праздников КНР).
// Чистый модуль без WinForms — используется приложением и тестами.
using System.Globalization;
using System.Text.RegularExpressions;

namespace DeepSeekPeakWidget;

public sealed record PeakWindow(int StartMin, int EndMin)
{
    public string StartText => Schedule.FormatMinutes(StartMin);
    public string EndText => Schedule.FormatMinutes(EndMin);
    public string Label => $"{StartText}–{EndText}";
}

public sealed record PeakInterval(long StartMs, long EndMs, PeakWindow Window, int WindowIndex)
{
    public bool Contains(long epochMs) => StartMs <= epochMs && epochMs < EndMs;
}

public sealed class PeakState
{
    public long NowMs { get; init; }
    public bool IsPeak { get; init; }
    public bool Disabled { get; init; }
    public int RemainingSeconds { get; init; }
    public long? BoundaryMs { get; init; }
    public PeakWindow? CurrentWindow { get; init; }
    public int CurrentWindowIndex { get; init; } = -1;
    public PeakInterval? CurrentInterval { get; init; }
    public PeakInterval? NextInterval { get; init; }
    public bool TodayHasPeak { get; init; }
    public bool TodayIsHoliday { get; init; }
    public IReadOnlyList<PeakWindow> Windows { get; init; } = Array.Empty<PeakWindow>();
    public IReadOnlyList<int> Days { get; init; } = Array.Empty<int>();
    public bool HonorCnHolidays { get; init; } = true;
}

public static class Schedule
{
    public const int MskOffsetMin = 3 * 60;
    public const int CstOffsetMin = 8 * 60;
    public const int MinutesPerDay = 24 * 60;

    private const long MskOffsetMs = MskOffsetMin * 60_000L;
    private const long CstOffsetMs = CstOffsetMin * 60_000L;

    public static readonly string[] DefaultWindows = { "04:00-07:00", "09:00-13:00" };
    public static readonly int[] DefaultDays = { 0, 1, 2, 3, 4 }; // Пн–Пт (0 = понедельник)

    public static readonly string[] WeekdayShort = { "пн", "вт", "ср", "чт", "пт", "сб", "вс" };
    public static readonly string[] WeekdayCap = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" };
    public static readonly string[] WeekdayFull =
    {
        "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье",
    };

    // Государственные праздники КНР (нерабочие дни), постановления Госсовета КНР:
    // 2026 — 国办发明电〔2025〕7号; 2027 — 国办发明电〔2026〕10号.
    // В эти даты (по пекинскому времени) DeepSeek относит весь день к непиковым.
    private static readonly (string Start, string End, string Name)[] HolidayRanges =
    {
        // 2026
        ("2026-01-01", "2026-01-03", "Новый год"),
        ("2026-02-15", "2026-02-23", "Праздник весны"),
        ("2026-04-04", "2026-04-06", "Цинмин"),
        ("2026-05-01", "2026-05-05", "День труда"),
        ("2026-06-19", "2026-06-21", "Дуаньу"),
        ("2026-09-25", "2026-09-27", "Чжунцю"),
        ("2026-10-01", "2026-10-07", "Национальный день"),
        // 2027
        ("2027-01-01", "2027-01-03", "Новый год"),
        ("2027-02-05", "2027-02-13", "Праздник весны"),
        ("2027-04-03", "2027-04-05", "Цинмин"),
        ("2027-05-01", "2027-05-05", "День труда"),
        ("2027-06-09", "2027-06-09", "Дуаньу"),
        ("2027-09-15", "2027-09-15", "Чжунцю"),
        ("2027-10-01", "2027-10-07", "Национальный день"),
    };

    public static readonly IReadOnlySet<string> CnHolidays = ExpandRanges(HolidayRanges);

    private static readonly Regex WindowRegex = new(
        @"^\s*(\d{1,2}):(\d{2})\s*[-–—]\s*(\d{1,2}):(\d{2})\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SplitRegex = new(@"[,;\n]+", RegexOptions.Compiled);

    private static HashSet<string> ExpandRanges((string Start, string End, string Name)[] ranges)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (startS, endS, _) in ranges)
        {
            var cur = DateOnly.ParseExact(startS, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var end = DateOnly.ParseExact(endS, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            while (cur <= end)
            {
                result.Add(cur.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                cur = cur.AddDays(1);
            }
        }
        return result;
    }

    public static string FormatMinutes(int minutes)
    {
        minutes = Math.Max(0, minutes);
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60:00}:{minutes % 60:00}");
    }

    public static int WeekdayOf(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    public static PeakWindow ParseWindow(string? text)
    {
        if (text is not string s)
            throw new FormatException("Окно должно быть строкой вида ЧЧ:ММ–ЧЧ:ММ");
        var match = WindowRegex.Match(s);
        if (!match.Success)
            throw new FormatException($"Неверный формат окна: «{s}». Нужно ЧЧ:ММ–ЧЧ:ММ");
        var sh = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var sm = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var eh = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        var em = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
        if (!(sh >= 0 && sh <= 23 && sm >= 0 && sm <= 59))
            throw new FormatException($"Неверное время начала: «{s}»");
        if (!(eh >= 0 && eh <= 24 && em >= 0 && em <= 59))
            throw new FormatException($"Неверное время окончания: «{s}»");
        if (eh == 24 && em != 0)
            throw new FormatException($"Неверное время окончания: «{s}»");
        var start = sh * 60 + sm;
        var end = eh * 60 + em;
        if (start >= end)
            throw new FormatException($"Окно должно заканчиваться позже начала: «{s}»");
        return new PeakWindow(start, end);
    }

    public static List<PeakWindow> ParseWindows(string? value)
    {
        if (value is null) return new List<PeakWindow>();
        var raw = SplitRegex.Split(value).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        return ParseWindowItems(raw);
    }

    public static List<PeakWindow> ParseWindows(IEnumerable<string?>? value)
    {
        if (value is null) return new List<PeakWindow>();
        var raw = value.Select(p => (p ?? string.Empty).Trim()).Where(p => p.Length > 0).ToList();
        return ParseWindowItems(raw);
    }

    private static List<PeakWindow> ParseWindowItems(List<string> items)
    {
        var windows = items.Select(ParseWindow).ToList();
        windows.Sort((a, b) =>
        {
            var c = a.StartMin.CompareTo(b.StartMin);
            return c != 0 ? c : a.EndMin.CompareTo(b.EndMin);
        });
        for (var i = 1; i < windows.Count; i++)
        {
            var prev = windows[i - 1];
            var cur = windows[i];
            if (cur.StartMin < prev.EndMin)
                throw new FormatException($"Окна пересекаются: {prev.Label} и {cur.Label}");
        }
        return windows;
    }

    public static string FormatWindows(IEnumerable<PeakWindow> windows)
        => string.Join(", ", windows.Select(w => w.Label.Replace('–', '-')));

    public static List<PeakWindow> ParseWindowsOrDefault(IEnumerable<string>? windows)
    {
        try
        {
            return ParseWindows(windows ?? Array.Empty<string>());
        }
        catch (FormatException)
        {
            return ParseWindows(DefaultWindows);
        }
    }

    public static List<int> NormalizeDays(IEnumerable<int>? days)
    {
        if (days is null) return DefaultDays.ToList();
        return days.Where(d => d >= 0 && d <= 6).Distinct().OrderBy(d => d).ToList();
    }

    public static List<int> NormalizeDaysFromNumbers(IEnumerable<double>? days)
    {
        if (days is null) return DefaultDays.ToList();
        var set = new HashSet<int>();
        foreach (var d in days)
        {
            if (double.IsFinite(d))
            {
                var n = (int)Math.Truncate(d);
                if (n >= 0 && n <= 6) set.Add(n);
            }
        }
        return set.OrderBy(x => x).ToList();
    }

    // ------------------------------------------------------------------
    // Фиксированные пояса: МСК (UTC+3) и Пекин (UTC+8)
    // ------------------------------------------------------------------

    public static DateOnly MskDate(long epochMs)
    {
        var dt = DateTimeOffset.FromUnixTimeMilliseconds(epochMs + MskOffsetMs).UtcDateTime;
        return DateOnly.FromDateTime(dt);
    }

    public static long MskMidnightMs(DateOnly date)
        => new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, TimeSpan.FromHours(3))
            .ToUnixTimeMilliseconds();

    public static DateOnly DateAtFixedOffset(long epochMs, int offsetMin)
    {
        var dt = DateTimeOffset.FromUnixTimeMilliseconds(epochMs + offsetMin * 60_000L).UtcDateTime;
        return DateOnly.FromDateTime(dt);
    }

    public static bool IsCnHoliday(long epochMs)
    {
        var dt = DateTimeOffset.FromUnixTimeMilliseconds(epochMs + CstOffsetMs).UtcDateTime;
        var key = DateOnly.FromDateTime(dt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return CnHolidays.Contains(key);
    }

    // ------------------------------------------------------------------
    // Интервалы и состояние
    // ------------------------------------------------------------------

    private static List<PeakInterval> DayIntervals(
        DateOnly day,
        List<PeakWindow> windows,
        HashSet<int> activeDays,
        bool honorCnHolidays)
    {
        var result = new List<PeakInterval>();
        if (!activeDays.Contains(WeekdayOf(day))) return result;
        var midnight = MskMidnightMs(day);
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            var start = midnight + w.StartMin * 60_000L;
            var end = midnight + w.EndMin * 60_000L;
            if (honorCnHolidays && IsCnHoliday(start)) continue;
            result.Add(new PeakInterval(start, end, w, i));
        }
        return result;
    }

    public static List<PeakInterval> GetIntervalsAround(
        long nowMs,
        IReadOnlyList<string> windowsRaw,
        IReadOnlyList<int> daysRaw,
        bool honorCnHolidays,
        int fromOffset = -1,
        int toOffset = 14)
    {
        var windows = ParseWindowsOrDefault(windowsRaw);
        var days = NormalizeDays(daysRaw);
        var activeDays = new HashSet<int>(days);
        var today = MskDate(nowMs);
        var result = new List<PeakInterval>();
        for (var offset = fromOffset; offset <= toOffset; offset++)
            result.AddRange(DayIntervals(today.AddDays(offset), windows, activeDays, honorCnHolidays));
        result.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));
        return result;
    }

    private static int CeilSecondsUntil(long boundaryMs, long nowMs)
    {
        var diff = (boundaryMs - nowMs) / 1000.0;
        return (int)Math.Max(0, Math.Ceiling(diff - 1e-6));
    }

    public static PeakState GetState(long nowMs, AppConfig cfg)
    {
        List<PeakWindow> windows;
        try
        {
            windows = ParseWindows(cfg.Windows);
        }
        catch (FormatException)
        {
            windows = new List<PeakWindow>();
        }
        var days = NormalizeDays(cfg.Days);
        var honor = cfg.HonorCnHolidays;
        var activeDays = new HashSet<int>(days);

        var today = MskDate(nowMs);
        var todayIntervals = DayIntervals(today, windows, activeDays, honor);
        var todayHasPeak = todayIntervals.Count > 0;
        var todayIsHoliday = IsCnHoliday(MskMidnightMs(today) + 12 * 3600_000L);

        if (windows.Count == 0 || activeDays.Count == 0)
        {
            return new PeakState
            {
                NowMs = nowMs,
                IsPeak = false,
                Disabled = true,
                RemainingSeconds = 0,
                BoundaryMs = null,
                CurrentWindow = null,
                CurrentWindowIndex = -1,
                CurrentInterval = null,
                NextInterval = null,
                TodayHasPeak = false,
                TodayIsHoliday = todayIsHoliday,
                Windows = windows,
                Days = days,
                HonorCnHolidays = honor,
            };
        }

        var intervals = new List<PeakInterval>();
        for (var offset = -1; offset <= 14; offset++)
            intervals.AddRange(DayIntervals(today.AddDays(offset), windows, activeDays, honor));
        intervals.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));

        PeakInterval? current = null;
        foreach (var interval in intervals)
        {
            if (interval.Contains(nowMs))
            {
                current = interval;
                break;
            }
        }

        if (current is not null)
        {
            var remaining = CeilSecondsUntil(current.EndMs, nowMs);
            return new PeakState
            {
                NowMs = nowMs,
                IsPeak = true,
                Disabled = false,
                RemainingSeconds = remaining,
                BoundaryMs = current.EndMs,
                CurrentWindow = current.Window,
                CurrentWindowIndex = current.WindowIndex,
                CurrentInterval = current,
                NextInterval = null,
                TodayHasPeak = todayHasPeak,
                TodayIsHoliday = todayIsHoliday,
                Windows = windows,
                Days = days,
                HonorCnHolidays = honor,
            };
        }

        PeakInterval? next = null;
        foreach (var interval in intervals)
        {
            if (interval.StartMs > nowMs)
            {
                next = interval;
                break;
            }
        }

        if (next is null)
        {
            return new PeakState
            {
                NowMs = nowMs,
                IsPeak = false,
                Disabled = true,
                RemainingSeconds = 0,
                BoundaryMs = null,
                CurrentWindow = null,
                CurrentWindowIndex = -1,
                CurrentInterval = null,
                NextInterval = null,
                TodayHasPeak = todayHasPeak,
                TodayIsHoliday = todayIsHoliday,
                Windows = windows,
                Days = days,
                HonorCnHolidays = honor,
            };
        }

        return new PeakState
        {
            NowMs = nowMs,
            IsPeak = false,
            Disabled = false,
            RemainingSeconds = CeilSecondsUntil(next.StartMs, nowMs),
            BoundaryMs = next.StartMs,
            CurrentWindow = null,
            CurrentWindowIndex = -1,
            CurrentInterval = null,
            NextInterval = next,
            TodayHasPeak = todayHasPeak,
            TodayIsHoliday = todayIsHoliday,
            Windows = windows,
            Days = days,
            HonorCnHolidays = honor,
        };
    }

    // ------------------------------------------------------------------
    // Отображение
    // ------------------------------------------------------------------

    public static List<(string Unit, string Value)> CountdownParts(int remainingSeconds, bool showSeconds = true)
    {
        var total = Math.Max(0, remainingSeconds);
        if (!showSeconds)
        {
            var totalMin = (total + 59) / 60;
            return new List<(string, string)>
            {
                ("ч", (totalMin / 60).ToString("00", CultureInfo.InvariantCulture)),
                ("мин", (totalMin % 60).ToString("00", CultureInfo.InvariantCulture)),
            };
        }
        var hours = total / 3600;
        var minutes = (total % 3600) / 60;
        var seconds = total % 60;
        return new List<(string, string)>
        {
            ("ч", hours.ToString("00", CultureInfo.InvariantCulture)),
            ("мин", minutes.ToString("00", CultureInfo.InvariantCulture)),
            ("сек", seconds.ToString("00", CultureInfo.InvariantCulture)),
        };
    }

    public static string RelativeDayLabel(DateOnly target, DateOnly today)
    {
        var delta = target.DayNumber - today.DayNumber;
        if (delta == 0) return "сегодня";
        if (delta == 1) return "завтра";
        var wd = WeekdayOf(target);
        return string.Create(CultureInfo.InvariantCulture, $"{WeekdayShort[wd]}, {target.Day:00}.{target.Month:00}");
    }

    public static string DescribeDays(IEnumerable<int> days)
    {
        var normalized = NormalizeDays(days);
        if (normalized.Count == 0) return "нет дней";
        if (normalized.Count == 7) return "Ежедневно";
        return CompactDayRanges(normalized);
    }

    private static string CompactDayRanges(List<int> days)
    {
        var parts = new List<string>();
        var i = 0;
        while (i < days.Count)
        {
            var j = i;
            while (j + 1 < days.Count && days[j + 1] == days[j] + 1) j++;
            if (j - i >= 2)
            {
                parts.Add($"{WeekdayCap[days[i]]}–{WeekdayCap[days[j]]}");
            }
            else
            {
                for (var k = i; k <= j; k++) parts.Add(WeekdayCap[days[k]]);
            }
            i = j + 1;
        }
        return string.Join(", ", parts);
    }

    public static string FooterNote(AppConfig cfg)
    {
        var days = NormalizeDays(cfg.Days);
        var honor = cfg.HonorCnHolidays;
        var daysText = DescribeDays(days);
        if (days.Count == 7)
            return honor ? "Ежедневно · праздники КНР — не пик" : "Ежедневно";
        return honor
            ? $"{daysText} · выходные и праздники КНР — не пик"
            : $"{daysText} · выходные — не пик";
    }

    public static string WindowsTextMsk(IEnumerable<PeakWindow> windows)
        => string.Join(" · ", windows.Select(w => w.Label));

    public static double TimelinePosition(int minutes)
        => Math.Max(0.0, Math.Min(1.0, minutes / (double)MinutesPerDay));

    public static string DayNameFull(int weekday) => WeekdayFull[weekday];
}
