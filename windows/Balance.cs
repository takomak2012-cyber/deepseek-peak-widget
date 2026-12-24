// DeepSeek Peak Widget — баланс DeepSeek API.
//
// Официальный эндпоинт: GET https://api.deepseek.com/user/balance
// Заголовок: Authorization: Bearer <API-ключ>.
// Ключ никогда не записывается в кэш, не логируется и не возвращается в UI.
// Чистый модуль (System.Net.Http входит в стандартную библиотеку .NET).
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace DeepSeekPeakWidget;

public sealed class BalanceInfo
{
    public string Currency { get; set; } = "";
    public string TotalBalance { get; set; } = "";

    public BalanceInfo Clone() => new() { Currency = Currency, TotalBalance = TotalBalance };
}

public sealed class BalanceCache
{
    public bool Ok { get; set; }
    public bool IsAvailable { get; set; }
    public List<BalanceInfo> BalanceInfos { get; set; } = new();
    public long FetchedAt { get; set; }
    public string DailyDate { get; set; } = "";
    public Dictionary<string, double> DailyBaseline { get; set; } = new();
    public string LastDate { get; set; } = "";
    public Dictionary<string, double> LastBalances { get; set; } = new();

    public BalanceCache Clone() => new()
    {
        Ok = Ok,
        IsAvailable = IsAvailable,
        BalanceInfos = BalanceInfos.Select(i => i.Clone()).ToList(),
        FetchedAt = FetchedAt,
        DailyDate = DailyDate,
        DailyBaseline = new Dictionary<string, double>(DailyBaseline),
        LastDate = LastDate,
        LastBalances = new Dictionary<string, double>(LastBalances),
    };
}

public sealed class BalanceState
{
    public string Status { get; init; } = "no_key"; // no_key | loading | ok | error | unauthorized
    public bool IsAvailable { get; init; } = true;
    public List<BalanceInfo> BalanceInfos { get; init; } = new();
    public long FetchedAt { get; init; }
    public string DailyDate { get; init; } = "";
    public Dictionary<string, double> DailyBaseline { get; init; } = new();
    public string LastDate { get; init; } = "";
    public Dictionary<string, double> LastBalances { get; init; } = new();

    public BalanceState Clone() => new()
    {
        Status = Status,
        IsAvailable = IsAvailable,
        BalanceInfos = BalanceInfos.Select(i => i.Clone()).ToList(),
        FetchedAt = FetchedAt,
        DailyDate = DailyDate,
        DailyBaseline = new Dictionary<string, double>(DailyBaseline),
        LastDate = LastDate,
        LastBalances = new Dictionary<string, double>(LastBalances),
    };
}

public sealed class BalanceFetchResult
{
    public bool Ok { get; init; }
    public string Code { get; init; } = "network";
    public int Status { get; init; }
    public bool IsAvailable { get; init; } = true;
    public List<BalanceInfo> BalanceInfos { get; init; } = new();
}

public sealed record BalanceFormatResult(string Text, string Tone);

public static class Balance
{
    public const string BalanceUrl = "https://api.deepseek.com/user/balance";
    public const int DefaultTimeoutMs = 12000;
    public const int MaxBodyBytes = 64 * 1024;

    private static readonly Dictionary<string, string> CurrencySymbols = new(StringComparer.Ordinal)
    {
        ["CNY"] = "¥",
        ["USD"] = "$",
    };

    public static string FormatAmount(string? value)
    {
        var raw = (value ?? "").Trim();
        if (raw.Length > 0 &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
            double.IsFinite(number))
        {
            return number.ToString("F2", CultureInfo.InvariantCulture);
        }
        return raw.Length > 0 ? raw : "0.00";
    }

    public static string FormatMoney(BalanceInfo? info)
    {
        var currency = NormalizeCurrency(info?.Currency);
        var amount = FormatAmount(info?.TotalBalance);
        if (CurrencySymbols.TryGetValue(currency, out var symbol))
            return $"{symbol} {amount}";
        return currency.Length > 0 ? $"{currency} {amount}" : amount;
    }

    private static string NormalizeCurrency(string? currency)
        => (currency ?? "").Trim().ToUpperInvariant();

    public static string LocalDay(DateTime? now = null)
        => (now ?? DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static Dictionary<string, double> ParseBalances(IEnumerable<BalanceInfo>? infos)
    {
        var result = new Dictionary<string, double>();
        if (infos is null) return result;
        foreach (var info in infos)
        {
            if (info is null) continue;
            var currency = NormalizeCurrency(info.Currency);
            if (currency.Length == 0) continue;
            if (double.TryParse((info.TotalBalance ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var amount) && double.IsFinite(amount))
                result[currency] = amount;
        }
        return result;
    }

    public static string FormatDailyChange(
        IReadOnlyDictionary<string, double> balances,
        IReadOnlyDictionary<string, double>? baseline,
        IEnumerable<string>? order = null)
    {
        var parts = new List<string>();
        var seen = new HashSet<string>();
        var currencies = order is not null ? order : balances.Keys;
        foreach (var rawCurrency in currencies)
        {
            var currency = NormalizeCurrency(rawCurrency);
            if (currency.Length == 0 || !seen.Add(currency)) continue;
            if (!balances.TryGetValue(currency, out var current)) continue;
            var baseAmount = baseline is not null && baseline.TryGetValue(currency, out var b) ? b : current;
            var delta = Math.Round(current - baseAmount, 2);
            if (!double.IsFinite(delta) || Math.Abs(delta) < 0.005) continue;
            var sign = delta > 0 ? "+" : "−";
            var amount = Math.Abs(delta).ToString("F2", CultureInfo.InvariantCulture);
            var money = CurrencySymbols.TryGetValue(currency, out var symbol)
                ? $"{symbol} {amount}"
                : (currency.Length > 0 ? $"{currency} {amount}" : amount);
            parts.Add(sign + money);
        }
        return parts.Count > 0 ? string.Join(", ", parts) : "0.00";
    }

    public static BalanceCache BuildCache(
        BalanceFetchResult result,
        BalanceCache? previous,
        long fetchedAt,
        DateTime? now = null)
    {
        var infos = (result.BalanceInfos ?? new List<BalanceInfo>())
            .Where(i => i is not null)
            .Select(i => i.Clone())
            .ToList();
        var moment = now ?? DateTime.Now;
        var today = LocalDay(moment);
        var yesterday = moment.Date.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var current = ParseBalances(infos);
        var prevDay = previous?.DailyDate ?? "";
        var prevBaseline = previous?.DailyBaseline ?? new Dictionary<string, double>();
        var prevLastDate = previous?.LastDate ?? "";
        var prevLast = previous?.LastBalances ?? new Dictionary<string, double>();
        var baseline = new Dictionary<string, double>();
        foreach (var pair in current)
        {
            var currency = pair.Key;
            if (prevDay == today && prevBaseline.TryGetValue(currency, out var baseSameDay))
                baseline[currency] = baseSameDay;
            else if (prevDay != today && prevLastDate == yesterday &&
                     prevLast.TryGetValue(currency, out var baseYesterday))
                baseline[currency] = baseYesterday;
            else
                baseline[currency] = pair.Value;
        }
        return new BalanceCache
        {
            Ok = true,
            IsAvailable = result.IsAvailable,
            BalanceInfos = infos,
            FetchedAt = fetchedAt,
            DailyDate = today,
            DailyBaseline = baseline,
            LastDate = today,
            LastBalances = new Dictionary<string, double>(current),
        };
    }

    public static BalanceFormatResult FormatBalance(BalanceState? state, DateTime? now = null)
    {
        var st = state ?? new BalanceState { Status = "no_key" };
        switch (st.Status)
        {
            case "no_key":
                return new BalanceFormatResult("Баланс: укажите API-ключ", "muted");
            case "loading":
                return new BalanceFormatResult("Баланс: загрузка…", "muted");
            case "unauthorized":
                return new BalanceFormatResult("Баланс: неверный API-ключ", "error");
            case "error":
                return new BalanceFormatResult("Баланс: нет связи", "error");
            case "ok":
            {
                var infos = st.BalanceInfos ?? new List<BalanceInfo>();
                var amounts = infos.Select(FormatMoney).Where(s => s.Length > 0).ToList();
                var text = $"Баланс DeepSeek · {(amounts.Count > 0 ? string.Join(" · ", amounts) : "нет данных")}";
                if (!string.IsNullOrEmpty(st.DailyDate))
                {
                    var today = LocalDay(now);
                    var change = st.DailyDate == today
                        ? FormatDailyChange(ParseBalances(infos), st.DailyBaseline,
                            infos.Select(i => i.Currency))
                        : "0.00";
                    text += $" · за сутки {change}";
                }
                var tone = "normal";
                if (!st.IsAvailable)
                {
                    text += " · недостаточно средств";
                    tone = "warn";
                }
                return new BalanceFormatResult(text, tone);
            }
            default:
                return new BalanceFormatResult("Баланс: укажите API-ключ", "muted");
        }
    }

    private static string StringValue(JsonNode? node)
    {
        if (node is null) return "";
        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out var s)) return s;
            if (value.TryGetValue<bool>(out var b)) return b ? "true" : "false";
            return value.ToJsonString();
        }
        return node.ToJsonString();
    }

    private static bool BoolValue(JsonNode? node, bool def = false)
    {
        if (node is JsonValue value && value.TryGetValue<bool>(out var b)) return b;
        return def;
    }

    public static BalanceFetchResult ParseBalancePayload(JsonNode? json)
    {
        if (json is not JsonObject obj || obj["balance_infos"] is not JsonArray arr)
            return new BalanceFetchResult { Ok = false, Code = "bad_response" };

        var infos = new List<BalanceInfo>();
        foreach (var item in arr)
        {
            if (item is not JsonObject info) continue;
            infos.Add(new BalanceInfo
            {
                Currency = StringValue(info["currency"]),
                TotalBalance = StringValue(info["total_balance"]),
            });
        }
        return new BalanceFetchResult
        {
            Ok = true,
            Code = "ok",
            IsAvailable = BoolValue(obj["is_available"]),
            BalanceInfos = infos,
        };
    }

    public static BalanceFetchResult ParseBalanceResponse(int statusCode, string? bodyText)
    {
        if (statusCode == 401 || statusCode == 403)
            return new BalanceFetchResult { Ok = false, Code = "unauthorized", Status = statusCode };
        if (statusCode < 200 || statusCode >= 300)
            return new BalanceFetchResult { Ok = false, Code = "http_error", Status = statusCode };
        JsonNode? json;
        try
        {
            json = JsonNode.Parse(bodyText ?? "");
        }
        catch (Exception)
        {
            return new BalanceFetchResult { Ok = false, Code = "bad_response", Status = statusCode };
        }
        return ParseBalancePayload(json);
    }

    /// <summary>
    /// Запрашивает баланс. Всегда возвращает результат (не бросает исключений):
    ///   Ok=true, IsAvailable, BalanceInfos
    ///   Ok=false, Code = no_key | unauthorized | http_error | bad_response | network | timeout
    /// </summary>
    public static async Task<BalanceFetchResult> FetchBalanceAsync(
        string? apiKey,
        HttpClient? httpClient = null,
        string url = BalanceUrl,
        int timeoutMs = DefaultTimeoutMs,
        CancellationToken cancellationToken = default)
    {
        var key = (apiKey ?? "").Trim();
        if (key.Length == 0)
            return new BalanceFetchResult { Ok = false, Code = "no_key" };

        HttpClient? ownClient = null;
        var client = httpClient;
        if (client is null)
        {
            ownClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            client = ownClient;
        }

        var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeoutMs > 0) timeoutCts.CancelAfter(timeoutMs);
        var timedOut = false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);

            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            var status = (int)response.StatusCode;
            if (status == 401 || status == 403)
                return new BalanceFetchResult { Ok = false, Code = "unauthorized", Status = status };
            if (status < 200 || status >= 300)
                return new BalanceFetchResult { Ok = false, Code = "http_error", Status = status };

            var bodyBytes = new List<byte>(4096);
            await using (var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
            {
                var buffer = new byte[8192];
                while (true)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), timeoutCts.Token)
                        .ConfigureAwait(false);
                    if (read <= 0) break;
                    if (bodyBytes.Count + read > MaxBodyBytes)
                        return new BalanceFetchResult { Ok = false, Code = "bad_response", Status = status };
                    bodyBytes.AddRange(buffer.AsSpan(0, read).ToArray());
                }
            }
            var bodyText = Encoding.UTF8.GetString(bodyBytes.ToArray());
            return ParseBalanceResponse(status, bodyText);
        }
        catch (OperationCanceledException)
        {
            timedOut = timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            return new BalanceFetchResult { Ok = false, Code = timedOut ? "timeout" : "network" };
        }
        catch (Exception)
        {
            // Не логируем детали запроса: в них может быть заголовок с ключом.
            return new BalanceFetchResult { Ok = false, Code = "network" };
        }
        finally
        {
            timeoutCts.Dispose();
            ownClient?.Dispose();
        }
    }
}
