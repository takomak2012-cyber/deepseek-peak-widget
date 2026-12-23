/*
 * DeepSeek Peak Widget — расчёт пиковых и непиковых окон DeepSeek API.
 *
 * Пиковые часы DeepSeek (официально, api-docs.deepseek.com/quick_start/pricing):
 *     01:00–04:00 и 06:00–10:00 UTC, понедельник–пятница,
 *     кроме государственных праздников КНР.
 *     Выходные и праздники КНР — непиковое время весь день.
 *
 * Перевод на московское время (UTC+3, без перехода на летнее время):
 *     04:00–07:00 и 09:00–13:00 МСК.
 *
 * Алгоритм не зависит от системной часовой зоны: все вычисления идут
 * в фиксированных UTC+3 (Москва) и UTC+8 (Пекин, для праздников КНР).
 * Отображение времени в выбранном часовом поясе — в timezone.js.
 *
 * Модуль работает и в Node.js (require), и в браузере (window.DeepSeekSchedule).
 */
'use strict';

(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) {
    module.exports = api;
  } else {
    root.DeepSeekSchedule = api;
  }
})(typeof globalThis !== 'undefined' ? globalThis : this, function () {
  const MSK_OFFSET_MIN = 3 * 60;
  const CST_OFFSET_MIN = 8 * 60;
  const MINUTES_PER_DAY = 24 * 60;

  const DEFAULT_WINDOWS = ['04:00-07:00', '09:00-13:00'];
  const DEFAULT_DAYS = [0, 1, 2, 3, 4]; // Пн–Пт (0 = понедельник)

  const WEEKDAY_SHORT = ['пн', 'вт', 'ср', 'чт', 'пт', 'сб', 'вс'];
  const WEEKDAY_CAP = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'];
  const WEEKDAY_FULL = [
    'Понедельник', 'Вторник', 'Среда', 'Четверг', 'Пятница', 'Суббота', 'Воскресенье',
  ];

  // Государственные праздники КНР (нерабочие дни), постановления Госсовета КНР:
  // 2026 — 国办发明电〔2025〕7号; 2027 — 国办发明电〔2026〕10号.
  // В эти даты (по пекинскому времени) DeepSeek относит весь день к непиковым.
  const HOLIDAY_RANGES = [
    // 2026
    ['2026-01-01', '2026-01-03'], // Новый год
    ['2026-02-15', '2026-02-23'], // Праздник весны
    ['2026-04-04', '2026-04-06'], // Цинмин
    ['2026-05-01', '2026-05-05'], // День труда
    ['2026-06-19', '2026-06-21'], // Дуаньу
    ['2026-09-25', '2026-09-27'], // Чжунцю
    ['2026-10-01', '2026-10-07'], // Национальный день
    // 2027
    ['2027-01-01', '2027-01-03'], // Новый год
    ['2027-02-05', '2027-02-13'], // Праздник весны
    ['2027-04-03', '2027-04-05'], // Цинмин
    ['2027-05-01', '2027-05-05'], // День труда
    ['2027-06-09', '2027-06-09'], // Дуаньу
    ['2027-09-15', '2027-09-15'], // Чжунцю
    ['2027-10-01', '2027-10-07'], // Национальный день
  ];

  const CN_HOLIDAYS = expandRanges(HOLIDAY_RANGES);

  const WINDOW_RE = /^\s*(\d{1,2}):(\d{2})\s*[-–—]\s*(\d{1,2}):(\d{2})\s*$/;

  function pad2(n) {
    return String(n).padStart(2, '0');
  }

  function expandRanges(ranges) {
    const set = new Set();
    for (const [startS, endS] of ranges) {
      let cur = Date.UTC(
        Number(startS.slice(0, 4)), Number(startS.slice(5, 7)) - 1, Number(startS.slice(8, 10))
      );
      const end = Date.UTC(
        Number(endS.slice(0, 4)), Number(endS.slice(5, 7)) - 1, Number(endS.slice(8, 10))
      );
      while (cur <= end) {
        set.add(new Date(cur).toISOString().slice(0, 10));
        cur += 86400000;
      }
    }
    return set;
  }

  /** Дата (Y-M-D) в фиксированном поясе UTC+offsetMin для момента epochMs. */
  function datePartsAt(epochMs, offsetMin) {
    const d = new Date(epochMs + offsetMin * 60000);
    return { y: d.getUTCFullYear(), mo: d.getUTCMonth() + 1, d: d.getUTCDate() };
  }

  /** Полная дата-время в фиксированном поясе UTC+offsetMin (для МСК). */
  function partsAt(epochMs, offsetMin) {
    const d = new Date(epochMs + offsetMin * 60000);
    const y = d.getUTCFullYear();
    const mo = d.getUTCMonth() + 1;
    const day = d.getUTCDate();
    return {
      y, mo, d: day,
      h: d.getUTCHours(), mi: d.getUTCMinutes(), s: d.getUTCSeconds(),
      ms: ((Math.floor(epochMs) % 1000) + 1000) % 1000,
      weekday: weekdayOf(y, mo, day),
      dateKey: `${String(y).padStart(4, '0')}-${pad2(mo)}-${pad2(day)}`,
    };
  }

  /** День недели: 0 = понедельник … 6 = воскресенье. */
  function weekdayOf(y, mo, d) {
    return (new Date(Date.UTC(y, mo - 1, d)).getUTCDay() + 6) % 7;
  }

  function addDays(y, mo, d, delta) {
    const dt = new Date(Date.UTC(y, mo - 1, d + delta));
    return { y: dt.getUTCFullYear(), mo: dt.getUTCMonth() + 1, d: dt.getUTCDate() };
  }

  function dayNumber(date) {
    return Math.round(Date.UTC(date.y, date.mo - 1, date.d) / 86400000);
  }

  /** Момент времени в МСК (UTC+3). */
  function mskParts(epochMs) {
    return partsAt(epochMs, MSK_OFFSET_MIN);
  }

  /** Праздник КНР по пекинской дате (UTC+8). */
  function isCnHoliday(epochMs) {
    const p = datePartsAt(epochMs, CST_OFFSET_MIN);
    const key = `${String(p.y).padStart(4, '0')}-${pad2(p.mo)}-${pad2(p.d)}`;
    return CN_HOLIDAYS.has(key);
  }

  function formatMinutes(minutes) {
    const m = Math.max(0, Math.trunc(Number(minutes) || 0));
    return `${pad2(Math.floor(m / 60))}:${pad2(m % 60)}`;
  }

  function makeWindow(startMin, endMin) {
    const startText = formatMinutes(startMin);
    const endText = formatMinutes(endMin);
    return { startMin, endMin, startText, endText, label: `${startText}–${endText}` };
  }

  function parseWindow(text) {
    if (typeof text !== 'string') {
      throw new Error('Окно должно быть строкой вида ЧЧ:ММ–ЧЧ:ММ');
    }
    const match = WINDOW_RE.exec(text);
    if (!match) {
      throw new Error(`Неверный формат окна: «${text}». Нужно ЧЧ:ММ–ЧЧ:ММ`);
    }
    const sh = Number(match[1]);
    const sm = Number(match[2]);
    const eh = Number(match[3]);
    const em = Number(match[4]);
    if (!(sh >= 0 && sh <= 23 && sm >= 0 && sm <= 59)) {
      throw new Error(`Неверное время начала: «${text}»`);
    }
    if (!(eh >= 0 && eh <= 24 && em >= 0 && em <= 59)) {
      throw new Error(`Неверное время окончания: «${text}»`);
    }
    if (eh === 24 && em !== 0) {
      throw new Error(`Неверное время окончания: «${text}»`);
    }
    const start = sh * 60 + sm;
    const end = eh * 60 + em;
    if (start >= end) {
      throw new Error(`Окно должно заканчиваться позже начала: «${text}»`);
    }
    return makeWindow(start, end);
  }

  function parseWindows(value) {
    if (value === null || value === undefined) return [];
    let rawItems;
    if (typeof value === 'string') {
      rawItems = value.split(/[,;\n]+/).map((p) => p.trim()).filter(Boolean);
    } else if (Array.isArray(value)) {
      rawItems = value.map((p) => String(p).trim()).filter(Boolean);
    } else {
      throw new Error('Окна должны быть строкой или списком строк');
    }
    const windows = rawItems.map(parseWindow);
    windows.sort((a, b) => (a.startMin - b.startMin) || (a.endMin - b.endMin));
    for (let i = 1; i < windows.length; i += 1) {
      const prev = windows[i - 1];
      const cur = windows[i];
      if (cur.startMin < prev.endMin) {
        throw new Error(`Окна пересекаются: ${prev.label} и ${cur.label}`);
      }
    }
    return windows;
  }

  function formatWindows(windows) {
    return windows.map((w) => w.label.replace('–', '-')).join(', ');
  }

  /** Безопасно разбирает окна для отрисовки шкалы (при ошибке — пусто). */
  function windowsForTimeline(value) {
    try {
      return parseWindows(value);
    } catch (err) {
      return [];
    }
  }

  function normalizeDays(days) {
    if (!Array.isArray(days)) return DEFAULT_DAYS.slice();
    const result = new Set();
    for (const d of days) {
      if (typeof d === 'number' && Number.isFinite(d)) {
        const n = Math.trunc(d);
        if (n >= 0 && n <= 6) result.add(n);
      }
    }
    return Array.from(result).sort((a, b) => a - b);
  }

  function dayIntervals(day, windows, activeDays, honorCnHolidays) {
    if (!activeDays.has(weekdayOf(day.y, day.mo, day.d))) return [];
    const midnightMs = Date.UTC(day.y, day.mo - 1, day.d) - MSK_OFFSET_MIN * 60000;
    const result = [];
    windows.forEach((w, windowIndex) => {
      const startMs = midnightMs + w.startMin * 60000;
      const endMs = midnightMs + w.endMin * 60000;
      if (honorCnHolidays && isCnHoliday(startMs)) return;
      result.push({ startMs, endMs, window: w, windowIndex });
    });
    return result;
  }

  function toEpochMs(input) {
    if (input === null || input === undefined) return Date.now();
    if (input instanceof Date) return input.getTime();
    if (typeof input === 'number') return input;
    if (typeof input === 'string') {
      let s = input.trim();
      if (/^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?$/.test(s)) {
        s = `${s.replace(' ', 'T')}Z`; // наивное время трактуем как UTC
      }
      const t = Date.parse(s);
      if (Number.isNaN(t)) throw new Error(`Некорректная дата: ${input}`);
      return t;
    }
    throw new Error('Некорректный момент времени');
  }

  function relativeDayLabel(target, today) {
    const delta = Math.round(
      (Date.UTC(target.y, target.mo - 1, target.d) - Date.UTC(today.y, today.mo - 1, today.d)) / 86400000
    );
    if (delta === 0) return 'сегодня';
    if (delta === 1) return 'завтра';
    const wd = weekdayOf(target.y, target.mo, target.d);
    return `${WEEKDAY_SHORT[wd]}, ${pad2(target.d)}.${pad2(target.mo)}`;
  }

  /** Интервалы пиковых окон вокруг момента now (вчера … +14 дней по МСК). */
  function getIntervalsAround(nowMs, config) {
    const cfg = config || {};
    const windows = parseWindows(cfg.windows !== undefined ? cfg.windows : DEFAULT_WINDOWS);
    const days = normalizeDays(cfg.days !== undefined ? cfg.days : DEFAULT_DAYS);
    const honor = cfg.honor_cn_holidays !== undefined ? Boolean(cfg.honor_cn_holidays) : true;
    const activeDays = new Set(days);
    const todayMsk = mskParts(nowMs);
    const today = { y: todayMsk.y, mo: todayMsk.mo, d: todayMsk.d };
    const intervals = [];
    for (let offset = -1; offset <= 14; offset += 1) {
      const day = addDays(today.y, today.mo, today.d, offset);
      intervals.push(...dayIntervals(day, windows, activeDays, honor));
    }
    intervals.sort((a, b) => a.startMs - b.startMs);
    return intervals;
  }

  function getState(nowInput, config) {
    const nowMs = toEpochMs(nowInput);
    const nowMsk = mskParts(nowMs);
    const cfg = config || {};
    const windows = parseWindows(cfg.windows !== undefined ? cfg.windows : DEFAULT_WINDOWS);
    const days = normalizeDays(cfg.days !== undefined ? cfg.days : DEFAULT_DAYS);
    const honor = cfg.honor_cn_holidays !== undefined ? Boolean(cfg.honor_cn_holidays) : true;
    const activeDays = new Set(days);
    const today = { y: nowMsk.y, mo: nowMsk.mo, d: nowMsk.d };
    const todayList = dayIntervals(today, windows, activeDays, honor);
    const todayHasPeak = todayList.length > 0;
    const noonMs = Date.UTC(today.y, today.mo - 1, today.d, 12, 0, 0) - MSK_OFFSET_MIN * 60000;
    const todayIsHoliday = isCnHoliday(noonMs);
    const base = {
      nowMs,
      nowMsk,
      windows,
      days,
      honorCnHolidays: honor,
      todayHasPeak,
      todayIsHoliday,
    };
    const disabledState = () => ({
      ...base,
      isPeak: false,
      disabled: true,
      remainingSeconds: 0,
      boundaryMs: null,
      boundaryTimeText: '--:--',
      detailText: '',
      currentWindow: null,
      currentWindowIndex: -1,
      currentInterval: null,
      nextInterval: null,
    });
    if (!windows.length || !activeDays.size) return disabledState();

    const intervals = getIntervalsAround(nowMs, cfg);
    const current = intervals.find((iv) => iv.startMs <= nowMs && nowMs < iv.endMs) || null;
    if (current) {
      const boundaryMs = current.endMs;
      const remainingSeconds = Math.max(0, Math.ceil((boundaryMs - nowMs) / 1000 - 1e-6));
      const bp = mskParts(boundaryMs);
      const boundaryTimeText = formatMinutes(bp.h * 60 + bp.mi);
      return {
        ...base,
        isPeak: true,
        disabled: false,
        remainingSeconds,
        boundaryMs,
        boundaryTimeText,
        detailText: `до ${boundaryTimeText} МСК`,
        currentWindow: current.window,
        currentWindowIndex: current.windowIndex,
        currentInterval: { startMs: current.startMs, endMs: current.endMs, windowIndex: current.windowIndex },
        nextInterval: null,
      };
    }

    const next = intervals.find((iv) => iv.startMs > nowMs) || null;
    if (!next) return disabledState();
    const boundaryMs = next.startMs;
    const remainingSeconds = Math.max(0, Math.ceil((boundaryMs - nowMs) / 1000 - 1e-6));
    const bp = mskParts(boundaryMs);
    const boundaryTimeText = formatMinutes(bp.h * 60 + bp.mi);
    const todayDate = { y: nowMsk.y, mo: nowMsk.mo, d: nowMsk.d };
    const detailText = `${relativeDayLabel({ y: bp.y, mo: bp.mo, d: bp.d }, todayDate)}, ${boundaryTimeText} МСК`;
    return {
      ...base,
      isPeak: false,
      disabled: false,
      remainingSeconds,
      boundaryMs,
      boundaryTimeText,
      detailText,
      currentWindow: null,
      currentWindowIndex: -1,
      currentInterval: null,
      nextInterval: { startMs: next.startMs, endMs: next.endMs, windowIndex: next.windowIndex },
    };
  }

  /** [['ч','06'], ['мин','08'], ['сек','42']] (или без секунд). */
  function countdownParts(remainingSeconds, showSeconds = true) {
    const total = Math.max(0, Math.trunc(Number(remainingSeconds) || 0));
    if (!showSeconds) {
      const totalMin = Math.ceil(total / 60);
      return [['ч', pad2(Math.floor(totalMin / 60))], ['мин', pad2(totalMin % 60)]];
    }
    const hours = Math.floor(total / 3600);
    const minutes = Math.floor((total % 3600) / 60);
    const seconds = total % 60;
    return [['ч', pad2(hours)], ['мин', pad2(minutes)], ['сек', pad2(seconds)]];
  }

  function compactDayRanges(days) {
    const parts = [];
    let i = 0;
    while (i < days.length) {
      let j = i;
      while (j + 1 < days.length && days[j + 1] === days[j] + 1) j += 1;
      if (j - i >= 2) {
        parts.push(`${WEEKDAY_CAP[days[i]]}–${WEEKDAY_CAP[days[j]]}`);
      } else {
        for (let k = i; k <= j; k += 1) parts.push(WEEKDAY_CAP[days[k]]);
      }
      i = j + 1;
    }
    return parts.join(', ');
  }

  function describeDays(days) {
    const normalized = Array.from(new Set(
      Array.from(days || [])
        .filter((d) => typeof d === 'number' && Number.isFinite(d))
        .map((d) => Math.trunc(d))
        .filter((d) => d >= 0 && d <= 6)
    )).sort((a, b) => a - b);
    if (!normalized.length) return 'нет дней';
    if (normalized.length === 7) return 'Ежедневно';
    return compactDayRanges(normalized);
  }

  function footerNote(config) {
    const cfg = config || {};
    const days = normalizeDays(cfg.days !== undefined ? cfg.days : DEFAULT_DAYS);
    const honor = cfg.honor_cn_holidays !== undefined ? Boolean(cfg.honor_cn_holidays) : true;
    const daysText = describeDays(days);
    if (days.length === 7) {
      if (honor) return 'Ежедневно · праздники КНР — не пик';
      return 'Ежедневно';
    }
    if (honor) return `${daysText} · выходные и праздники КНР — не пик`;
    return `${daysText} · выходные — не пик`;
  }

  function windowsTextMsk(windows) {
    return windows.map((w) => w.label).join(' · ');
  }

  function timelinePosition(minutes) {
    return Math.max(0, Math.min(1, minutes / MINUTES_PER_DAY));
  }

  function dayNameFull(weekday) {
    return WEEKDAY_FULL[weekday];
  }

  return {
    MSK_OFFSET_MIN,
    CST_OFFSET_MIN,
    MINUTES_PER_DAY,
    DEFAULT_WINDOWS,
    DEFAULT_DAYS,
    WEEKDAY_SHORT,
    WEEKDAY_CAP,
    CN_HOLIDAYS,
    HOLIDAY_RANGES,
    pad2,
    weekdayOf,
    addDays,
    dayNumber,
    partsAt,
    mskParts,
    isCnHoliday,
    formatMinutes,
    parseWindow,
    parseWindows,
    formatWindows,
    windowsForTimeline,
    normalizeDays,
    toEpochMs,
    relativeDayLabel,
    getIntervalsAround,
    getState,
    countdownParts,
    describeDays,
    footerNote,
    windowsTextMsk,
    timelinePosition,
    dayNameFull,
  };
});
