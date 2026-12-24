package com.takomak.deepseekwidget;

import android.content.Context;
import android.content.SharedPreferences;
import android.text.TextUtils;

import org.json.JSONObject;

import java.time.LocalDate;
import java.time.ZoneId;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Iterator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

/** Локальные настройки виджета и кэш баланса в SharedPreferences. */
public final class WidgetPrefs {

    public static final String PREFS = "deepseek_widget_prefs";

    public static final String KEY_THEME = "theme";
    public static final String KEY_SHOW_BALANCE = "show_balance";
    public static final String KEY_API_KEY = "api_key";
    public static final String KEY_WINDOWS = "windows";
    public static final String KEY_DAYS_MASK = "days_mask";
    public static final String KEY_HONOR = "honor_cn_holidays";
    public static final String KEY_ZONE = "display_timezone";
    public static final String KEY_OPACITY = "widget_opacity";
    public static final String KEY_SHOW_TIMELINE = "show_timeline";
    public static final String KEY_WIDGET_SIZE = "widget_size";

    public static final int OPACITY_MIN = 45;
    public static final int OPACITY_MAX = 100;
    public static final int OPACITY_DEFAULT = 100;
    public static final int WIDGET_SIZE_DEFAULT = 1;

    public static final String KEY_BAL_HAS = "balance_has";
    public static final String KEY_BAL_OK = "balance_ok";
    public static final String KEY_BAL_TEXT = "balance_text";
    public static final String KEY_BAL_TIME = "balance_time_ms";
    public static final String KEY_BAL_HASH = "balance_key_hash";
    public static final String KEY_BAL_DAILY_DATE = "balance_daily_date";
    public static final String KEY_BAL_DAILY_BASELINE = "balance_daily_baseline";
    public static final String KEY_BAL_LAST_DATE = "balance_last_date";
    public static final String KEY_BAL_LAST_BALANCES = "balance_last_balances";

    public static final long BALANCE_REFRESH_MS = 15 * 60 * 1000L;

    private WidgetPrefs() {
    }

    public static SharedPreferences get(Context context) {
        return context.getApplicationContext()
                .getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    public static String getTheme(Context context) {
        String key = get(context).getString(KEY_THEME, ThemePalette.KEYS[0]);
        return ThemePalette.byKey(key).key;
    }

    public static boolean getShowBalance(Context context) {
        return get(context).getBoolean(KEY_SHOW_BALANCE, true);
    }

    public static String getApiKey(Context context) {
        String value = get(context).getString(KEY_API_KEY, "");
        return value == null ? "" : value;
    }

    public static String getWindowsRaw(Context context) {
        String value = get(context).getString(KEY_WINDOWS, PeakLogic.DEFAULT_WINDOWS);
        return value == null ? "" : value;
    }

    public static int getDaysMask(Context context) {
        return get(context).getInt(KEY_DAYS_MASK, PeakLogic.DEFAULT_DAYS_MASK) & 0x7F;
    }

    public static boolean getHonor(Context context) {
        return get(context).getBoolean(KEY_HONOR, true);
    }

    public static ZoneId getDisplayZoneId(Context context) {
        String id = get(context).getString(KEY_ZONE, TimeZones.DEFAULT_ZONE);
        return TimeZones.parseOrDefault(id, ZoneId.of(TimeZones.DEFAULT_ZONE));
    }

    public static String getDisplayZoneRaw(Context context) {
        String id = get(context).getString(KEY_ZONE, TimeZones.DEFAULT_ZONE);
        return TimeZones.isValid(id) ? id.trim() : TimeZones.DEFAULT_ZONE;
    }

    public static int getOpacity(Context context) {
        int value = get(context).getInt(KEY_OPACITY, OPACITY_DEFAULT);
        return Math.max(OPACITY_MIN, Math.min(OPACITY_MAX, value));
    }

    public static boolean getShowTimeline(Context context) {
        return get(context).getBoolean(KEY_SHOW_TIMELINE, true);
    }

    public static int getWidgetSize(Context context) {
        int value = get(context).getInt(KEY_WIDGET_SIZE, WIDGET_SIZE_DEFAULT);
        return Math.max(0, Math.min(3, value));
    }

    public static void saveSettings(Context context, String themeKey, boolean showBalance,
                                    String apiKey, String windowsRaw, int daysMask,
                                    boolean honor, String zoneId, int opacity,
                                    boolean showTimeline, int widgetSize) {
        String safeTheme = ThemePalette.byKey(themeKey).key;
        String safeZone = TimeZones.isValid(zoneId) ? zoneId.trim() : TimeZones.DEFAULT_ZONE;
        int safeOpacity = Math.max(OPACITY_MIN, Math.min(OPACITY_MAX, opacity));
        int safeSize = Math.max(0, Math.min(3, widgetSize));
        String safeKey = apiKey == null ? "" : apiKey.trim();
        SharedPreferences prefs = get(context);
        String oldKey = prefs.getString(KEY_API_KEY, "");
        oldKey = oldKey == null ? "" : oldKey.trim();
        SharedPreferences.Editor editor = prefs.edit()
                .putString(KEY_THEME, safeTheme)
                .putBoolean(KEY_SHOW_BALANCE, showBalance)
                .putString(KEY_API_KEY, safeKey)
                .putString(KEY_WINDOWS, windowsRaw == null ? "" : windowsRaw)
                .putInt(KEY_DAYS_MASK, daysMask & 0x7F)
                .putBoolean(KEY_HONOR, honor)
                .putString(KEY_ZONE, safeZone)
                .putInt(KEY_OPACITY, safeOpacity)
                .putBoolean(KEY_SHOW_TIMELINE, showTimeline)
                .putInt(KEY_WIDGET_SIZE, safeSize);
        if (!oldKey.equals(safeKey)) {
            editor.putBoolean(KEY_BAL_HAS, false)
                    .putBoolean(KEY_BAL_OK, false)
                    .putString(KEY_BAL_TEXT, "")
                    .putLong(KEY_BAL_TIME, 0L)
                    .putInt(KEY_BAL_HASH, 0)
                    .remove(KEY_BAL_DAILY_DATE)
                    .remove(KEY_BAL_DAILY_BASELINE)
                    .remove(KEY_BAL_LAST_DATE)
                    .remove(KEY_BAL_LAST_BALANCES);
        }
        editor.apply();
    }

    public static List<PeakLogic.PeakWindow> loadWindowsSafe(Context context) {
        try {
            return PeakLogic.parseWindows(getWindowsRaw(context));
        } catch (IllegalArgumentException e) {
            return Collections.emptyList();
        }
    }

    public static void saveBalanceResult(Context context, String key, BalanceFetcher.Result result) {
        String trimmed = key == null ? "" : key.trim();
        int hash = trimmed.hashCode();
        SharedPreferences prefs = get(context);
        boolean sameKey = prefs.getBoolean(KEY_BAL_HAS, false)
                && prefs.getInt(KEY_BAL_HASH, 0) == hash;
        boolean ok = result != null && result.ok;
        SharedPreferences.Editor editor = prefs.edit()
                .putBoolean(KEY_BAL_HAS, true)
                .putBoolean(KEY_BAL_OK, ok)
                .putString(KEY_BAL_TEXT, ok ? result.text : "")
                .putLong(KEY_BAL_TIME, System.currentTimeMillis())
                .putInt(KEY_BAL_HASH, hash);
        if (ok) {
            Map<String, Double> balances = result.balances == null
                    ? new LinkedHashMap<>() : result.balances;
            String today = LocalDate.now().toString();
            String yesterday = LocalDate.now().minusDays(1).toString();
            String prevDay = sameKey ? prefs.getString(KEY_BAL_DAILY_DATE, "") : "";
            Map<String, Double> prevBaseline = sameKey
                    ? parseAmountMap(prefs.getString(KEY_BAL_DAILY_BASELINE, ""))
                    : new LinkedHashMap<>();
            String prevLastDate = sameKey ? prefs.getString(KEY_BAL_LAST_DATE, "") : "";
            Map<String, Double> prevLast = sameKey
                    ? parseAmountMap(prefs.getString(KEY_BAL_LAST_BALANCES, ""))
                    : new LinkedHashMap<>();
            Map<String, Double> baseline = new LinkedHashMap<>();
            for (Map.Entry<String, Double> entry : balances.entrySet()) {
                String currency = entry.getKey();
                double current = entry.getValue();
                Double base = null;
                if (today.equals(prevDay) && prevBaseline.containsKey(currency)) {
                    base = prevBaseline.get(currency);
                } else if (!today.equals(prevDay) && yesterday.equals(prevLastDate)
                        && prevLast.containsKey(currency)) {
                    base = prevLast.get(currency);
                }
                baseline.put(currency, base == null ? current : base);
            }
            editor.putString(KEY_BAL_DAILY_DATE, today)
                    .putString(KEY_BAL_DAILY_BASELINE, mapToJson(baseline))
                    .putString(KEY_BAL_LAST_DATE, today)
                    .putString(KEY_BAL_LAST_BALANCES, mapToJson(balances));
        } else if (!sameKey) {
            editor.remove(KEY_BAL_DAILY_DATE)
                    .remove(KEY_BAL_DAILY_BASELINE)
                    .remove(KEY_BAL_LAST_DATE)
                    .remove(KEY_BAL_LAST_BALANCES);
        }
        editor.apply();
    }

    public static void clearBalance(Context context) {
        get(context).edit()
                .putBoolean(KEY_BAL_HAS, false)
                .putBoolean(KEY_BAL_OK, false)
                .putString(KEY_BAL_TEXT, "")
                .putLong(KEY_BAL_TIME, 0L)
                .putInt(KEY_BAL_HASH, 0)
                .remove(KEY_BAL_DAILY_DATE)
                .remove(KEY_BAL_DAILY_BASELINE)
                .remove(KEY_BAL_LAST_DATE)
                .remove(KEY_BAL_LAST_BALANCES)
                .apply();
    }

    /** Строка баланса для виджета и настроек. */
    public static String getBalanceLine(Context context) {
        String key = getApiKey(context).trim();
        if (key.isEmpty()) {
            return "Баланс: укажите API-ключ";
        }
        SharedPreferences prefs = get(context);
        if (!prefs.getBoolean(KEY_BAL_HAS, false)) {
            return "Баланс DeepSeek: проверка…";
        }
        if (prefs.getBoolean(KEY_BAL_OK, false)) {
            String text = prefs.getString(KEY_BAL_TEXT, "");
            if (text != null && !text.isEmpty()) {
                String line = "Баланс DeepSeek: " + text;
                String daily = formatDailyChange(prefs);
                if (daily != null) {
                    line += " · за сутки " + daily;
                }
                return line;
            }
        }
        return "Баланс: нет связи";
    }

    private static String formatDailyChange(SharedPreferences prefs) {
        String dailyDate = prefs.getString(KEY_BAL_DAILY_DATE, "");
        if (dailyDate == null || dailyDate.isEmpty()) {
            return null;
        }
        if (!LocalDate.now().toString().equals(dailyDate)) {
            return "0.00";
        }
        Map<String, Double> balances = parseAmountMap(
                prefs.getString(KEY_BAL_LAST_BALANCES, ""));
        Map<String, Double> baseline = parseAmountMap(
                prefs.getString(KEY_BAL_DAILY_BASELINE, ""));
        List<String> parts = new ArrayList<>();
        for (Map.Entry<String, Double> entry : balances.entrySet()) {
            String currency = entry.getKey();
            double current = entry.getValue();
            Double prev = baseline.get(currency);
            double base = prev == null ? current : prev;
            long cents = Math.round((current - base) * 100.0);
            if (cents == 0) {
                continue;
            }
            String sign = cents > 0 ? "+" : "\u2212";
            String amount = String.format(Locale.US, "%.2f", Math.abs(cents) / 100.0);
            String symbol = currencySymbol(currency);
            parts.add(sign + (symbol.isEmpty() ? amount : symbol + " " + amount));
        }
        return parts.isEmpty() ? "0.00" : TextUtils.join(", ", parts);
    }

    private static String currencySymbol(String currency) {
        String c = currency == null ? "" : currency.trim().toUpperCase(Locale.US);
        if ("CNY".equals(c)) {
            return "¥";
        }
        if ("USD".equals(c)) {
            return "$";
        }
        return c;
    }

    private static Map<String, Double> parseAmountMap(String raw) {
        Map<String, Double> result = new LinkedHashMap<>();
        if (raw == null || raw.isEmpty()) {
            return result;
        }
        try {
            JSONObject obj = new JSONObject(raw);
            Iterator<String> keys = obj.keys();
            while (keys.hasNext()) {
                String rawKey = keys.next();
                String currency = rawKey == null ? "" : rawKey.trim().toUpperCase(Locale.US);
                if (currency.isEmpty()) {
                    continue;
                }
                double value = obj.optDouble(rawKey, Double.NaN);
                if (Double.isFinite(value)) {
                    result.put(currency, value);
                }
            }
        } catch (Throwable ignored) {
        }
        return result;
    }

    private static String mapToJson(Map<String, Double> map) {
        JSONObject obj = new JSONObject();
        if (map != null) {
            for (Map.Entry<String, Double> entry : map.entrySet()) {
                if (entry.getKey() != null && entry.getValue() != null
                        && Double.isFinite(entry.getValue())) {
                    try {
                        obj.put(entry.getKey(), entry.getValue());
                    } catch (Throwable ignored) {
                    }
                }
            }
        }
        return obj.toString();
    }

    public static boolean shouldRefreshBalance(Context context, String rawKey) {
        String key = rawKey == null ? "" : rawKey.trim();
        if (key.isEmpty()) {
            return false;
        }
        SharedPreferences prefs = get(context);
        if (!prefs.getBoolean(KEY_BAL_HAS, false)) {
            return true;
        }
        if (prefs.getInt(KEY_BAL_HASH, 0) != key.hashCode()) {
            return true;
        }
        long last = prefs.getLong(KEY_BAL_TIME, 0L);
        long now = System.currentTimeMillis();
        return last <= 0L || last > now + 60000L || now - last >= BALANCE_REFRESH_MS;
    }

    public static long getBalanceUpdatedMs(Context context) {
        return get(context).getLong(KEY_BAL_TIME, 0L);
    }
}
