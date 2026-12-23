package com.takomak.deepseekwidget;

import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneId;
import java.time.ZoneOffset;
import java.time.ZonedDateTime;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * Расчёт пиковых часов DeepSeek API (порт logic.py).
 *
 * <p>Расписание всегда привязано к московскому времени (фиксированно UTC+3):
 * пик Пн–Пт 04:00–07:00 и 09:00–13:00 МСК, кроме государственных праздников
 * КНР (по пекинской дате, фиксированно UTC+8). Отображение времени при этом
 * пересчитывается в выбранный пользователем часовой пояс {@link ZoneId}.</p>
 */
public final class PeakLogic {

    public static final ZoneOffset MSK = ZoneOffset.ofHours(3);
    public static final ZoneOffset CST = ZoneOffset.ofHours(8);

    public static final String DEFAULT_WINDOWS = "04:00-07:00, 09:00-13:00";
    public static final int DEFAULT_DAYS_MASK = 0b0011111; // Пн–Пт

    private static final String[] WEEKDAY_SHORT = {"пн", "вт", "ср", "чт", "пт", "сб", "вс"};
    private static final String[] WEEKDAY_CAP = {"Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"};

    private static final Pattern WINDOW_RE = Pattern.compile(
            "^\\s*(\\d{1,2}):(\\d{2})\\s*[-–—]\\s*(\\d{1,2}):(\\d{2})\\s*$");

    // Государственные праздники КНР (нерабочие дни), постановления Госсовета КНР:
    // 2026 — 国办发明电〔2025〕7号; 2027 — 国办发明电〔2026〕10号.
    private static final String[][] HOLIDAY_RANGES = {
            // 2026
            {"2026-01-01", "2026-01-03"}, // Новый год
            {"2026-02-15", "2026-02-23"}, // Праздник весны
            {"2026-04-04", "2026-04-06"}, // Цинмин
            {"2026-05-01", "2026-05-05"}, // День труда
            {"2026-06-19", "2026-06-21"}, // Дуаньу
            {"2026-09-25", "2026-09-27"}, // Чжунцю
            {"2026-10-01", "2026-10-07"}, // Национальный день
            // 2027
            {"2027-01-01", "2027-01-03"}, // Новый год
            {"2027-02-05", "2027-02-13"}, // Праздник весны
            {"2027-04-03", "2027-04-05"}, // Цинмин
            {"2027-05-01", "2027-05-05"}, // День труда
            {"2027-06-09", "2027-06-09"}, // Дуаньу
            {"2027-09-15", "2027-09-15"}, // Чжунцю
            {"2027-10-01", "2027-10-07"}, // Национальный день
    };

    public static final Set<LocalDate> CN_HOLIDAYS = buildHolidays();

    private PeakLogic() {
    }

    private static Set<LocalDate> buildHolidays() {
        Set<LocalDate> result = new HashSet<>();
        for (String[] range : HOLIDAY_RANGES) {
            LocalDate cur = LocalDate.parse(range[0]);
            LocalDate end = LocalDate.parse(range[1]);
            while (!cur.isAfter(end)) {
                result.add(cur);
                cur = cur.plusDays(1);
            }
        }
        return Collections.unmodifiableSet(result);
    }

    /** Пиковое окно внутри суток в минутах от полуночи по МСК. */
    public static final class PeakWindow {
        public final int startMin;
        public final int endMin;

        public PeakWindow(int startMin, int endMin) {
            this.startMin = startMin;
            this.endMin = endMin;
        }

        public String label() {
            return formatMinutes(startMin) + "–" + formatMinutes(endMin);
        }

        public String plainLabel() {
            return formatMinutes(startMin) + "-" + formatMinutes(endMin);
        }
    }

    public static String formatMinutes(int minutes) {
        int m = Math.max(0, minutes);
        return String.format(Locale.US, "%02d:%02d", m / 60, m % 60);
    }

    private static PeakWindow parseWindow(String text) {
        Matcher match = WINDOW_RE.matcher(text);
        if (!match.matches()) {
            throw new IllegalArgumentException(
                    "Неверный формат окна: «" + text + "». Нужно ЧЧ:ММ–ЧЧ:ММ");
        }
        int sh, sm, eh, em;
        try {
            sh = Integer.parseInt(match.group(1));
            sm = Integer.parseInt(match.group(2));
            eh = Integer.parseInt(match.group(3));
            em = Integer.parseInt(match.group(4));
        } catch (NumberFormatException e) {
            throw new IllegalArgumentException(
                    "Неверный формат окна: «" + text + "». Нужно ЧЧ:ММ–ЧЧ:ММ");
        }
        if (!(sh >= 0 && sh <= 23 && sm >= 0 && sm <= 59)) {
            throw new IllegalArgumentException("Неверное время начала: «" + text + "»");
        }
        if (!(eh >= 0 && eh <= 24 && em >= 0 && em <= 59)) {
            throw new IllegalArgumentException("Неверное время окончания: «" + text + "»");
        }
        if (eh == 24 && em != 0) {
            throw new IllegalArgumentException("Неверное время окончания: «" + text + "»");
        }
        int start = sh * 60 + sm;
        int end = eh * 60 + em;
        if (start >= end) {
            throw new IllegalArgumentException(
                    "Окно должно заканчиваться позже начала: «" + text + "»");
        }
        return new PeakWindow(start, end);
    }

    /**
     * Разбирает список окон (строка через запятую/точку с запятой/перевод строки).
     * Возвращает отсортированный список без пересечений; при ошибке бросает
     * IllegalArgumentException с понятным сообщением.
     */
    public static List<PeakWindow> parseWindows(String value) {
        List<PeakWindow> windows = new ArrayList<>();
        if (value != null) {
            String[] rawItems = value.split("[,;\\n]+");
            for (String raw : rawItems) {
                String item = raw.trim();
                if (item.isEmpty()) {
                    continue;
                }
                windows.add(parseWindow(item));
            }
        }
        Collections.sort(windows, new Comparator<PeakWindow>() {
            @Override
            public int compare(PeakWindow a, PeakWindow b) {
                int c = Integer.compare(a.startMin, b.startMin);
                return c != 0 ? c : Integer.compare(a.endMin, b.endMin);
            }
        });
        for (int i = 1; i < windows.size(); i++) {
            PeakWindow prev = windows.get(i - 1);
            PeakWindow cur = windows.get(i);
            if (cur.startMin < prev.endMin) {
                throw new IllegalArgumentException(
                        "Окна пересекаются: " + prev.label() + " и " + cur.label());
            }
        }
        return windows;
    }

    public static String formatWindowsPlain(List<PeakWindow> windows) {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < windows.size(); i++) {
            if (i > 0) {
                sb.append(", ");
            }
            sb.append(windows.get(i).plainLabel());
        }
        return sb.toString();
    }

    public static boolean isCnHoliday(Instant instant) {
        LocalDate beijingDate = instant.atOffset(CST).toLocalDate();
        return CN_HOLIDAYS.contains(beijingDate);
    }

    private static final class Interval {
        final Instant start;
        final Instant end;
        final PeakWindow window;

        Interval(Instant start, Instant end, PeakWindow window) {
            this.start = start;
            this.end = end;
            this.window = window;
        }

        boolean contains(Instant moment) {
            return !moment.isBefore(start) && moment.isBefore(end);
        }
    }

    /** Сегменты пиковых окон на шкале суток 00:00–24:00 в выбранном поясе. */
    public static final class TimelineSegment {
        public final float startMin;
        public final float endMin;
        public final PeakWindow window;

        TimelineSegment(float startMin, float endMin, PeakWindow window) {
            this.startMin = startMin;
            this.endMin = endMin;
            this.window = window;
        }

        boolean sameWindow(PeakWindow other) {
            return other != null
                    && other.startMin == window.startMin
                    && other.endMin == window.endMin;
        }
    }

    /** Состояние расписания в конкретный момент. */
    public static final class State {
        public final Instant now;
        public final ZoneId displayZone;
        public final boolean isPeak;
        public final boolean disabled;
        public final long remainingSeconds;
        public final Instant boundary;
        public final PeakWindow currentWindow;
        public final List<PeakWindow> windows;
        public final int daysMask;
        public final boolean honorCnHolidays;
        public final boolean todayHasPeak;

        State(Instant now, ZoneId displayZone, boolean isPeak, boolean disabled,
              long remainingSeconds, Instant boundary, PeakWindow currentWindow,
              List<PeakWindow> windows, int daysMask, boolean honorCnHolidays,
              boolean todayHasPeak) {
            this.now = now;
            this.displayZone = displayZone;
            this.isPeak = isPeak;
            this.disabled = disabled;
            this.remainingSeconds = remainingSeconds;
            this.boundary = boundary;
            this.currentWindow = currentWindow;
            this.windows = windows;
            this.daysMask = daysMask;
            this.honorCnHolidays = honorCnHolidays;
            this.todayHasPeak = todayHasPeak;
        }

        public String caption() {
            if (disabled) {
                return "Расписание не задано";
            }
            return isPeak ? "До окончания пика" : "До пикового времени";
        }

        public String zoneLabel() {
            ZonedDateTime nowDisplay = now.atZone(displayZone);
            return TimeZones.shortLabel(displayZone, nowDisplay);
        }

        /** Подпись границы: «сегодня, 09:00 МСК» / «до 07:00 МСК» в выбранном поясе. */
        public String boundaryLine() {
            if (disabled || boundary == null) {
                return "";
            }
            ZonedDateTime b = boundary.atZone(displayZone);
            String time = formatMinutes(b.getHour() * 60 + b.getMinute());
            String zone = TimeZones.shortLabel(displayZone, b);
            if (isPeak) {
                return "до " + time + " " + zone;
            }
            ZonedDateTime n = now.atZone(displayZone);
            return relativeDayLabel(b.toLocalDate(), n.toLocalDate())
                    + ", " + time + " " + zone;
        }

        /** Строка пиковых окон, пересчитанных в выбранный часовой пояс. */
        public String peakLine() {
            if (windows.isEmpty()) {
                return "Пик: окна не заданы";
            }
            if (daysMask == 0) {
                return "Пик: дни не выбраны";
            }
            LocalDate mskDay = now.atOffset(MSK).toLocalDate();
            long dayStartMs = mskDay.atStartOfDay(MSK).toInstant().toEpochMilli();
            StringBuilder sb = new StringBuilder("Пик: ");
            for (int i = 0; i < windows.size(); i++) {
                if (i > 0) {
                    sb.append(" · ");
                }
                PeakWindow w = windows.get(i);
                ZonedDateTime s = Instant.ofEpochMilli(dayStartMs + w.startMin * 60000L)
                        .atZone(displayZone);
                ZonedDateTime e = Instant.ofEpochMilli(dayStartMs + w.endMin * 60000L)
                        .atZone(displayZone);
                sb.append(formatMinutes(s.getHour() * 60 + s.getMinute()));
                sb.append('–');
                sb.append(formatMinutes(e.getHour() * 60 + e.getMinute()));
                if (e.toLocalDate().isAfter(s.toLocalDate())) {
                    sb.append("+1");
                }
            }
            sb.append(' ').append(zoneLabel());
            return sb.toString();
        }

        public String scheduleLine() {
            return footerNote(daysMask, honorCnHolidays);
        }
    }

    public static String relativeDayLabel(LocalDate target, LocalDate today) {
        long delta = ChronoUnit.DAYS.between(today, target);
        if (delta == 0) {
            return "сегодня";
        }
        if (delta == 1) {
            return "завтра";
        }
        return WEEKDAY_SHORT[target.getDayOfWeek().getValue() - 1]
                + String.format(Locale.US, ", %02d.%02d", target.getDayOfMonth(), target.getMonthValue());
    }

    public static String describeDays(int daysMask) {
        List<Integer> days = new ArrayList<>();
        for (int i = 0; i < 7; i++) {
            if ((daysMask & (1 << i)) != 0) {
                days.add(i);
            }
        }
        if (days.isEmpty()) {
            return "нет дней";
        }
        if (days.size() == 7) {
            return "Ежедневно";
        }
        List<String> parts = new ArrayList<>();
        int i = 0;
        while (i < days.size()) {
            int j = i;
            while (j + 1 < days.size() && days.get(j + 1) == days.get(j) + 1) {
                j++;
            }
            if (j - i >= 2) {
                parts.add(WEEKDAY_CAP[days.get(i)] + "–" + WEEKDAY_CAP[days.get(j)]);
            } else {
                for (int k = i; k <= j; k++) {
                    parts.add(WEEKDAY_CAP[days.get(k)]);
                }
            }
            i = j + 1;
        }
        StringBuilder sb = new StringBuilder();
        for (int k = 0; k < parts.size(); k++) {
            if (k > 0) {
                sb.append(", ");
            }
            sb.append(parts.get(k));
        }
        return sb.toString();
    }

    public static String footerNote(int daysMask, boolean honorCnHolidays) {
        if ((daysMask & 0x7F) == 0) {
            return "Расписание выключено";
        }
        String daysText = describeDays(daysMask);
        if ((daysMask & 0x7F) == 0x7F) {
            return honorCnHolidays
                    ? "Ежедневно · праздники КНР — не пик"
                    : "Ежедневно";
        }
        return honorCnHolidays
                ? daysText + " · выходные и праздники КНР — не пик"
                : daysText + " · выходные — не пик";
    }

    public static State compute(long nowMillis, List<PeakWindow> windows, int daysMask,
                                boolean honorCnHolidays, ZoneId displayZone) {
        Instant now = Instant.ofEpochMilli(nowMillis);
        ZoneId zone = displayZone != null ? displayZone : ZoneId.of(TimeZones.DEFAULT_ZONE);
        List<PeakWindow> safeWindows = windows == null
                ? Collections.<PeakWindow>emptyList()
                : new ArrayList<>(windows);
        int mask = daysMask & 0x7F;

        if (safeWindows.isEmpty() || mask == 0) {
            return new State(now, zone, false, true, 0, null, null,
                    safeWindows, mask, honorCnHolidays, false);
        }

        LocalDate todayMsk = now.atOffset(MSK).toLocalDate();
        boolean todayHasPeak = dayHasPeak(todayMsk, safeWindows, mask, honorCnHolidays);
        List<Interval> intervals = new ArrayList<>();
        for (int offset = -1; offset <= 14; offset++) {
            LocalDate day = todayMsk.plusDays(offset);
            int dow = day.getDayOfWeek().getValue() - 1; // 0 = Пн ... 6 = Вс
            if ((mask & (1 << dow)) == 0) {
                continue;
            }
            ZonedDateTime midnight = day.atStartOfDay(MSK);
            for (PeakWindow window : safeWindows) {
                ZonedDateTime start = midnight.plusMinutes(window.startMin);
                if (honorCnHolidays && isCnHoliday(start.toInstant())) {
                    continue;
                }
                ZonedDateTime end = midnight.plusMinutes(window.endMin);
                intervals.add(new Interval(start.toInstant(), end.toInstant(), window));
            }
        }
        Collections.sort(intervals, new Comparator<Interval>() {
            @Override
            public int compare(Interval a, Interval b) {
                return a.start.compareTo(b.start);
            }
        });

        Interval current = null;
        for (Interval interval : intervals) {
            if (interval.contains(now)) {
                current = interval;
                break;
            }
        }
        if (current != null) {
            long diffMs = current.end.toEpochMilli() - nowMillis;
            long remaining = diffMs <= 0 ? 0 : (diffMs + 999) / 1000;
            return new State(now, zone, true, false, remaining, current.end,
                    current.window, safeWindows, mask, honorCnHolidays, todayHasPeak);
        }

        Interval next = null;
        for (Interval interval : intervals) {
            if (interval.start.isAfter(now)) {
                next = interval;
                break;
            }
        }
        if (next == null) {
            return new State(now, zone, false, true, 0, null, null,
                    safeWindows, mask, honorCnHolidays, todayHasPeak);
        }
        long diffMs = next.start.toEpochMilli() - nowMillis;
        long remaining = diffMs <= 0 ? 0 : (diffMs + 999) / 1000;
        return new State(now, zone, false, false, remaining, next.start,
                null, safeWindows, mask, honorCnHolidays, todayHasPeak);
    }

    /** Есть ли в указанный день (по МСК) хотя бы одно активное пиковое окно. */
    static boolean dayHasPeak(LocalDate mskDate, List<PeakWindow> windows,
                              int daysMask, boolean honorCnHolidays) {
        if (mskDate == null || windows == null || windows.isEmpty()) {
            return false;
        }
        int mask = daysMask & 0x7F;
        int dow = mskDate.getDayOfWeek().getValue() - 1;
        if ((mask & (1 << dow)) == 0) {
            return false;
        }
        ZonedDateTime midnight = mskDate.atStartOfDay(MSK);
        for (PeakWindow window : windows) {
            ZonedDateTime start = midnight.plusMinutes(window.startMin);
            if (honorCnHolidays && isCnHoliday(start.toInstant())) {
                continue;
            }
            return true;
        }
        return false;
    }

    /**
     * Пиковые окна для шкалы суток 00:00–24:00 в выбранном часовом поясе.
     * Учитывает окна соседних дней по МСК, выходящие за границы локальных суток
     * (как в desktop-версии), и склеивает соседние части одного окна.
     */
    public static List<TimelineSegment> timelineSegmentsDisplay(List<PeakWindow> windows,
                                                                 ZoneId displayZone,
                                                                 LocalDate localDate) {
        ZoneId zone = displayZone != null ? displayZone : ZoneId.of(TimeZones.DEFAULT_ZONE);
        LocalDate date = localDate != null ? localDate : LocalDate.now(zone);
        List<TimelineSegment> raw = new ArrayList<>();
        if (windows == null || windows.isEmpty()) {
            return raw;
        }
        ZonedDateTime dayStart = date.atStartOfDay(zone);
        ZonedDateTime dayEnd = date.plusDays(1).atStartOfDay(zone);
        for (int delta = -1; delta <= 1; delta++) {
            LocalDate mskDay = date.plusDays(delta);
            ZonedDateTime midnight = mskDay.atStartOfDay(MSK);
            for (PeakWindow window : windows) {
                ZonedDateTime start = midnight.plusMinutes(window.startMin)
                        .withZoneSameInstant(zone);
                ZonedDateTime end = midnight.plusMinutes(window.endMin)
                        .withZoneSameInstant(zone);
                ZonedDateTime overlapStart = start.isAfter(dayStart) ? start : dayStart;
                ZonedDateTime overlapEnd = end.isBefore(dayEnd) ? end : dayEnd;
                if (!overlapStart.isBefore(overlapEnd)) {
                    continue;
                }
                float startMin = !overlapStart.isAfter(dayStart)
                        ? 0f : minuteOfDay(overlapStart);
                float endMin = !overlapEnd.isBefore(dayEnd)
                        ? 1440f : minuteOfDay(overlapEnd);
                if (endMin > startMin) {
                    raw.add(new TimelineSegment(startMin, endMin, window));
                }
            }
        }
        Collections.sort(raw, new Comparator<TimelineSegment>() {
            @Override
            public int compare(TimelineSegment a, TimelineSegment b) {
                int c = Float.compare(a.startMin, b.startMin);
                return c != 0 ? c : Float.compare(a.endMin, b.endMin);
            }
        });
        List<TimelineSegment> merged = new ArrayList<>();
        for (TimelineSegment seg : raw) {
            if (!merged.isEmpty()) {
                TimelineSegment prev = merged.get(merged.size() - 1);
                if (prev.sameWindow(seg.window)
                        && Math.abs(prev.endMin - seg.startMin) < 0.01f) {
                    merged.set(merged.size() - 1,
                            new TimelineSegment(prev.startMin, seg.endMin, prev.window));
                    continue;
                }
            }
            merged.add(seg);
        }
        return merged;
    }

    private static float minuteOfDay(ZonedDateTime time) {
        return time.getHour() * 60f + time.getMinute()
                + time.getSecond() / 60f + time.getNano() / 60_000_000_000f;
    }
}
