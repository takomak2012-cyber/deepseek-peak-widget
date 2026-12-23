package com.takomak.deepseekwidget;

import android.app.AlarmManager;
import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.appwidget.AppWidgetProviderInfo;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Color;
import android.os.Build;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.View;
import android.widget.RemoteViews;

import java.util.List;

/**
 * Домашние виджеты DeepSeek: 4 размера (мини 2×2, обычный 4×2, крупный 4×3,
 * большой 4×4), пилюля ПИК/НЕ ПИК, обратный отсчёт, шкала 24 часов с окнами
 * и маркером времени, окна пиков, расписание, баланс и настройка прозрачности.
 */
public class DeepSeekWidgetProvider extends AppWidgetProvider {

    public static final String ACTION_TICK = "com.takomak.deepseekwidget.action.TICK";
    public static final String ACTION_MINUTE_TICK =
            "com.takomak.deepseekwidget.action.MINUTE_TICK";
    private static final int REQUEST_TICK = 1001;
    private static final int REQUEST_OPEN = 1002;
    private static final int REQUEST_MINUTE = 1003;

    /** Порядок классов-провайдеров совпадает с порядком размеров (0..3). */
    static final Class<?>[] PROVIDER_CLASSES = {
            DeepSeekWidgetMiniProvider.class,
            DeepSeekWidgetProvider.class,
            DeepSeekWidgetLargeProvider.class,
            DeepSeekWidgetXlProvider.class
    };

    private static final int[] LAYOUTS = {
            R.layout.widget_mini,
            R.layout.widget_medium,
            R.layout.widget_large,
            R.layout.widget_xl
    };

    private static final int[] FALLBACK_WIDTH_DP = {150, 290, 290, 290};
    private static final int[] PAD_H_DP = {9, 12, 14, 17};
    private static final int[] TIMELINE_H_DP = {18, 22, 28, 40};
    private static final float[] TIMELINE_BAR_DP = {4.2f, 6f, 8f, 10f};
    private static final float[] TIMELINE_TICK_SP = {6.2f, 7.8f, 8.8f, 10.5f};

    @Override
    public void onUpdate(Context context, AppWidgetManager appWidgetManager, int[] appWidgetIds) {
        if (appWidgetIds != null) {
            for (int widgetId : appWidgetIds) {
                renderWidget(context, appWidgetManager, widgetId);
            }
        }
        scheduleFromPrefs(context);
        maybeAutoRefreshBalance(context);
    }

    @Override
    public void onEnabled(Context context) {
        updateAllWidgets(context);
        maybeAutoRefreshBalance(context);
    }

    @Override
    public void onDisabled(Context context) {
        // Возможно, другие размеры виджета ещё добавлены на экран.
        updateAllWidgets(context);
    }

    @Override
    public void onAppWidgetOptionsChanged(Context context, AppWidgetManager appWidgetManager,
                                          int appWidgetId, Bundle newOptions) {
        super.onAppWidgetOptionsChanged(context, appWidgetManager, appWidgetId, newOptions);
        renderWidget(context, appWidgetManager, appWidgetId);
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        String action = intent == null ? null : intent.getAction();
        if (ACTION_TICK.equals(action)) {
            updateAllWidgets(context);
            maybeAutoRefreshBalance(context);
            return;
        }
        if (ACTION_MINUTE_TICK.equals(action)) {
            updateAllWidgets(context);
            return;
        }
        super.onReceive(context, intent);
    }

    /** Перерисовать все экземпляры всех размеров и переставить будильники. */
    public static void updateAllWidgets(Context context) {
        Context app = context.getApplicationContext();
        AppWidgetManager manager = AppWidgetManager.getInstance(app);
        int total = 0;
        for (Class<?> providerClass : PROVIDER_CLASSES) {
            ComponentName component = new ComponentName(app, providerClass);
            int[] ids = manager.getAppWidgetIds(component);
            if (ids == null) {
                continue;
            }
            for (int id : ids) {
                renderWidget(app, manager, id);
                total++;
            }
        }
        if (total == 0) {
            cancelAlarm(app);
            return;
        }
        scheduleFromPrefs(app);
    }

    static PeakLogic.State currentState(Context context) {
        List<PeakLogic.PeakWindow> windows = WidgetPrefs.loadWindowsSafe(context);
        return PeakLogic.compute(
                System.currentTimeMillis(),
                windows,
                WidgetPrefs.getDaysMask(context),
                WidgetPrefs.getHonor(context),
                WidgetPrefs.getDisplayZoneId(context));
    }

    private static int resolveBucket(AppWidgetManager manager, int widgetId) {
        AppWidgetProviderInfo info = manager.getAppWidgetInfo(widgetId);
        if (info != null && info.provider != null) {
            String name = info.provider.getClassName();
            if (name.endsWith(".DeepSeekWidgetMiniProvider")) {
                return 0;
            }
            if (name.endsWith(".DeepSeekWidgetLargeProvider")) {
                return 2;
            }
            if (name.endsWith(".DeepSeekWidgetXlProvider")) {
                return 3;
            }
        }
        return 1;
    }

    private static void renderWidget(Context context, AppWidgetManager manager, int widgetId) {
        int bucket = resolveBucket(manager, widgetId);
        PeakLogic.State state = currentState(context);
        ThemePalette theme = ThemePalette.byKey(WidgetPrefs.getTheme(context));

        RemoteViews views = new RemoteViews(context.getPackageName(), LAYOUTS[bucket]);
        views.setImageViewResource(R.id.widget_bg, theme.bgRes);

        views.setTextColor(R.id.title, theme.text);
        views.setTextColor(R.id.subtitle, theme.muted);
        views.setTextColor(R.id.current_time, theme.soft);
        views.setTextColor(R.id.current_zone, theme.muted);
        views.setTextColor(R.id.caption, theme.muted);
        views.setTextColor(R.id.boundary, theme.soft);
        views.setTextColor(R.id.countdown, theme.text);
        views.setTextColor(R.id.timeline_title, theme.muted);
        views.setTextColor(R.id.peak_line, theme.soft);
        views.setTextColor(R.id.schedule_line, theme.dim);
        views.setTextColor(R.id.balance_line, theme.accent);

        boolean mini = bucket == 0;
        views.setViewVisibility(R.id.subtitle, bucket >= 2 ? View.VISIBLE : View.GONE);
        views.setViewVisibility(R.id.current_time, mini ? View.GONE : View.VISIBLE);
        views.setViewVisibility(R.id.current_zone, mini ? View.GONE : View.VISIBLE);
        views.setViewVisibility(R.id.boundary, mini ? View.GONE : View.VISIBLE);
        views.setViewVisibility(R.id.schedule_line, mini ? View.GONE : View.VISIBLE);

        // Шапка: текущее время и сокращение зоны в выбранном часовом поясе.
        views.setString(R.id.current_time, "setTimeZone", state.displayZone.getId());
        views.setTextViewText(R.id.current_zone, state.zoneLabel());

        if (state.disabled) {
            views.setTextViewText(R.id.status_pill, "ВЫКЛ");
            views.setInt(R.id.status_pill, "setBackgroundResource", R.drawable.pill_disabled);
            views.setTextColor(R.id.status_pill, Color.parseColor("#E6EAFF"));
            views.setTextViewText(R.id.caption, state.caption());
            views.setTextViewText(R.id.boundary, "");
            views.setChronometerCountDown(R.id.countdown, true);
            views.setChronometer(R.id.countdown, SystemClock.elapsedRealtime(), "%s", false);
            views.setTextViewText(R.id.countdown, "00:00");
        } else {
            if (state.isPeak) {
                views.setTextViewText(R.id.status_pill, "ПИК");
                views.setInt(R.id.status_pill, "setBackgroundResource", R.drawable.pill_peak);
                views.setTextColor(R.id.status_pill, Color.parseColor("#2A1204"));
            } else {
                views.setTextViewText(R.id.status_pill, "НЕ ПИК");
                views.setInt(R.id.status_pill, "setBackgroundResource", R.drawable.pill_offpeak);
                views.setTextColor(R.id.status_pill, Color.parseColor("#06251D"));
            }
            views.setTextViewText(R.id.caption, state.caption());
            views.setTextViewText(R.id.boundary, state.boundaryLine());

            views.setChronometerCountDown(R.id.countdown, true);
            long base = SystemClock.elapsedRealtime() + state.remainingSeconds * 1000L;
            views.setChronometer(R.id.countdown, base, "%s", true);
        }

        views.setTextViewText(R.id.peak_line, state.peakLine());
        views.setTextViewText(R.id.schedule_line, state.scheduleLine());

        if (WidgetPrefs.getShowBalance(context)) {
            views.setViewVisibility(R.id.balance_line, View.VISIBLE);
            views.setTextViewText(R.id.balance_line, WidgetPrefs.getBalanceLine(context));
        } else {
            views.setViewVisibility(R.id.balance_line, View.GONE);
        }

        // Шкала 24 часов: пиковые окна, маркер текущего времени и подписи.
        if (WidgetPrefs.getShowTimeline(context)) {
            views.setViewVisibility(R.id.timeline, View.VISIBLE);
            if (mini) {
                views.setViewVisibility(R.id.timeline_title, View.GONE);
            } else {
                views.setViewVisibility(R.id.timeline_title, View.VISIBLE);
                views.setTextViewText(R.id.timeline_title, timelineHeading(state));
            }
            Bundle options = manager.getAppWidgetOptions(widgetId);
            int minWidthDp = options == null ? 0
                    : options.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, 0);
            int widthDp = (minWidthDp > 0 ? minWidthDp : FALLBACK_WIDTH_DP[bucket])
                    - 2 * PAD_H_DP[bucket];
            widthDp = Math.max(48, widthDp);
            Bitmap timeline = TimelineRenderer.render(
                    context, state, theme,
                    widthDp, TIMELINE_H_DP[bucket],
                    TIMELINE_BAR_DP[bucket], TIMELINE_TICK_SP[bucket]);
            views.setImageViewBitmap(R.id.timeline, timeline);
        } else {
            views.setViewVisibility(R.id.timeline, View.GONE);
            views.setViewVisibility(R.id.timeline_title, View.GONE);
        }

        // Прозрачность всей карточки (45–100 %).
        int opacity = WidgetPrefs.getOpacity(context);
        views.setFloat(R.id.widget_root, "setAlpha", opacity / 100f);

        Intent openIntent = new Intent(context, MainActivity.class);
        openIntent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent openPending = PendingIntent.getActivity(
                context, REQUEST_OPEN, openIntent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        views.setOnClickPendingIntent(R.id.widget_root, openPending);

        manager.updateAppWidget(widgetId, views);
    }

    private static String timelineHeading(PeakLogic.State state) {
        if (TimeZones.DEFAULT_ZONE.equals(state.displayZone.getId())) {
            return "Пиковые часы · МСК";
        }
        return "Пиковые часы · " + state.zoneLabel();
    }

    private static PendingIntent tickPendingIntent(Context context) {
        Intent intent = new Intent(context, DeepSeekWidgetProvider.class);
        intent.setAction(ACTION_TICK);
        return PendingIntent.getBroadcast(
                context, REQUEST_TICK, intent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static PendingIntent minutePendingIntent(Context context) {
        Intent intent = new Intent(context, DeepSeekWidgetProvider.class);
        intent.setAction(ACTION_MINUTE_TICK);
        return PendingIntent.getBroadcast(
                context, REQUEST_MINUTE, intent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static void scheduleFromPrefs(Context context) {
        PeakLogic.State state = currentState(context);
        AlarmManager alarmManager =
                (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager == null) {
            return;
        }

        PendingIntent boundaryPending = tickPendingIntent(context);
        if (state.disabled || state.boundary == null) {
            alarmManager.cancel(boundaryPending);
        } else {
            long now = System.currentTimeMillis();
            long triggerAt = state.boundary.toEpochMilli() + 300L;
            if (triggerAt <= now) {
                triggerAt = now + 1000L;
            }
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    if (alarmManager.canScheduleExactAlarms()) {
                        alarmManager.setExactAndAllowWhileIdle(
                                AlarmManager.RTC_WAKEUP, triggerAt, boundaryPending);
                    } else {
                        alarmManager.setAndAllowWhileIdle(
                                AlarmManager.RTC_WAKEUP, triggerAt, boundaryPending);
                    }
                } else {
                    alarmManager.setExactAndAllowWhileIdle(
                            AlarmManager.RTC_WAKEUP, triggerAt, boundaryPending);
                }
            } catch (SecurityException e) {
                try {
                    alarmManager.setAndAllowWhileIdle(
                            AlarmManager.RTC_WAKEUP, triggerAt, boundaryPending);
                } catch (Throwable ignored) {
                }
            }
        }

        // Раз в минуту двигаем маркер на шкале 24 часов.
        PendingIntent minutePending = minutePendingIntent(context);
        if (WidgetPrefs.getShowTimeline(context)) {
            long nowMs = System.currentTimeMillis();
            long nextMinute = nowMs + (60000L - (nowMs % 60000L)) + 200L;
            try {
                alarmManager.set(AlarmManager.RTC, nextMinute, minutePending);
            } catch (Throwable ignored) {
            }
        } else {
            alarmManager.cancel(minutePending);
        }
    }

    private static void cancelAlarm(Context context) {
        AlarmManager alarmManager =
                (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager != null) {
            alarmManager.cancel(tickPendingIntent(context));
            alarmManager.cancel(minutePendingIntent(context));
        }
    }

    private void maybeAutoRefreshBalance(Context context) {
        final Context app = context.getApplicationContext();
        final String key = WidgetPrefs.getApiKey(app).trim();
        if (key.isEmpty()) {
            return;
        }
        if (!WidgetPrefs.shouldRefreshBalance(app, key)) {
            return;
        }
        final PendingResult pendingResult;
        try {
            pendingResult = goAsync();
        } catch (Throwable t) {
            return;
        }
        BalanceFetcher.fetch(app, key, new BalanceFetcher.Callback() {
            @Override
            public void onResult(BalanceFetcher.Result result) {
                try {
                    updateAllWidgets(app);
                } catch (Throwable ignored) {
                }
                if (pendingResult != null) {
                    try {
                        pendingResult.finish();
                    } catch (Throwable ignored) {
                    }
                }
            }
        });
    }
}
