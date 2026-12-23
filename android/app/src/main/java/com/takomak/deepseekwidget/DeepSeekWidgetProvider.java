package com.takomak.deepseekwidget;

import android.app.AlarmManager;
import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.graphics.Color;
import android.os.Build;
import android.os.SystemClock;
import android.view.View;
import android.widget.RemoteViews;

import java.util.List;

/**
 * Домашний виджет 4x2: пилюля ПИК/НЕ ПИК, обратный отсчёт (Chronometer),
 * граница в выбранном часовом поясе, окна пиков, расписание и баланс.
 */
public class DeepSeekWidgetProvider extends AppWidgetProvider {

    public static final String ACTION_TICK = "com.takomak.deepseekwidget.action.TICK";
    private static final int REQUEST_TICK = 1001;
    private static final int REQUEST_OPEN = 1002;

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
        cancelAlarm(context);
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        String action = intent == null ? null : intent.getAction();
        if (ACTION_TICK.equals(action)) {
            updateAllWidgets(context);
            maybeAutoRefreshBalance(context);
            return;
        }
        super.onReceive(context, intent);
    }

    /** Перерисовать все экземпляры виджета и переставить будильник на границу. */
    public static void updateAllWidgets(Context context) {
        Context app = context.getApplicationContext();
        AppWidgetManager manager = AppWidgetManager.getInstance(app);
        ComponentName component = new ComponentName(app, DeepSeekWidgetProvider.class);
        int[] ids = manager.getAppWidgetIds(component);
        if (ids == null || ids.length == 0) {
            cancelAlarm(app);
            return;
        }
        for (int id : ids) {
            renderWidget(app, manager, id);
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

    private static void renderWidget(Context context, AppWidgetManager manager, int widgetId) {
        PeakLogic.State state = currentState(context);
        ThemePalette theme = ThemePalette.byKey(WidgetPrefs.getTheme(context));

        RemoteViews views = new RemoteViews(context.getPackageName(), R.layout.widget_layout);
        views.setImageViewResource(R.id.widget_bg, theme.bgRes);

        views.setTextColor(R.id.title, theme.text);
        views.setTextColor(R.id.current_time, theme.soft);
        views.setTextColor(R.id.current_zone, theme.muted);
        views.setTextColor(R.id.caption, theme.muted);
        views.setTextColor(R.id.boundary, theme.soft);
        views.setTextColor(R.id.countdown, theme.text);
        views.setTextColor(R.id.peak_line, theme.soft);
        views.setTextColor(R.id.schedule_line, theme.dim);
        views.setTextColor(R.id.balance_line, theme.accent);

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

        Intent openIntent = new Intent(context, MainActivity.class);
        openIntent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent openPending = PendingIntent.getActivity(
                context, REQUEST_OPEN, openIntent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        views.setOnClickPendingIntent(R.id.widget_root, openPending);

        manager.updateAppWidget(widgetId, views);
    }

    private static PendingIntent tickPendingIntent(Context context) {
        Intent intent = new Intent(context, DeepSeekWidgetProvider.class);
        intent.setAction(ACTION_TICK);
        return PendingIntent.getBroadcast(
                context, REQUEST_TICK, intent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static void scheduleFromPrefs(Context context) {
        PeakLogic.State state = currentState(context);
        AlarmManager alarmManager =
                (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager == null) {
            return;
        }
        PendingIntent pending = tickPendingIntent(context);
        if (state.disabled || state.boundary == null) {
            alarmManager.cancel(pending);
            return;
        }
        long now = System.currentTimeMillis();
        long triggerAt = state.boundary.toEpochMilli() + 300L;
        if (triggerAt <= now) {
            triggerAt = now + 1000L;
        }
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                if (alarmManager.canScheduleExactAlarms()) {
                    alarmManager.setExactAndAllowWhileIdle(
                            AlarmManager.RTC_WAKEUP, triggerAt, pending);
                } else {
                    alarmManager.setAndAllowWhileIdle(
                            AlarmManager.RTC_WAKEUP, triggerAt, pending);
                }
            } else {
                alarmManager.setExactAndAllowWhileIdle(
                        AlarmManager.RTC_WAKEUP, triggerAt, pending);
            }
        } catch (SecurityException e) {
            try {
                alarmManager.setAndAllowWhileIdle(
                        AlarmManager.RTC_WAKEUP, triggerAt, pending);
            } catch (Throwable ignored) {
            }
        }
    }

    private static void cancelAlarm(Context context) {
        AlarmManager alarmManager =
                (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager != null) {
            alarmManager.cancel(tickPendingIntent(context));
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
