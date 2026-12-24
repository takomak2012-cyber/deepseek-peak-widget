package com.takomak.deepseekwidget;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import android.text.TextUtils;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Фоновый запрос баланса DeepSeek: GET https://api.deepseek.com/user/balance
 * с заголовком Authorization: Bearer <key>. Ключ не логируется.
 */
public final class BalanceFetcher {

    public static final String ENDPOINT = "https://api.deepseek.com/user/balance";
    private static final int TIMEOUT_MS = 10000;
    private static final int MAX_BODY_BYTES = 512 * 1024;

    public interface Callback {
        void onResult(Result result);
    }

    public static final class Result {
        public final boolean ok;
        public final String text;
        public final Map<String, Double> balances;

        private Result(boolean ok, String text, Map<String, Double> balances) {
            this.ok = ok;
            this.text = text == null ? "" : text;
            if (balances == null || balances.isEmpty()) {
                this.balances = Collections.emptyMap();
            } else {
                this.balances = Collections.unmodifiableMap(new LinkedHashMap<>(balances));
            }
        }

        public static Result success(String text) {
            return new Result(true, text, null);
        }

        public static Result success(String text, Map<String, Double> balances) {
            return new Result(true, text, balances);
        }

        public static Result failure() {
            return new Result(false, "", null);
        }
    }

    private static final ExecutorService EXECUTOR = Executors.newCachedThreadPool();
    private static final Handler MAIN = new Handler(Looper.getMainLooper());

    private BalanceFetcher() {
    }

    public static void fetch(Context context, String rawKey, final Callback callback) {
        final Context app = context.getApplicationContext();
        final String key = rawKey == null ? "" : rawKey.trim();
        if (key.isEmpty()) {
            postResult(callback, Result.failure());
            return;
        }
        try {
            EXECUTOR.execute(new Runnable() {
                @Override
                public void run() {
                    Result result;
                    try {
                        result = request(key);
                    } catch (Throwable t) {
                        result = Result.failure();
                    }
                    try {
                        WidgetPrefs.saveBalanceResult(app, key, result);
                    } catch (Throwable ignored) {
                    }
                    postResult(callback, result);
                }
            });
        } catch (Throwable t) {
            Result result = Result.failure();
            try {
                WidgetPrefs.saveBalanceResult(app, key, result);
            } catch (Throwable ignored) {
            }
            postResult(callback, result);
        }
    }

    private static void postResult(final Callback callback, final Result result) {
        if (callback == null) {
            return;
        }
        MAIN.post(new Runnable() {
            @Override
            public void run() {
                callback.onResult(result);
            }
        });
    }

    private static Result request(String key) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(ENDPOINT);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("GET");
            conn.setConnectTimeout(TIMEOUT_MS);
            conn.setReadTimeout(TIMEOUT_MS);
            conn.setUseCaches(false);
            conn.setRequestProperty("Authorization", "Bearer " + key);
            conn.setRequestProperty("Accept", "application/json");
            conn.setRequestProperty("User-Agent", "DeepSeekWidget/1.0.4");

            int code = conn.getResponseCode();
            if (code != HttpURLConnection.HTTP_OK) {
                return Result.failure();
            }
            InputStream in = conn.getInputStream();
            ByteArrayOutputStream bos = new ByteArrayOutputStream();
            byte[] buffer = new byte[4096];
            int read;
            int total = 0;
            try {
                while ((read = in.read(buffer)) != -1) {
                    total += read;
                    if (total > MAX_BODY_BYTES) {
                        break;
                    }
                    bos.write(buffer, 0, read);
                }
            } finally {
                try {
                    in.close();
                } catch (Throwable ignored) {
                }
            }
            String body = new String(bos.toByteArray(), StandardCharsets.UTF_8);
            return parseBody(body);
        } catch (Throwable t) {
            return Result.failure();
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Throwable ignored) {
                }
            }
        }
    }

    private static Result parseBody(String body) {
        try {
            JSONObject root = new JSONObject(body);
            JSONArray infos = root.optJSONArray("balance_infos");
            List<String> parts = new ArrayList<>();
            Map<String, Double> balances = new LinkedHashMap<>();
            if (infos != null) {
                for (int i = 0; i < infos.length(); i++) {
                    JSONObject info = infos.optJSONObject(i);
                    if (info == null) {
                        continue;
                    }
                    String currency = info.isNull("currency")
                            ? "" : info.optString("currency", "").trim();
                    String total = info.isNull("total_balance")
                            ? "" : info.optString("total_balance", "").trim();
                    if (total.isEmpty()) {
                        total = "0";
                    }
                    String symbol = currencySymbol(currency);
                    parts.add((symbol.isEmpty() ? "" : symbol + " ") + total);
                    try {
                        double value = Double.parseDouble(total);
                        if (Double.isFinite(value) && !currency.isEmpty()) {
                            balances.put(currency.toUpperCase(Locale.US), value);
                        }
                    } catch (NumberFormatException ignored) {
                    }
                }
            }
            if (parts.isEmpty()) {
                return Result.success("нет данных");
            }
            return Result.success(TextUtils.join(" · ", parts), balances);
        } catch (Throwable t) {
            return Result.failure();
        }
    }

    private static String currencySymbol(String currency) {
        if (currency == null) {
            return "";
        }
        if ("CNY".equalsIgnoreCase(currency)) {
            return "¥";
        }
        if ("USD".equalsIgnoreCase(currency)) {
            return "$";
        }
        return currency;
    }
}
