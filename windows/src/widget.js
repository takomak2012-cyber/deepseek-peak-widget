/* DeepSeek Peak Widget — renderer виджета. */
'use strict';

(function () {
  const S = window.DeepSeekSchedule;
  const T = window.DeepSeekTime;
  const B = window.DeepSeekBalance;
  const api = window.widgetApi;
  const PAD = 16;

  // Палитры (идентичны Linux-версии).
  const PALETTES = {
    aurora: {
      bg1: '#0B1024', bg2: '#1B1740', bg3: '#0A2033',
      glow1: '#7C5CFF', glow2: '#22D3EE',
      text: '#F7F8FF', text_soft: '#D5DAF4', text_muted: '#9DA6C9', text_dim: '#7882A8',
      accent: '#8E7CFF', peak: '#FF8F5E', peak_fg: '#FFC2A6',
      offpeak: '#3DE0B0', offpeak_fg: '#8FF3D8',
      surface: 'rgba(255,255,255,0.065)', surface_border: 'rgba(255,255,255,0.095)',
      track: 'rgba(255,255,255,0.08)', shadow_alpha: 0.62, light: false,
    },
    midnight: {
      bg1: '#050812', bg2: '#0D1529', bg3: '#081223',
      glow1: '#4C7DFF', glow2: '#8B5CF6',
      text: '#F4F7FF', text_soft: '#CFD9F3', text_muted: '#8D9ABD', text_dim: '#647294',
      accent: '#6F9BFF', peak: '#FF9F43', peak_fg: '#FFC078',
      offpeak: '#2DD4BF', offpeak_fg: '#7EEADB',
      surface: 'rgba(255,255,255,0.06)', surface_border: 'rgba(255,255,255,0.09)',
      track: 'rgba(255,255,255,0.075)', shadow_alpha: 0.66, light: false,
    },
    sunset: {
      bg1: '#1A0E1E', bg2: '#2C1434', bg3: '#1B1022',
      glow1: '#FF6B6B', glow2: '#FFB86B',
      text: '#FFF8F4', text_soft: '#EBD7DE', text_muted: '#BEA4B2', text_dim: '#917887',
      accent: '#FF8E72', peak: '#FFB347', peak_fg: '#FFD08A',
      offpeak: '#5EEAD4', offpeak_fg: '#9CF3E6',
      surface: 'rgba(255,255,255,0.065)', surface_border: 'rgba(255,255,255,0.10)',
      track: 'rgba(255,255,255,0.085)', shadow_alpha: 0.64, light: false,
    },
    forest: {
      bg1: '#071A17', bg2: '#0D2B26', bg3: '#071E20',
      glow1: '#22C58B', glow2: '#2DD4BF',
      text: '#F2FFF9', text_soft: '#C9E9DD', text_muted: '#8DB4A7', text_dim: '#64897D',
      accent: '#34D399', peak: '#FBBF24', peak_fg: '#FDE08A',
      offpeak: '#5EEAD4', offpeak_fg: '#A7F3E4',
      surface: 'rgba(255,255,255,0.065)', surface_border: 'rgba(255,255,255,0.10)',
      track: 'rgba(255,255,255,0.085)', shadow_alpha: 0.62, light: false,
    },
    frost: {
      bg1: '#F9FBFF', bg2: '#E8F0FF', bg3: '#EEFAFF',
      glow1: '#8EA8FF', glow2: '#67D5F5',
      text: '#13203D', text_soft: '#334669', text_muted: '#617293', text_dim: '#8795AF',
      accent: '#3B6CFF', peak: '#F97316', peak_fg: '#C2410C',
      offpeak: '#0D9488', offpeak_fg: '#0F766E',
      surface: 'rgba(20,45,95,0.055)', surface_border: 'rgba(20,45,95,0.10)',
      track: 'rgba(20,45,95,0.09)', shadow_alpha: 0.26, light: true,
    },
  };

  // Метрики масштабов (идентичны Linux-версии).
  const SCALE_METRICS = {
    compact: {
      card_w: 336, card_pad: 18, radius: 22, logo: 32,
      title: 15.5, subtitle: 9.6, status_font: 9.0,
      status_pad_x: 8, status_pad_y: 3.5, dot: 11,
      caption: 11.5, detail: 9.6, tile_num: 30, tile_unit: 8.8,
      tile_pad_v: 5, tile_radius: 12,
      gap_header: 11, gap_small: 7, gap_tile: 6,
      timeline_head: 9.3, chip: 8.8, chip_pad_x: 7, chip_pad_y: 3,
      footer: 8.7, gear: 24, gear_icon: 13,
      timeline_h: 28, timeline_bar: 7, tick_font: 8.0, tick_gap: 6,
    },
    normal: {
      card_w: 392, card_pad: 22, radius: 26, logo: 38,
      title: 17.5, subtitle: 10.8, status_font: 10.2,
      status_pad_x: 10, status_pad_y: 4.5, dot: 12,
      caption: 12.5, detail: 10.6, tile_num: 37, tile_unit: 10.0,
      tile_pad_v: 6, tile_radius: 14,
      gap_header: 13, gap_small: 9, gap_tile: 8,
      timeline_head: 10.2, chip: 9.7, chip_pad_x: 8, chip_pad_y: 3.5,
      footer: 9.5, gear: 26, gear_icon: 14,
      timeline_h: 31, timeline_bar: 8, tick_font: 8.6, tick_gap: 7,
    },
    large: {
      card_w: 468, card_pad: 27, radius: 30, logo: 44,
      title: 21.0, subtitle: 12.5, status_font: 11.8,
      status_pad_x: 12, status_pad_y: 5.5, dot: 14,
      caption: 14.5, detail: 12.2, tile_num: 45, tile_unit: 11.8,
      tile_pad_v: 8, tile_radius: 17,
      gap_header: 15, gap_small: 11, gap_tile: 10,
      timeline_head: 11.8, chip: 11.2, chip_pad_x: 10, chip_pad_y: 4.5,
      footer: 11.0, gear: 30, gear_icon: 16,
      timeline_h: 37, timeline_bar: 9, tick_font: 9.6, tick_gap: 8,
    },
  };

  const METRIC_VARS = {
    card_w: '--card-w', card_pad: '--card-pad', radius: '--radius', logo: '--logo',
    title: '--title', subtitle: '--subtitle', status_font: '--status-font',
    status_pad_x: '--status-pad-x', status_pad_y: '--status-pad-y', dot: '--dot',
    caption: '--caption', detail: '--detail', tile_num: '--tile-num', tile_unit: '--tile-unit',
    tile_pad_v: '--tile-pad-v', tile_radius: '--tile-radius',
    gap_header: '--gap-header', gap_small: '--gap-small', gap_tile: '--gap-tile',
    timeline_head: '--timeline-head', chip: '--chip', chip_pad_x: '--chip-pad-x',
    chip_pad_y: '--chip-pad-y', footer: '--footer', gear: '--gear', gear_icon: '--gear-icon',
    timeline_h: '--timeline-h', timeline_bar: '--timeline-bar',
    tick_font: '--tick-font', tick_gap: '--tick-gap',
  };
  const THEME_CLASSES = ['theme-aurora', 'theme-midnight', 'theme-sunset', 'theme-forest', 'theme-frost'];

  const el = (id) => document.getElementById(id);
  let cfg = null;
  let balance = { status: 'no_key' };
  let lastMode = '';
  let chipsSig = '';
  let segsSig = '';
  let lastHeight = 0;

  function setVar(name, value) {
    document.documentElement.style.setProperty(name, value);
  }

  function applyMetrics() {
    const m = SCALE_METRICS[cfg.scale] || SCALE_METRICS.normal;
    for (const key of Object.keys(METRIC_VARS)) {
      setVar(METRIC_VARS[key], `${m[key]}px`);
    }
  }

  function applyPalette(pal) {
    setVar('--bg1', pal.bg1);
    setVar('--bg2', pal.bg2);
    setVar('--bg3', pal.bg3);
    setVar('--glow1', pal.glow1);
    setVar('--glow2', pal.glow2);
    setVar('--text', pal.text);
    setVar('--text-soft', pal.text_soft);
    setVar('--text-muted', pal.text_muted);
    setVar('--text-dim', pal.text_dim);
    setVar('--accent', pal.accent);
    setVar('--peak', pal.peak);
    setVar('--peak-fg', pal.peak_fg);
    setVar('--offpeak', pal.offpeak);
    setVar('--offpeak-fg', pal.offpeak_fg);
    setVar('--surface', pal.surface);
    setVar('--surface-border', pal.surface_border);
    setVar('--track', pal.track);
    setVar('--shadow-alpha', String(pal.shadow_alpha));
    setVar('--sheen-alpha', pal.light ? '0.14' : '0.075');
    if (pal.light) {
      setVar('--border1', 'rgba(255,255,255,0.98)');
      setVar('--border2', 'rgba(255,255,255,0.55)');
      setVar('--border3', 'rgba(20,46,94,0.16)');
    } else {
      setVar('--border1', 'rgba(255,255,255,0.42)');
      setVar('--border2', 'rgba(255,255,255,0.16)');
      setVar('--border3', 'rgba(255,255,255,0.06)');
    }
  }

  function applyMode(mode) {
    const pal = PALETTES[cfg.theme] || PALETTES.aurora;
    const card = el('card');
    card.classList.remove('mode-peak', 'mode-offpeak', 'mode-off', 'theme-light');
    card.classList.add(`mode-${mode}`);
    if (pal.light) card.classList.add('theme-light');
    const glowColor = mode === 'peak' ? pal.peak : pal.glow1;
    setVar('--glow-current', glowColor);
    setVar('--ring-color', pal.light ? pal.text : glowColor);
    setVar('--logo-end', mode === 'peak' ? pal.peak : pal.glow2);
    setVar('--dot-color', mode === 'off' ? pal.text_muted : (mode === 'peak' ? pal.peak : pal.offpeak));
  }

  function applyConfig(next) {
    if (!next) return;
    cfg = next;
    const pal = PALETTES[cfg.theme] || PALETTES.aurora;
    applyMetrics();
    applyPalette(pal);
    const card = el('card');
    for (const cls of THEME_CLASSES) card.classList.remove(cls);
    card.classList.add(`theme-${cfg.theme}`);

    el('tileS').classList.toggle('hidden', !cfg.show_seconds);
    el('timeline').classList.toggle('hidden', !cfg.show_timeline);
    el('balanceRow').hidden = !cfg.show_balance;
    el('content').classList.toggle('has-balance', Boolean(cfg.show_balance));

    lastMode = '';
    chipsSig = '';
    segsSig = '';
    renderBalance();
    refresh(true);
    reportHeight();
  }

  function renderChips(windows) {
    const box = el('chips');
    box.textContent = '';
    if (!windows.length) {
      const ph = document.createElement('span');
      ph.className = 'chip placeholder';
      ph.textContent = 'Пиковые окна не заданы';
      box.appendChild(ph);
      return;
    }
    for (const w of windows) {
      const chip = document.createElement('span');
      chip.className = 'chip';
      chip.textContent = w.label;
      box.appendChild(chip);
    }
  }

  function renderSegments(segments, todayActive) {
    const box = el('tlSegments');
    box.textContent = '';
    for (const seg of segments) {
      const d = document.createElement('div');
      d.className = `tl-seg${seg.active ? ' active' : ''}${todayActive ? '' : ' dim'}`;
      d.style.left = `${(seg.start * 100).toFixed(3)}%`;
      d.style.width = `${((seg.end - seg.start) * 100).toFixed(3)}%`;
      box.appendChild(d);
    }
  }

  function renderBalance() {
    if (!cfg) return;
    const row = el('balanceRow');
    row.hidden = !cfg.show_balance;
    el('content').classList.toggle('has-balance', Boolean(cfg.show_balance));
    if (!cfg.show_balance) return;
    const fmt = B.formatBalance(balance);
    row.dataset.tone = fmt.tone;
    const textEl = el('balanceText');
    if (textEl.textContent !== fmt.text) textEl.textContent = fmt.text;
    let tip = fmt.text;
    if (balance.status === 'ok' && balance.fetched_at) {
      const tz = cfg.timezone || 'Europe/Moscow';
      tip += `\nОбновлено: ${T.formatClock(balance.fetched_at, tz, true)} ${T.zoneAbbr(balance.fetched_at, tz)}`;
    }
    tip += '\nПравый клик по виджету → «Обновить баланс»';
    row.title = tip;
  }

  function reportHeight() {
    const card = el('card');
    const h = Math.ceil(card.getBoundingClientRect().height) + 2 * PAD;
    if (h > 0 && h !== lastHeight) {
      lastHeight = h;
      api.reportHeight(h);
    }
  }

  function refresh(force = false) {
    if (!cfg) return;
    const now = Date.now();
    const st = S.getState(now, cfg);
    const disp = T.buildDisplay(st, now, cfg);
    const mode = st.disabled ? 'off' : (st.isPeak ? 'peak' : 'offpeak');

    if (force || mode !== lastMode) {
      lastMode = mode;
      applyMode(mode);
      el('statusText').textContent = st.disabled ? 'ВЫКЛ' : (st.isPeak ? 'ПИК' : 'НЕ ПИК');
      el('statusPill').title = st.disabled
        ? 'Расписание отключено'
        : (st.isPeak ? 'Сейчас пиковое время DeepSeek' : 'Сейчас непиковое время DeepSeek');
    }

    const timeStr = cfg.show_seconds ? disp.timeText : disp.timeTextShort;
    el('subtitle').textContent = `Пиковые часы API · ${timeStr} ${disp.abbr}`;

    let caption;
    let detail;
    let digits;
    if (st.disabled) {
      caption = 'Расписание не задано';
      detail = 'откройте настройки';
      digits = ['--', '--', '--'];
    } else {
      caption = st.isPeak ? 'До окончания пикового времени' : 'До пикового времени';
      detail = disp.detailText;
      const parts = S.countdownParts(st.remainingSeconds, cfg.show_seconds);
      digits = parts.map((p) => p[1]);
      if (digits.length === 2) digits.push('');
    }
    el('caption').textContent = caption;
    el('detail').textContent = detail;
    el('numH').textContent = digits[0];
    el('numM').textContent = digits[1];
    if (digits[2]) el('numS').textContent = digits[2];

    // Заголовок расписания и подсказка «Пик: …» в выбранном поясе.
    const head = el('scheduleHead');
    head.textContent = `Пиковые часы · ${disp.abbr}`;
    const peakLabels = disp.windows.map((w) => w.label).join(', ');
    const mskLabels = st.windows.map((w) => w.label).join(', ');
    if (!peakLabels) {
      head.title = 'Пиковые окна не заданы';
    } else if (disp.tz === 'Europe/Moscow') {
      head.title = `Пик: ${peakLabels} ${disp.abbr}`;
    } else {
      head.title = `Пик: ${peakLabels} ${disp.abbr} · МСК: ${mskLabels}`;
    }

    // Чипы пиковых окон.
    const sig = `${disp.windows.map((w) => w.label).join('|')}#${disp.windows.length}#${st.disabled ? 1 : 0}`;
    if (sig !== chipsSig) {
      chipsSig = sig;
      renderChips(disp.windows);
    }
    const chipEls = el('chips').children;
    for (let i = 0; i < disp.windows.length; i += 1) {
      const w = disp.windows[i];
      const node = chipEls[i];
      if (!node) continue;
      node.classList.toggle('active', w.active);
      const text = w.active ? `● ${w.label}` : w.label;
      if (node.textContent !== text) node.textContent = text;
      node.title = `Пиковое окно: ${w.label} (${disp.abbr}) · МСК: ${w.mskLabel}`;
    }

    // Шкала суток в выбранном поясе.
    const segKey = `${disp.segments.map((s) => `${s.start.toFixed(4)}-${s.end.toFixed(4)}-${s.active ? 1 : 0}`).join('|')}#${disp.todayActive ? 1 : 0}`;
    if (segKey !== segsSig) {
      segsSig = segKey;
      renderSegments(disp.segments, disp.todayActive);
    }
    const frac = Math.min(0.995, Math.max(0.005, disp.markerFraction));
    el('tlMarker').style.left = `${(frac * 100).toFixed(3)}%`;

    el('footerNote').textContent = st.disabled
      ? 'Расписание отключено — задайте окна и дни'
      : S.footerNote(cfg);
  }

  async function init() {
    const initial = await api.getState();
    if (!initial) return;
    balance = initial.balance || { status: 'no_key' };
    applyConfig(initial.config);

    api.onConfigChanged((next) => applyConfig(next));
    api.onBalanceState((next) => {
      balance = next || { status: 'no_key' };
      renderBalance();
    });

    if (typeof ResizeObserver === 'function') {
      const ro = new ResizeObserver(() => reportHeight());
      ro.observe(el('card'));
    }
    if (document.fonts && document.fonts.ready) {
      document.fonts.ready.then(() => reportHeight());
    }
    window.addEventListener('resize', () => reportHeight());
    el('gearButton').addEventListener('click', (event) => {
      event.stopPropagation();
      api.openSettings();
    });
    window.addEventListener('contextmenu', (event) => {
      event.preventDefault();
      api.showContextMenu();
    });
    window.setInterval(() => refresh(false), 250);
  }

  init().catch((err) => {
    console.error('[widget] Ошибка инициализации:', err);
  });
})();
