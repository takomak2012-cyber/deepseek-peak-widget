package com.takomak.deepseekwidget;

import android.graphics.Color;

/** Пять тем оформления карточки виджета (палитры из Linux-версии). */
public final class ThemePalette {

    public static final String[] KEYS = {"aurora", "midnight", "sunset", "forest", "frost"};
    public static final String[] TITLES = {"Aurora", "Midnight", "Sunset", "Forest", "Frost"};

    public final String key;
    public final String title;
    public final int bgRes;
    public final int text;
    public final int soft;
    public final int muted;
    public final int dim;
    public final int accent;
    public final int peak;
    public final int peakFg;
    public final int track;
    public final int innerBg;

    private ThemePalette(String key, String title, int bgRes,
                         int text, int soft, int muted, int dim, int accent,
                         int peak, int peakFg, int track, int innerBg) {
        this.key = key;
        this.title = title;
        this.bgRes = bgRes;
        this.text = text;
        this.soft = soft;
        this.muted = muted;
        this.dim = dim;
        this.accent = accent;
        this.peak = peak;
        this.peakFg = peakFg;
        this.track = track;
        this.innerBg = innerBg;
    }

    private static final ThemePalette[] ALL = {
            new ThemePalette("aurora", "Aurora", R.drawable.widget_bg_aurora,
                    Color.parseColor("#F7F8FF"), Color.parseColor("#D5DAF4"),
                    Color.parseColor("#9DA6C9"), Color.parseColor("#7882A8"),
                    Color.parseColor("#A99BFF"),
                    Color.parseColor("#FF8F5E"), Color.parseColor("#FFC2A6"),
                    Color.argb(20, 255, 255, 255), Color.parseColor("#1B1740")),
            new ThemePalette("midnight", "Midnight", R.drawable.widget_bg_midnight,
                    Color.parseColor("#F4F7FF"), Color.parseColor("#CFD9F3"),
                    Color.parseColor("#8D9ABD"), Color.parseColor("#647294"),
                    Color.parseColor("#8FB0FF"),
                    Color.parseColor("#FF9F43"), Color.parseColor("#FFC078"),
                    Color.argb(19, 255, 255, 255), Color.parseColor("#0D1529")),
            new ThemePalette("sunset", "Sunset", R.drawable.widget_bg_sunset,
                    Color.parseColor("#FFF8F4"), Color.parseColor("#EBD7DE"),
                    Color.parseColor("#BEA4B2"), Color.parseColor("#917887"),
                    Color.parseColor("#FF9C84"),
                    Color.parseColor("#FFB347"), Color.parseColor("#FFD08A"),
                    Color.argb(22, 255, 255, 255), Color.parseColor("#2C1434")),
            new ThemePalette("forest", "Forest", R.drawable.widget_bg_forest,
                    Color.parseColor("#F2FFF9"), Color.parseColor("#C9E9DD"),
                    Color.parseColor("#8DB4A7"), Color.parseColor("#64897D"),
                    Color.parseColor("#5EE0B8"),
                    Color.parseColor("#FBBF24"), Color.parseColor("#FDE08A"),
                    Color.argb(22, 255, 255, 255), Color.parseColor("#0D2B26")),
            new ThemePalette("frost", "Frost", R.drawable.widget_bg_frost,
                    Color.parseColor("#13203D"), Color.parseColor("#334669"),
                    Color.parseColor("#617293"), Color.parseColor("#8795AF"),
                    Color.parseColor("#3B6CFF"),
                    Color.parseColor("#F97316"), Color.parseColor("#C2410C"),
                    Color.argb(23, 20, 45, 95), Color.parseColor("#E8F0FF")),
    };

    public static ThemePalette byKey(String key) {
        if (key != null) {
            for (ThemePalette palette : ALL) {
                if (palette.key.equals(key)) {
                    return palette;
                }
            }
        }
        return ALL[0];
    }

    public static int indexOfKey(String key) {
        if (key != null) {
            for (int i = 0; i < ALL.length; i++) {
                if (ALL[i].key.equals(key)) {
                    return i;
                }
            }
        }
        return 0;
    }
}
