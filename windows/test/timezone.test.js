'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const S = require('../src/schedule.js');
const T = require('../src/timezone.js');
const C = require('../src/config.js');

function msk(y, mo, d, h, mi, s = 0) {
  return Date.UTC(y, mo - 1, d, h - 3, mi, s);
}

function display(nowMs, overrides = {}) {
  const cfg = C.normalizeConfig({ ...C.DEFAULTS, ...overrides });
  const state = S.getState(nowMs, cfg);
  return { state, disp: T.buildDisplay(state, nowMs, cfg), cfg };
}

function segs(disp) {
  return disp.segments.map((s) => ({
    start: Number(s.start.toFixed(4)),
    end: Number(s.end.toFixed(4)),
    active: s.active,
  }));
}

test('Europe/Moscow: подписи и шкала как раньше', () => {
  const now = msk(2026, 12, 23, 8, 0, 0);
  const { state, disp } = display(now);
  assert.equal(state.detailText, 'сегодня, 09:00 МСК');
  assert.equal(disp.abbr, 'МСК');
  assert.equal(disp.detailText, 'сегодня, 09:00 МСК');
  assert.equal(disp.timeText, '08:00:00');
  assert.equal(disp.boundaryTimeText, '09:00');
  assert.deepEqual(disp.windows.map((w) => w.label), ['04:00–07:00', '09:00–13:00']);
  assert.deepEqual(segs(disp), [
    { start: 0.1667, end: 0.2917, active: false },
    { start: 0.375, end: 0.5417, active: false },
  ]);
  assert.equal(Number(disp.markerFraction.toFixed(4)), 0.3333);
});

test('Europe/Berlin зимой: МСК 04:00–07:00 = 02:00–05:00 CET', () => {
  // Ср 23.12.2026 08:00 МСК = 06:00 CET (UTC+1)
  const now = msk(2026, 12, 23, 8, 0, 0);
  const { state, disp } = display(now, { timezone: 'Europe/Berlin' });
  assert.equal(state.remainingSeconds, 3600); // отсчёт по-прежнему привязан к МСК
  assert.equal(disp.abbr, 'CET');
  assert.equal(disp.offsetMinutes, 60);
  assert.equal(disp.timeText, '06:00:00');
  assert.equal(disp.detailText, 'сегодня, 07:00 CET');
  assert.equal(disp.boundaryTimeText, '07:00');
  assert.deepEqual(disp.windows.map((w) => w.label), ['02:00–05:00', '07:00–11:00']);
  assert.deepEqual(segs(disp), [
    { start: 0.0833, end: 0.2083, active: false },
    { start: 0.2917, end: 0.4583, active: false },
  ]);
  assert.equal(Number(disp.markerFraction.toFixed(4)), 0.25);
});

test('Europe/Berlin: пик 05:00 МСК → «до 05:00 CET»', () => {
  const now = msk(2026, 12, 23, 5, 0, 0);
  const { state, disp } = display(now, { timezone: 'Europe/Berlin' });
  assert.equal(state.isPeak, true);
  assert.equal(disp.detailText, 'до 05:00 CET');
  assert.deepEqual(segs(disp), [
    { start: 0.0833, end: 0.2083, active: true },
    { start: 0.2917, end: 0.4583, active: false },
  ]);
});

test('Europe/Berlin летом: CEST (UTC+2)', () => {
  // Чт 04.02.2027 12:00 МСК = 10:00 CET (зимой Берлин ещё CET)
  let r = display(msk(2027, 2, 4, 12, 0), { timezone: 'Europe/Berlin' });
  assert.equal(r.disp.abbr, 'CET');
  assert.equal(r.disp.detailText, 'до 11:00 CET');
  // Чт 01.07.2027 12:00 МСК = 11:00 CEST
  r = display(msk(2027, 7, 1, 12, 0), { timezone: 'Europe/Berlin' });
  assert.equal(r.disp.abbr, 'CEST');
  assert.equal(r.disp.offsetMinutes, 120);
  assert.equal(r.disp.timeText, '11:00:00');
  assert.equal(r.disp.detailText, 'до 12:00 CEST');
  assert.deepEqual(r.disp.windows.map((w) => w.label), ['03:00–06:00', '08:00–12:00']);
});

test('Europe/Berlin: день перехода на летнее время (28.03.2027)', () => {
  // 28.03.2027 в 01:00 UTC (04:00 МСК) Берлин переходит с CET на CEST.
  // Своё расписание: воскресенье, окно 04:00–07:00 МСК = 03:00–06:00 CEST.
  const cfg = { timezone: 'Europe/Berlin', days: [6], windows: ['04:00-07:00'] };
  const now = msk(2027, 3, 28, 5, 0, 0); // 02:00 UTC = 04:00 CEST
  const { state, disp } = display(now, cfg);
  assert.equal(state.isPeak, true);
  assert.equal(disp.abbr, 'CEST');
  assert.equal(disp.timeText, '04:00:00');
  assert.equal(disp.detailText, 'до 06:00 CEST');
  assert.deepEqual(segs(disp), [{ start: 0.125, end: 0.25, active: true }]);
  assert.equal(Number(disp.markerFraction.toFixed(4)), Number((4 / 24).toFixed(4)));
  // Длина локальных суток — 23 часа
  assert.equal((disp.dayEndMs - disp.dayStartMs) / 3600000, 23);
});

test('Europe/Berlin: день перехода на зимнее время (25.10.2026) — 25 часов', () => {
  const cfg = { timezone: 'Europe/Berlin', days: [6], windows: ['04:00-07:00'] };
  const now = msk(2026, 10, 25, 8, 0, 0); // 05:00 UTC = 06:00 CET (переход в 01:00 UTC)
  const { disp } = display(now, cfg);
  assert.equal((disp.dayEndMs - disp.dayStartMs) / 3600000, 25);
  assert.equal(disp.abbr, 'CET');
  // Окно 04:00–07:00 МСК = 01:00–04:00 UTC; в 01:00 UTC Берлин переводит часы
  // с 03:00 CEST на 02:00 CET, поэтому окно на шкале — 02:00–05:00 CET.
  assert.equal(disp.timeText, '06:00:00');
  // Окно уже прошло (02:00–05:00 CET), следующий пик — в воскресенье 01.11 в 02:00 CET
  assert.equal(disp.detailText, 'вс, 01.11, 02:00 CET');
  assert.deepEqual(segs(disp), [{ start: Number((2 / 24).toFixed(4)), end: Number((5 / 24).toFixed(4)), active: false }]);
});

test('Asia/Yekaterinburg: +2 часа к МСК', () => {
  // Ср 23.12.2026 08:00 МСК = 10:00 YEKT (UTC+5)
  const now = msk(2026, 12, 23, 8, 0, 0);
  const { state, disp } = display(now, { timezone: 'Asia/Yekaterinburg' });
  assert.equal(state.remainingSeconds, 3600);
  assert.equal(disp.abbr, 'YEKT');
  assert.equal(disp.offsetMinutes, 300);
  assert.equal(disp.timeText, '10:00:00');
  assert.equal(disp.detailText, 'сегодня, 11:00 YEKT');
  assert.deepEqual(disp.windows.map((w) => w.label), ['06:00–09:00', '11:00–15:00']);
  assert.deepEqual(segs(disp), [
    { start: 0.25, end: 0.375, active: false },
    { start: 0.4583, end: 0.625, active: false },
  ]);
  assert.equal(Number(disp.markerFraction.toFixed(4)), Number((10 / 24).toFixed(4)));
});

test('пятница 14:00 МСК в Екатеринбурге: «пн, 28.12, 06:00 YEKT»', () => {
  const { disp } = display(msk(2026, 12, 25, 14, 0), { timezone: 'Asia/Yekaterinburg' });
  assert.equal(disp.detailText, 'пн, 28.12, 06:00 YEKT');
});

test('America/Los_Angeles: переход окна через полночь', () => {
  // Ср 23.12.2026 10:00 МСК = 23:00 22.12 PST (UTC-8)
  const now = msk(2026, 12, 23, 10, 0, 0);
  const { state, disp } = display(now, { timezone: 'America/Los_Angeles' });
  assert.equal(disp.abbr, 'PST');
  assert.equal(disp.timeText, '23:00:00');
  assert.equal(disp.nowParts.d, 22);
  // 10:00 МСК — идёт пик 09:00–13:00 МСК = 22:00–02:00 PST (активный сегмент 22:00–24:00).
  // На локальных сутках 22.12 также видны 00:00–02:00 (окно МСК 22.12) и 17:00–20:00.
  assert.equal(state.detailText, 'до 13:00 МСК');
  assert.equal(disp.detailText, 'до 02:00 PST');
  assert.deepEqual(disp.windows.map((w) => w.label), ['17:00–20:00', '22:00–02:00']);
  assert.deepEqual(segs(disp), [
    { start: 0, end: Number((2 / 24).toFixed(4)), active: false },
    { start: Number((17 / 24).toFixed(4)), end: Number((20 / 24).toFixed(4)), active: false },
    { start: Number((22 / 24).toFixed(4)), end: 1, active: true },
  ]);
  // 12:00 МСК = 01:00 PST 23.12 — идёт пик 09:00–13:00 МСК (22:00–02:00 PST):
  // на локальных сутках 23.12 это сегмент 00:00–02:00 (активный) и вечерние окна.
  const next = display(msk(2026, 12, 23, 12, 0, 0), { timezone: 'America/Los_Angeles' });
  assert.equal(next.state.isPeak, true);
  assert.equal(next.disp.detailText, 'до 02:00 PST');
  assert.deepEqual(next.disp.windows.map((w) => w.label), ['17:00–20:00', '22:00–02:00']);
  assert.deepEqual(segs(next.disp), [
    { start: 0, end: Number((2 / 24).toFixed(4)), active: true },
    { start: Number((17 / 24).toFixed(4)), end: Number((20 / 24).toFixed(4)), active: false },
    { start: Number((22 / 24).toFixed(4)), end: 1, active: false },
  ]);
});

test('UTC: подпись UTC и время на 3 часа меньше МСК', () => {
  const { disp } = display(msk(2026, 12, 23, 5, 0, 0), { timezone: 'UTC' });
  assert.equal(disp.abbr, 'UTC');
  assert.equal(disp.timeText, '02:00:00');
  assert.equal(disp.detailText, 'до 04:00 UTC');
  assert.deepEqual(disp.windows.map((w) => w.label), ['01:00–04:00', '06:00–10:00']);
});

test('Америка/Нью-Йорк: EST/EDT', () => {
  let r = display(msk(2026, 12, 23, 8, 0, 0), { timezone: 'America/New_York' });
  assert.equal(r.disp.abbr, 'EST');
  assert.equal(r.disp.timeText, '00:00:00');
  assert.equal(r.disp.detailText, 'сегодня, 01:00 EST');
  r = display(msk(2027, 7, 1, 8, 0, 0), { timezone: 'America/New_York' });
  assert.equal(r.disp.abbr, 'EDT');
  assert.equal(r.disp.timeText, '01:00:00');
});

test('произвольный IANA-пояс и сокращения', () => {
  assert.equal(T.isValidTimeZone('Europe/Berlin'), true);
  assert.equal(T.isValidTimeZone('Mars/Olympus'), false);
  assert.equal(T.isValidTimeZone(''), false);
  assert.equal(T.normalizeTimeZone('bad/zone'), 'Europe/Moscow');
  assert.equal(T.canonicalTimeZone('UTC'), 'UTC');
  // Asia/Kolkata не в списке популярных: аббревиатура через Intl или UTC+5:30
  const abbr = T.zoneAbbr(msk(2026, 12, 23, 8, 0, 0), 'Asia/Kolkata');
  assert.match(abbr, /^(IST|UTC\+5:30)$/);
  const r = display(msk(2026, 12, 23, 8, 0, 0), { timezone: 'Asia/Kolkata' });
  assert.equal(r.disp.timeText, '10:30:00');
  assert.equal(r.disp.detailText, 'сегодня, 11:30 ' + r.disp.abbr);
});

test('список популярных зон содержит все требуемые IANA-идентификаторы', () => {
  const required = [
    'Europe/Moscow', 'Europe/Kaliningrad', 'Europe/Samara', 'Asia/Yekaterinburg', 'Asia/Omsk',
    'Asia/Novosibirsk', 'Asia/Krasnoyarsk', 'Asia/Irkutsk', 'Asia/Yakutsk', 'Asia/Vladivostok',
    'Asia/Magadan', 'Asia/Kamchatka', 'Europe/Minsk', 'Europe/Kyiv', 'Europe/Berlin',
    'Europe/London', 'Europe/Paris', 'Europe/Istanbul', 'Asia/Dubai', 'Asia/Almaty',
    'Asia/Tashkent', 'Asia/Tbilisi', 'Asia/Yerevan', 'Asia/Shanghai', 'Asia/Tokyo', 'Asia/Seoul',
    'Asia/Singapore', 'America/New_York', 'America/Chicago', 'America/Denver',
    'America/Los_Angeles', 'America/Toronto', 'America/Sao_Paulo', 'Australia/Sydney', 'UTC',
  ];
  for (const z of required) {
    assert.ok(T.POPULAR_ZONE_IDS.includes(z), z);
    assert.equal(T.isValidTimeZone(z), true, z);
  }
  const now = msk(2026, 12, 23, 8, 0, 0);
  for (const z of required) {
    assert.ok(T.zoneAbbr(now, z).length > 0, z);
  }
});
