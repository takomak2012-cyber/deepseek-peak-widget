'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const B = require('../src/balance.js');

test('formatBalance: состояния строки баланса', () => {
  assert.equal(B.formatBalance({ status: 'no_key' }).text, 'Баланс: укажите API-ключ');
  assert.equal(B.formatBalance(null).text, 'Баланс: укажите API-ключ');
  assert.equal(B.formatBalance({ status: 'loading' }).text, 'Баланс: загрузка…');
  assert.equal(B.formatBalance({ status: 'error' }).text, 'Баланс: нет связи');
  assert.equal(B.formatBalance({ status: 'unauthorized' }).text, 'Баланс: неверный API-ключ');
});

test('formatBalance: успешный ответ в ¥ и $', () => {
  const r = B.formatBalance({
    status: 'ok',
    is_available: true,
    balance_infos: [{ currency: 'CNY', total_balance: '12.34' }],
  });
  assert.equal(r.text, 'Баланс DeepSeek · ¥ 12.34');
  assert.equal(r.tone, 'normal');

  const both = B.formatBalance({
    status: 'ok',
    is_available: true,
    balance_infos: [
      { currency: 'CNY', total_balance: '12.3' },
      { currency: 'USD', total_balance: '5' },
    ],
  });
  assert.equal(both.text, 'Баланс DeepSeek · ¥ 12.30 · $ 5.00');

  const other = B.formatBalance({
    status: 'ok',
    is_available: true,
    balance_infos: [{ currency: 'EUR', total_balance: '7.5' }],
  });
  assert.equal(other.text, 'Баланс DeepSeek · EUR 7.50');
});

test('formatBalance: is_available=false и пустой список', () => {
  const r = B.formatBalance({
    status: 'ok',
    is_available: false,
    balance_infos: [{ currency: 'CNY', total_balance: '0.00' }],
  });
  assert.equal(r.text, 'Баланс DeepSeek · ¥ 0.00 · недостаточно средств');
  assert.equal(r.tone, 'warn');
  const empty = B.formatBalance({ status: 'ok', is_available: true, balance_infos: [] });
  assert.equal(empty.text, 'Баланс DeepSeek · нет данных');
});

test('parseBalanceResponse: успешный разбор', () => {
  const body = JSON.stringify({
    is_available: true,
    balance_infos: [
      { currency: 'CNY', total_balance: '110.00', granted_balance: '10.00', topped_up_balance: '100.00' },
    ],
  });
  const r = B.parseBalanceResponse(200, body);
  assert.deepEqual(r, { ok: true, is_available: true, balance_infos: [{ currency: 'CNY', total_balance: '110.00' }] });
});

test('parseBalanceResponse: ошибки', () => {
  assert.deepEqual(B.parseBalanceResponse(401, '{}'), { ok: false, code: 'unauthorized' });
  assert.deepEqual(B.parseBalanceResponse(403, '{}'), { ok: false, code: 'unauthorized' });
  assert.deepEqual(B.parseBalanceResponse(500, 'oops'), { ok: false, code: 'http_error', status: 500 });
  assert.deepEqual(B.parseBalanceResponse(200, 'not json'), { ok: false, code: 'bad_response' });
  assert.deepEqual(B.parseBalanceResponse(200, '{"is_available":true}'), { ok: false, code: 'bad_response' });
  assert.deepEqual(B.parseBalanceResponse(200, '[]'), { ok: false, code: 'bad_response' });
});
