"""Расчёт пиковых и непиковых окон DeepSeek API.

Пиковые часы DeepSeek (официально, api-docs.deepseek.com/quick_start/pricing):
    01:00–04:00 и 06:00–10:00 UTC, понедельник–пятница,
    кроме государственных праздников КНР.
    Выходные и праздники КНР — непиковое время весь день.

Перевод на московское время (UTC+3, без перехода на летнее время):
    04:00–07:00 и 09:00–13:00 МСК.

Алгоритм не зависит от системной часовой зоны: все вычисления идут
в фиксированных UTC+3 (Москва) и UTC+8 (Пекин, для праздников КНР).
"""
from __future__ import annotations

import calendar
import math
import re
from dataclasses import dataclass
from datetime import date, datetime, time, timedelta, timezone
from typing import Any, Iterable
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError

MSK = timezone(timedelta(hours=3), "MSK")
CST = timezone(timedelta(hours=8), "CST")

DEFAULT_TIMEZONE = "Europe/Moscow"

# Популярные часовые пояса для настроек (IANA-идентификатор, подпись).
# Расписание пиков задано по МСК; в выбранном поясе отображаются все времена.
TZ_OPTIONS: list[tuple[str, str]] = [
    ("Europe/Moscow", "Москва"),
    ("Europe/Kaliningrad", "Калининград"),
    ("Europe/Samara", "Самара"),
    ("Asia/Yekaterinburg", "Екатеринбург"),
    ("Asia/Omsk", "Омск"),
    ("Asia/Novosibirsk", "Новосибирск"),
    ("Asia/Krasnoyarsk", "Красноярск"),
    ("Asia/Irkutsk", "Иркутск"),
    ("Asia/Yakutsk", "Якутск"),
    ("Asia/Vladivostok", "Владивосток"),
    ("Asia/Magadan", "Магадан"),
    ("Asia/Kamchatka", "Камчатка"),
    ("Europe/Minsk", "Минск"),
    ("Europe/Kyiv", "Киев"),
    ("Europe/Berlin", "Берлин"),
    ("Europe/London", "Лондон"),
    ("Europe/Paris", "Париж"),
    ("Europe/Istanbul", "Стамбул"),
    ("Asia/Dubai", "Дубай"),
    ("Asia/Almaty", "Алматы"),
    ("Asia/Tashkent", "Ташкент"),
    ("Asia/Tbilisi", "Тбилиси"),
    ("Asia/Yerevan", "Ереван"),
    ("Asia/Shanghai", "Пекин"),
    ("Asia/Tokyo", "Токио"),
    ("Asia/Seoul", "Сеул"),
    ("Asia/Singapore", "Сингапур"),
    ("America/New_York", "Нью-Йорк"),
    ("America/Chicago", "Чикаго"),
    ("America/Denver", "Денвер"),
    ("America/Los_Angeles", "Лос-Анджелес"),
    ("America/Toronto", "Торонто"),
    ("America/Sao_Paulo", "Сан-Паулу"),
    ("Australia/Sydney", "Сидней"),
    ("UTC", "UTC"),
]
TZ_CITY = dict(TZ_OPTIONS)
TZ_KEYS = [name for name, _ in TZ_OPTIONS]

MINUTES_PER_DAY = 24 * 60

DEFAULT_WINDOWS = ["04:00-07:00", "09:00-13:00"]
DEFAULT_DAYS = [0, 1, 2, 3, 4]  # Пн–Пт (0 = понедельник)

WEEKDAY_SHORT = ["пн", "вт", "ср", "чт", "пт", "сб", "вс"]
WEEKDAY_CAP = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"]

# Государственные праздники КНР (нерабочие дни), постановления Госсовета КНР:
# 2026 — 国办发明电〔2025〕7号; 2027 — 国办发明电〔2026〕10号.
# В эти даты (по пекинскому времени) DeepSeek относит весь день к непиковым.
_HOLIDAY_RANGES = [
    # 2026
    ("2026-01-01", "2026-01-03"),  # Новый год
    ("2026-02-15", "2026-02-23"),  # Праздник весны
    ("2026-04-04", "2026-04-06"),  # Цинмин
    ("2026-05-01", "2026-05-05"),  # День труда
    ("2026-06-19", "2026-06-21"),  # Дуаньу
    ("2026-09-25", "2026-09-27"),  # Чжунцю
    ("2026-10-01", "2026-10-07"),  # Национальный день
    # 2027
    ("2027-01-01", "2027-01-03"),  # Новый год
    ("2027-02-05", "2027-02-13"),  # Праздник весны
    ("2027-04-03", "2027-04-05"),  # Цинмин
    ("2027-05-01", "2027-05-05"),  # День труда
    ("2027-06-09", "2027-06-09"),  # Дуаньу
    ("2027-09-15", "2027-09-15"),  # Чжунцю
    ("2027-10-01", "2027-10-07"),  # Национальный день
]


def _expand_ranges(ranges: Iterable[tuple[str, str]]) -> frozenset[str]:
    result: set[str] = set()
    for start_s, end_s in ranges:
        cur = date.fromisoformat(start_s)
        end = date.fromisoformat(end_s)
        while cur <= end:
            result.add(cur.isoformat())
            cur += timedelta(days=1)
    return frozenset(result)


CN_HOLIDAYS: frozenset[str] = _expand_ranges(_HOLIDAY_RANGES)

_WINDOW_RE = re.compile(
    r"^\s*(\d{1,2}):(\d{2})\s*[-–—]\s*(\d{1,2}):(\d{2})\s*$"
)


@dataclass(frozen=True)
class PeakWindow:
    """Пиковое окно внутри одних суток (в минутах от полуночи по МСК)."""

    start_min: int
    end_min: int

    @property
    def start_text(self) -> str:
        return format_minutes(self.start_min)

    @property
    def end_text(self) -> str:
        return format_minutes(self.end_min)

    @property
    def label(self) -> str:
        return f"{self.start_text}–{self.end_text}"


@dataclass(frozen=True)
class PeakInterval:
    start: datetime
    end: datetime
    window: PeakWindow

    def contains(self, moment: datetime) -> bool:
        return self.start <= moment < self.end


@dataclass(frozen=True)
class PeakState:
    """Состояние расписания в конкретный момент времени."""

    now_msk: datetime
    is_peak: bool
    disabled: bool
    remaining_seconds: int
    boundary: datetime | None
    current_window: PeakWindow | None
    current_interval: PeakInterval | None
    next_interval: PeakInterval | None
    today_has_peak: bool
    today_is_holiday: bool
    windows: tuple[PeakWindow, ...]
    days: tuple[int, ...]
    honor_cn_holidays: bool
    timezone: str = DEFAULT_TIMEZONE

    @property
    def boundary_msk(self) -> datetime | None:
        return self.boundary.astimezone(MSK) if self.boundary else None

    @property
    def boundary_local(self) -> datetime | None:
        return self.boundary.astimezone(get_zone(self.timezone)) if self.boundary else None

    @property
    def now_local(self) -> datetime:
        return self.now_msk.astimezone(get_zone(self.timezone))

    @property
    def boundary_time_text(self) -> str:
        b = self.boundary_local
        return format_minutes(b.hour * 60 + b.minute) if b else "--:--"

    @property
    def boundary_abbr(self) -> str:
        b = self.boundary_local
        if self.timezone == "Europe/Moscow":
            return "МСК"
        if self.timezone == "UTC":
            return "UTC"
        if b is None:
            return timezone_short(self.timezone)
        return b.tzname() or tz_offset_text(self.timezone, b)

    @property
    def detail_text(self) -> str:
        """Короткая подпись справа от заголовка обратного отсчёта."""
        b = self.boundary_local
        if b is None:
            return ""
        if self.is_peak:
            return f"до {format_minutes(b.hour * 60 + b.minute)} {self.boundary_abbr}"
        return (
            f"{relative_day_label(b.date(), self.now_local.date())}, "
            f"{format_minutes(b.hour * 60 + b.minute)} {self.boundary_abbr}"
        )


@dataclass(frozen=True)
class DisplayWindow:
    """Пиковое окно, пересчитанное в часовой пояс отображения."""

    window: PeakWindow
    start: datetime
    end: datetime
    label: str


def get_zone(tz_name: str | None) -> ZoneInfo:
    try:
        return ZoneInfo((tz_name or DEFAULT_TIMEZONE).strip() or DEFAULT_TIMEZONE)
    except (ZoneInfoNotFoundError, ValueError, KeyError):
        return ZoneInfo(DEFAULT_TIMEZONE)


def normalize_timezone(value: Any) -> str:
    if isinstance(value, str):
        name = value.strip()
        if name:
            try:
                ZoneInfo(name)
                return name
            except (ZoneInfoNotFoundError, ValueError, KeyError):
                pass
    return DEFAULT_TIMEZONE


def timezone_label(tz_name: str) -> str:
    return TZ_CITY.get(tz_name, tz_name)


def timezone_short(tz_name: str) -> str:
    if tz_name == "Europe/Moscow":
        return "МСК"
    if tz_name == "UTC":
        return "UTC"
    return TZ_CITY.get(tz_name, tz_name.replace("_", " ").split("/")[-1])


def tz_offset_text(tz_name: str, now: datetime | None = None) -> str:
    if now is None:
        now = datetime.now(timezone.utc)
    local = now.astimezone(get_zone(tz_name))
    offset = local.utcoffset() or timedelta(0)
    total = int(offset.total_seconds())
    sign = "+" if total >= 0 else "-"
    total = abs(total)
    return f"UTC{sign}{total // 3600:02d}:{(total % 3600) // 60:02d}"


def convert_windows_display(
    windows: Iterable[PeakWindow],
    tz_name: str,
    reference_msk_date: date | None = None,
) -> list[DisplayWindow]:
    """Пересчитывает окна МСК в пояс отображения для подписей/чипов."""
    if reference_msk_date is None:
        reference_msk_date = datetime.now(timezone.utc).astimezone(MSK).date()
    zone = get_zone(tz_name)
    midnight = datetime(
        reference_msk_date.year,
        reference_msk_date.month,
        reference_msk_date.day,
        tzinfo=MSK,
    )
    result: list[DisplayWindow] = []
    for window in windows:
        start = (midnight + timedelta(minutes=window.start_min)).astimezone(zone)
        end = (midnight + timedelta(minutes=window.end_min)).astimezone(zone)
        label = f"{start:%H:%M}–{end:%H:%M}"
        result.append(DisplayWindow(window, start, end, label))
    return result


def timeline_segments_display(
    windows: Iterable[PeakWindow],
    tz_name: str,
    local_date: date,
) -> list[tuple[float, float, PeakWindow]]:
    """Сегменты пиковых окон на шкале суток выбранного пояса (минуты 0..1440)."""
    zone = get_zone(tz_name)
    day_start = datetime.combine(local_date, time.min, tzinfo=zone)
    next_date = local_date + timedelta(days=1)
    day_end = datetime.combine(next_date, time.min, tzinfo=zone)
    raw: list[tuple[float, float, PeakWindow]] = []

    for delta in (-1, 0, 1):
        msk_day = local_date + timedelta(days=delta)
        midnight = datetime(msk_day.year, msk_day.month, msk_day.day, tzinfo=MSK)
        for window in windows:
            start = (midnight + timedelta(minutes=window.start_min)).astimezone(zone)
            end = (midnight + timedelta(minutes=window.end_min)).astimezone(zone)
            ov_start = max(start, day_start)
            ov_end = min(end, day_end)
            if ov_start >= ov_end:
                continue
            if ov_start <= day_start:
                start_min = 0.0
            else:
                start_min = (
                    ov_start.hour * 60 + ov_start.minute
                    + ov_start.second / 60.0 + ov_start.microsecond / 60e6
                )
            if ov_end >= day_end:
                end_min = 1440.0
            else:
                end_min = (
                    ov_end.hour * 60 + ov_end.minute
                    + ov_end.second / 60.0 + ov_end.microsecond / 60e6
                )
            if end_min > start_min:
                raw.append((start_min, end_min, window))

    raw.sort(key=lambda s: (s[0], s[1]))
    # Склеиваем соседние части одного окна (например, на границе суток/поясов)
    merged: list[tuple[float, float, PeakWindow]] = []
    for start_min, end_min, window in raw:
        if (
            merged
            and merged[-1][2].label == window.label
            and abs(merged[-1][1] - start_min) < 0.01
        ):
            prev = merged[-1]
            merged[-1] = (prev[0], end_min, prev[2])
        else:
            merged.append((start_min, end_min, window))
    return merged


def format_minutes(minutes: int) -> str:
    minutes = max(0, int(minutes))
    return f"{minutes // 60:02d}:{minutes % 60:02d}"


def parse_window(text: str) -> PeakWindow:
    """Разбирает строку вида '04:00-07:00' в PeakWindow."""
    if not isinstance(text, str):
        raise ValueError("Окно должно быть строкой вида ЧЧ:ММ–ЧЧ:ММ")
    match = _WINDOW_RE.match(text)
    if not match:
        raise ValueError(f"Неверный формат окна: «{text}». Нужно ЧЧ:ММ–ЧЧ:ММ")
    sh, sm, eh, em = (int(g) for g in match.groups())
    if not (0 <= sh <= 23 and 0 <= sm <= 59):
        raise ValueError(f"Неверное время начала: «{text}»")
    if not (0 <= eh <= 24 and 0 <= em <= 59):
        raise ValueError(f"Неверное время окончания: «{text}»")
    if eh == 24 and em != 0:
        raise ValueError(f"Неверное время окончания: «{text}»")
    start = sh * 60 + sm
    end = eh * 60 + em
    if start >= end:
        raise ValueError(f"Окно должно заканчиваться позже начала: «{text}»")
    return PeakWindow(start, end)


def parse_windows(value: str | Iterable[str] | None) -> list[PeakWindow]:
    """Разбирает список окон (строку через запятую/точку с запятой или список).

    Возвращает отсортированный список без пересечений. Бросает ValueError
    с понятным сообщением при ошибке.
    """
    if value is None:
        return []
    if isinstance(value, str):
        raw_items = [p.strip() for p in re.split(r"[,;\n]+", value) if p.strip()]
    else:
        raw_items = [str(p).strip() for p in value if str(p).strip()]

    windows: list[PeakWindow] = []
    for item in raw_items:
        # Позволяем писать несколько окон в одной строке через пробел?
        # Нет: пробелы вокруг тире допустимы, но два окна — только через запятую.
        window = parse_window(item)
        windows.append(window)

    windows.sort(key=lambda w: (w.start_min, w.end_min))
    for prev, cur in zip(windows, windows[1:]):
        if cur.start_min < prev.end_min:
            raise ValueError(
                f"Окна пересекаются: {prev.label} и {cur.label}"
            )
    return windows


def format_windows(windows: Iterable[PeakWindow]) -> str:
    return ", ".join(w.label.replace("–", "-") for w in windows)


def windows_for_timeline(value: Any) -> list[PeakWindow]:
    """Безопасно разбирает окна для отрисовки шкалы (при ошибке — пусто)."""
    try:
        return parse_windows(value)
    except (ValueError, TypeError):
        return []


def normalize_days(days: Any) -> list[int]:
    if not isinstance(days, (list, tuple, set)):
        return list(DEFAULT_DAYS)
    result = sorted({int(d) for d in days if isinstance(d, (int, float)) and 0 <= int(d) <= 6})
    return result


def is_cn_holiday(dt: datetime) -> bool:
    """Праздник КНР по пекинской дате (UTC+8)."""
    return dt.astimezone(CST).date().isoformat() in CN_HOLIDAYS


def _day_intervals(
    day: date,
    windows: list[PeakWindow],
    active_days: set[int],
    honor_cn_holidays: bool,
) -> list[PeakInterval]:
    if day.weekday() not in active_days:
        return []
    midnight = datetime(day.year, day.month, day.day, 0, 0, tzinfo=MSK)
    result: list[PeakInterval] = []
    for window in windows:
        start = midnight + timedelta(minutes=window.start_min)
        end = midnight + timedelta(minutes=window.end_min)
        if honor_cn_holidays and is_cn_holiday(start):
            # Для окон в пределах дня пекинская дата начала совпадает
            # с пекинской датой всего окна (по умолчанию 09:00–18:00 по Пекину).
            continue
        result.append(PeakInterval(start, end, window))
    return result


def get_state(now: datetime | None, config: dict[str, Any] | None = None) -> PeakState:
    """Вычисляет состояние пика/не-пика и обратный отсчёт до границы.

    now может быть любым aware datetime (наивное считается по UTC).
    """
    if now is None:
        now = datetime.now(timezone.utc)
    elif now.tzinfo is None:
        now = now.replace(tzinfo=timezone.utc)
    now_msk = now.astimezone(MSK)
    cfg = config or {}
    tz_name = normalize_timezone(cfg.get("timezone", DEFAULT_TIMEZONE))

    windows = parse_windows(cfg.get("windows", DEFAULT_WINDOWS))
    days = tuple(normalize_days(cfg.get("days", DEFAULT_DAYS)))
    honor = bool(cfg.get("honor_cn_holidays", True))
    active_days = set(days)

    today = now_msk.date()
    today_interval_list = _day_intervals(today, windows, active_days, honor)
    today_has_peak = bool(today_interval_list)
    today_is_holiday = is_cn_holiday(now_msk.replace(hour=12, minute=0, second=0, microsecond=0))

    if not windows or not active_days:
        return PeakState(
            now_msk=now_msk,
            is_peak=False,
            disabled=True,
            remaining_seconds=0,
            boundary=None,
            current_window=None,
            current_interval=None,
            next_interval=None,
            today_has_peak=False,
            today_is_holiday=today_is_holiday,
            windows=tuple(windows),
            days=days,
            honor_cn_holidays=honor,
            timezone=tz_name,
        )

    # Собираем интервалы вокруг текущей даты: вчера .. +14 дней.
    intervals: list[PeakInterval] = []
    for offset in range(-1, 15):
        day = today + timedelta(days=offset)
        intervals.extend(_day_intervals(day, windows, active_days, honor))
    intervals.sort(key=lambda i: i.start)

    current: PeakInterval | None = None
    for interval in intervals:
        if interval.contains(now_msk):
            current = interval
            break

    if current is not None:
        boundary = current.end
        diff = (boundary - now_msk).total_seconds()
        remaining = max(0, int(math.ceil(diff - 1e-6)))
        return PeakState(
            now_msk=now_msk,
            is_peak=True,
            disabled=False,
            remaining_seconds=remaining,
            boundary=boundary,
            current_window=current.window,
            current_interval=current,
            next_interval=None,
            today_has_peak=today_has_peak,
            today_is_holiday=today_is_holiday,
            windows=tuple(windows),
            days=days,
            honor_cn_holidays=honor,
            timezone=tz_name,
        )

    next_interval: PeakInterval | None = None
    for interval in intervals:
        if interval.start > now_msk:
            next_interval = interval
            break

    if next_interval is None:
        # Практически недостижимо (14 дней впереди), но обработаем безопасно.
        return PeakState(
            now_msk=now_msk,
            is_peak=False,
            disabled=True,
            remaining_seconds=0,
            boundary=None,
            current_window=None,
            current_interval=None,
            next_interval=None,
            today_has_peak=today_has_peak,
            today_is_holiday=today_is_holiday,
            windows=tuple(windows),
            days=days,
            honor_cn_holidays=honor,
            timezone=tz_name,
        )

    boundary = next_interval.start
    diff = (boundary - now_msk).total_seconds()
    remaining = max(0, int(math.ceil(diff - 1e-6)))
    return PeakState(
        now_msk=now_msk,
        is_peak=False,
        disabled=False,
        remaining_seconds=remaining,
        boundary=boundary,
        current_window=None,
        current_interval=None,
        next_interval=next_interval,
        today_has_peak=today_has_peak,
        today_is_holiday=today_is_holiday,
        windows=tuple(windows),
        days=days,
        honor_cn_holidays=honor,
        timezone=tz_name,
    )


def countdown_parts(remaining_seconds: int, show_seconds: bool = True) -> list[tuple[str, str]]:
    """Возвращает [('ч', '06'), ('мин', '08'), ('сек', '42')]."""
    total = max(0, int(remaining_seconds))
    if not show_seconds:
        total_min = (total + 59) // 60
        return [("ч", f"{total_min // 60:02d}"), ("мин", f"{total_min % 60:02d}")]
    hours = total // 3600
    minutes = (total % 3600) // 60
    seconds = total % 60
    return [("ч", f"{hours:02d}"), ("мин", f"{minutes:02d}"), ("сек", f"{seconds:02d}")]


def relative_day_label(target: date, today: date) -> str:
    """'сегодня', 'завтра' или 'пн, 28.12' для даты в МСК."""
    delta = (target - today).days
    if delta == 0:
        return "сегодня"
    if delta == 1:
        return "завтра"
    return f"{WEEKDAY_SHORT[target.weekday()]}, {target.day:02d}.{target.month:02d}"


def describe_days(days: Iterable[int]) -> str:
    """'Пн–Пт', 'Ежедневно', 'Пн, Ср, Пт' и т.п."""
    normalized = sorted({int(d) for d in days if 0 <= int(d) <= 6})
    if not normalized:
        return "нет дней"
    if len(normalized) == 7:
        return "Ежедневно"
    return _compact_day_ranges(normalized)


def _compact_day_ranges(days: list[int]) -> str:
    parts: list[str] = []
    i = 0
    while i < len(days):
        j = i
        while j + 1 < len(days) and days[j + 1] == days[j] + 1:
            j += 1
        if j - i >= 2:
            parts.append(f"{WEEKDAY_CAP[days[i]]}–{WEEKDAY_CAP[days[j]]}")
        else:
            parts.extend(WEEKDAY_CAP[d] for d in days[i : j + 1])
        i = j + 1
    return ", ".join(parts)


def footer_note(config: dict[str, Any]) -> str:
    """Короткая поясняющая строка внизу виджета."""
    days = normalize_days(config.get("days", DEFAULT_DAYS))
    honor = bool(config.get("honor_cn_holidays", True))
    days_text = describe_days(days)
    if len(days) == 7:
        if honor:
            return "Ежедневно · праздники КНР — не пик"
        return "Ежедневно"
    if honor:
        return f"{days_text} · выходные и праздники КНР — не пик"
    return f"{days_text} · выходные — не пик"


def windows_text_msk(windows: Iterable[PeakWindow]) -> str:
    return " · ".join(w.label for w in windows)


def timeline_position(minutes: int) -> float:
    """Доля суток 0..1 для минуты от полуночи."""
    return max(0.0, min(1.0, minutes / MINUTES_PER_DAY))


def day_name_full(weekday: int) -> str:
    return [
        "Понедельник",
        "Вторник",
        "Среда",
        "Четверг",
        "Пятница",
        "Суббота",
        "Воскресенье",
    ][weekday]


def next_holiday_info(now: datetime | None = None) -> list[tuple[date, str]]:
    """Вспомогательное: ближайшие праздники КНР (для отладки/проверок)."""
    if now is None:
        now = datetime.now(timezone.utc)
    today = now.astimezone(CST).date()
    result: list[tuple[date, str]] = []
    for day_s in sorted(CN_HOLIDAYS):
        d = date.fromisoformat(day_s)
        if d >= today:
            result.append((d, d.isoformat()))
    return result[:10]


def month_calendar(year: int, month: int) -> list[list[int | None]]:
    """Календарная сетка месяца (для тестов/утилит)."""
    cal = calendar.Calendar(firstweekday=0)
    return cal.monthdayscalendar(year, month)
