"""Получение и кэширование баланса DeepSeek API.

Использует официальный эндпоинт:
    GET https://api.deepseek.com/user/balance
    Authorization: Bearer <API key>

Ключ никогда не записывается в кэш и не попадает в сообщения об ошибках.
"""
from __future__ import annotations

import hashlib
import json
import os
import socket
import tempfile
import urllib.error
import urllib.request
from dataclasses import dataclass, asdict
from datetime import datetime, timezone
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

    def display(self) -> str:
        if self.status == "ok":
            return f"Баланс DeepSeek: {self.text}"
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


def parse_balance_response(data: Any) -> tuple[str, bool]:
    """Разбирает ответ /user/balance и возвращает (текст, is_available)."""
    if not isinstance(data, dict):
        raise ValueError("Некорректный ответ API")
    infos = data.get("balance_infos")
    if not isinstance(infos, list):
        raise ValueError("В ответе нет balance_infos")
    parts: list[str] = []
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
    if not parts:
        raise ValueError("В ответе нет данных о балансе")
    available = bool(data.get("is_available", True))
    return " · ".join(parts), available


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
        text, available = parse_balance_response(data)
        return BalanceResult(
            ok=True,
            status="ok",
            text=text,
            is_available=available,
            fetched_at=now,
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
        )
    except (TypeError, ValueError):
        return None


def no_key_result() -> BalanceResult:
    return BalanceResult(ok=False, status="no_key", error="API-ключ не указан")
