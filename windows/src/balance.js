/*
 * DeepSeek Peak Widget — форматирование и разбор ответа баланса DeepSeek.
 * Чистый модуль без сетевых вызовов (сеть — в balance-fetch.js, main-процесс).
 * Работает в Node.js (require) и в браузере (window.DeepSeekBalance).
 */
'use strict';

(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) {
    module.exports = api;
  } else {
    root.DeepSeekBalance = api;
  }
})(typeof globalThis !== 'undefined' ? globalThis : this, function () {
  const CURRENCY_SYMBOLS = { CNY: '¥', USD: '$' };

  // Состояния строки баланса:
  //   no_key       — ключ не задан или показ выключен
  //   loading      — идёт запрос
  //   ok           — успешный ответ (is_available, balance_infos)
  //   error        — нет связи / сервер недоступен / некорректный ответ
  //   unauthorized — 401/403 (неверный API-ключ)

  function formatAmount(value) {
    const raw = value === null || value === undefined ? '' : String(value).trim();
    if (raw !== '' && Number.isFinite(Number(raw))) {
      return Number(raw).toFixed(2);
    }
    return raw || '0.00';
  }

  function formatMoney(info) {
    const currency = String((info && info.currency) || '').trim().toUpperCase();
    const amount = formatAmount(info && info.total_balance);
    const symbol = CURRENCY_SYMBOLS[currency];
    if (symbol) return `${symbol} ${amount}`;
    return currency ? `${currency} ${amount}` : amount;
  }

  /**
   * Преобразует состояние баланса в строку и тон для виджета.
   * Возвращает { text, tone }, tone: 'muted' | 'normal' | 'warn' | 'error'.
   */
  function formatBalance(state) {
    const st = state || { status: 'no_key' };
    switch (st.status) {
      case 'no_key':
        return { text: 'Баланс: укажите API-ключ', tone: 'muted' };
      case 'loading':
        return { text: 'Баланс: загрузка…', tone: 'muted' };
      case 'unauthorized':
        return { text: 'Баланс: неверный API-ключ', tone: 'error' };
      case 'error':
        return { text: 'Баланс: нет связи', tone: 'error' };
      case 'ok': {
        const infos = Array.isArray(st.balance_infos) ? st.balance_infos : [];
        const amounts = infos.map(formatMoney).filter(Boolean);
        let text = `Баланс DeepSeek · ${amounts.length ? amounts.join(' · ') : 'нет данных'}`;
        let tone = 'normal';
        if (st.is_available === false) {
          text += ' · недостаточно средств';
          tone = 'warn';
        }
        return { text, tone };
      }
      default:
        return { text: 'Баланс: укажите API-ключ', tone: 'muted' };
    }
  }

  /** Разбор JSON-тела ответа /user/balance (без учёта HTTP-статуса). */
  function parseBalancePayload(json) {
    if (!json || typeof json !== 'object' || Array.isArray(json)) {
      return { ok: false, code: 'bad_response' };
    }
    if (!Array.isArray(json.balance_infos)) {
      return { ok: false, code: 'bad_response' };
    }
    const infos = [];
    for (const item of json.balance_infos) {
      if (!item || typeof item !== 'object') continue;
      infos.push({
        currency: String(item.currency === undefined || item.currency === null ? '' : item.currency),
        total_balance: String(
          item.total_balance === undefined || item.total_balance === null ? '' : item.total_balance
        ),
      });
    }
    return {
      ok: true,
      is_available: Boolean(json.is_available),
      balance_infos: infos,
    };
  }

  /** Разбор ответа с учётом HTTP-статуса. */
  function parseBalanceResponse(statusCode, bodyText) {
    if (statusCode === 401 || statusCode === 403) {
      return { ok: false, code: 'unauthorized' };
    }
    if (!(statusCode >= 200 && statusCode < 300)) {
      return { ok: false, code: 'http_error', status: statusCode };
    }
    let json;
    try {
      json = JSON.parse(String(bodyText || ''));
    } catch (err) {
      return { ok: false, code: 'bad_response' };
    }
    return parseBalancePayload(json);
  }

  return {
    CURRENCY_SYMBOLS,
    formatAmount,
    formatMoney,
    formatBalance,
    parseBalancePayload,
    parseBalanceResponse,
  };
});
