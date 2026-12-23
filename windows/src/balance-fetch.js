/*
 * DeepSeek Peak Widget — запрос баланса DeepSeek (только main-процесс).
 * GET https://api.deepseek.com/user/balance с Authorization: Bearer <key>.
 * Ключ не логируется и не возвращается в renderer.
 */
'use strict';

const https = require('https');
const B = require('./balance.js');

const BALANCE_URL = 'https://api.deepseek.com/user/balance';
const DEFAULT_TIMEOUT_MS = 12000;
const MAX_BODY_BYTES = 64 * 1024;

/**
 * Запрашивает баланс. Всегда возвращает объект (не бросает исключений):
 *   { ok: true, is_available, balance_infos }
 *   { ok: false, code: 'unauthorized' | 'http_error' | 'bad_response' | 'network' | 'timeout' }
 */
function fetchBalance(apiKey, options = {}) {
  const timeoutMs = Number(options.timeoutMs) > 0 ? Number(options.timeoutMs) : DEFAULT_TIMEOUT_MS;
  const key = typeof apiKey === 'string' ? apiKey.trim() : '';
  if (!key) return Promise.resolve({ ok: false, code: 'no_key' });

  return new Promise((resolve) => {
    let settled = false;
    let timedOut = false;
    const finish = (result) => {
      if (settled) return;
      settled = true;
      resolve(result);
    };

    let req;
    try {
      req = https.request(
        BALANCE_URL,
        {
          method: 'GET',
          headers: {
            Authorization: `Bearer ${key}`,
            Accept: 'application/json',
            'User-Agent': 'DeepSeekPeakWidget/1.0.1 (Windows)',
          },
          timeout: timeoutMs,
        },
        (res) => {
          const chunks = [];
          let total = 0;
          res.on('data', (chunk) => {
            total += chunk.length;
            if (total > MAX_BODY_BYTES) {
              req.destroy();
              finish({ ok: false, code: 'bad_response' });
              return;
            }
            chunks.push(chunk);
          });
          res.on('end', () => {
            const body = Buffer.concat(chunks).toString('utf8');
            finish(B.parseBalanceResponse(res.statusCode, body));
          });
          res.on('error', () => finish({ ok: false, code: 'network' }));
        }
      );
    } catch (err) {
      finish({ ok: false, code: 'network' });
      return;
    }

    req.on('timeout', () => {
      timedOut = true;
      req.destroy();
    });
    req.on('error', () => {
      finish({ ok: false, code: timedOut ? 'timeout' : 'network' });
    });
    req.end();
  });
}

module.exports = { fetchBalance, BALANCE_URL, DEFAULT_TIMEOUT_MS };
