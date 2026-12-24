"""Получение и кэширование баланса DeepSeek API.

Использует официальный эндпоинт:
    GET https://api.deepseek.com/user/balance
    Authorization: Bearer <API key>

Ключ никогда не записывается в кэш и не попадает в сообщения об ошибках.
"""
from __future__ import annotations

import hashlib
import json
import math
import os
import socket
import tempfile
import urllib.error
import urllib.request
from dataclasses import dataclass, asdict, field
from datetime import date, datetime, timedelta, timezone
from pathlib import Path
from typing import Any

API_URL = "https://api.deepseek.com/user/balance"

CACHE_DIR = Path(os.environ.get("XDG_CACHE_HOME", Path.home() / ".cache")) / "deepseek-peak-widget"
CACHE_PATH = CACHE_DIR / "balance.json"

CURRENCY_SYMBOLS = {
    "CNY": "¥",
    "USD": "$",
    "EUR": "€",
    "RUB": "₽",
}


@dataclass
class BalanceResult:
    ok: bool
    status: str  # ok | no_key | error
    text: str = ""  # например, "¥ 12.34"
    error: str = ""
    is_available: bool = True
    fetched_at: float = 0.0
    balances: dict[str, float] = field(default_factory=dict)
    daily_date: str = ""
    daily_baseline: dict[str, float] = field(default_factory=dict)
    last_date: str = ""
    last_balances: dict[str, float] = field(default_factory=dict)

    def daily_change_text(self, today: date | None = None) -> str | None:
        """Изменение баланса за текущие сутки (None — дневных данных ещё нет)."""
        if not self.daily_date:
            return None
        today_str = today.isoformat() if today is not None else local_day()
        if self.daily_date != today_str:
            return "0.00"
        return format_daily_change(self.balances, self.daily_baseline)

    def display(self, today: date | None = None) -> str:
        if self.status == "ok":
            text = f"Баланс DeepSeek: {self.text}"
            delta = self.daily_change_text(today)
            if delta is not None:
                text += f" · за сутки {delta}"
            return text
        if self.status == "no_key":
            return "Баланс DeepSeek: укажите API-ключ"
        return "Баланс DeepSeek: нет связи"


def key_fingerprint(api_key: str) -> str:
    """Короткий хэш ключа для привязки кэша к ключу (сам ключ не хранится)."""
    return hashlib.sha256((api_key or "").encode("utf-8")).hexdigest()[:16]


def _format_amount(value: Any) -> str:
    try:
        number = float(str(value).strip())
    except (TypeError, ValueError):
        return str(value).strip()
    return f"{number:.2f}"


def _parse_amount(value: Any) -> float | None:
    try:
        number = float(str(value).strip())
    except (TypeError, ValueError):
        return None
    return number if math.isfinite(number) else None


def parse_balance_data(data: Any) -> tuple[str, bool, dict[str, float]]:
    """Разбирает ответ /user/balance: (текст, is_available, суммы по валютам)."""
    if not isinstance(data, dict):
        raise ValueError("Некорректный ответ API")
    infos = data.get("balance_infos")
    if not isinstance(infos, list):
        raise ValueError("В ответе нет balance_infos")
    parts: list[str] = []
    balances: dict[str, float] = {}
    for info in infos:
        if not isinstance(info, dict):
            continue
        currency = str(info.get("currency", "")).upper().strip()
        total = info.get("total_balance")
        if total is None:
            continue
        symbol = CURRENCY_SYMBOLS.get(currency, currency or "")
        amount = _format_amount(total)
        parts.append(f"{symbol} {amount}".strip())
        parsed = _parse_amount(total)
        if parsed is not None:
            balances[currency] = parsed
    if not parts:
        raise ValueError("В ответе нет данных о балансе")
    available = bool(data.get("is_available", True))
    return " · ".join(parts), available, balances


def parse_balance_response(data: Any) -> tuple[str, bool]:
    """Разбирает ответ /user/balance и возвращает (текст, is_available)."""
    text, available, _balances = parse_balance_data(data)
    return text, available


def _currency_money(currency: str, amount: float) -> str:
    symbol = CURRENCY_SYMBOLS.get(currency, currency or "")
    formatted = f"{abs(amount):.2f}"
    return f"{symbol} {formatted}".strip() if symbol else formatted


def format_daily_change(
    balances: dict[str, float], baseline: dict[str, float]
) -> str:
    """Форматирует изменение за сутки: '+¥ 1.00, −$ 0.50' или '0.00'."""
    parts: list[str] = []
    for currency, current in balances.items():
        base = baseline.get(currency, current)
        delta = round(current - base, 2)
        if abs(delta) < 0.005:
            continue
        sign = "+" if delta > 0 else "−"
        parts.append(f"{sign}{_currency_money(currency, delta)}")
    return ", ".join(parts) if parts else "0.00"


def _float_map(value: Any) -> dict[str, float]:
    if not isinstance(value, dict):
        return {}
    result: dict[str, float] = {}
    for key, raw in value.items():
        parsed = _parse_amount(raw)
        if parsed is not None:
            result[str(key).upper().strip()] = parsed
    return result


def local_day(now: datetime | None = None) -> str:
    """Локальная дата в формате YYYY-MM-DD."""
    moment = now or datetime.now().astimezone()
    if moment.tzinfo is None:
        moment = moment.astimezone()
    return moment.date().isoformat()


def _load_cache_for_key(api_key: str) -> dict[str, Any] | None:
    data = load_cache()
    if not data or not (api_key or "").strip():
        return None
    if data.get("key_fingerprint") != key_fingerprint(api_key):
        return None
    return data


def apply_daily_change(
    result: BalanceResult, api_key: str, now: datetime | None = None
) -> BalanceResult:
    """Вычисляет дневную базовую сумму и изменение за текущие сутки.

    База хранится в результате (и затем в кэше) и не сбрасывается при ошибках.
    """
    if not result.ok or not result.balances:
        return result
    today = local_day(now)
    yesterday = (date.fromisoformat(today) - timedelta(days=1)).isoformat()
    prev = _load_cache_for_key(api_key)
    prev_day = str(prev.get("daily_date", "") or "") if prev else ""
    prev_baseline = _float_map(prev.get("daily_baseline")) if prev else {}
    prev_last_date = str(prev.get("last_date", "") or "") if prev else ""
    prev_last = _float_map(prev.get("last_balances")) if prev else {}

    baseline: dict[str, float] = {}
    for currency, current in result.balances.items():
        base: float | None = None
        if prev_day == today and currency in prev_baseline:
            base = prev_baseline[currency]
        elif prev_day != today and prev_last_date == yesterday and currency in prev_last:
            base = prev_last[currency]
        baseline[currency] = current if base is None else base

    result.daily_date = today
    result.daily_baseline = baseline
    result.last_date = today
    result.last_balances = dict(result.balances)
    return result


def fetch_balance(api_key: str, timeout: float = 10.0, url: str = API_URL) -> BalanceResult:
    """Запрашивает баланс. Сетевые ошибки возвращаются как status='error'."""
    key = (api_key or "").strip()
    if not key:
        return BalanceResult(ok=False, status="no_key", error="API-ключ не указан")
    request = urllib.request.Request(
        url,
        headers={
            "Authorization": f"Bearer {key}",
            "Accept": "application/json",
            "User-Agent": "DeepSeekPeakWidget/1.0",
        },
        method="GET",
    )
    now = datetime.now(timezone.utc).timestamp()
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            raw = response.read(256 * 1024)
        data = json.loads(raw.decode("utf-8"))
        text, available, balances = parse_balance_data(data)
        return BalanceResult(
            ok=True,
            status="ok",
            text=text,
            is_available=available,
            fetched_at=now,
            balances=balances,
        )
    except urllib.error.HTTPError as exc:
        if exc.code in (401, 403):
            message = "Неверный API-ключ"
        elif exc.code == 429:
            message = "Слишком много запросов"
        else:
            message = f"Ошибка API (HTTP {exc.code})"
        return BalanceResult(ok=False, status="error", error=message, fetched_at=now)
    except (socket.timeout, TimeoutError):
        return BalanceResult(ok=False, status="error", error="Превышено время ожидания", fetched_at=now)
    except urllib.error.URLError as exc:
        reason = getattr(exc, "reason", "")
        return BalanceResult(ok=False, status="error", error=f"Нет связи с API: {reason}", fetched_at=now)
    except (ValueError, json.JSONDecodeError) as exc:
        return BalanceResult(ok=False, status="error", error=f"Некорректный ответ API: {exc}", fetched_at=now)
    except OSError as exc:
        return BalanceResult(ok=False, status="error", error=f"Сетевая ошибка: {exc}", fetched_at=now)


def cache_path() -> Path:
    override = os.environ.get("DEEPSEEK_WIDGET_BALANCE_CACHE")
    return Path(override).expanduser() if override else CACHE_PATH


def load_cache() -> dict[str, Any] | None:
    path = cache_path()
    try:
        with path.open("r", encoding="utf-8") as fh:
            data = json.load(fh)
        return data if isinstance(data, dict) else None
    except (OSError, ValueError):
        return None


def save_cache(result: BalanceResult, api_key: str, path: Path | None = None) -> None:
    file_path = path or cache_path()
    payload = asdict(result)
    payload["key_fingerprint"] = key_fingerprint(api_key)
    if not result.ok:
        old = _load_cache_for_key(api_key)
        if old:
            for key in ("balances", "daily_date", "daily_baseline", "last_date", "last_balances"):
                if not payload.get(key) and old.get(key) is not None:
                    payload[key] = old.get(key)
    try:
        file_path.parent.mkdir(parents=True, exist_ok=True)
        fd, tmp = tempfile.mkstemp(prefix=".balance-", suffix=".json", dir=str(file_path.parent))
        try:
            with os.fdopen(fd, "w", encoding="utf-8") as fh:
                json.dump(payload, fh, ensure_ascii=False, indent=2)
            os.chmod(tmp, 0o600)
            os.replace(tmp, file_path)
        except Exception:
            try:
                os.unlink(tmp)
            except OSError:
                pass
            raise
    except OSError:
        pass


def load_cached_result(api_key: str) -> BalanceResult | None:
    """Возвращает кэш, только если он относится к текущему ключу."""
    data = load_cache()
    if not data or not (api_key or "").strip():
        return None
    if data.get("key_fingerprint") != key_fingerprint(api_key):
        return None
    try:
        return BalanceResult(
            ok=bool(data.get("ok", False)),
            status=str(data.get("status", "error")),
            text=str(data.get("text", "")),
            error=str(data.get("error", "")),
            is_available=bool(data.get("is_available", True)),
            fetched_at=float(data.get("fetched_at", 0.0)),
            balances=_float_map(data.get("balances")),
            daily_date=str(data.get("daily_date", "") or ""),
            daily_baseline=_float_map(data.get("daily_baseline")),
            last_date=str(data.get("last_date", "") or ""),
            last_balances=_float_map(data.get("last_balances")),
        )
    except (TypeError, ValueError):
        return None


def no_key_result() -> BalanceResult:
    return BalanceResult(ok=False, status="no_key", error="API-ключ не указан")
