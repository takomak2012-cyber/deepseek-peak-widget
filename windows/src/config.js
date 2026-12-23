/*
 * DeepSeek Peak Widget — конфигурация: значения по умолчанию и нормализация.
 * Чистый модуль (Node.js): используется main-процессом и тестами.
 */
'use strict';

const S = require('./schedule.js');
const T = require('./timezone.js');

const THEMES = [
  { id: 'aurora', label: 'Aurora · фиолетовая' },
  { id: 'midnight', label: 'Midnight · синяя' },
  { id: 'sunset', label: 'Sunset · закатная' },
  { id: 'forest', label: 'Forest · изумрудная' },
  { id: 'frost', label: 'Frost · светлая' },
];

const SCALES = [
  { id: 'compact', label: 'Компактный' },
  { id: 'normal', label: 'Обычный' },
  { id: 'large', label: 'Крупный' },
];

const BALANCE_INTERVALS = [1, 5, 10, 15, 30, 60];

const DEFAULTS = Object.freeze({
  version: 1,
  theme: 'aurora',
  scale: 'normal',
  opacity: 100,
  show_seconds: true,
  show_timeline: true,
  always_on_top: true,
  skip_taskbar: true,
  bounds: null,
  timezone: 'Europe/Moscow',
  windows: S.DEFAULT_WINDOWS.slice(),
  days: S.DEFAULT_DAYS.slice(),
  honor_cn_holidays: true,
  autostart: false,
  show_balance: false,
  api_key: '',
  balance_interval_min: 5,
  balance_cache: null,
});

function clampInt(value, def, lo, hi) {
  const n = Number(value);
  if (!Number.isFinite(n)) return def;
  return Math.max(lo, Math.min(hi, Math.round(n)));
}

function toBool(value, def) {
  return typeof value === 'boolean' ? value : def;
}

function defaultsCopy() {
  return {
    ...DEFAULTS,
    windows: DEFAULTS.windows.slice(),
    days: DEFAULTS.days.slice(),
    bounds: null,
    balance_cache: null,
  };
}

function normalizeBounds(raw) {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return null;
  const x = Number(raw.x);
  const y = Number(raw.y);
  if (!Number.isFinite(x) || !Number.isFinite(y)) return null;
  return { x: Math.round(x), y: Math.round(y) };
}

function normalizeBalanceCache(raw) {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return null;
  if (raw.ok !== true) return null;
  const infos = Array.isArray(raw.balance_infos)
    ? raw.balance_infos
        .filter((x) => x && typeof x === 'object')
        .map((x) => ({
          currency: String(x.currency === undefined || x.currency === null ? '' : x.currency),
          total_balance: String(
            x.total_balance === undefined || x.total_balance === null ? '' : x.total_balance
          ),
        }))
    : [];
  const fetchedAt = Number(raw.fetched_at);
  return {
    ok: true,
    is_available: Boolean(raw.is_available),
    balance_infos: infos,
    fetched_at: Number.isFinite(fetchedAt) ? Math.round(fetchedAt) : 0,
  };
}

/** Приводит произвольный объект к валидной конфигурации. */
function normalizeConfig(raw) {
  const cfg = defaultsCopy();
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return cfg;

  const themeIds = THEMES.map((t) => t.id);
  const scaleIds = SCALES.map((s) => s.id);
  cfg.theme = themeIds.includes(raw.theme) ? raw.theme : cfg.theme;
  cfg.scale = scaleIds.includes(raw.scale) ? raw.scale : cfg.scale;
  cfg.opacity = clampInt(raw.opacity, cfg.opacity, 50, 100);
  cfg.show_seconds = toBool(raw.show_seconds, cfg.show_seconds);
  cfg.show_timeline = toBool(raw.show_timeline, cfg.show_timeline);
  cfg.always_on_top = toBool(raw.always_on_top, cfg.always_on_top);
  cfg.skip_taskbar = toBool(raw.skip_taskbar, cfg.skip_taskbar);
  cfg.honor_cn_holidays = toBool(raw.honor_cn_holidays, cfg.honor_cn_holidays);
  cfg.autostart = toBool(raw.autostart, cfg.autostart);
  cfg.show_balance = toBool(raw.show_balance, cfg.show_balance);
  cfg.bounds = normalizeBounds(raw.bounds);

  cfg.timezone = T.canonicalTimeZone(raw.timezone) || DEFAULTS.timezone;

  const windowsRaw = raw.windows === undefined || raw.windows === null ? DEFAULTS.windows : raw.windows;
  try {
    const parsed = S.parseWindows(windowsRaw);
    cfg.windows = parsed.map((w) => w.label.replace('–', '-'));
  } catch (err) {
    cfg.windows = DEFAULTS.windows.slice();
  }

  const daysRaw = raw.days === undefined || raw.days === null ? DEFAULTS.days : raw.days;
  cfg.days = S.normalizeDays(daysRaw);

  cfg.api_key = typeof raw.api_key === 'string' ? raw.api_key.trim() : '';
  cfg.balance_interval_min = clampInt(raw.balance_interval_min, cfg.balance_interval_min, 1, 1440);
  cfg.balance_cache = normalizeBalanceCache(raw.balance_cache);
  cfg.version = 1;
  return cfg;
}

module.exports = {
  THEMES,
  SCALES,
  BALANCE_INTERVALS,
  DEFAULTS,
  normalizeConfig,
};
