// DeepSeek Peak Widget — конфигурация: значения по умолчанию, нормализация,
// загрузка и атомарное сохранение config.json.
//
// Ключи совместимы с Linux-версией (config.py): theme, position, custom_x,
// custom_y, margin, scale, opacity, always_on_top, show_seconds, show_timeline,
// timezone, show_balance, api_key, balance_refresh_min, windows, days,
// honor_cn_holidays. Дополнительно поддерживаются autostart и balance_cache
// (кэш без API-ключа) и старые ключи Electron-версии (bounds, balance_interval_min).
// Чистый модуль без WinForms — используется приложением и тестами.
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace DeepSeekPeakWidget;

public sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public string Theme { get; set; } = "aurora";
    public string Position { get; set; } = "top-right";
    public int? CustomX { get; set; }
    public int? CustomY { get; set; }
    public int Margin { get; set; } = 24;
    public string Scale { get; set; } = "normal";
    public int Opacity { get; set; } = 100;
    public bool AlwaysOnTop { get; set; }
    public bool ShowSeconds { get; set; } = true;
    public bool ShowTimeline { get; set; } = true;
    public string Timezone { get; set; } = TimeZones.DefaultZone;
    public bool ShowBalance { get; set; }
    public string ApiKey { get; set; } = "";
    public int BalanceRefreshMin { get; set; } = 5;
    public List<string> Windows { get; set; } = Schedule.DefaultWindows.ToList();
    public List<int> Days { get; set; } = Schedule.DefaultDays.ToList();
    public bool HonorCnHolidays { get; set; } = true;
    public bool Autostart { get; set; }
    public BalanceCache? BalanceCache { get; set; }

    public AppConfig Clone() => new()
    {
        Version = Version,
        Theme = Theme,
        Position = Position,
        CustomX = CustomX,
        CustomY = CustomY,
        Margin = Margin,
        Scale = Scale,
        Opacity = Opacity,
        AlwaysOnTop = AlwaysOnTop,
        ShowSeconds = ShowSeconds,
        ShowTimeline = ShowTimeline,
        Timezone = Timezone,
        ShowBalance = ShowBalance,
        ApiKey = ApiKey,
        BalanceRefreshMin = BalanceRefreshMin,
        Windows = Windows.ToList(),
        Days = Days.ToList(),
        HonorCnHolidays = HonorCnHolidays,
        Autostart = Autostart,
        BalanceCache = BalanceCache?.Clone(),
    };
}

public static class ConfigStore
{
    public const int DefaultMargin = 24;
    public const int MinMargin = 8;
    public const int MaxMargin = 96;
    public const int DefaultOpacity = 100;
    public const int MinOpacity = 45;
    public const int MaxOpacity = 100;
    public const int DefaultBalanceRefreshMin = 5;
    public const int MinBalanceRefreshMin = 1;
    public const int MaxBalanceRefreshMin = 120;
    public const int MinCoord = -20000;
    public const int MaxCoord = 20000;
    public const string DefaultTimeZone = TimeZones.DefaultZone;

    public static readonly IReadOnlyList<(string Id, string Label)> Positions = new (string Id, string Label)[]
    {
        ("top-right", "Сверху справа"),
        ("top-left", "Сверху слева"),
        ("bottom-right", "Снизу справа"),
        ("bottom-left", "Снизу слева"),
        ("free", "Свободное перемещение"),
    };

    public static readonly IReadOnlyList<string> PositionIds = Positions.Select(p => p.Id).ToList();

    public static readonly IReadOnlyList<int> BalanceIntervals = new[] { 1, 5, 10, 15, 30, 60, 120 };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static AppConfig Default() => Normalize(new AppConfig());

    public static string ConfigPath()
    {
        var overridePath = Environment.GetEnvironmentVariable("DEEPSEEK_WIDGET_CONFIG");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            var p = overridePath.Trim();
            if (p == "~" || p.StartsWith("~/", StringComparison.Ordinal) || p.StartsWith("~\\", StringComparison.Ordinal))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                p = p.Length == 1 ? home : Path.Combine(home, p[2..]);
            }
            try
            {
                return Path.GetFullPath(p);
            }
            catch (Exception)
            {
                return p;
            }
        }
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, AppInfo.AppId, "config.json");
    }

    public static AppConfig Normalize(AppConfig raw)
    {
        var cfg = new AppConfig
        {
            Version = 1,
            Theme = ThemeCatalog.ThemeIds.Contains(raw.Theme ?? "") ? raw.Theme! : "aurora",
            Position = PositionIds.Contains(raw.Position ?? "") ? raw.Position! : "top-right",
            CustomX = raw.CustomX is int cx && cx >= MinCoord && cx <= MaxCoord ? cx : null,
            CustomY = raw.CustomY is int cy && cy >= MinCoord && cy <= MaxCoord ? cy : null,
            Margin = Math.Clamp(raw.Margin, MinMargin, MaxMargin),
            Scale = ThemeCatalog.ScaleIds.Contains(raw.Scale ?? "") ? raw.Scale! : "normal",
            Opacity = Math.Clamp(raw.Opacity, MinOpacity, MaxOpacity),
            AlwaysOnTop = raw.AlwaysOnTop,
            ShowSeconds = raw.ShowSeconds,
            ShowTimeline = raw.ShowTimeline,
            Timezone = TimeZones.NormalizeTimeZone(raw.Timezone),
            ShowBalance = raw.ShowBalance,
            ApiKey = (raw.ApiKey ?? "").Trim(),
            BalanceRefreshMin = Math.Clamp(raw.BalanceRefreshMin, MinBalanceRefreshMin, MaxBalanceRefreshMin),
            HonorCnHolidays = raw.HonorCnHolidays,
            Autostart = raw.Autostart,
        };

        if (raw.Windows is null)
        {
            cfg.Windows = Schedule.DefaultWindows.ToList();
        }
        else
        {
            try
            {
                var parsed = Schedule.ParseWindows(raw.Windows);
                cfg.Windows = parsed.Select(w => w.Label.Replace('–', '-')).ToList();
            }
            catch (FormatException)
            {
                cfg.Windows = Schedule.DefaultWindows.ToList();
            }
        }

        cfg.Days = raw.Days is null
            ? Schedule.DefaultDays.ToList()
            : Schedule.NormalizeDays(raw.Days);

        if (raw.BalanceCache is { Ok: true } cache)
        {
            cfg.BalanceCache = new BalanceCache
            {
                Ok = true,
                IsAvailable = cache.IsAvailable,
                BalanceInfos = (cache.BalanceInfos ?? new List<BalanceInfo>())
                    .Where(i => i is not null)
                    .Select(i => new BalanceInfo
                    {
                        Currency = i.Currency ?? "",
                        TotalBalance = i.TotalBalance ?? "",
                    })
                    .ToList(),
                FetchedAt = cache.FetchedAt < 0 ? 0 : cache.FetchedAt,
                DailyDate = (cache.DailyDate ?? "").Trim(),
                DailyBaseline = NormalizeAmountMap(cache.DailyBaseline),
                LastDate = (cache.LastDate ?? "").Trim(),
                LastBalances = NormalizeAmountMap(cache.LastBalances),
            };
        }
        else
        {
            cfg.BalanceCache = null;
        }
        return cfg;
    }

    // ------------------------------------------------------------------
    // Разбор JSON
    // ------------------------------------------------------------------

    private static bool TryGetBool(JsonNode? node, bool def)
    {
        if (node is JsonValue v)
        {
            try
            {
                if (v.TryGetValue<bool>(out var b)) return b;
            }
            catch (Exception)
            {
                // ignore
            }
        }
        return def;
    }

    private static bool TryGetNumber(JsonNode? node, out double value, bool allowString)
    {
        value = 0;
        if (node is not JsonValue v) return false;
        try
        {
            if (v.TryGetValue<double>(out var d))
            {
                if (!double.IsFinite(d)) return false;
                value = d;
                return true;
            }
        }
        catch (Exception) { }
        try
        {
            if (v.TryGetValue<long>(out var l)) { value = l; return true; }
        }
        catch (Exception) { }
        try
        {
            if (v.TryGetValue<int>(out var i)) { value = i; return true; }
        }
        catch (Exception) { }
        try
        {
            if (v.TryGetValue<decimal>(out var m)) { value = (double)m; return true; }
        }
        catch (Exception) { }
        if (allowString)
        {
            try
            {
                if (v.TryGetValue<string>(out var s) &&
                    double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d2) &&
                    double.IsFinite(d2))
                {
                    value = d2;
                    return true;
                }
            }
            catch (Exception) { }
        }
        return false;
    }

    private static string GetString(JsonNode? node, string def)
    {
        if (node is JsonValue v)
        {
            try
            {
                if (v.TryGetValue<string>(out var s)) return s;
            }
            catch (Exception) { }
        }
        return def;
    }

    private static string StringValue(JsonNode? node)
    {
        if (node is null) return "";
        if (node is JsonValue v)
        {
            try
            {
                if (v.TryGetValue<string>(out var s)) return s;
            }
            catch (Exception) { }
            return v.ToJsonString();
        }
        return node.ToJsonString();
    }

    private static int ClampIntNode(JsonNode? node, int def, int lo, int hi)
    {
        if (!TryGetNumber(node, out var d, allowString: true)) return def;
        if (d < lo) d = lo;
        if (d > hi) d = hi;
        return (int)Math.Truncate(d);
    }

    private static int? CoordNode(JsonNode? node)
    {
        if (node is null) return null;
        if (node is JsonValue)
        {
            // bool не должен приниматься за координату
            try
            {
                if (node.AsValue().TryGetValue<bool>(out _)) return null;
            }
            catch (Exception) { }
        }
        if (!TryGetNumber(node, out var d, allowString: true)) return null;
        if (!double.IsFinite(d)) return null;
        var n = (long)Math.Truncate(d);
        if (n < MinCoord || n > MaxCoord) return null;
        return (int)n;
    }

    private static Dictionary<string, double> NormalizeAmountMap(Dictionary<string, double>? source)
    {
        var result = new Dictionary<string, double>();
        if (source is null) return result;
        foreach (var pair in source)
        {
            var currency = (pair.Key ?? "").Trim().ToUpperInvariant();
            if (currency.Length == 0 || !double.IsFinite(pair.Value)) continue;
            result[currency] = pair.Value;
        }
        return result;
    }

    private static Dictionary<string, double> AmountMapNode(JsonNode? node)
    {
        var result = new Dictionary<string, double>();
        if (node is not JsonObject obj) return result;
        foreach (var pair in obj)
        {
            var currency = pair.Key.Trim().ToUpperInvariant();
            if (currency.Length == 0) continue;
            if (TryGetNumber(pair.Value, out var amount, allowString: true) && double.IsFinite(amount))
                result[currency] = amount;
        }
        return result;
    }

    private static JsonObject AmountMapJson(Dictionary<string, double>? map)
    {
        var result = new JsonObject();
        if (map is null) return result;
        foreach (var pair in map)
        {
            if (!double.IsFinite(pair.Value)) continue;
            result[pair.Key] = pair.Value;
        }
        return result;
    }

    private static BalanceCache? CacheNode(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        if (!TryGetBool(obj["ok"], false)) return null;
        var infos = new List<BalanceInfo>();
        if (obj["balance_infos"] is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is not JsonObject info) continue;
                infos.Add(new BalanceInfo
                {
                    Currency = StringValue(info["currency"]),
                    TotalBalance = StringValue(info["total_balance"]),
                });
            }
        }
        long fetchedAt = 0;
        if (TryGetNumber(obj["fetched_at"], out var d, allowString: true) && double.IsFinite(d))
            fetchedAt = (long)Math.Round(Math.Max(0, Math.Min(d, 9e15)));
        return new BalanceCache
        {
            Ok = true,
            IsAvailable = TryGetBool(obj["is_available"], false),
            BalanceInfos = infos,
            FetchedAt = fetchedAt,
            DailyDate = StringValue(obj["daily_date"]).Trim(),
            DailyBaseline = AmountMapNode(obj["daily_baseline"]),
            LastDate = StringValue(obj["last_date"]).Trim(),
            LastBalances = AmountMapNode(obj["last_balances"]),
        };
    }

    public static AppConfig NormalizeJson(JsonNode? raw)
    {
        if (raw is not JsonObject obj) return Default();

        var cfg = new AppConfig
        {
            Theme = GetString(obj["theme"], "aurora"),
            Position = GetString(obj["position"], "top-right"),
            CustomX = CoordNode(obj["custom_x"]),
            CustomY = CoordNode(obj["custom_y"]),
            Margin = ClampIntNode(obj["margin"], DefaultMargin, MinMargin, MaxMargin),
            Scale = GetString(obj["scale"], "normal"),
            Opacity = ClampIntNode(obj["opacity"], DefaultOpacity, MinOpacity, MaxOpacity),
            AlwaysOnTop = TryGetBool(obj["always_on_top"], false),
            ShowSeconds = TryGetBool(obj["show_seconds"], true),
            ShowTimeline = TryGetBool(obj["show_timeline"], true),
            Timezone = TimeZones.NormalizeTimeZone(GetString(obj["timezone"], DefaultTimeZone)),
            ShowBalance = TryGetBool(obj["show_balance"], false),
            ApiKey = (GetString(obj["api_key"], "") ?? "").Trim(),
            BalanceRefreshMin = ClampIntNode(
                obj.ContainsKey("balance_refresh_min") ? obj["balance_refresh_min"] : obj["balance_interval_min"],
                DefaultBalanceRefreshMin,
                MinBalanceRefreshMin,
                MaxBalanceRefreshMin),
            HonorCnHolidays = TryGetBool(obj["honor_cn_holidays"], true),
            Autostart = TryGetBool(obj["autostart"], false),
            BalanceCache = CacheNode(obj["balance_cache"]),
        };

        // Совместимость со старой Electron-версией: bounds {x, y} → position=free, custom_x/y.
        if (!obj.ContainsKey("custom_x") && !obj.ContainsKey("custom_y") &&
            obj["bounds"] is JsonObject bounds)
        {
            var bx = CoordNode(bounds["x"]);
            var by = CoordNode(bounds["y"]);
            if (bx.HasValue && by.HasValue)
            {
                cfg.Position = "free";
                cfg.CustomX = bx;
                cfg.CustomY = by;
            }
        }

        // windows: строка "04:00-07:00, 09:00-13:00" или массив строк;
        // отсутствие ключа/null → значения по умолчанию; пустое значение → расписание отключено.
        if (obj.ContainsKey("windows") && obj["windows"] is not null)
        {
            var winNode = obj["windows"];
            try
            {
                List<PeakWindow> parsed;
                if (winNode is JsonValue wv && wv.TryGetValue<string>(out var winStr))
                {
                    parsed = Schedule.ParseWindows(winStr);
                }
                else if (winNode is JsonArray warr)
                {
                    var items = new List<string>();
                    foreach (var item in warr)
                    {
                        if (item is JsonValue iv && iv.TryGetValue<string>(out var s))
                            items.Add(s);
                        else
                            items.Add("\u0000invalid");
                    }
                    parsed = Schedule.ParseWindows(items);
                }
                else
                {
                    parsed = Schedule.ParseWindows(Schedule.DefaultWindows);
                }
                cfg.Windows = parsed.Select(w => w.Label.Replace('–', '-')).ToList();
            }
            catch (FormatException)
            {
                cfg.Windows = Schedule.DefaultWindows.ToList();
            }
        }

        // days: массив чисел 0..6 (0 = Пн); отсутствие/null → значения по умолчанию.
        if (obj.ContainsKey("days") && obj["days"] is not null)
        {
            if (obj["days"] is JsonArray darr)
            {
                var nums = new List<double>();
                foreach (var item in darr)
                {
                    if (TryGetNumber(item, out var d, allowString: false)) nums.Add(d);
                }
                cfg.Days = Schedule.NormalizeDaysFromNumbers(nums);
            }
            else
            {
                cfg.Days = Schedule.DefaultDays.ToList();
            }
        }

        return Normalize(cfg);
    }

    // ------------------------------------------------------------------
    // Сериализация
    // ------------------------------------------------------------------

    public static JsonObject ToJson(AppConfig cfg)
    {
        var o = new JsonObject
        {
            ["version"] = 1,
            ["theme"] = cfg.Theme,
            ["position"] = cfg.Position,
            ["custom_x"] = cfg.CustomX.HasValue ? JsonValue.Create(cfg.CustomX.Value) : null,
            ["custom_y"] = cfg.CustomY.HasValue ? JsonValue.Create(cfg.CustomY.Value) : null,
            ["margin"] = cfg.Margin,
            ["scale"] = cfg.Scale,
            ["opacity"] = cfg.Opacity,
            ["always_on_top"] = cfg.AlwaysOnTop,
            ["show_seconds"] = cfg.ShowSeconds,
            ["show_timeline"] = cfg.ShowTimeline,
            ["timezone"] = cfg.Timezone,
            ["show_balance"] = cfg.ShowBalance,
            ["api_key"] = cfg.ApiKey,
            ["balance_refresh_min"] = cfg.BalanceRefreshMin,
        };

        var winArr = new JsonArray();
        foreach (var w in cfg.Windows) winArr.Add(w);
        o["windows"] = winArr;

        var daysArr = new JsonArray();
        foreach (var d in cfg.Days) daysArr.Add(d);
        o["days"] = daysArr;

        o["honor_cn_holidays"] = cfg.HonorCnHolidays;
        o["autostart"] = cfg.Autostart;

        if (cfg.BalanceCache is { Ok: true } cache)
        {
            var c = new JsonObject
            {
                ["ok"] = true,
                ["is_available"] = cache.IsAvailable,
            };
            var infos = new JsonArray();
            foreach (var info in cache.BalanceInfos)
            {
                infos.Add(new JsonObject
                {
                    ["currency"] = info.Currency,
                    ["total_balance"] = info.TotalBalance,
                });
            }
            c["balance_infos"] = infos;
            c["fetched_at"] = cache.FetchedAt;
            c["daily_date"] = cache.DailyDate;
            c["daily_baseline"] = AmountMapJson(cache.DailyBaseline);
            c["last_date"] = cache.LastDate;
            c["last_balances"] = AmountMapJson(cache.LastBalances);
            o["balance_cache"] = c;
        }
        else
        {
            o["balance_cache"] = null;
        }
        return o;
    }

    public static string Serialize(AppConfig cfg)
        => ToJson(Normalize(cfg)).ToJsonString(JsonOptions) + "\n";

    // ------------------------------------------------------------------
    // Файл
    // ------------------------------------------------------------------

    public static AppConfig Load(string? path = null)
    {
        var filePath = path ?? ConfigPath();
        try
        {
            var text = File.ReadAllText(filePath, Encoding.UTF8);
            var node = JsonNode.Parse(text);
            return NormalizeJson(node);
        }
        catch (Exception)
        {
            return Default();
        }
    }

    public static AppConfig Save(AppConfig cfg, string? path = null)
    {
        var normalized = Normalize(cfg);
        var filePath = path ?? ConfigPath();
        var dir = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(dir)) dir = ".";
        Directory.CreateDirectory(dir);
        var text = Serialize(normalized);
        var utf8 = new UTF8Encoding(false);
        var tmp = Path.Combine(dir, $".config-{Environment.ProcessId}-{DateTime.UtcNow.Ticks}.json");
        try
        {
            File.WriteAllText(tmp, text, utf8);
            try
            {
                File.Move(tmp, filePath, overwrite: true);
            }
            catch (Exception)
            {
                File.WriteAllText(filePath, text, utf8);
                try { File.Delete(tmp); } catch (Exception) { }
            }
        }
        catch (Exception)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            throw;
        }
        return normalized;
    }
}
