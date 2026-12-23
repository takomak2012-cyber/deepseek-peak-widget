package com.takomak.deepseekwidget;

import java.time.Instant;
import java.time.ZoneId;
import java.time.ZoneOffset;
import java.time.ZonedDateTime;
import java.time.format.TextStyle;
import java.util.Locale;

/** Разбор IANA-идентификаторов и короткие подписи часовых поясов. */
public final class TimeZones {

    public static final String DEFAULT_ZONE = "Europe/Moscow";

    private TimeZones() {
    }

    public static boolean isValid(String id) {
        if (id == null) {
            return false;
        }
        String trimmed = id.trim();
        if (trimmed.isEmpty()) {
            return false;
        }
        try {
            ZoneId.of(trimmed);
            return true;
        } catch (Exception e) {
            return false;
        }
    }

    public static ZoneId parseOrDefault(String id, ZoneId fallback) {
        if (id == null) {
            return fallback;
        }
        try {
            return ZoneId.of(id.trim());
        } catch (Exception e) {
            return fallback;
        }
    }

    /**
     * Короткое имя зоны для подписи времени. Для Europe/Moscow всегда «МСК»
     * (поведение и подписи по умолчанию не меняются), для остальных —
     * общепринятое сокращение с учётом летнего времени либо short display name.
     */
    public static String shortLabel(ZoneId zone, ZonedDateTime at) {
        if (zone == null) {
            return "МСК";
        }
        String id = zone.getId();
        boolean dst = false;
        try {
            Instant moment = at != null ? at.toInstant() : Instant.now();
            dst = zone.getRules().isDaylightSavings(moment);
        } catch (Exception ignored) {
        }
        switch (id) {
            case "Europe/Moscow":
                return "МСК";
            case "Europe/Kaliningrad":
                return "EET";
            case "Asia/Yekaterinburg":
                return "YEKT";
            case "Asia/Novosibirsk":
                return "NOVT";
            case "Asia/Vladivostok":
                return "VLAT";
            case "Europe/Berlin":
                return dst ? "CEST" : "CET";
            case "Europe/London":
                return dst ? "BST" : "GMT";
            case "Europe/Istanbul":
                return "TRT";
            case "Asia/Dubai":
                return "GST";
            case "Asia/Almaty":
                return "ALMT";
            case "Asia/Shanghai":
                return "CST";
            case "Asia/Tokyo":
                return "JST";
            case "Asia/Singapore":
                return "SGT";
            case "Asia/Kolkata":
                return "IST";
            case "America/New_York":
                return dst ? "EDT" : "EST";
            case "America/Los_Angeles":
                return dst ? "PDT" : "PST";
            case "UTC":
            case "Etc/UTC":
                return "UTC";
            default:
                break;
        }
        try {
            String name = zone.getDisplayName(TextStyle.SHORT, Locale.ENGLISH);
            if (name != null && !name.isEmpty() && !name.equals(id)) {
                return name;
            }
        } catch (Exception ignored) {
        }
        try {
            ZoneOffset offset = at != null
                    ? at.getOffset()
                    : zone.getRules().getOffset(Instant.now());
            int total = offset.getTotalSeconds();
            if (total == 0) {
                return "UTC";
            }
            return "UTC" + offset.getId();
        } catch (Exception ignored) {
        }
        return id;
    }
}
