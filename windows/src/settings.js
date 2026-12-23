/* DeepSeek Peak Widget — renderer окна настроек. */
'use strict';

(function () {
  const S = window.DeepSeekSchedule;
  const T = window.DeepSeekTime;
  const B = window.DeepSeekBalance;
  const api = window.widgetApi;
  const el = (id) => document.getElementById(id);

  const DAY_LABELS = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'];
  const CUSTOM_TZ = '__custom__';
  const RESET_HINT = 'Вернуть все параметры к значениям по умолчанию';
  const INTERVAL_LABELS = { 1: 'Каждую минуту', 5: 'Каждые 5 минут', 10: 'Каждые 10 минут', 15: 'Каждые 15 минут', 30: 'Каждые 30 минут', 60: 'Каждый час' };

  let cfg = null;
  let balance = { status: 'no_key' };
  let zones = [];
  let lastRenderedTz = '';
  let opacityTimer = null;
  let resetArmed = false;
  let resetArmTimer = null;

  function setOptions(select, items) {
    select.textContent = '';
    for (const item of items) {
      const opt = document.createElement('option');
      opt.value = String(item.value);
      opt.textContent = item.label;
      select.appendChild(opt);
    }
  }

  function ensureOption(select, value, label) {
    const exists = Array.from(select.options).some((o) => o.value === String(value));
    if (!exists) {
      const opt = document.createElement('option');
      opt.value = String(value);
      opt.textContent = label;
      select.appendChild(opt);
    }
  }

  function showTzError(message) {
    const err = el('customTzError');
    err.textContent = message;
    err.hidden = !message;
    el('customTz').classList.toggle('invalid', Boolean(message));
  }

  function showWindowsError(message) {
    const err = el('windowsError');
    err.textContent = message || '';
    err.hidden = !message;
    el('windows').classList.toggle('invalid', Boolean(message));
  }

  function buildDays() {
    const box = el('days');
    box.textContent = '';
    DAY_LABELS.forEach((label, idx) => {
      const wrap = document.createElement('label');
      wrap.className = 'day-chip';
      const input = document.createElement('input');
      input.type = 'checkbox';
      input.dataset.day = String(idx);
      const span = document.createElement('span');
      span.textContent = label;
      wrap.appendChild(input);
      wrap.appendChild(span);
      input.addEventListener('change', () => {
        wrap.classList.toggle('checked', input.checked);
        const days = [];
        box.querySelectorAll('input[type="checkbox"]').forEach((cb) => {
          if (cb.checked) days.push(Number(cb.dataset.day));
        });
        days.sort((a, b) => a - b);
        sendPatch({ days }, { skipControls: true });
      });
      box.appendChild(wrap);
    });
  }

  async function sendPatch(patch, opts = {}) {
    const updated = await api.updateSettings(patch);
    if (!updated) return null;
    cfg = updated;
    if (!opts.skipControls) {
      applyConfigToControls(updated, { skipFocused: true });
    }
    updatePreview();
    return updated;
  }

  function applyConfigToControls(next, opts = {}) {
    if (!next) return;
    const force = Boolean(opts.force);
    const skipFocused = Boolean(opts.skipFocused);
    const active = document.activeElement;
    cfg = next;

    el('theme').value = next.theme;
    el('scale').value = next.scale;
    const range = el('opacity');
    if (force || active !== range) range.value = String(next.opacity);
    el('opacityValue').textContent = String(next.opacity);

    for (const key of ['show_seconds', 'show_timeline', 'always_on_top', 'autostart', 'show_balance', 'honor_cn_holidays']) {
      el(key).checked = Boolean(next[key]);
    }

    const keyInput = el('api_key');
    if (force || !(skipFocused && active === keyInput)) {
      if (document.activeElement !== keyInput) keyInput.value = next.api_key;
    }

    const intervalSel = el('balance_interval');
    ensureOption(intervalSel, next.balance_interval_min, INTERVAL_LABELS[next.balance_interval_min] || `${next.balance_interval_min} мин`);
    intervalSel.value = String(next.balance_interval_min);

    // Часовой пояс: популярный список + свой IANA-пояс.
    if (force || next.timezone !== lastRenderedTz) {
      lastRenderedTz = next.timezone;
      const isPopular = zones.some((z) => z.id === next.timezone);
      if (isPopular) {
        el('timezone').value = next.timezone;
        if (force || document.activeElement !== el('customTz')) el('customTz').value = '';
        showTzError('');
      } else {
        el('timezone').value = CUSTOM_TZ;
        el('customTz').value = next.timezone;
        showTzError('');
      }
    }

    const winInput = el('windows');
    if (force || !(skipFocused && active === winInput)) {
      if (document.activeElement !== winInput) {
        winInput.value = next.windows.join(', ');
        showWindowsError('');
      }
    }

    const box = el('days');
    box.querySelectorAll('input[type="checkbox"]').forEach((cb) => {
      const day = Number(cb.dataset.day);
      cb.checked = next.days.includes(day);
      cb.parentElement.classList.toggle('checked', cb.checked);
    });
  }

  function renderBalanceStatus(state) {
    const st = state || balance || { status: 'no_key' };
    const fmt = B.formatBalance(st);
    const target = el('balanceStatus');
    target.dataset.tone = fmt.tone;
    if (st.status === 'ok' && st.fetched_at && cfg) {
      const tz = cfg.timezone || 'Europe/Moscow';
      target.textContent = `${fmt.text} · обновлено ${T.formatClock(st.fetched_at, tz, true)} ${T.zoneAbbr(st.fetched_at, tz)}`;
    } else {
      target.textContent = fmt.text;
    }
  }

  function updatePreview() {
    if (!cfg) return;
    const box = el('tzPreview');
    const now = Date.now();
    let parsed;
    try {
      parsed = S.parseWindows(cfg.windows);
    } catch (err) {
      parsed = [];
    }
    let disp;
    try {
      const st = S.getState(now, cfg);
      disp = T.buildDisplay(st, now, cfg);
    } catch (err) {
      return;
    }
    const nowClock = T.formatClock(now, cfg.timezone, true);
    box.textContent = '';

    const line = document.createElement('div');
    const b = document.createElement('b');
    if (!disp.windows.length) {
      b.textContent = 'Пик: ';
      line.appendChild(b);
      line.appendChild(document.createTextNode('расписание отключено (окна не заданы)'));
    } else {
      const displayLabels = disp.windows.map((w) => w.label).join(', ');
      const mskLabels = parsed.map((w) => w.label).join(', ');
      if (disp.tz === 'Europe/Moscow') {
        b.textContent = 'Пик: ';
        line.appendChild(b);
        line.appendChild(document.createTextNode(`${displayLabels} МСК`));
      } else {
        b.textContent = `Пик (${disp.abbr}): `;
        line.appendChild(b);
        line.appendChild(document.createTextNode(`${displayLabels} · МСК: ${mskLabels}`));
      }
    }
    box.appendChild(line);
    const sub = document.createElement('span');
    sub.className = 'preview-sub';
    sub.textContent = `Сейчас: ${nowClock} ${disp.abbr} (${disp.offsetText}) · пояс: ${disp.tz}`;
    box.appendChild(sub);
    renderBalanceStatus(balance);
  }

  async function flushApiKey() {
    const input = el('api_key');
    const value = input.value.trim();
    if (input.value !== value) input.value = value;
    if (!cfg || value === cfg.api_key) return cfg;
    const updated = await sendPatch({ api_key: value });
    return updated || cfg;
  }

  async function applyCustomTimeZone() {
    const input = el('customTz');
    const raw = input.value.trim();
    if (!raw) {
      showTzError('Укажите IANA-пояс, например Europe/Lisbon или Asia/Tokyo');
      input.focus();
      return;
    }
    const canonical = T.canonicalTimeZone(raw);
    if (!canonical) {
      showTzError(`Неизвестный часовой пояс «${raw}». Пример: Europe/Berlin, Asia/Tokyo, UTC`);
      input.focus();
      return;
    }
    showTzError('');
    input.value = canonical;
    await sendPatch({ timezone: canonical });
    if (cfg) updatePreview();
  }

  function bindEvents() {
    el('theme').addEventListener('change', (e) => sendPatch({ theme: e.target.value }));
    el('scale').addEventListener('change', (e) => sendPatch({ scale: e.target.value }));

    el('opacity').addEventListener('input', (e) => {
      const value = Number(e.target.value);
      el('opacityValue').textContent = String(value);
      clearTimeout(opacityTimer);
      opacityTimer = setTimeout(() => sendPatch({ opacity: value }, { skipControls: true }), 60);
    });

    for (const key of ['show_seconds', 'show_timeline', 'always_on_top', 'autostart', 'show_balance', 'honor_cn_holidays']) {
      el(key).addEventListener('change', (e) => {
        sendPatch({ [key]: Boolean(e.target.checked) });
      });
    }

    el('api_key').addEventListener('change', () => { flushApiKey(); });
    el('api_key').addEventListener('keydown', (e) => {
      if (e.key === 'Enter') {
        e.preventDefault();
        el('api_key').blur();
      }
    });
    el('toggleKey').addEventListener('click', () => {
      const input = el('api_key');
      const show = input.type === 'password';
      input.type = show ? 'text' : 'password';
      el('toggleKey').textContent = show ? 'Скрыть' : 'Показать';
    });

    el('balance_interval').addEventListener('change', (e) => {
      sendPatch({ balance_interval_min: Number(e.target.value) });
    });

    el('checkBalance').addEventListener('click', async () => {
      const btn = el('checkBalance');
      btn.disabled = true;
      try {
        await flushApiKey();
        if (!cfg || !cfg.api_key) {
          balance = { status: 'no_key' };
          renderBalanceStatus(balance);
          return;
        }
        balance = { status: 'loading' };
        renderBalanceStatus(balance);
        const result = await api.checkBalance();
        if (result) {
          balance = result;
          renderBalanceStatus(result);
        }
      } finally {
        btn.disabled = false;
      }
    });

    el('timezone').addEventListener('change', async (e) => {
      const value = e.target.value;
      if (value === CUSTOM_TZ) {
        // Ждём ввода своего пояса в поле ниже.
        showTzError('');
        el('customTz').focus();
        return;
      }
      showTzError('');
      el('customTz').value = '';
      await sendPatch({ timezone: value });
      updatePreview();
    });

    el('applyCustomTz').addEventListener('click', () => { applyCustomTimeZone(); });
    el('customTz').addEventListener('keydown', (e) => {
      if (e.key === 'Enter') {
        e.preventDefault();
        applyCustomTimeZone();
      }
    });
    el('customTz').addEventListener('input', () => {
      if (!el('customTzError').hidden) showTzError('');
    });

    const winInput = el('windows');
    winInput.addEventListener('input', () => {
      let parsed;
      try {
        parsed = S.parseWindows(winInput.value);
      } catch (err) {
        showWindowsError(err.message || 'Неверный формат окон');
        return;
      }
      showWindowsError('');
      sendPatch({ windows: S.formatWindows(parsed) }, { skipControls: true });
    });
    winInput.addEventListener('blur', () => {
      if (!cfg) return;
      try {
        S.parseWindows(winInput.value);
        winInput.value = cfg.windows.join(', ');
        showWindowsError('');
      } catch (err) {
        showWindowsError(err.message || 'Неверный формат окон');
      }
    });

    el('resetPosition').addEventListener('click', async () => {
      const btn = el('resetPosition');
      await api.resetPosition();
      const original = 'Сбросить позицию';
      btn.textContent = 'Позиция сброшена';
      btn.disabled = true;
      setTimeout(() => {
        btn.textContent = original;
        btn.disabled = false;
      }, 1500);
    });

    el('resetSettings').addEventListener('click', async () => {
      const btn = el('resetSettings');
      const hint = el('resetHint');
      if (!resetArmed) {
        resetArmed = true;
        btn.textContent = 'Нажмите ещё раз для сброса';
        hint.textContent = 'Все настройки, позиция и API-ключ вернутся к значениям по умолчанию';
        clearTimeout(resetArmTimer);
        resetArmTimer = setTimeout(() => {
          resetArmed = false;
          btn.textContent = 'Сбросить настройки';
          hint.textContent = RESET_HINT;
        }, 3500);
        return;
      }
      clearTimeout(resetArmTimer);
      resetArmed = false;
      btn.textContent = 'Сбросить настройки';
      hint.textContent = RESET_HINT;
      const updated = await api.resetSettings();
      if (updated) {
        cfg = updated;
        el('api_key').value = '';
        applyConfigToControls(updated, { force: true });
        balance = { status: 'no_key' };
        renderBalanceStatus(balance);
        updatePreview();
      }
    });

    el('devLink').addEventListener('click', (e) => {
      e.preventDefault();
      api.openExternal(e.currentTarget.href);
    });
  }

  async function init() {
    const state = await api.getState();
    if (!state) return;
    cfg = state.config;
    balance = state.balance || { status: 'no_key' };
    zones = state.zones || [];
    const version = state.version || '1.0.1';

    el('versionHeader').textContent = version;
    el('versionInfo').textContent = version;
    el('versionFooter').textContent = version;
    document.title = `Настройки — DeepSeek Peak Widget ${version}`;
    el('configPath').textContent = state.configPath || '—';

    setOptions(el('theme'), (state.themes || []).map((t) => ({ value: t.id, label: t.label })));
    setOptions(el('scale'), (state.scales || []).map((s) => ({ value: s.id, label: s.label })));
    setOptions(el('balance_interval'), (state.balanceIntervals || [1, 5, 10, 15, 30, 60]).map((n) => ({
      value: n,
      label: INTERVAL_LABELS[n] || `${n} мин`,
    })));
    const tzOptions = zones.map((z) => ({ value: z.id, label: `${z.id} — ${z.city}` }));
    tzOptions.push({ value: CUSTOM_TZ, label: 'Свой IANA-пояс…' });
    setOptions(el('timezone'), tzOptions);

    buildDays();
    bindEvents();
    lastRenderedTz = '';
    applyConfigToControls(cfg, { force: true });
    updatePreview();
    renderBalanceStatus(balance);

    api.onConfigChanged((next) => {
      if (!next) return;
      const tzChanged = !cfg || next.timezone !== cfg.timezone;
      const keyChanged = !cfg || next.api_key !== cfg.api_key;
      cfg = next;
      applyConfigToControls(next, { skipFocused: !keyChanged && !tzChanged });
      if (tzChanged) renderBalanceStatus(balance);
      updatePreview();
    });
    api.onBalanceState((next) => {
      balance = next || { status: 'no_key' };
      renderBalanceStatus(balance);
      if (cfg) updatePreview();
    });

    window.setInterval(() => updatePreview(), 1000);
  }

  init().catch((err) => {
    console.error('[settings] Ошибка инициализации:', err);
  });
})();
