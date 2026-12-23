/*
 * DeepSeek Peak Widget — main-процесс Electron (Windows x64, портативная сборка).
 *
 * Отвечает за:
 *   - frameless/transparent окно виджета, позицию (с запоминанием и ограничением
 *     по рабочей области, поддержка нескольких мониторов через screen);
 *   - прозрачность, «поверх всех окон», скрытие из панели задач, иконку в трее;
 *   - окно настроек, контекстное меню, автозагрузку (setLoginItemSettings);
 *   - запрос баланса DeepSeek (https, 12 с) и кэширование в config.json.
 *
 * Конфиг: app.getPath('userData')/config.json (можно переопределить
 * переменной окружения DEEPSEEK_WIDGET_CONFIG). API-ключ не логируется.
 */
'use strict';

const { app, BrowserWindow, ipcMain, Menu, Tray, nativeImage, screen, shell } = require('electron');
const path = require('path');
const fs = require('fs');

const T = require('./timezone.js');
const { fetchBalance } = require('./balance-fetch.js');
const Config = require('./config.js');

const PAD = 16; // прозрачное поле вокруг карточки (тень/свечение)
const CARD_WIDTHS = { compact: 336, normal: 392, large: 468 };
const EDGE_MARGIN = 8; // окно: 8 + PAD = 24 px от края экрана до карточки
const DEV_SITE_URL = 'https://takomak2012-cyber.github.io/';
const DEV_SITE_HOST = 'takomak2012-cyber.github.io';

let configPath = '';
let cfg = null;
let widgetWin = null;
let settingsWin = null;
let tray = null;
let isQuitting = false;
let suppressMoveUntil = 0;
let boundsSaveTimer = null;

let balanceState = { status: 'no_key' };
let balanceTimer = null;
let balanceSeq = 0;
let balanceInFlight = null;

let contextMenuOpen = false;
let lastContextMenuAt = 0;

function log(...args) {
  console.log('[deepseek-widget]', ...args);
}

const gotLock = app.requestSingleInstanceLock();
if (!gotLock) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (widgetWin && !widgetWin.isDestroyed()) widgetWin.showInactive();
    openSettings();
  });
  app.whenReady()
    .then(onReady)
    .catch((err) => {
      log('Ошибка запуска:', err && err.message ? err.message : String(err));
      app.quit();
    });
}

// ---------------------------------------------------------------------------
// Конфигурация
// ---------------------------------------------------------------------------
function resolveConfigPath() {
  const override = process.env.DEEPSEEK_WIDGET_CONFIG;
  if (override) return path.resolve(override);
  return path.join(app.getPath('userData'), 'config.json');
}

function loadConfigFromDisk() {
  try {
    const raw = JSON.parse(fs.readFileSync(configPath, 'utf8'));
    return Config.normalizeConfig(raw);
  } catch (err) {
    return Config.normalizeConfig({});
  }
}

function saveConfigToDisk() {
  const text = `${JSON.stringify(cfg, null, 2)}\n`;
  try {
    const dir = path.dirname(configPath);
    fs.mkdirSync(dir, { recursive: true });
    const tmp = path.join(dir, `.config-${process.pid}-${Date.now()}.json`);
    fs.writeFileSync(tmp, text, 'utf8');
    try {
      fs.renameSync(tmp, configPath);
    } catch (renameErr) {
      fs.writeFileSync(configPath, text, 'utf8');
      try { fs.unlinkSync(tmp); } catch (e) { /* ignore */ }
    }
  } catch (err) {
    log('Не удалось сохранить настройки:', err.message);
  }
}

function publicConfig(full = false) {
  const copy = {
    ...cfg,
    windows: cfg.windows.slice(),
    days: cfg.days.slice(),
    bounds: cfg.bounds ? { ...cfg.bounds } : null,
    balance_cache: null,
  };
  if (full) {
    copy.balance_cache = cfg.balance_cache
      ? {
          ...cfg.balance_cache,
          balance_infos: cfg.balance_cache.balance_infos.map((i) => ({ ...i })),
        }
      : null;
  } else {
    copy.api_key = '';
  }
  return copy;
}

function publicBalance() {
  const out = { status: balanceState.status };
  if (balanceState.status === 'ok') {
    out.is_available = Boolean(balanceState.is_available);
    out.balance_infos = (balanceState.balance_infos || []).map((i) => ({ ...i }));
    out.fetched_at = balanceState.fetched_at || 0;
  }
  return out;
}

// ---------------------------------------------------------------------------
// Пути к ресурсам
// ---------------------------------------------------------------------------
function assetPath(name) {
  if (app.isPackaged) return path.join(process.resourcesPath, name);
  return path.join(__dirname, '..', 'assets', name);
}

function iconPath() {
  return assetPath(process.platform === 'win32' ? 'icon.ico' : 'icon.png');
}

// ---------------------------------------------------------------------------
// Геометрия окна (несколько мониторов, рабочая область)
// ---------------------------------------------------------------------------
function widgetWidth() {
  return (CARD_WIDTHS[cfg.scale] || CARD_WIDTHS.normal) + 2 * PAD;
}

function clampOpacity(opacity) {
  return Math.max(0.5, Math.min(1, Number(opacity) / 100));
}

function workAreaForPoint(x, y) {
  try {
    const display = screen.getDisplayNearestPoint({ x: Math.round(x), y: Math.round(y) });
    if (display && display.workArea) return display.workArea;
  } catch (err) { /* ignore */ }
  return screen.getPrimaryDisplay().workArea;
}

function clampRectToWorkArea(rect, wa) {
  const maxX = Math.max(wa.x, wa.x + wa.width - rect.width);
  const maxY = Math.max(wa.y, wa.y + wa.height - rect.height);
  return {
    x: Math.round(Math.min(Math.max(rect.x, wa.x), maxX)),
    y: Math.round(Math.min(Math.max(rect.y, wa.y), maxY)),
    width: Math.round(rect.width),
    height: Math.round(rect.height),
  };
}

function cornerPosition(width, height) {
  const wa = screen.getPrimaryDisplay().workArea;
  return clampRectToWorkArea(
    { x: wa.x + wa.width - width - EDGE_MARGIN, y: wa.y + EDGE_MARGIN, width, height },
    wa
  );
}

function initialWindowBounds(width, height) {
  const saved = cfg.bounds;
  if (!saved) return cornerPosition(width, height);
  const wa = workAreaForPoint(saved.x + 40, saved.y + 20);
  return clampRectToWorkArea({ x: saved.x, y: saved.y, width, height }, wa);
}

function setWidgetBounds(bounds, silent = true) {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  if (silent) suppressMoveUntil = Date.now() + 350;
  try {
    widgetWin.setBounds(bounds);
  } catch (err) {
    log('setBounds:', err.message);
  }
}

function scheduleSaveBounds() {
  if (boundsSaveTimer) clearTimeout(boundsSaveTimer);
  boundsSaveTimer = setTimeout(saveCurrentBounds, 300);
}

function saveCurrentBounds() {
  boundsSaveTimer = null;
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const b = widgetWin.getBounds();
  if (cfg.bounds && cfg.bounds.x === b.x && cfg.bounds.y === b.y) return;
  cfg = { ...cfg, bounds: { x: b.x, y: b.y } };
  saveConfigToDisk();
}

function ensureWindowOnScreen() {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const b = widgetWin.getBounds();
  const wa = workAreaForPoint(b.x + b.width / 2, b.y + b.height / 2);
  const next = clampRectToWorkArea(b, wa);
  if (next.x !== b.x || next.y !== b.y) {
    setWidgetBounds({ ...b, x: next.x, y: next.y });
    cfg = { ...cfg, bounds: { x: next.x, y: next.y } };
    saveConfigToDisk();
  }
}

function resetWidgetPosition() {
  cfg = Config.normalizeConfig({ ...cfg, bounds: null });
  saveConfigToDisk();
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const cur = widgetWin.getBounds();
  const pos = cornerPosition(cur.width, cur.height);
  setWidgetBounds({ x: pos.x, y: pos.y, width: cur.width, height: cur.height });
  if (!widgetWin.isVisible()) widgetWin.showInactive();
}

// ---------------------------------------------------------------------------
// Окно виджета
// ---------------------------------------------------------------------------
function hardenWindow(win) {
  win.webContents.setWindowOpenHandler(({ url }) => {
    openExternalSafe(url);
    return { action: 'deny' };
  });
  win.webContents.on('will-navigate', (event, url) => {
    if (!String(url).startsWith('file://')) {
      event.preventDefault();
      openExternalSafe(url);
    }
  });
}

function openExternalSafe(url) {
  try {
    const parsed = new URL(String(url));
    if (parsed.protocol !== 'https:' || parsed.hostname !== DEV_SITE_HOST) return false;
    shell.openExternal(parsed.toString());
    return true;
  } catch (err) {
    return false;
  }
}

function createWidgetWindow() {
  const width = widgetWidth();
  const initialHeight = 420;
  const pos = initialWindowBounds(width, initialHeight);

  widgetWin = new BrowserWindow({
    x: pos.x, y: pos.y, width, height: initialHeight,
    frame: false,
    transparent: true,
    backgroundColor: '#00000000',
    resizable: false,
    maximizable: false,
    minimizable: false,
    fullscreenable: false,
    skipTaskbar: Boolean(cfg.skip_taskbar),
    alwaysOnTop: Boolean(cfg.always_on_top),
    hasShadow: false,
    roundedCorners: false,
    show: false,
    focusable: true,
    title: 'DeepSeek Peak Widget',
    icon: iconPath(),
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      spellcheck: false,
      backgroundThrottling: false,
    },
  });

  try {
    widgetWin.setOpacity(clampOpacity(cfg.opacity));
    widgetWin.setAlwaysOnTop(Boolean(cfg.always_on_top));
    widgetWin.setSkipTaskbar(Boolean(cfg.skip_taskbar));
  } catch (err) {
    log('Настройка окна:', err.message);
  }

  hardenWindow(widgetWin);
  widgetWin.loadFile(path.join(__dirname, 'widget.html'));

  // Показываем окно после первого сообщения о высоте; страховка — 800 мс.
  setTimeout(() => {
    if (widgetWin && !widgetWin.isDestroyed() && !widgetWin.isVisible()) widgetWin.showInactive();
  }, 800);

  // Windows: 'moved' приходит один раз после перетаскивания; 'move' — на Linux.
  widgetWin.on('moved', () => {
    if (Date.now() > suppressMoveUntil) scheduleSaveBounds();
  });
  widgetWin.on('move', () => {
    if (Date.now() > suppressMoveUntil) scheduleSaveBounds();
  });
  widgetWin.on('close', (event) => {
    if (!isQuitting) {
      event.preventDefault();
      if (!widgetWin.isDestroyed()) widgetWin.showInactive();
    }
  });
  widgetWin.on('closed', () => {
    widgetWin = null;
  });
  // Завершение сеанса Windows (выход из системы / выключение) — не блокируем закрытие.
  widgetWin.on('session-end', () => {
    isQuitting = true;
  });
  // Правый клик по draggable-области на Windows приходит системным событием.
  widgetWin.webContents.on('system-context-menu', (event) => {
    event.preventDefault();
    showWidgetContextMenu();
  });
}

function applyWidgetHeight(height) {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const h = Math.round(Number(height));
  if (!Number.isFinite(h) || h < 80 || h > 1600) return;
  const cur = widgetWin.getBounds();
  const width = widgetWidth();
  const wa = workAreaForPoint(cur.x + cur.width / 2, cur.y + cur.height / 2);
  const next = clampRectToWorkArea({ x: cur.x, y: cur.y, width, height: h }, wa);
  if (cur.x !== next.x || cur.y !== next.y || cur.width !== next.width || cur.height !== next.height) {
    setWidgetBounds(next);
  }
  if (!widgetWin.isVisible()) {
    suppressMoveUntil = Date.now() + 350;
    widgetWin.showInactive();
  }
}

function resizeWidgetForScale() {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const cur = widgetWin.getBounds();
  const newWidth = widgetWidth();
  if (cur.width === newWidth) return;
  const wa = workAreaForPoint(cur.x + cur.width / 2, cur.y + cur.height / 2);
  const nx = cur.x - Math.round((newWidth - cur.width) / 2);
  const next = clampRectToWorkArea({ x: nx, y: cur.y, width: newWidth, height: cur.height }, wa);
  setWidgetBounds(next);
}

function applyWidgetSettings(prev) {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  try {
    widgetWin.setOpacity(clampOpacity(cfg.opacity));
    widgetWin.setAlwaysOnTop(Boolean(cfg.always_on_top));
    widgetWin.setSkipTaskbar(Boolean(cfg.skip_taskbar));
  } catch (err) {
    log('Применение настроек окна:', err.message);
  }
  if (!prev || prev.scale !== cfg.scale) resizeWidgetForScale();
}

function showWidgetContextMenu() {
  if (!widgetWin || widgetWin.isDestroyed()) return;
  const now = Date.now();
  if (contextMenuOpen || now - lastContextMenuAt < 300) return;
  lastContextMenuAt = now;
  const menu = Menu.buildFromTemplate([
    { label: 'Настройки…', click: () => openSettings() },
    { label: 'Обновить баланс', click: () => { refreshBalance({ manual: true }); } },
    { type: 'separator' },
    { label: 'Сбросить позицию', click: () => resetWidgetPosition() },
    { type: 'separator' },
    { label: 'Выход', click: () => quitApp() },
  ]);
  contextMenuOpen = true;
  menu.popup({
    window: widgetWin,
    callback: () => { contextMenuOpen = false; },
  });
}

function createTray() {
  let image = nativeImage.createFromPath(iconPath());
  if (image.isEmpty()) image = nativeImage.createEmpty();
  tray = new Tray(image);
  tray.setToolTip('DeepSeek Peak Widget');
  tray.setContextMenu(Menu.buildFromTemplate([
    { label: 'Настройки', click: () => openSettings() },
    { label: 'Сбросить позицию', click: () => resetWidgetPosition() },
    { type: 'separator' },
    { label: 'Выход', click: () => quitApp() },
  ]));
  // Клик по иконке в трее открывает настройки.
  tray.on('click', () => openSettings());
  tray.on('double-click', () => openSettings());
}

function openSettings() {
  if (settingsWin && !settingsWin.isDestroyed()) {
    if (settingsWin.isMinimized()) settingsWin.restore();
    settingsWin.show();
    settingsWin.focus();
    return;
  }
  settingsWin = new BrowserWindow({
    width: 620,
    height: 840,
    minWidth: 520,
    minHeight: 560,
    title: 'Настройки — DeepSeek Peak Widget',
    backgroundColor: '#0B1024',
    autoHideMenuBar: true,
    show: false,
    icon: iconPath(),
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      spellcheck: false,
    },
  });
  if (typeof settingsWin.setMenu === 'function') settingsWin.setMenu(null);
  hardenWindow(settingsWin);
  settingsWin.loadFile(path.join(__dirname, 'settings.html'));
  settingsWin.once('ready-to-show', () => {
    if (settingsWin && !settingsWin.isDestroyed()) settingsWin.show();
  });
  settingsWin.on('closed', () => {
    settingsWin = null;
  });
}

// ---------------------------------------------------------------------------
// Баланс DeepSeek
// ---------------------------------------------------------------------------
function setBalanceState(state) {
  balanceState = state;
  const payload = publicBalance();
  for (const win of [widgetWin, settingsWin]) {
    if (win && !win.isDestroyed()) win.webContents.send('balance:state', payload);
  }
}

function cacheIsFresh(cache) {
  if (!cache || cache.ok !== true || !cache.fetched_at) return false;
  const age = Date.now() - cache.fetched_at;
  const ttl = Math.max(1, Number(cfg.balance_interval_min) || 5) * 60000;
  return age >= 0 && age < ttl;
}

function balanceFromCache(cache) {
  return {
    status: 'ok',
    is_available: cache.is_available,
    balance_infos: cache.balance_infos,
    fetched_at: cache.fetched_at,
  };
}

function refreshBalance(options = {}) {
  const manual = Boolean(options.manual);
  if (!cfg.api_key) {
    setBalanceState({ status: 'no_key' });
    return Promise.resolve(publicBalance());
  }
  const key = cfg.api_key;
  if (balanceInFlight && balanceInFlight.key === key && balanceInFlight.seq === balanceSeq) {
    return balanceInFlight.promise;
  }
  const seq = ++balanceSeq;
  if (manual || balanceState.status !== 'ok') {
    setBalanceState({ status: 'loading' });
  }
  const promise = (async () => {
    try {
      const result = await fetchBalance(key);
      if (seq !== balanceSeq || key !== cfg.api_key) return publicBalance();
      if (result.ok) {
        const cache = {
          ok: true,
          is_available: result.is_available,
          balance_infos: result.balance_infos,
          fetched_at: Date.now(),
        };
        cfg = { ...cfg, balance_cache: cache };
        saveConfigToDisk();
        setBalanceState(balanceFromCache(cache));
      } else {
        if (result.code === 'unauthorized' && cfg.balance_cache) {
          cfg = { ...cfg, balance_cache: null };
          saveConfigToDisk();
        }
        setBalanceState({
          status: result.code === 'unauthorized' ? 'unauthorized' : 'error',
        });
      }
      return publicBalance();
    } finally {
      if (balanceInFlight && balanceInFlight.seq === seq) balanceInFlight = null;
    }
  })();
  balanceInFlight = { key, seq, promise };
  return promise;
}

function restartBalanceTimer() {
  if (balanceTimer) {
    clearInterval(balanceTimer);
    balanceTimer = null;
  }
  const ms = Math.max(1, Number(cfg.balance_interval_min) || 5) * 60000;
  balanceTimer = setInterval(() => {
    if (cfg.show_balance && cfg.api_key) refreshBalance({ manual: false });
  }, ms);
}

function initBalance() {
  if (!cfg.show_balance || !cfg.api_key) {
    balanceState = { status: 'no_key' };
  } else if (cfg.balance_cache && cfg.balance_cache.ok) {
    balanceState = balanceFromCache(cfg.balance_cache);
  } else {
    balanceState = { status: 'no_key' };
  }
  restartBalanceTimer();
  if (cfg.show_balance && cfg.api_key && !cacheIsFresh(cfg.balance_cache)) {
    refreshBalance({ manual: false });
  }
}

function handleBalanceConfigChange(prev, keyChanged) {
  const changed = keyChanged
    || prev.show_balance !== cfg.show_balance
    || prev.balance_interval_min !== cfg.balance_interval_min;
  if (!changed) return;
  if (prev.balance_interval_min !== cfg.balance_interval_min) restartBalanceTimer();

  if (keyChanged) {
    balanceSeq += 1; // отменяем устаревший запрос со старым ключом
    if (cfg.api_key && cfg.show_balance) refreshBalance({ manual: true });
    else setBalanceState({ status: 'no_key' });
    return;
  }
  if (!cfg.show_balance) {
    balanceSeq += 1;
    setBalanceState({ status: 'no_key' });
    return;
  }
  if (!cfg.api_key) {
    setBalanceState({ status: 'no_key' });
    return;
  }
  // Показ баланса включили при уже заданном ключе.
  if (cacheIsFresh(cfg.balance_cache)) {
    setBalanceState(balanceFromCache(cfg.balance_cache));
  } else if (cfg.balance_cache && cfg.balance_cache.ok) {
    setBalanceState(balanceFromCache(cfg.balance_cache));
    refreshBalance({ manual: false });
  } else {
    refreshBalance({ manual: true });
  }
}

// ---------------------------------------------------------------------------
// Автозагрузка, изменение и сброс настроек
// ---------------------------------------------------------------------------
function applyAutostart() {
  if (process.platform !== 'win32' || !app.isPackaged) return;
  try {
    app.setLoginItemSettings({
      openAtLogin: Boolean(cfg.autostart),
      path: process.execPath,
      args: [],
    });
  } catch (err) {
    log('Автозагрузка:', err.message);
  }
}

function applySettingsPatch(patch) {
  const prev = cfg;
  const merged = { ...cfg, ...(patch && typeof patch === 'object' ? patch : {}) };
  const next = Config.normalizeConfig(merged);
  const keyChanged = next.api_key !== prev.api_key;
  if (keyChanged) next.balance_cache = null;
  cfg = next;
  saveConfigToDisk();

  applyWidgetSettings(prev);
  if (prev.autostart !== cfg.autostart) applyAutostart();

  if (widgetWin && !widgetWin.isDestroyed()) {
    widgetWin.webContents.send('config:changed', publicConfig(false));
  }
  handleBalanceConfigChange(prev, keyChanged);
  return publicConfig(true);
}

function resetAllSettings() {
  const prev = cfg;
  cfg = Config.normalizeConfig({});
  saveConfigToDisk();

  applyWidgetSettings(prev);
  applyAutostart();

  if (widgetWin && !widgetWin.isDestroyed()) {
    const cur = widgetWin.getBounds();
    const width = widgetWidth();
    const pos = cornerPosition(width, cur.height);
    setWidgetBounds({ x: pos.x, y: pos.y, width, height: cur.height });
    widgetWin.webContents.send('config:changed', publicConfig(false));
  }
  balanceSeq += 1;
  balanceInFlight = null;
  setBalanceState({ status: 'no_key' });
  restartBalanceTimer();
  return publicConfig(true);
}

// ---------------------------------------------------------------------------
// IPC
// ---------------------------------------------------------------------------
function isFromWidget(event) {
  return Boolean(widgetWin && !widgetWin.isDestroyed() && event.sender === widgetWin.webContents);
}

function isFromSettings(event) {
  return Boolean(settingsWin && !settingsWin.isDestroyed() && event.sender === settingsWin.webContents);
}

function registerIpc() {
  ipcMain.handle('app:get-state', (event) => {
    const fromSettings = isFromSettings(event);
    if (!fromSettings && !isFromWidget(event)) return null;
    return {
      config: publicConfig(fromSettings),
      balance: publicBalance(),
      version: app.getVersion(),
      platform: process.platform,
      configPath,
      themes: Config.THEMES,
      scales: Config.SCALES,
      balanceIntervals: Config.BALANCE_INTERVALS,
      zones: T.POPULAR_ZONES,
      devSiteUrl: DEV_SITE_URL,
    };
  });

  ipcMain.handle('settings:update', (event, patch) => {
    if (!isFromSettings(event)) return null;
    return applySettingsPatch(patch);
  });

  ipcMain.handle('settings:reset', (event) => {
    if (!isFromSettings(event)) return null;
    return resetAllSettings();
  });

  ipcMain.handle('balance:check', (event) => {
    if (!isFromWidget(event) && !isFromSettings(event)) return { status: 'no_key' };
    if (!cfg.api_key) {
      setBalanceState({ status: 'no_key' });
      return publicBalance();
    }
    return refreshBalance({ manual: true });
  });

  ipcMain.handle('app:open-external', (event, url) => {
    if (!isFromWidget(event) && !isFromSettings(event)) return false;
    return openExternalSafe(url);
  });

  ipcMain.handle('app:reset-position', (event) => {
    if (!isFromWidget(event) && !isFromSettings(event)) return false;
    resetWidgetPosition();
    return true;
  });

  ipcMain.on('widget:height', (event, height) => {
    if (isFromWidget(event)) applyWidgetHeight(height);
  });
  ipcMain.on('widget:open-settings', (event) => {
    if (isFromWidget(event)) openSettings();
  });
  ipcMain.on('widget:context-menu', (event) => {
    if (isFromWidget(event)) showWidgetContextMenu();
  });
}

// ---------------------------------------------------------------------------
// Запуск и выход
// ---------------------------------------------------------------------------
function quitApp() {
  isQuitting = true;
  if (boundsSaveTimer) {
    clearTimeout(boundsSaveTimer);
    boundsSaveTimer = null;
    saveCurrentBounds();
  }
  if (balanceTimer) {
    clearInterval(balanceTimer);
    balanceTimer = null;
  }
  if (tray) {
    try { tray.destroy(); } catch (err) { /* ignore */ }
    tray = null;
  }
  app.quit();
}

function onReady() {
  app.setAppUserModelId('com.takomak2012.deepseekpeakwidget');
  Menu.setApplicationMenu(null);

  configPath = resolveConfigPath();
  cfg = loadConfigFromDisk();
  if (!fs.existsSync(configPath)) saveConfigToDisk();

  applyAutostart();
  registerIpc();
  createWidgetWindow();
  createTray();
  initBalance();

  screen.on('display-removed', () => ensureWindowOnScreen());
  screen.on('display-added', () => ensureWindowOnScreen());
  screen.on('display-metrics-changed', () => ensureWindowOnScreen());
}

app.on('before-quit', () => {
  isQuitting = true;
});

app.on('window-all-closed', () => {
  // Приложение живёт в трее; выход — только через меню «Выход».
});
