/*
 * DeepSeek Peak Widget — отображение времени в выбранном часовом поясе (IANA).
 *
 * Расписание пиковых окон и дней недели всегда задано по МСК (schedule.js).
 * Этот модуль пересчитывает все подписи, чипы, шкалу 24 часов и маркер
 * текущего времени в выбранный пояс с учётом даты, смещения и перехода
 * на летнее время (через Intl.DateTimeFormat).
 *
 * Работает в Node.js (require) и в браузере (window.DeepSeekTime).
 */
'use strict';

(function (root, factory) {
  if (typeof module === 'object' && module.exports) {
    module.exports = factory(require('./schedule.js'));
  } else {
    root.DeepSeekTime = factory(root.DeepSeekSchedule);
  }
})(typeof globalThis !== 'undefined' ? globalThis : this, function (S) {
  const DEFAULT_ZONE = 'Europe/Moscow';

  // Популярные пояса (IANA id + город для списка настроек). Порядок важен.
  const POPULAR_ZONES = [
    { id: 'Europe/Moscow', city: 'Москва' },
    { id: 'Europe/Kaliningrad', city: 'Калининград' },
    { id: 'Europe/Samara', city: 'Самара' },
    { id: 'Asia/Yekaterinburg', city: 'Екатеринбург' },
    { id: 'Asia/Omsk', city: 'Омск' },
    { id: 'Asia/Novosibirsk', city: 'Новосибирск' },
    { id: 'Asia/Krasnoyarsk', city: 'Красноярск' },
    { id: 'Asia/Irkutsk', city: 'Иркутск' },
    { id: 'Asia/Yakutsk', city: 'Якутск' },
    { id: 'Asia/Vladivostok', city: 'Владивосток' },
    { id: 'Asia/Magadan', city: 'Магадан' },
    { id: 'Asia/Kamchatka', city: 'Петропавловск-Камчатский' },
    { id: 'Europe/Minsk', city: 'Минск' },
    { id: 'Europe/Kyiv', city: 'Киев' },
    { id: 'Europe/Berlin', city: 'Берлин' },
    { id: 'Europe/London', city: 'Лондон' },
    { id: 'Europe/Paris', city: 'Париж' },
    { id: 'Europe/Istanbul', city: 'Стамбул' },
    { id: 'Asia/Dubai', city: 'Дубай' },
    { id: 'Asia/Almaty', city: 'Алматы' },
    { id: 'Asia/Tashkent', city: 'Ташкент' },
    { id: 'Asia/Tbilisi', city: 'Тбилиси' },
    { id: 'Asia/Yerevan', city: 'Ереван' },
    { id: 'Asia/Shanghai', city: 'Шанхай' },
    { id: 'Asia/Tokyo', city: 'Токио' },
    { id: 'Asia/Seoul', city: 'Сеул' },
    { id: 'Asia/Singapore', city: 'Сингапур' },
    { id: 'America/New_York', city: 'Нью-Йорк' },
    { id: 'America/Chicago', city: 'Чикаго' },
    { id: 'America/Denver', city: 'Денвер' },
    { id: 'America/Los_Angeles', city: 'Лос-Анджелес' },
    { id: 'America/Toronto', city: 'Торонто' },
    { id: 'America/Sao_Paulo', city: 'Сан-Паулу' },
    { id: 'Australia/Sydney', city: 'Сидней' },
    { id: 'UTC', city: 'UTC' },
  ];
  const POPULAR_ZONE_IDS = POPULAR_ZONES.map((z) => z.id);

  // Сокращения зон: [стандартное] или [стандартное, летнее].
  // Для Москвы сохраняем привычное «МСК»; для остальных — общепринятые аббревиатуры.
  const ZONE_ABBR = {
    'Europe/Moscow': ['МСК'],
    'Europe/Kaliningrad': ['EET'],
    'Europe/Samara': ['SAMT'],
    'Asia/Yekaterinburg': ['YEKT'],
    'Asia/Omsk': ['OMST'],
    'Asia/Novosibirsk': ['NOVT'],
    'Asia/Krasnoyarsk': ['KRAT'],
    'Asia/Irkutsk': ['IRKT'],
    'Asia/Yakutsk': ['YAKT'],
    'Asia/Vladivostok': ['VLAT'],
    'Asia/Magadan': ['MAGT'],
    'Asia/Kamchatka': ['PETT'],
    'Europe/Minsk': ['MSK'],
    'Europe/Kyiv': ['EET', 'EEST'],
    'Europe/Berlin': ['CET', 'CEST'],
    'Europe/London': ['GMT', 'BST'],
    'Europe/Paris': ['CET', 'CEST'],
    'Europe/Istanbul': ['TRT'],
    'Asia/Dubai': ['GST'],
    'Asia/Almaty': ['ALMT'],
    'Asia/Tashkent': ['UZT'],
    'Asia/Tbilisi': ['GET'],
    'Asia/Yerevan': ['AMT'],
    'Asia/Shanghai': ['CST'],
    'Asia/Tokyo': ['JST'],
    'Asia/Seoul': ['KST'],
    'Asia/Singapore': ['SGT'],
    'America/New_York': ['EST', 'EDT'],
    'America/Chicago': ['CST', 'CDT'],
    'America/Denver': ['MST', 'MDT'],
    'America/Los_Angeles': ['PST', 'PDT'],
    'America/Toronto': ['EST', 'EDT'],
    'America/Sao_Paulo': ['BRT'],
    'Australia/Sydney': ['AEST', 'AEDT'],
    'UTC': ['UTC'],
  };

  const partsFmtCache = new Map();
  const offsetFmtCache = new Map();
  const shortFmtCache = new Map();
  const canonicalCache = new Map();
  const offsetMemo = new Map();

  function pad2(n) {
    return String(n).padStart(2, '0');
  }

  function isValidTimeZone(tz) {
    if (typeof tz !== 'string') return false;
    const v = tz.trim();
    if (!v || v.length > 64 || /\s/.test(v)) return false;
    try {
      new Intl.DateTimeFormat('en-US', { timeZone: v });
      return true;
    } catch (err) {
      return false;
    }
  }

  /** Каноническое IANA-имя (например, 'utc' → 'UTC', 'US/Eastern' → 'America/New_York') или null. */
  function canonicalTimeZone(tz) {
    if (!isValidTimeZone(tz)) return null;
    const key = tz.trim();
    if (canonicalCache.has(key)) return canonicalCache.get(key);
    let resolved = null;
    try {
      resolved = new Intl.DateTimeFormat('en-US', { timeZone: key }).resolvedOptions().timeZone || null;
    } catch (err) {
      resolved = null;
    }
    canonicalCache.set(key, resolved);
    return resolved;
  }

  /** Нормализует пояс для конфига: каноническое имя или Europe/Moscow. */
  function normalizeTimeZone(tz) {
    return canonicalTimeZone(tz) || DEFAULT_ZONE;
  }

  function partsFormatter(tz) {
    let f = partsFmtCache.get(tz);
    if (!f) {
      f = new Intl.DateTimeFormat('en-US', {
        timeZone: tz,
        year: 'numeric', month: '2-digit', day: '2-digit',
        hour: '2-digit', minute: '2-digit', second: '2-digit',
        hourCycle: 'h23',
      });
      partsFmtCache.set(tz, f);
    }
    return f;
  }

  function offsetFormatter(tz) {
    let f = offsetFmtCache.get(tz);
    if (!f) {
      f = new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'longOffset' });
      offsetFmtCache.set(tz, f);
    }
    return f;
  }

  function shortFormatter(tz) {
    let f = shortFmtCache.get(tz);
    if (!f) {
      f = new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'short' });
      shortFmtCache.set(tz, f);
    }
    return f;
  }

  function parseOffsetName(name) {
    const m = /^(?:GMT|UTC)(?:([+-])(\d{1,2})(?::?(\d{2}))?)?$/.exec(String(name || '').trim());
    if (!m) return 0;
    if (!m[1]) return 0;
    const sign = m[1] === '-' ? -1 : 1;
    return sign * (Number(m[2]) * 60 + Number(m[3] || 0));
  }

  /** Смещение пояса относительно UTC в минутах для момента epochMs. */
  function getOffsetMinutes(epochMs, tz) {
    const key = `${tz}|${Math.floor(epochMs / 3600000)}`;
    const cached = offsetMemo.get(key);
    if (cached !== undefined) return cached;
    let offset = 0;
    try {
      const parts = offsetFormatter(tz).formatToParts(new Date(epochMs));
      const part = parts.find((x) => x.type === 'timeZoneName');
      offset = parseOffsetName(part ? part.value : 'GMT');
    } catch (err) {
      offset = 0;
    }
    if (offsetMemo.size > 2000) offsetMemo.clear();
    offsetMemo.set(key, offset);
    return offset;
  }

  function partsAtSafe(epochMs, tz) {
    const f = partsFormatter(tz);
    const parts = f.formatToParts(new Date(epochMs));
    const map = {};
    for (const p of parts) if (p.type !== 'literal') map[p.type] = p.value;
    const y = Number(map.year);
    const mo = Number(map.month);
    const d = Number(map.day);
    const h = Number(map.hour) % 24;
    const mi = Number(map.minute);
    const s = Number(map.second);
    return {
      y, mo, d, h, mi, s,
      ms: ((Math.floor(epochMs) % 1000) + 1000) % 1000,
      weekday: (new Date(Date.UTC(y, mo - 1, d)).getUTCDay() + 6) % 7,
      dateKey: `${String(y).padStart(4, '0')}-${pad2(mo)}-${pad2(d)}`,
    };
  }

  /** Локальные дата и время в поясе tz для момента epochMs. */
  function getZonedParts(epochMs, tz) {
    return partsAtSafe(epochMs, tz);
  }

  function formatUtcOffset(minutes) {
    const sign = minutes < 0 ? '-' : '+';
    const abs = Math.abs(minutes);
    const h = Math.floor(abs / 60);
    const m = abs % 60;
    if (abs === 0) return 'UTC';
    return m === 0 ? `UTC${sign}${h}` : `UTC${sign}${h}:${pad2(m)}`;
  }

  /** Находится ли момент epochMs в летнем времени пояса tz. */
  function isDstAt(epochMs, tz) {
    const p = partsAtSafe(epochMs, tz);
    const jan = getOffsetMinutes(Date.UTC(p.y, 0, 15), tz);
    const jul = getOffsetMinutes(Date.UTC(p.y, 6, 15), tz);
    return getOffsetMinutes(epochMs, tz) > Math.min(jan, jul);
  }

  /** Короткое обозначение пояса: МСК, CET/CEST, EST/EDT, UTC, UTC+5 и т.п. */
  function zoneAbbr(epochMs, tz) {
    const zone = normalizeTimeZone(tz);
    if (zone === 'Europe/Moscow') return 'МСК';
    const entry = ZONE_ABBR[zone];
    if (entry) {
      if (entry.length === 1) return entry[0];
      return isDstAt(epochMs, zone) ? entry[1] : entry[0];
    }
    let name = '';
    try {
      const parts = shortFormatter(zone).formatToParts(new Date(epochMs));
      const part = parts.find((x) => x.type === 'timeZoneName');
      name = part ? part.value : '';
    } catch (err) {
      name = '';
    }
    if (name && !/^(GMT|UTC)([+-]\d|\d|$)/.test(name)) return name;
    return formatUtcOffset(getOffsetMinutes(epochMs, zone));
  }

  /** 'HH:MM' или 'HH:MM:SS' в поясе tz. */
  function formatClock(epochMs, tz, withSeconds = false) {
    const p = partsAtSafe(epochMs, tz);
    const base = `${pad2(p.h)}:${pad2(p.mi)}`;
    return withSeconds ? `${base}:${pad2(p.s)}` : base;
  }

  /**
   * Первый момент epoch, когда локальная дата в поясе tz >= (y, mo, d).
   * Бинарный поиск по секундам — корректно работает и в дни перехода на летнее
   * время, когда полночь может отсутствовать или день длится 23/25 часов.
   */
  function dayStartEpoch(y, mo, d, tz) {
    const targetKey = `${String(y).padStart(4, '0')}-${pad2(mo)}-${pad2(d)}`;
    const utcGuess = Date.UTC(y, mo - 1, d);
    let lo = Math.floor((utcGuess - 40 * 3600000) / 1000);
    let hi = Math.ceil((utcGuess + 40 * 3600000) / 1000);
    while (lo < hi) {
      const mid = Math.floor((lo + hi) / 2);
      const key = partsAtSafe(mid * 1000, tz).dateKey;
      if (key >= targetKey) hi = mid;
      else lo = mid + 1;
    }
    return lo * 1000;
  }

  /** Минуты от полуночи по локальным стенным часам (00:00–24:00). */
  function wallMinutes(epochMs, tz) {
    const p = partsAtSafe(epochMs, tz);
    return p.h * 60 + p.mi + p.s / 60 + p.ms / 60000;
  }

  function clamp01(v) {
    return Math.max(0, Math.min(1, v));
  }

  function relativeDayLabelZoned(target, today) {
    const delta = Math.round(
      (Date.UTC(target.y, target.mo - 1, target.d) - Date.UTC(today.y, today.mo - 1, today.d)) / 86400000
    );
    if (delta === 0) return 'сегодня';
    if (delta === 1) return 'завтра';
    const wd = S.weekdayOf(target.y, target.mo, target.d);
    return `${S.WEEKDAY_SHORT[wd]}, ${pad2(target.d)}.${pad2(target.mo)}`;
  }

  /**
   * Полная модель для отрисовки виджета в выбранном поясе.
   * state — результат S.getState(nowMs, cfg); cfg — конфиг с timezone и windows.
   */
  function buildDisplay(state, nowMs, cfg) {
    const config = cfg || {};
    const tz = normalizeTimeZone(config.timezone || DEFAULT_ZONE);
    const abbr = zoneAbbr(nowMs, tz);
    const parts = partsAtSafe(nowMs, tz);
    const offsetMinutes = getOffsetMinutes(nowMs, tz);

    let boundaryTimeText = '--:--';
    let detailText = '';
    if (state.boundaryMs !== null && state.boundaryMs !== undefined) {
      const bp = partsAtSafe(state.boundaryMs, tz);
      boundaryTimeText = `${pad2(bp.h)}:${pad2(bp.mi)}`;
      if (state.isPeak) {
        detailText = `до ${boundaryTimeText} ${abbr}`;
      } else {
        detailText = `${relativeDayLabelZoned(bp, parts)}, ${boundaryTimeText} ${abbr}`;
      }
    }

    // Окна для чипов: текущие сутки по МСК, пересчитанные в пояс отображения.
    let parsedWindows;
    try {
      parsedWindows = S.parseWindows(config.windows !== undefined ? config.windows : S.DEFAULT_WINDOWS);
    } catch (err) {
      parsedWindows = [];
    }
    const mskNow = S.mskParts(nowMs);
    const mskMidnight = Date.UTC(mskNow.y, mskNow.mo - 1, mskNow.d) - S.MSK_OFFSET_MIN * 60000;
    const windows = parsedWindows.map((w, index) => {
      const startP = partsAtSafe(mskMidnight + w.startMin * 60000, tz);
      const endP = partsAtSafe(mskMidnight + w.endMin * 60000, tz);
      const label = `${pad2(startP.h)}:${pad2(startP.mi)}–${pad2(endP.h)}:${pad2(endP.mi)}`;
      const active = Boolean(state.isPeak && !state.disabled && state.currentWindowIndex === index);
      return { index, mskLabel: w.label, label, active };
    });

    // Шкала 24 часов: сегменты окон на текущие локальные сутки пояса отображения.
    // Учитываются переходы через полночь (окно может попасть на соседние сутки)
    // и DST (день может длиться 23 или 25 часов).
    const dayStartMs = dayStartEpoch(parts.y, parts.mo, parts.d, tz);
    const nextDate = S.addDays(parts.y, parts.mo, parts.d, 1);
    const dayEndMs = dayStartEpoch(nextDate.y, nextDate.mo, nextDate.d, tz);
    const segments = [];
    if (parsedWindows.length && dayEndMs > dayStartMs) {
      const firstMsk = S.mskParts(dayStartMs);
      const lastMsk = S.mskParts(dayEndMs - 1);
      let cur = S.addDays(firstMsk.y, firstMsk.mo, firstMsk.d, -1);
      const last = S.addDays(lastMsk.y, lastMsk.mo, lastMsk.d, 1);
      const lastNum = S.dayNumber(last);
      while (S.dayNumber(cur) <= lastNum) {
        const midnight = Date.UTC(cur.y, cur.mo - 1, cur.d) - S.MSK_OFFSET_MIN * 60000;
        for (const w of parsedWindows) {
          const sMs = midnight + w.startMin * 60000;
          const eMs = midnight + w.endMin * 60000;
          const s = Math.max(sMs, dayStartMs);
          const e = Math.min(eMs, dayEndMs);
          if (e <= s) continue;
          let sf = s <= dayStartMs ? 0 : wallMinutes(s, tz) / 1440;
          let ef = e >= dayEndMs ? 1 : wallMinutes(e, tz) / 1440;
          if (ef <= sf) {
            // Запасной вариант (например, повтор времени при переходе с летнего
            // времени на зимнее): используем долю прошедшего времени суток.
            sf = (s - dayStartMs) / (dayEndMs - dayStartMs);
            ef = (e - dayStartMs) / (dayEndMs - dayStartMs);
          }
          sf = clamp01(sf);
          ef = clamp01(ef);
          if (ef - sf < 1e-6) continue;
          const active = Boolean(state.isPeak && !state.disabled && sMs <= nowMs && nowMs < eMs);
          segments.push({ start: sf, end: ef, active, mskLabel: w.label });
        }
        cur = S.addDays(cur.y, cur.mo, cur.d, 1);
      }
      segments.sort((a, b) => (a.start - b.start) || (a.end - b.end));
    }

    const markerFraction = clamp01(
      (parts.h * 3600 + parts.mi * 60 + parts.s + parts.ms / 1000) / 86400
    );
    const timeText = `${pad2(parts.h)}:${pad2(parts.mi)}:${pad2(parts.s)}`;

    return {
      tz,
      abbr,
      offsetMinutes,
      offsetText: formatUtcOffset(offsetMinutes),
      nowParts: parts,
      timeText,
      timeTextShort: `${pad2(parts.h)}:${pad2(parts.mi)}`,
      boundaryTimeText,
      detailText,
      windows,
      segments,
      markerFraction,
      todayActive: Boolean(state.todayHasPeak && !state.disabled),
      dayStartMs,
      dayEndMs,
    };
  }

  /** Часовой пояс в формате «Europe/Berlin (CET, UTC+1)» для настроек. */
  function describeZone(epochMs, tz) {
    const zone = normalizeTimeZone(tz);
    const abbr = zoneAbbr(epochMs, zone);
    const off = getOffsetMinutes(epochMs, zone);
    return { tz: zone, abbr, offsetMinutes: off, offsetText: formatUtcOffset(off) };
  }

  return {
    DEFAULT_ZONE,
    POPULAR_ZONES,
    POPULAR_ZONE_IDS,
    ZONE_ABBR,
    isValidTimeZone,
    canonicalTimeZone,
    normalizeTimeZone,
    getZonedParts,
    getOffsetMinutes,
    isDstAt,
    zoneAbbr,
    formatUtcOffset,
    formatClock,
    dayStartEpoch,
    buildDisplay,
    describeZone,
  };
});
