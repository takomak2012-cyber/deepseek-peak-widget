'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const S = require('../src/schedule.js');
const C = require('../src/config.js');

function msk(y, mo, d, h, mi, s = 0) {
  return Date.UTC(y, mo - 1, d, h - 3, mi, s);
}

const CFG = C.DEFAULTS;

test('parseWindows: значения по умолчанию и форматирование', () => {
  const w = S.parseWindows(S.DEFAULT_WINDOWS);
  assert.deepEqual(w.map((x) => [x.startText, x.endText]), [['04:00', '07:00'], ['09:00', '13:00']]);
  assert.equal(S.formatWindows(w), '04:00-07:00, 09:00-13:00');
});

test('parseWindows: разные разделители и сортировка', () => {
  const w = S.parseWindows('09:00–13:00, 04:00 - 07:00');
  assert.deepEqual(w.map((x) => x.label), ['04:00–07:00', '09:00–13:00']);
});

test('parseWindows: некорректные значения', () => {
  assert.deepEqual(S.parseWindows(''), []);
  for (const bad of ['25:00-26:00', '10:00-09:00', 'abc', '04:60-05:00', '04:00-07:00, 06:00-10:00', '24:30-24:40']) {
    assert.throws(() => S.parseWindows(bad), /./, bad);
  }
});

test('Ср 08:00 МСК — не пик, 1 час до пика 09:00', () => {
  const st = S.getState(msk(2026, 12, 23, 8, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 3600);
  assert.equal(st.boundaryTimeText, '09:00');
  assert.equal(st.detailText, 'сегодня, 09:00 МСК');
});

test('Ср 05:00 МСК — пик 04:00–07:00, 2 часа до конца', () => {
  const st = S.getState(msk(2026, 12, 23, 5, 0), CFG);
  assert.equal(st.isPeak, true);
  assert.equal(st.currentWindow.label, '04:00–07:00');
  assert.equal(st.remainingSeconds, 7200);
  assert.equal(st.detailText, 'до 07:00 МСК');
});

test('между окнами 07:30 — 1.5 часа до 09:00', () => {
  const st = S.getState(msk(2026, 12, 23, 7, 30), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 5400);
  assert.equal(st.detailText, 'сегодня, 09:00 МСК');
});

test('точные границы окон', () => {
  let st = S.getState(msk(2026, 12, 23, 4, 0, 0), CFG);
  assert.equal(st.isPeak, true);
  assert.equal(st.remainingSeconds, 3 * 3600);
  st = S.getState(msk(2026, 12, 23, 7, 0, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 2 * 3600);
  st = S.getState(msk(2026, 12, 23, 13, 0, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 15 * 3600);
  assert.equal(st.detailText, 'завтра, 04:00 МСК');
});

test('последняя секунда пика', () => {
  const st = S.getState(msk(2026, 12, 23, 12, 59, 59), CFG);
  assert.equal(st.isPeak, true);
  assert.equal(st.remainingSeconds, 1);
});

test('пятница 14:00 → понедельник 04:00 (62 часа)', () => {
  const st = S.getState(msk(2026, 12, 25, 14, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 62 * 3600);
  assert.equal(st.detailText, 'пн, 28.12, 04:00 МСК');
});

test('суббота — не пик весь день', () => {
  let st = S.getState(msk(2026, 12, 26, 12, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.remainingSeconds, 40 * 3600);
  assert.equal(st.todayHasPeak, false);
  st = S.getState(msk(2026, 12, 26, 5, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.boundaryMs, msk(2026, 12, 28, 4, 0));
});

test('праздники КНР 1–3 января 2027 — не пик', () => {
  for (const day of [1, 2, 3]) {
    for (const hour of [5, 10, 12]) {
      const st = S.getState(msk(2027, 1, day, hour, 0), CFG);
      assert.equal(st.isPeak, false, `${day}.01 hour=${hour}`);
      assert.equal(st.todayIsHoliday, true, `${day}.01`);
    }
  }
  const st = S.getState(msk(2027, 1, 1, 10, 0), CFG);
  assert.equal(st.boundaryMs, msk(2027, 1, 4, 4, 0));
  assert.equal(st.remainingSeconds, 66 * 3600);
  assert.equal(st.detailText, 'пн, 04.01, 04:00 МСК');
});

test('праздник КНР можно отключить', () => {
  const cfg = { ...CFG, honor_cn_holidays: false };
  const st = S.getState(msk(2027, 1, 1, 5, 0), cfg);
  assert.equal(st.isPeak, true);
});

test('граница праздника по пекинскому времени', () => {
  const st = S.getState(msk(2026, 12, 31, 20, 0), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.boundaryMs, msk(2027, 1, 4, 4, 0));
});

test('праздник весны 5–13 февраля 2027 — не пик', () => {
  for (let day = 5; day <= 13; day += 1) {
    for (const hour of [5, 10]) {
      const st = S.getState(msk(2027, 2, day, hour, 0), CFG);
      assert.equal(st.isPeak, false, `${day}.02 hour=${hour}`);
      assert.equal(st.todayIsHoliday, true, `${day}.02`);
    }
  }
  const stPeak = S.getState(msk(2027, 2, 4, 12, 0), CFG);
  assert.equal(stPeak.isPeak, true);
  const stHoliday = S.getState(msk(2027, 2, 5, 5, 0), CFG);
  assert.equal(stHoliday.isPeak, false);
  assert.equal(stHoliday.boundaryMs, msk(2027, 2, 15, 4, 0));
  const stAfter = S.getState(msk(2027, 2, 15, 4, 0), CFG);
  assert.equal(stAfter.isPeak, true);
});

test('однодневный праздник 9 июня 2027 (Дуаньу)', () => {
  assert.equal(S.getState(msk(2027, 6, 9, 10, 0), CFG).isPeak, false);
  assert.equal(S.getState(msk(2027, 6, 8, 10, 0), CFG).isPeak, true);
  assert.equal(S.getState(msk(2027, 6, 10, 10, 0), CFG).isPeak, true);
});

test('свои окна и дни недели', () => {
  const cfg = { ...CFG, windows: ['10:00-11:00'], days: [6] }; // только воскресенье
  let st = S.getState(msk(2026, 12, 23, 10, 30), cfg);
  assert.equal(st.isPeak, false);
  assert.equal(st.boundaryMs, msk(2026, 12, 27, 10, 0));
  st = S.getState(msk(2026, 12, 27, 10, 30), cfg);
  assert.equal(st.isPeak, true);
  assert.equal(st.boundaryMs, msk(2026, 12, 27, 11, 0));
});

test('отключённое расписание (нет окон или дней)', () => {
  let st = S.getState(msk(2026, 12, 23, 10, 0), { ...CFG, windows: [], days: [0, 1] });
  assert.equal(st.disabled, true);
  assert.equal(st.boundaryMs, null);
  st = S.getState(msk(2026, 12, 23, 10, 0), { ...CFG, days: [] });
  assert.equal(st.disabled, true);
});

test('countdownParts', () => {
  assert.deepEqual(S.countdownParts(3661, true), [['ч', '01'], ['мин', '01'], ['сек', '01']]);
  assert.deepEqual(S.countdownParts(63 * 3600 + 5, true), [['ч', '63'], ['мин', '00'], ['сек', '05']]);
  assert.deepEqual(S.countdownParts(61, false), [['ч', '00'], ['мин', '02']]);
  assert.deepEqual(S.countdownParts(60, false), [['ч', '00'], ['мин', '01']]);
});

test('describeDays и footerNote', () => {
  assert.equal(S.describeDays([0, 1, 2, 3, 4]), 'Пн–Пт');
  assert.equal(S.describeDays([0, 1, 2, 3, 4, 5, 6]), 'Ежедневно');
  assert.equal(S.describeDays([0, 2, 4]), 'Пн, Ср, Пт');
  assert.equal(S.describeDays([]), 'нет дней');
  assert.equal(S.footerNote(CFG), 'Пн–Пт · выходные и праздники КНР — не пик');
  assert.equal(S.footerNote({ ...CFG, honor_cn_holidays: false }), 'Пн–Пт · выходные — не пик');
  assert.equal(S.footerNote({ ...CFG, days: [0, 1, 2, 3, 4, 5, 6] }), 'Ежедневно · праздники КНР — не пик');
});

test('момент времени в любой часовой зоне (UTC)', () => {
  let st = S.getState(new Date('2026-12-23T05:00:00Z'), CFG);
  assert.equal(st.isPeak, false);
  assert.equal(st.boundaryTimeText, '09:00');
  st = S.getState(new Date('2026-12-23T01:00:00Z'), CFG);
  assert.equal(st.isPeak, true);
});

test('нормализация конфигурации', () => {
  const cfg = C.normalizeConfig({
    theme: 'nope', scale: 'huge', timezone: 'Mars/Olympus',
    opacity: 500, bounds: { x: 'abc' }, windows: ['bad'], days: [9, -1],
    api_key: '  sk-test  ', balance_interval_min: 0,
  });
  assert.equal(cfg.theme, 'aurora');
  assert.equal(cfg.scale, 'normal');
  assert.equal(cfg.timezone, 'Europe/Moscow');
  assert.equal(cfg.opacity, 100);
  assert.equal(cfg.bounds, null);
  assert.deepEqual(cfg.windows, S.DEFAULT_WINDOWS);
  assert.deepEqual(cfg.days, []);
  assert.equal(cfg.api_key, 'sk-test');
  assert.equal(cfg.balance_interval_min, 1);
  assert.equal(S.getState(msk(2026, 12, 23, 10, 0), cfg).disabled, true);
  const clamped = C.normalizeConfig({ opacity: 20 });
  assert.equal(clamped.opacity, 50);
  const berlin = C.normalizeConfig({ timezone: 'Europe/Berlin' });
  assert.equal(berlin.timezone, 'Europe/Berlin');
});
