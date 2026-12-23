package com.takomak.deepseekwidget;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.util.DisplayMetrics;

import java.time.ZonedDateTime;
import java.util.List;

/** Рисует шкалу 24 часов (дорожка, пиковые окна, маркер времени, подписи). */
final class TimelineRenderer {

    private TimelineRenderer() {
    }

    static Bitmap render(Context context, PeakLogic.State state, ThemePalette pal,
                         int widthDp, int heightDp, float barDp, float tickSp) {
        DisplayMetrics dm = context.getResources().getDisplayMetrics();
        float density = dm.density;
        float scaledDensity = dm.scaledDensity;
        int width = Math.max(1, Math.round(widthDp * density));
        int height = Math.max(1, Math.round(heightDp * density));

        Bitmap bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(bitmap);

        Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        paint.setStyle(Paint.Style.FILL);

        float barY = dp(2f, density);
        float barH = Math.max(dp(2.5f, density), barDp * density);
        float radius = barH / 2f;

        paint.setColor(pal.track);
        canvas.drawRoundRect(new RectF(0f, barY, width, barY + barH),
                radius, radius, paint);

        ZonedDateTime nowLocal = state.now.atZone(state.displayZone);
        List<PeakLogic.TimelineSegment> segments =
                PeakLogic.timelineSegmentsDisplay(state.windows, state.displayZone,
                        nowLocal.toLocalDate());
        boolean todayActive = state.todayHasPeak && !state.disabled;

        for (PeakLogic.TimelineSegment seg : segments) {
            float x1 = width * seg.startMin / 1440f;
            float x2 = width * seg.endMin / 1440f;
            float segW = Math.max(x2 - x1, barH);
            x2 = Math.min(width, x1 + segW);
            if (x2 <= x1) {
                continue;
            }
            float segR = Math.min(radius, (x2 - x1) / 2f);
            boolean isCurrent = state.isPeak
                    && state.currentWindow != null
                    && seg.window.startMin == state.currentWindow.startMin
                    && seg.window.endMin == state.currentWindow.endMin;
            if (isCurrent) {
                float glowPad = dp(2f, density);
                paint.setShader(null);
                paint.setColor(withAlpha(pal.peak, 0.22f));
                float glowR = segR + glowPad;
                canvas.drawRoundRect(
                        new RectF(x1 - glowPad, barY - glowPad,
                                x2 + glowPad, barY + barH + glowPad),
                        glowR, glowR, paint);
            }
            float alpha = todayActive ? 0.95f : 0.36f;
            LinearGradient gradient = new LinearGradient(
                    x1, barY, x1, barY + barH,
                    withAlpha(pal.peakFg, alpha), withAlpha(pal.peak, alpha),
                    Shader.TileMode.CLAMP);
            paint.setShader(gradient);
            paint.setAlpha(255);
            canvas.drawRoundRect(new RectF(x1, barY, x2, barY + barH),
                    segR, segR, paint);
            paint.setShader(null);
        }

        // Маркер текущего времени в выбранном часовом поясе.
        float nowMin = nowLocal.getHour() * 60f + nowLocal.getMinute()
                + nowLocal.getSecond() / 60f + nowLocal.getNano() / 60_000_000_000f;
        float markerPad = dp(2f, density);
        float x = Math.max(markerPad, Math.min(width - markerPad,
                width * nowMin / 1440f));
        float cy = barY + barH / 2f;

        paint.setShader(null);
        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(Math.max(1f, 1.2f * density));
        paint.setStrokeCap(Paint.Cap.ROUND);
        paint.setColor(withAlpha(pal.text, 0.45f));
        canvas.drawLine(x, barY - dp(2.5f, density),
                x, barY + barH + dp(2.5f, density), paint);

        paint.setStyle(Paint.Style.FILL);
        paint.setColor(withAlpha(pal.text, 0.18f));
        canvas.drawCircle(x, cy, barH * 1.10f, paint);
        paint.setColor(pal.text);
        canvas.drawCircle(x, cy, barH * 0.62f, paint);
        paint.setColor(withAlpha(pal.innerBg, 0.95f));
        canvas.drawCircle(x, cy, barH * 0.25f, paint);

        // Подписи 00:00 / 06:00 / 12:00 / 18:00 / 24:00.
        float labelTop = barY + barH + dp(2.5f, density);
        float available = height - labelTop - dp(0.8f, density);
        float textSize = Math.max(dp(4.5f, density), tickSp * scaledDensity);
        if (available > 0f && available < textSize * 1.25f) {
            textSize = Math.max(dp(4.5f, density), available / 1.25f);
        }
        paint.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        paint.setTextSize(textSize);
        paint.setTextAlign(Paint.Align.LEFT);
        paint.setColor(pal.dim);
        Paint.FontMetrics fm = paint.getFontMetrics();
        float baseline = height - dp(0.8f, density) - fm.descent;

        String[] labels = {"00:00", "06:00", "12:00", "18:00", "24:00"};
        float[] positions = {0f, 0.25f, 0.5f, 0.75f, 1f};
        for (int i = 0; i < labels.length; i++) {
            String label = labels[i];
            float textWidth = paint.measureText(label);
            float tx;
            if (i == 0) {
                tx = 0f;
            } else if (i == labels.length - 1) {
                tx = width - textWidth;
            } else {
                tx = positions[i] * width - textWidth / 2f;
                tx = Math.max(0f, Math.min(width - textWidth, tx));
            }
            canvas.drawText(label, tx, baseline, paint);
        }
        return bitmap;
    }

    private static float dp(float value, float density) {
        return value * density;
    }

    private static int withAlpha(int color, float alpha) {
        int a = Math.round(Color.alpha(color) * Math.max(0f, Math.min(1f, alpha)));
        return Color.argb(a, Color.red(color), Color.green(color), Color.blue(color));
    }
}
