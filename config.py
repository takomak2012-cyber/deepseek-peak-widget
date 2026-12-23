"""Загрузка, проверка и сохранение настроек виджета DeepSeek."""
from __future__ import annotations

import json
import os
import tempfile
from pathlib import Path
from typing import Any

import logic

APP_ID = "deepseek-peak-widget"
APP_VERSION = "1.0.1"
APP_WEBSITE = "https://takomak2012-cyber.github.io/"
CONFIG_DIR = Path(os.environ.get("XDG_CONFIG_HOME", Path.home() / ".config")) / APP_ID
CONFIG_PATH = CONFIG_DIR / "config.json"

THEMES = [
    ("aurora", "Aurora · фиолетовая"),
    ("midnight", "Midnight · синяя"),
    ("sunset", "Sunset · закатная"),
    ("forest", "Forest · изумрудная"),
    ("frost", "Frost · светлая"),
]
THEME_KEYS = [k for k, _ in THEMES]

SCALES = [
    ("compact", "Компактный"),
    ("normal", "Обычный"),
    ("large", "Крупный"),
]
SCALE_KEYS = [k for k, _ in SCALES]

POSITIONS = [
    ("top-right", "Сверху справа"),
    ("top-left", "Сверху слева"),
    ("bottom-right", "Снизу справа"),
    ("bottom-left", "Снизу слева"),
    ("free", "Свободное перемещение"),
]
POSITION_KEYS = [k for k, _ in POSITIONS]

DEFAULTS: dict[str, Any] = {
    "version": 1,
    "theme": "aurora",
    "position": "top-right",
    "custom_x": None,
    "custom_y": None,
    "margin": 24,
    "scale": "normal",
    "opacity": 100,
    "always_on_top": False,
    "show_seconds": True,
    "show_timeline": True,
    "timezone": logic.DEFAULT_TIMEZONE,
    "show_balance": False,
    "api_key": "",
    "balance_refresh_min": 5,
    "windows": list(logic.DEFAULT_WINDOWS),
    "days": list(logic.DEFAULT_DAYS),
    "honor_cn_holidays": True,
}

DEEPSEEK_SCHEDULE = {
    "windows": list(logic.DEFAULT_WINDOWS),
    "days": list(logic.DEFAULT_DAYS),
    "honor_cn_holidays": True,
}


def config_path() -> Path:
    override = os.environ.get("DEEPSEEK_WIDGET_CONFIG")
    return Path(override).expanduser() if override else CONFIG_PATH


def _clamp_int(value: Any, default: int, lo: int, hi: int) -> int:
    try:
        ivalue = int(value)
    except (TypeError, ValueError):
        return default
    return max(lo, min(hi, ivalue))


def normalize_config(raw: Any) -> dict[str, Any]:
    """Приводит произвольный словарь к валидной конфигурации.

    Ошибки в расписании заменяются значениями DeepSeek по умолчанию,
    чтобы виджет всегда запускался.
    """
    cfg = dict(DEFAULTS)
    if not isinstance(raw, dict):
        return cfg

    theme = raw.get("theme", cfg["theme"])
    cfg["theme"] = theme if theme in THEME_KEYS else cfg["theme"]

    scale = raw.get("scale", cfg["scale"])
    cfg["scale"] = scale if scale in SCALE_KEYS else cfg["scale"]

    position = raw.get("position", cfg["position"])
    cfg["position"] = position if position in POSITION_KEYS else cfg["position"]

    cfg["margin"] = _clamp_int(raw.get("margin", cfg["margin"]), cfg["margin"], 8, 96)
    cfg["opacity"] = _clamp_int(raw.get("opacity", cfg["opacity"]), cfg["opacity"], 45, 100)
    cfg["show_seconds"] = bool(raw.get("show_seconds", cfg["show_seconds"]))
    cfg["show_timeline"] = bool(raw.get("show_timeline", cfg["show_timeline"]))
    cfg["honor_cn_holidays"] = bool(raw.get("honor_cn_holidays", cfg["honor_cn_holidays"]))
    cfg["always_on_top"] = bool(raw.get("always_on_top", cfg["always_on_top"]))
    cfg["show_balance"] = bool(raw.get("show_balance", cfg["show_balance"]))
    cfg["timezone"] = logic.normalize_timezone(raw.get("timezone", cfg["timezone"]))
    api_key = raw.get("api_key", cfg["api_key"])
    cfg["api_key"] = api_key.strip() if isinstance(api_key, str) else ""
    cfg["balance_refresh_min"] = _clamp_int(
        raw.get("balance_refresh_min", cfg["balance_refresh_min"]),
        cfg["balance_refresh_min"],
        1,
        120,
    )
    for key in ("custom_x", "custom_y"):
        raw_value = raw.get(key)
        if isinstance(raw_value, bool) or raw_value is None:
            cfg[key] = None
            continue
        try:
            ivalue = int(raw_value)
        except (TypeError, ValueError):
            cfg[key] = None
        else:
            cfg[key] = ivalue if -20000 <= ivalue <= 20000 else None

    windows_raw = raw.get("windows", cfg["windows"])
    try:
        parsed = logic.parse_windows(windows_raw)
        cfg["windows"] = [w.label.replace("–", "-") for w in parsed] if parsed else []
    except (ValueError, TypeError):
        cfg["windows"] = list(DEFAULTS["windows"])

    cfg["days"] = logic.normalize_days(raw.get("days", cfg["days"]))
    cfg["version"] = 1
    return cfg


def load_config(path: Path | None = None) -> dict[str, Any]:
    file_path = path or config_path()
    try:
        with file_path.open("r", encoding="utf-8") as fh:
            raw = json.load(fh)
    except (OSError, ValueError):
        raw = {}
    return normalize_config(raw)


def save_config(cfg: dict[str, Any], path: Path | None = None) -> dict[str, Any]:
    file_path = path or config_path()
    normalized = normalize_config(cfg)
    file_path.parent.mkdir(parents=True, exist_ok=True)
    fd, tmp_name = tempfile.mkstemp(prefix=".config-", suffix=".json", dir=str(file_path.parent))
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as fh:
            json.dump(normalized, fh, ensure_ascii=False, indent=2)
            fh.write("\n")
            fh.flush()
            os.fsync(fh.fileno())
        os.replace(tmp_name, file_path)
    except Exception:
        try:
            os.unlink(tmp_name)
        except OSError:
            pass
        raise
    return normalized


def update_config(path: Path | None = None, **changes: Any) -> dict[str, Any]:
    cfg = load_config(path)
    cfg.update(changes)
    return save_config(cfg, path)


if __name__ == "__main__":
    # Небольшая утилита для проверки из командной строки.
    import argparse

    parser = argparse.ArgumentParser(description="Настройки виджета DeepSeek")
    parser.add_argument("--show", action="store_true", help="показать текущие настройки")
    parser.add_argument("--reset", action="store_true", help="сбросить настройки")
    args = parser.parse_args()
    if args.reset:
        save_config(DEFAULTS)
        print("Настройки сброшены:", config_path())
    if args.show or not args.reset:
        print(json.dumps(load_config(), ensure_ascii=False, indent=2))
