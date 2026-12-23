// DeepSeek Peak Widget — отображение времени в выбранном часовом поясе (IANA).
//
// Расписание пиковых окон и дней недели всегда задано по МСК (Schedule.cs).
// Этот модуль пересчитывает все подписи, чипы, шкалу 24 часов и маркер
// текущего времени в выбранный пояс с учётом даты, смещения и перехода
// на летнее время (через TimeZoneInfo из .NET, ICU на Windows 10+).
// Чистый модуль без WinForms — используется приложением и тестами.
using System.Globalization;

namespace DeepSeekPeakWidget;

public sealed record ZoneOption(string Id, string City);

public sealed class ZonedParts
{
    public int Year { get; init; }
    public int Month { get; init; }
    public int Day { get; init; }
    public int Hour { get; init; }
    public int Minute { get; init; }
    public int Second { get; init; }
    public int Ms { get; init; }
    public int Weekday { get; init; }
    public DateOnly Date { get; init; }
    public string DateKey => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class DisplayWindow
{
    public int Index { get; init; }
    public string MskLabel { get; init; } = "";
    public string Label { get; init; } = "";
    public bool Active { get; init; }
}

public sealed class DisplaySegment
{
    public double Start { get; init; }
    public double End { get; init; }
    public bool Active { get; init; }
    public string MskLabel { get; init; } = "";
}

public sealed class DisplayModel
{
    public string Tz { get; init; } = TimeZones.DefaultZone;
    public string Abbr { get; init; } = "МСК";
    public int OffsetMinutes { get; init; }
    public string OffsetText { get; init; } = "UTC";
    public ZonedParts NowParts { get; init; } = new();
    public string TimeText { get; init; } = "--:--:--";
    public string TimeTextShort { get; init; } = "--:--";
    public string BoundaryTimeText { get; init; } = "--:--";
    public string DetailText { get; init; } = "";
    public List<DisplayWindow> Windows { get; init; } = new();
    public List<DisplaySegment> Segments { get; init; } = new();
    public double MarkerFraction { get; init; }
    public bool TodayActive { get; init; }
    public long DayStartMs { get; init; }
    public long DayEndMs { get; init; }
    public string MskLabels { get; init; } = "";
}

public static class TimeZones
{
    public const string DefaultZone = "Europe/Moscow";

    // Популярные пояса (IANA id + город для списка настроек). Порядок важен.
    public static readonly IReadOnlyList<ZoneOption> PopularZones = new List<ZoneOption>
    {
        new("Europe/Moscow", "Москва"),
        new("Europe/Kaliningrad", "Калининград"),
        new("Europe/Samara", "Самара"),
        new("Asia/Yekaterinburg", "Екатеринбург"),
        new("Asia/Omsk", "Омск"),
        new("Asia/Novosibirsk", "Новосибирск"),
        new("Asia/Krasnoyarsk", "Красноярск"),
        new("Asia/Irkutsk", "Иркутск"),
        new("Asia/Yakutsk", "Якутск"),
        new("Asia/Vladivostok", "Владивосток"),
        new("Asia/Magadan", "Магадан"),
        new("Asia/Kamchatka", "Петропавловск-Камчатский"),
        new("Europe/Minsk", "Минск"),
        new("Europe/Kyiv", "Киев"),
        new("Europe/Berlin", "Берлин"),
        new("Europe/London", "Лондон"),
        new("Europe/Paris", "Париж"),
        new("Europe/Istanbul", "Стамбул"),
        new("Asia/Dubai", "Дубай"),
        new("Asia/Almaty", "Алматы"),
        new("Asia/Tashkent", "Ташкент"),
        new("Asia/Tbilisi", "Тбилиси"),
        new("Asia/Yerevan", "Ереван"),
        new("Asia/Shanghai", "Шанхай"),
        new("Asia/Tokyo", "Токио"),
        new("Asia/Seoul", "Сеул"),
        new("Asia/Singapore", "Сингапур"),
        new("America/New_York", "Нью-Йорк"),
        new("America/Chicago", "Чикаго"),
        new("America/Denver", "Денвер"),
        new("America/Los_Angeles", "Лос-Анджелес"),
        new("America/Toronto", "Торонто"),
        new("America/Sao_Paulo", "Сан-Паулу"),
        new("Australia/Sydney", "Сидней"),
        new("UTC", "UTC"),
        // Дополнительные популярные направления (всего 47 городов + UTC).
        new("Europe/Madrid", "Мадрид"),
        new("Europe/Rome", "Рим"),
        new("Europe/Warsaw", "Варшава"),
        new("Europe/Amsterdam", "Амстердам"),
        new("Asia/Kolkata", "Калькутта"),
        new("Asia/Bangkok", "Бангкок"),
        new("Asia/Hong_Kong", "Гонконг"),
        new("Africa/Cairo", "Каир"),
        new("Pacific/Auckland", "Окленд"),
        new("America/Mexico_City", "Мехико"),
        new("America/Argentina/Buenos_Aires", "Буэнос-Айрес"),
        new("Asia/Jerusalem", "Иерусалим"),
        new("Asia/Baku", "Баку"),
    };

    public static readonly IReadOnlyList<string> PopularZoneIds =
        PopularZones.Select(z => z.Id).ToList();

    private static readonly Dictionary<string, string> CityById =
        PopularZones.ToDictionary(z => z.Id, z => z.City, StringComparer.Ordinal);

    // Сокращения зон: [стандартное] или [стандартное, летнее].
    // Для Москвы сохраняем привычное «МСК»; для остальных — общепринятые аббревиатуры.
    private static readonly Dictionary<string, string[]> ZoneAbbrMap = new(StringComparer.Ordinal)
    {
        ["Europe/Moscow"] = new[] { "МСК" },
        ["Europe/Kaliningrad"] = new[] { "EET" },
        ["Europe/Samara"] = new[] { "SAMT" },
        ["Asia/Yekaterinburg"] = new[] { "YEKT" },
        ["Asia/Omsk"] = new[] { "OMST" },
        ["Asia/Novosibirsk"] = new[] { "NOVT" },
        ["Asia/Krasnoyarsk"] = new[] { "KRAT" },
        ["Asia/Irkutsk"] = new[] { "IRKT" },
        ["Asia/Yakutsk"] = new[] { "YAKT" },
        ["Asia/Vladivostok"] = new[] { "VLAT" },
        ["Asia/Magadan"] = new[] { "MAGT" },
        ["Asia/Kamchatka"] = new[] { "PETT" },
        ["Europe/Minsk"] = new[] { "MSK" },
        ["Europe/Kyiv"] = new[] { "EET", "EEST" },
        ["Europe/Berlin"] = new[] { "CET", "CEST" },
        ["Europe/London"] = new[] { "GMT", "BST" },
        ["Europe/Paris"] = new[] { "CET", "CEST" },
        ["Europe/Istanbul"] = new[] { "TRT" },
        ["Asia/Dubai"] = new[] { "GST" },
        ["Asia/Almaty"] = new[] { "ALMT" },
        ["Asia/Tashkent"] = new[] { "UZT" },
        ["Asia/Tbilisi"] = new[] { "GET" },
        ["Asia/Yerevan"] = new[] { "AMT" },
        ["Asia/Shanghai"] = new[] { "CST" },
        ["Asia/Tokyo"] = new[] { "JST" },
        ["Asia/Seoul"] = new[] { "KST" },
        ["Asia/Singapore"] = new[] { "SGT" },
        ["America/New_York"] = new[] { "EST", "EDT" },
        ["America/Chicago"] = new[] { "CST", "CDT" },
        ["America/Denver"] = new[] { "MST", "MDT" },
        ["America/Los_Angeles"] = new[] { "PST", "PDT" },
        ["America/Toronto"] = new[] { "EST", "EDT" },
        ["America/Sao_Paulo"] = new[] { "BRT" },
        ["Australia/Sydney"] = new[] { "AEST", "AEDT" },
        ["UTC"] = new[] { "UTC" },
        ["Europe/Madrid"] = new[] { "CET", "CEST" },
        ["Europe/Rome"] = new[] { "CET", "CEST" },
        ["Europe/Warsaw"] = new[] { "CET", "CEST" },
        ["Europe/Amsterdam"] = new[] { "CET", "CEST" },
        ["Asia/Kolkata"] = new[] { "IST" },
        ["Asia/Bangkok"] = new[] { "ICT" },
        ["Asia/Hong_Kong"] = new[] { "HKT" },
        ["Africa/Cairo"] = new[] { "EET", "EEST" },
        ["Pacific/Auckland"] = new[] { "NZST", "NZDT" },
        ["America/Mexico_City"] = new[] { "CST" },
        ["America/Argentina/Buenos_Aires"] = new[] { "ART" },
        ["Asia/Jerusalem"] = new[] { "IST", "IDT" },
        ["Asia/Baku"] = new[] { "AZT" },
    };

    public static string TimezoneLabel(string tz) => CityById.TryGetValue(tz, out var city) ? city : tz;

    public static bool IsValidTimeZone(string? tz)
    {
        if (string.IsNullOrWhiteSpace(tz)) return false;
        var value = tz.Trim();
        if (value.Length == 0 || value.Length > 64) return false;
        if (value.Any(char.IsWhiteSpace)) return false;
        switch (value.ToUpperInvariant())
        {
            case "UTC":
            case "GMT":
            case "Z":
                return true;
        }
        return TimeZoneInfo.TryFindSystemTimeZoneById(value, out _);
    }

    /// <summary>Каноническое имя для ввода (для UTC — «UTC»), либо null.</summary>
    public static string? CanonicalTimeZone(string? tz)
    {
        if (string.IsNullOrWhiteSpace(tz)) return null;
        var value = tz.Trim();
        if (value.Length == 0 || value.Length > 64) return null;
        if (value.Any(char.IsWhiteSpace)) return null;
        if (value.Equals("utc", StringComparison.OrdinalIgnoreCase)) return "UTC";
        if (value.Equals("gmt", StringComparison.OrdinalIgnoreCase)) return "GMT";
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(value, out _)) return null;
        return value;
    }

    public static string NormalizeTimeZone(string? tz)
        => CanonicalTimeZone(tz) ?? DefaultZone;

    public static TimeZoneInfo GetZone(string? tz)
    {
        var name = NormalizeTimeZone(tz);
        try
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) && zone is not null)
                return zone;
        }
        catch (Exception)
        {
            // fallthrough
        }
        return TimeZoneInfo.Utc;
    }

    public static int GetOffsetMinutes(long epochMs, string tz)
    {
        var zone = GetZone(tz);
        var dto = DateTimeOffset.FromUnixTimeMilliseconds(epochMs);
        var offset = zone.GetUtcOffset(dto);
        return (int)Math.Round(offset.TotalMinutes);
    }

    public static string FormatUtcOffset(int minutes)
    {
        if (minutes == 0) return "UTC";
        var sign = minutes < 0 ? "-" : "+";
        var abs = Math.Abs(minutes);
        var h = abs / 60;
        var m = abs % 60;
        return m == 0
            ? string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{h}")
            : string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{h}:{m:00}");
    }

    public static bool IsDstAt(long epochMs, string tz)
    {
        var zone = NormalizeTimeZone(tz);
        var local = GetZonedParts(epochMs, zone);
        var janMs = new DateTimeOffset(local.Year, 1, 15, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var julMs = new DateTimeOffset(local.Year, 7, 15, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var jan = GetOffsetMinutes(janMs, zone);
        var jul = GetOffsetMinutes(julMs, zone);
        return GetOffsetMinutes(epochMs, zone) > Math.Min(jan, jul);
    }

    public static string ZoneAbbr(long epochMs, string tz)
    {
        var zone = NormalizeTimeZone(tz);
        if (zone == DefaultZone) return "МСК";
        if (zone == "UTC") return "UTC";
        if (ZoneAbbrMap.TryGetValue(zone, out var entry))
        {
            if (entry.Length == 1) return entry[0];
            return IsDstAt(epochMs, zone) ? entry[1] : entry[0];
        }
        return FormatUtcOffset(GetOffsetMinutes(epochMs, zone));
    }

    public static string ZoneShort(string tz)
    {
        var zone = NormalizeTimeZone(tz);
        if (zone == DefaultZone) return "МСК";
        if (zone == "UTC") return "UTC";
        return CityById.TryGetValue(zone, out var city)
            ? city
            : zone.Replace('_', ' ').Split('/').Last();
    }

    public static string FormatClock(long epochMs, string tz, bool withSeconds = false)
    {
        var p = GetZonedParts(epochMs, tz);
        var baseText = string.Create(CultureInfo.InvariantCulture, $"{p.Hour:00}:{p.Minute:00}");
        return withSeconds
            ? string.Create(CultureInfo.InvariantCulture, $"{p.Hour:00}:{p.Minute:00}:{p.Second:00}")
            : baseText;
    }

    public static ZonedParts GetZonedParts(long epochMs, string tz)
    {
        var zone = GetZone(tz);
        var dto = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(epochMs), zone);
        var date = DateOnly.FromDateTime(dto.DateTime);
        var ms = (int)(((epochMs % 1000) + 1000) % 1000);
        return new ZonedParts
        {
            Year = dto.Year,
            Month = dto.Month,
            Day = dto.Day,
            Hour = dto.Hour,
            Minute = dto.Minute,
            Second = dto.Second,
            Ms = ms,
            Weekday = Schedule.WeekdayOf(date),
            Date = date,
        };
    }

    private static long DateKeyInt(ZonedParts p) => p.Year * 10000L + p.Month * 100L + p.Day;

    /// <summary>
    /// Первый момент epoch, когда локальная дата в поясе tz >= (y, mo, d).
    /// Бинарный поиск по секундам — корректно работает и в дни перехода на летнее
    /// время, когда полночь может отсутствовать или день длится 23/25 часов.
    /// </summary>
    public static long DayStartEpochMs(int y, int mo, int d, string tz)
    {
        var zone = NormalizeTimeZone(tz);
        var targetKey = y * 10000L + mo * 100L + d;
        var utcGuessMs = new DateTimeOffset(y, mo, d, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var lo = (long)Math.Floor((utcGuessMs - 40 * 3600_000L) / 1000.0);
        var hi = (long)Math.Ceiling((utcGuessMs + 40 * 3600_000L) / 1000.0);
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            var key = DateKeyInt(GetZonedParts(mid * 1000L, zone));
            if (key >= targetKey) hi = mid;
            else lo = mid + 1;
        }
        return lo * 1000L;
    }

    /// <summary>Минуты от полуночи по локальным стенным часам (00:00–24:00).</summary>
    public static double WallMinutes(long epochMs, string tz)
    {
        var p = GetZonedParts(epochMs, tz);
        return p.Hour * 60.0 + p.Minute + p.Second / 60.0 + p.Ms / 60000.0;
    }

    private static double Clamp01(double v) => Math.Max(0.0, Math.Min(1.0, v));

    private static string RelativeDayLabelZoned(ZonedParts target, ZonedParts today)
    {
        var delta = target.Date.DayNumber - today.Date.DayNumber;
        if (delta == 0) return "сегодня";
        if (delta == 1) return "завтра";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Schedule.WeekdayShort[target.Weekday]}, {target.Day:00}.{target.Month:00}");
    }

    public static DisplayModel BuildDisplay(PeakState state, long nowMs, AppConfig cfg)
    {
        var tz = NormalizeTimeZone(cfg.Timezone);
        var abbr = ZoneAbbr(nowMs, tz);
        var parts = GetZonedParts(nowMs, tz);
        var offsetMinutes = GetOffsetMinutes(nowMs, tz);

        var boundaryTimeText = "--:--";
        var detailText = "";
        if (state.BoundaryMs is long boundaryMs)
        {
            var bp = GetZonedParts(boundaryMs, tz);
            boundaryTimeText = string.Create(CultureInfo.InvariantCulture, $"{bp.Hour:00}:{bp.Minute:00}");
            detailText = state.IsPeak
                ? $"до {boundaryTimeText} {abbr}"
                : $"{RelativeDayLabelZoned(bp, parts)}, {boundaryTimeText} {abbr}";
        }

        // Окна для чипов: текущие сутки по МСК, пересчитанные в пояс отображения.
        var parsedWindows = Schedule.ParseWindowsOrDefault(cfg.Windows);
        var mskToday = Schedule.MskDate(nowMs);
        var mskMidnight = Schedule.MskMidnightMs(mskToday);
        var windows = new List<DisplayWindow>();
        for (var i = 0; i < parsedWindows.Count; i++)
        {
            var w = parsedWindows[i];
            var startP = GetZonedParts(mskMidnight + w.StartMin * 60_000L, tz);
            var endP = GetZonedParts(mskMidnight + w.EndMin * 60_000L, tz);
            var label = string.Create(
                CultureInfo.InvariantCulture,
                $"{startP.Hour:00}:{startP.Minute:00}–{endP.Hour:00}:{endP.Minute:00}");
            var active = state.IsPeak && !state.Disabled && state.CurrentWindowIndex == i;
            windows.Add(new DisplayWindow
            {
                Index = i,
                MskLabel = w.Label,
                Label = label,
                Active = active,
            });
        }

        // Шкала 24 часов: сегменты окон на текущие локальные сутки пояса отображения.
        // Учитываются переходы через полночь (окно может попасть на соседние сутки)
        // и DST (день может длиться 23 или 25 часов).
        var dayStartMs = DayStartEpochMs(parts.Year, parts.Month, parts.Day, tz);
        var nextDate = parts.Date.AddDays(1);
        var dayEndMs = DayStartEpochMs(nextDate.Year, nextDate.Month, nextDate.Day, tz);
        var segments = new List<DisplaySegment>();
        if (parsedWindows.Count > 0 && dayEndMs > dayStartMs)
        {
            var firstMsk = Schedule.MskDate(dayStartMs);
            var lastMsk = Schedule.MskDate(dayEndMs - 1);
            var cur = firstMsk.AddDays(-1);
            var last = lastMsk.AddDays(1);
            while (cur <= last)
            {
                var midnight = Schedule.MskMidnightMs(cur);
                foreach (var w in parsedWindows)
                {
                    var sMs = midnight + w.StartMin * 60_000L;
                    var eMs = midnight + w.EndMin * 60_000L;
                    var s = Math.Max(sMs, dayStartMs);
                    var e = Math.Min(eMs, dayEndMs);
                    if (e <= s) continue;
                    var sf = s <= dayStartMs ? 0.0 : WallMinutes(s, tz) / 1440.0;
                    var ef = e >= dayEndMs ? 1.0 : WallMinutes(e, tz) / 1440.0;
                    if (ef <= sf)
                    {
                        // Запасной вариант (например, повтор времени при переходе с летнего
                        // времени на зимнее): используем долю прошедшего времени суток.
                        sf = (s - dayStartMs) / (double)(dayEndMs - dayStartMs);
                        ef = (e - dayStartMs) / (double)(dayEndMs - dayStartMs);
                    }
                    sf = Clamp01(sf);
                    ef = Clamp01(ef);
                    if (ef - sf < 1e-6) continue;
                    var active = state.IsPeak && !state.Disabled && sMs <= nowMs && nowMs < eMs;
                    segments.Add(new DisplaySegment
                    {
                        Start = sf,
                        End = ef,
                        Active = active,
                        MskLabel = w.Label,
                    });
                }
                cur = cur.AddDays(1);
            }
            segments.Sort((a, b) =>
            {
                var c = a.Start.CompareTo(b.Start);
                return c != 0 ? c : a.End.CompareTo(b.End);
            });
        }

        var markerFraction = Clamp01(
            (parts.Hour * 3600.0 + parts.Minute * 60.0 + parts.Second + parts.Ms / 1000.0) / 86400.0);

        return new DisplayModel
        {
            Tz = tz,
            Abbr = abbr,
            OffsetMinutes = offsetMinutes,
            OffsetText = FormatUtcOffset(offsetMinutes),
            NowParts = parts,
            TimeText = string.Create(CultureInfo.InvariantCulture, $"{parts.Hour:00}:{parts.Minute:00}:{parts.Second:00}"),
            TimeTextShort = string.Create(CultureInfo.InvariantCulture, $"{parts.Hour:00}:{parts.Minute:00}"),
            BoundaryTimeText = boundaryTimeText,
            DetailText = detailText,
            Windows = windows,
            Segments = segments,
            MarkerFraction = markerFraction,
            TodayActive = state.TodayHasPeak && !state.Disabled,
            DayStartMs = dayStartMs,
            DayEndMs = dayEndMs,
            MskLabels = string.Join(", ", parsedWindows.Select(w => w.Label)),
        };
    }

    public static (string Tz, string Abbr, int OffsetMinutes, string OffsetText) DescribeZone(long epochMs, string tz)
    {
        var zone = NormalizeTimeZone(tz);
        var abbr = ZoneAbbr(epochMs, zone);
        var off = GetOffsetMinutes(epochMs, zone);
        return (zone, abbr, off, FormatUtcOffset(off));
    }
}
