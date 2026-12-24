#!/usr/bin/env python3
"""DeepSeek Peak Widget — красивый виджет рабочего стола GNOME.

Показывает обратный отсчёт до начала пикового времени DeepSeek API
(или до его окончания, если пик уже идёт), пиковые часы по МСК,
шкалу суток и настройки.

Технически: GTK3 + Cairo, запуск через XWayland (GDK_BACKEND=x11),
X11 type hint DESKTOP — окно лежит на рабочем столе под окнами,
не занимает панель задач и не перехватывает фокус.
"""
from __future__ import annotations

import os

# Desktop-окно (type hint DESKTOP, keep-below) работает только через XWayland.
os.environ.setdefault("GDK_BACKEND", "x11")

import argparse
import fcntl
import math
import signal
import subprocess
import sys
import threading
import traceback
from datetime import datetime, timedelta, timezone
from pathlib import Path

import gi

gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
gi.require_version("Pango", "1.0")
gi.require_version("PangoCairo", "1.0")
gi.require_foreign("cairo")

import cairo  # noqa: E402
from gi.repository import Gdk, Gio, GLib, Gtk, Pango, PangoCairo  # noqa: E402

BASE_DIR = Path(__file__).resolve().parent
if str(BASE_DIR) not in sys.path:
    sys.path.insert(0, str(BASE_DIR))

import balance as balance_mod  # noqa: E402
import config as config_mod  # noqa: E402
import logic  # noqa: E402

PAD = 16  # прозрачное поле вокруг карточки для тени/свечения
CACHE_DIR = Path(os.environ.get("XDG_CACHE_HOME", Path.home() / ".cache")) / config_mod.APP_ID
LOG_PATH = CACHE_DIR / "widget.log"

TITLE = "DeepSeek"
SUBTITLE_BASE = "Пиковые часы API"

# ---------------------------------------------------------------------------
# Палитры
# ---------------------------------------------------------------------------
PALETTES: dict[str, dict] = {
    "aurora": {
        "bg1": "#0B1024", "bg2": "#1B1740", "bg3": "#0A2033",
        "glow1": "#7C5CFF", "glow2": "#22D3EE",
        "text": "#F7F8FF", "text_soft": "#D5DAF4", "text_muted": "#9DA6C9",
        "text_dim": "#7882A8",
        "accent": "#8E7CFF",
        "peak": "#FF8F5E", "peak_fg": "#FFC2A6",
        "offpeak": "#3DE0B0", "offpeak_fg": "#8FF3D8",
        "surface": "rgba(255,255,255,0.065)",
        "surface_border": "rgba(255,255,255,0.095)",
        "track": "rgba(255,255,255,0.08)",
        "shadow_alpha": 0.62,
        "light": False,
    },
    "midnight": {
        "bg1": "#050812", "bg2": "#0D1529", "bg3": "#081223",
        "glow1": "#4C7DFF", "glow2": "#8B5CF6",
        "text": "#F4F7FF", "text_soft": "#CFD9F3", "text_muted": "#8D9ABD",
        "text_dim": "#647294",
        "accent": "#6F9BFF",
        "peak": "#FF9F43", "peak_fg": "#FFC078",
        "offpeak": "#2DD4BF", "offpeak_fg": "#7EEADB",
        "surface": "rgba(255,255,255,0.06)",
        "surface_border": "rgba(255,255,255,0.09)",
        "track": "rgba(255,255,255,0.075)",
        "shadow_alpha": 0.66,
        "light": False,
    },
    "sunset": {
        "bg1": "#1A0E1E", "bg2": "#2C1434", "bg3": "#1B1022",
        "glow1": "#FF6B6B", "glow2": "#FFB86B",
        "text": "#FFF8F4", "text_soft": "#EBD7DE", "text_muted": "#BEA4B2",
        "text_dim": "#917887",
        "accent": "#FF8E72",
        "peak": "#FFB347", "peak_fg": "#FFD08A",
        "offpeak": "#5EEAD4", "offpeak_fg": "#9CF3E6",
        "surface": "rgba(255,255,255,0.065)",
        "surface_border": "rgba(255,255,255,0.10)",
        "track": "rgba(255,255,255,0.085)",
        "shadow_alpha": 0.64,
        "light": False,
    },
    "forest": {
        "bg1": "#071A17", "bg2": "#0D2B26", "bg3": "#071E20",
        "glow1": "#22C58B", "glow2": "#2DD4BF",
        "text": "#F2FFF9", "text_soft": "#C9E9DD", "text_muted": "#8DB4A7",
        "text_dim": "#64897D",
        "accent": "#34D399",
        "peak": "#FBBF24", "peak_fg": "#FDE08A",
        "offpeak": "#5EEAD4", "offpeak_fg": "#A7F3E4",
        "surface": "rgba(255,255,255,0.065)",
        "surface_border": "rgba(255,255,255,0.10)",
        "track": "rgba(255,255,255,0.085)",
        "shadow_alpha": 0.62,
        "light": False,
    },
    "frost": {
        "bg1": "#F9FBFF", "bg2": "#E8F0FF", "bg3": "#EEFAFF",
        "glow1": "#8EA8FF", "glow2": "#67D5F5",
        "text": "#13203D", "text_soft": "#334669", "text_muted": "#617293",
        "text_dim": "#8795AF",
        "accent": "#3B6CFF",
        "peak": "#F97316", "peak_fg": "#C2410C",
        "offpeak": "#0D9488", "offpeak_fg": "#0F766E",
        "surface": "rgba(20,45,95,0.055)",
        "surface_border": "rgba(20,45,95,0.10)",
        "track": "rgba(20,45,95,0.09)",
        "shadow_alpha": 0.26,
        "light": True,
    },
}

# ---------------------------------------------------------------------------
# Метрики масштабов
# ---------------------------------------------------------------------------
SCALE_METRICS: dict[str, dict] = {
    "compact": {
        "card_w": 336, "card_pad": 18, "radius": 22, "logo": 32,
        "title": 15.5, "subtitle": 9.6, "status_font": 9.0,
        "status_pad_x": 8, "status_pad_y": 3.5, "dot": 11,
        "caption": 11.5, "detail": 9.6, "tile_num": 30, "tile_unit": 8.8,
        "tile_pad_v": 5, "tile_radius": 12,
        "gap_header": 11, "gap_small": 7, "gap_tile": 6,
        "timeline_head": 9.3, "chip": 8.8, "chip_pad_x": 7, "chip_pad_y": 3,
        "footer": 8.7, "gear": 24, "gear_icon": 13,
        "timeline_h": 28, "timeline_bar": 7, "tick_font": 8.0,
        "tick_gap": 6, "chip_cols": 3,
    },
    "normal": {
        "card_w": 392, "card_pad": 22, "radius": 26, "logo": 38,
        "title": 17.5, "subtitle": 10.8, "status_font": 10.2,
        "status_pad_x": 10, "status_pad_y": 4.5, "dot": 12,
        "caption": 12.5, "detail": 10.6, "tile_num": 37, "tile_unit": 10.0,
        "tile_pad_v": 6, "tile_radius": 14,
        "gap_header": 13, "gap_small": 9, "gap_tile": 8,
        "timeline_head": 10.2, "chip": 9.7, "chip_pad_x": 8, "chip_pad_y": 3.5,
        "footer": 9.5, "gear": 26, "gear_icon": 14,
        "timeline_h": 31, "timeline_bar": 8, "tick_font": 8.6,
        "tick_gap": 7, "chip_cols": 3,
    },
    "large": {
        "card_w": 468, "card_pad": 27, "radius": 30, "logo": 44,
        "title": 21.0, "subtitle": 12.5, "status_font": 11.8,
        "status_pad_x": 12, "status_pad_y": 5.5, "dot": 14,
        "caption": 14.5, "detail": 12.2, "tile_num": 45, "tile_unit": 11.8,
        "tile_pad_v": 8, "tile_radius": 17,
        "gap_header": 15, "gap_small": 11, "gap_tile": 10,
        "timeline_head": 11.8, "chip": 11.2, "chip_pad_x": 10, "chip_pad_y": 4.5,
        "footer": 11.0, "gear": 30, "gear_icon": 16,
        "timeline_h": 37, "timeline_bar": 9, "tick_font": 9.6,
        "tick_gap": 8, "chip_cols": 4,
    },
}


# ---------------------------------------------------------------------------
# Утилиты
# ---------------------------------------------------------------------------
def log(message: str) -> None:
    try:
        CACHE_DIR.mkdir(parents=True, exist_ok=True)
        stamp = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
        with LOG_PATH.open("a", encoding="utf-8") as fh:
            fh.write(f"[{stamp}] {message}\n")
    except OSError:
        pass
    print(f"[deepseek-widget] {message}", file=sys.stderr, flush=True)


def _hex_rgb(hex_color: str) -> tuple[float, float, float]:
    h = hex_color.lstrip("#")
    return tuple(int(h[i : i + 2], 16) / 255.0 for i in (0, 2, 4))  # type: ignore[return-value]


def _c(hex_color: str, alpha: float = 1.0) -> tuple[float, float, float, float]:
    r, g, b = _hex_rgb(hex_color)
    return (r, g, b, alpha)


def _rgba(hex_color: str, alpha: float) -> str:
    r, g, b = (int(round(v * 255)) for v in _hex_rgb(hex_color))
    return f"rgba({r},{g},{b},{alpha:.3f})"


def rounded_rect(cr: cairo.Context, x: float, y: float, w: float, h: float, r: float) -> None:
    r = max(0.0, min(float(r), w / 2.0, h / 2.0))
    cr.new_sub_path()
    cr.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    cr.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    cr.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    cr.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    cr.close_path()


def set_tabular(label: Gtk.Label) -> None:
    attrs = Pango.AttrList()
    try:
        attrs.insert(Pango.attr_font_features_new("tnum=1"))
        label.set_attributes(attrs)
    except Exception:
        pass


def fmt_px(value: float) -> str:
    return f"{value:.2f}".rstrip("0").rstrip(".")


def build_css(pal: dict, m: dict) -> str:
    return f"""
    window.deepseek-widget {{
        background-color: transparent;
    }}
    .content {{
        padding: {m['card_pad']}px;
    }}
    .title {{
        font-family: Inter;
        font-size: {fmt_px(m['title'])}px;
        font-weight: 700;
        color: {pal['text']};
    }}
    .subtitle {{
        font-family: Inter;
        font-size: {fmt_px(m['subtitle'])}px;
        font-weight: 500;
        color: {pal['text_muted']};
    }}
    .status-pill {{
        border-radius: 14px;
        padding: {fmt_px(m['status_pad_y'])}px {m['status_pad_x']}px;
        border: 1px solid transparent;
    }}
    .status-pill.peak {{
        background-color: {_rgba(pal['peak'], 0.17)};
        border-color: {_rgba(pal['peak'], 0.45)};
    }}
    .status-pill.offpeak {{
        background-color: {_rgba(pal['offpeak'], 0.15)};
        border-color: {_rgba(pal['offpeak'], 0.40)};
    }}
    .status-pill.off {{
        background-color: {pal['surface']};
        border-color: {pal['surface_border']};
    }}
    .status-text {{
        font-family: Inter;
        font-size: {fmt_px(m['status_font'])}px;
        font-weight: 700;
    }}
    .status-text.peak {{ color: {pal['peak_fg']}; }}
    .status-text.offpeak {{ color: {pal['offpeak_fg']}; }}
    .status-text.off {{ color: {pal['text_muted']}; }}
    .caption {{
        font-family: Inter;
        font-size: {fmt_px(m['caption'])}px;
        font-weight: 600;
        color: {pal['text_soft']};
    }}
    .detail {{
        font-family: Inter;
        font-size: {fmt_px(m['detail'])}px;
        font-weight: 500;
        color: {pal['text_muted']};
    }}
    .tile {{
        border-radius: {m['tile_radius']}px;
        border: 1px solid {pal['surface_border']};
        background-color: {pal['surface']};
        padding: {m['tile_pad_v']}px 6px;
    }}
    .tile.peak {{
        background-color: {_rgba(pal['peak'], 0.085)};
        border-color: {_rgba(pal['peak'], 0.30)};
    }}
    .tile.offpeak {{
        background-color: {pal['surface']};
        border-color: {pal['surface_border']};
    }}
    .tile.off {{
        background-color: {pal['surface']};
        border-color: {pal['surface_border']};
    }}
    .tile-number {{
        font-family: Inter;
        font-size: {fmt_px(m['tile_num'])}px;
        font-weight: 700;
        color: {pal['text']};
    }}
    .tile-number.peak {{ color: {pal['peak_fg']}; }}
    .tile-number.offpeak {{ color: {pal['text']}; }}
    .tile-number.off {{ color: {pal['text_muted']}; }}
    .tile-unit {{
        font-family: Inter;
        font-size: {fmt_px(m['tile_unit'])}px;
        font-weight: 600;
        color: {pal['text_muted']};
    }}
    .timeline-head {{
        font-family: Inter;
        font-size: {fmt_px(m['timeline_head'])}px;
        font-weight: 700;
        color: {pal['text_muted']};
    }}
    .window-chip {{
        font-family: Inter;
        font-size: {fmt_px(m['chip'])}px;
        font-weight: 600;
        color: {pal['peak_fg']};
        background-color: {_rgba(pal['peak'], 0.12)};
        border: 1px solid {_rgba(pal['peak'], 0.28)};
        border-radius: 8px;
        padding: {fmt_px(m['chip_pad_y'])}px {m['chip_pad_x']}px;
    }}
    .window-chip.active {{
        background-color: {_rgba(pal['peak'], 0.26)};
        border-color: {_rgba(pal['peak'], 0.72)};
        color: {pal['text'] if not pal['light'] else pal['peak_fg']};
    }}
    .window-chip.placeholder {{
        color: {pal['text_muted']};
        background-color: {pal['surface']};
        border-color: {pal['surface_border']};
    }}
    .footer-note {{
        font-family: Inter;
        font-size: {fmt_px(m['footer'])}px;
        font-weight: 500;
        color: {pal['text_dim']};
    }}
    .balance-label {{
        font-family: Inter;
        font-size: {fmt_px(m['detail'] + 0.4)}px;
        font-weight: 600;
        color: {pal['text_soft']};
    }}
    .balance-label.error {{ color: {pal['text_muted']}; }}
    .balance-label.ok {{ color: {pal['offpeak_fg']}; }}
    .gear-button {{
        background-color: transparent;
        background-image: none;
        border: none;
        box-shadow: none;
        text-shadow: none;
        -gtk-icon-shadow: none;
        padding: 4px;
        border-radius: 8px;
        color: {pal['text_muted']};
        min-width: 0;
        min-height: 0;
    }}
    .gear-button:hover {{
        background-color: {pal['surface']};
        color: {pal['text']};
    }}
    .gear-button:active {{
        background-color: {_rgba(pal['glow1'], 0.22)};
    }}
    """


# ---------------------------------------------------------------------------
# Кастомные Cairo-виджеты
# ---------------------------------------------------------------------------
class BrandLogo(Gtk.DrawingArea):
    def __init__(self, size: int, pal: dict, is_peak: bool):
        super().__init__()
        self._size = size
        self._pal = pal
        self._is_peak = is_peak
        self.set_size_request(size, size)
        self.connect("draw", self._on_draw)

    def set_state(self, size: int, pal: dict, is_peak: bool) -> None:
        changed = (size, pal is not self._pal, is_peak)
        self._size = size
        self._pal = pal
        self._is_peak = is_peak
        self.set_size_request(size, size)
        if any(changed):
            self.queue_draw()

    def _on_draw(self, _widget, cr):
        w = self.get_allocated_width()
        h = self.get_allocated_height()
        s = min(w, h)
        x = (w - s) / 2.0
        y = (h - s) / 2.0
        r = s * 0.29
        pal = self._pal

        rounded_rect(cr, x, y, s, s, r)
        grad = cairo.LinearGradient(x, y, x + s, y + s)
        grad.add_color_stop_rgba(0.0, *_c(pal["accent"], 1.0))
        end_color = pal["peak"] if self._is_peak else pal["glow2"]
        grad.add_color_stop_rgba(1.0, *_c(end_color, 1.0))
        cr.set_source(grad)
        cr.fill()

        # Блик сверху
        cr.save()
        rounded_rect(cr, x, y, s, s, r)
        cr.clip()
        sheen = cairo.LinearGradient(x, y, x + s * 0.7, y + s * 0.8)
        sheen.add_color_stop_rgba(0.0, 1, 1, 1, 0.30)
        sheen.add_color_stop_rgba(0.55, 1, 1, 1, 0.04)
        sheen.add_color_stop_rgba(1.0, 1, 1, 1, 0.0)
        cr.set_source(sheen)
        cr.paint()
        cr.restore()

        # Тонкая рамка
        rounded_rect(cr, x + 0.5, y + 0.5, s - 1, s - 1, r - 0.5)
        cr.set_source_rgba(1, 1, 1, 0.32)
        cr.set_line_width(1.0)
        cr.stroke()

        # Искра (4-лучевая звезда)
        cx = x + s * 0.45
        cy = y + s * 0.43
        outer = s * 0.235
        inner = s * 0.062
        cr.new_path()
        for i in range(8):
            angle = -math.pi / 2 + i * math.pi / 4
            radius = outer if i % 2 == 0 else inner
            px = cx + math.cos(angle) * radius
            py = cy + math.sin(angle) * radius
            if i == 0:
                cr.move_to(px, py)
            else:
                cr.line_to(px, py)
        cr.close_path()
        cr.set_source_rgba(1, 1, 1, 0.97)
        cr.fill()

        # Маленькая точка-спутник
        cr.arc(x + s * 0.71, y + s * 0.69, s * 0.055, 0, 2 * math.pi)
        cr.set_source_rgba(1, 1, 1, 0.92)
        cr.fill()
        return False


class StatusDot(Gtk.DrawingArea):
    def __init__(self, pal: dict):
        super().__init__()
        self._pal = pal
        self._mode = "offpeak"
        self.set_size_request(12, 12)
        self.set_valign(Gtk.Align.CENTER)
        self.connect("draw", self._on_draw)

    def set_state(self, pal: dict, mode: str, size: int) -> None:
        if pal is not self._pal or mode != self._mode or self.get_size_request() != (size, size):
            self._pal = pal
            self._mode = mode
            self.set_size_request(size, size)
            self.queue_draw()

    def _on_draw(self, _widget, cr):
        w = self.get_allocated_width()
        h = self.get_allocated_height()
        cx, cy = w / 2.0, h / 2.0
        pal = self._pal
        color = pal["text_muted"] if self._mode == "off" else (
            pal["peak"] if self._mode == "peak" else pal["offpeak"]
        )
        # мягкое свечение
        glow = cairo.RadialGradient(cx, cy, 0, cx, cy, min(w, h) * 0.5)
        glow.add_color_stop_rgba(0.0, *_c(color, 0.45))
        glow.add_color_stop_rgba(0.55, *_c(color, 0.18))
        glow.add_color_stop_rgba(1.0, *_c(color, 0.0))
        cr.set_source(glow)
        cr.arc(cx, cy, min(w, h) * 0.5, 0, 2 * math.pi)
        cr.fill()
        # точка
        cr.arc(cx, cy, min(w, h) * 0.30, 0, 2 * math.pi)
        cr.set_source_rgba(*_c(color, 1.0))
        cr.fill()
        return False


class TimelineArea(Gtk.DrawingArea):
    def __init__(self, app: "DeepSeekWidget"):
        super().__init__()
        self._app = app
        self.set_hexpand(True)
        self.connect("draw", self._on_draw)

    def _on_draw(self, _widget, cr):
        app = self._app
        pal = app.pal
        m = app.metrics
        state = app.state
        w = self.get_allocated_width()
        h = self.get_allocated_height()
        if w <= 0 or state is None:
            return False

        bar_h = float(m["timeline_bar"])
        bar_y = 2.0
        bar_w = float(w)
        radius = bar_h / 2.0

        # Базовая дорожка суток
        rounded_rect(cr, 0, bar_y, bar_w, bar_h, radius)
        cr.set_source_rgba(*_parse_css_rgba(pal["track"]))
        cr.fill()

        windows = state.windows
        now = state.now_local
        now_min = now.hour * 60 + now.minute + now.second / 60.0 + now.microsecond / 60e6
        today_active = state.today_has_peak and not state.disabled
        segments = logic.timeline_segments_display(state.windows, state.timezone, now.date())

        for start_min, end_min, window in segments:
            x1 = bar_w * start_min / logic.MINUTES_PER_DAY
            x2 = bar_w * end_min / logic.MINUTES_PER_DAY
            seg_w = max(x2 - x1, bar_h)
            x2 = min(bar_w, x1 + seg_w)
            seg_r = min(radius, seg_w / 2.0)
            is_current = (
                state.is_peak
                and state.current_window == window
            )
            if is_current:
                # Свечение вокруг активного окна
                rounded_rect(cr, x1 - 2.0, bar_y - 2.0, (x2 - x1) + 4.0, bar_h + 4.0, seg_r + 2.0)
                cr.set_source_rgba(*_c(pal["peak"], 0.22))
                cr.fill()

            alpha = 0.95 if today_active else 0.36
            if windows and not today_active:
                alpha = 0.36
            # Лёгкий градиент по вертикали
            seg_grad = cairo.LinearGradient(x1, bar_y, x1, bar_y + bar_h)
            seg_grad.add_color_stop_rgba(0.0, *_c(pal["peak_fg"], alpha))
            seg_grad.add_color_stop_rgba(1.0, *_c(pal["peak"], alpha))
            rounded_rect(cr, x1, bar_y, x2 - x1, bar_h, seg_r)
            cr.set_source(seg_grad)
            cr.fill()

        # Отметка текущего времени
        x = max(2.0, min(bar_w - 2.0, bar_w * now_min / logic.MINUTES_PER_DAY))
        cy = bar_y + bar_h / 2.0
        cr.set_line_width(1.2)
        cr.set_source_rgba(*_c(pal["text"], 0.45))
        cr.move_to(x, bar_y - 2.5)
        cr.line_to(x, bar_y + bar_h + 2.5)
        cr.stroke()

        # Ореол и точка маркера
        cr.arc(x, cy, bar_h * 1.10, 0, 2 * math.pi)
        cr.set_source_rgba(*_c(pal["text"], 0.18))
        cr.fill()
        cr.arc(x, cy, bar_h * 0.62, 0, 2 * math.pi)
        cr.set_source_rgba(*_c(pal["text"], 1.0))
        cr.fill()
        cr.arc(x, cy, bar_h * 0.25, 0, 2 * math.pi)
        cr.set_source_rgba(*_c(pal["bg2"], 0.95))
        cr.fill()

        # Подписи шкалы
        label_y = bar_y + bar_h + m["tick_gap"]
        ticks = [("00:00", 0.0, 0.0), ("06:00", 0.25, 0.5), ("12:00", 0.5, 0.5),
                 ("18:00", 0.75, 0.5), ("24:00", 1.0, 1.0)]
        layout = PangoCairo.create_layout(cr)
        desc = Pango.FontDescription("Inter")
        desc.set_absolute_size(m["tick_font"] * Pango.SCALE)
        desc.set_weight(Pango.Weight.MEDIUM)
        layout.set_font_description(desc)
        cr.set_source_rgba(*_c(pal["text_dim"], 1.0))
        for text, pos, align in ticks:
            layout.set_text(text, -1)
            ink, logical = layout.get_pixel_extents()
            tw = logical.width
            tx = pos * (bar_w - tw) + 0.0
            # Выравнивание: 0 — по левому краю, 1 — по правому, 0.5 — по центру
            if align == 0.5:
                tx = pos * bar_w - tw / 2.0
                tx = max(0.0, min(bar_w - tw, tx))
            elif align == 1.0:
                tx = bar_w - tw
            else:
                tx = 0.0
            cr.move_to(tx, label_y)
            PangoCairo.show_layout(cr, layout)
        return False


def _parse_css_rgba(value: str) -> tuple[float, float, float, float]:
    """Парсит 'rgba(r,g,b,a)' или '#RRGGBB' в кортеж 0..1."""
    value = value.strip()
    if value.startswith("#"):
        return _c(value, 1.0)
    if value.startswith("rgba"):
        inside = value[value.find("(") + 1 : value.rfind(")")]
        parts = [p.strip() for p in inside.split(",")]
        if len(parts) == 4:
            return (
                float(parts[0]) / 255.0,
                float(parts[1]) / 255.0,
                float(parts[2]) / 255.0,
                float(parts[3]),
            )
    return (1.0, 1.0, 1.0, 1.0)


# ---------------------------------------------------------------------------
# Главное приложение
# ---------------------------------------------------------------------------
class DeepSeekWidget:
    def __init__(self, cfg: dict, config_path: Path, opts: argparse.Namespace):
        self.cfg = config_mod.normalize_config(cfg)
        self.config_path = config_path
        self.opts = opts
        self.pal = PALETTES[self.cfg["theme"]]
        self.metrics = SCALE_METRICS[self.cfg["scale"]]
        self.state: logic.PeakState | None = None
        self._fake_now = _parse_fake_now(opts.fake_now) if getattr(opts, "fake_now", None) else None
        self._last_digits: tuple | None = None
        self._last_detail = None
        self._last_caption = None
        self._last_subtitle = None
        self._last_mode = None
        self._last_today_signature = None
        self._last_geometry = None
        self._tick_counter = 0
        self._monitor = None
        self._pending_reload = None
        self._snapshot_path = getattr(opts, "snapshot", None)
        self._css_provider = Gtk.CssProvider()
        self._chips_key: tuple | None = None
        self._chip_widgets: list[tuple[logic.PeakWindow, Gtk.Label]] = []
        self._quitting = False
        self._drag_start: tuple[float, float, int, int] | None = None
        self._dragging = False
        self._drag_origin: tuple[int, int] | None = None
        self._balance_result: balance_mod.BalanceResult | None = None
        self._balance_key: str | None = None
        self._balance_thread: threading.Thread | None = None
        self._balance_next_fetch = 0.0
        self._balance_interval = 300.0

        Gtk.StyleContext.add_provider_for_screen(
            Gdk.Screen.get_default(),
            self._css_provider,
            Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION,
        )
        self._load_css()

        self._build_window()
        self._build_ui()
        self._apply_config(self.cfg, initial=True)
        self._setup_file_monitor()
        self._refresh(force=True)

        self._tick_id = GLib.timeout_add(250, self._on_tick)
        if self._snapshot_path:
            GLib.timeout_add(900, self._take_snapshot)

    # -- построение окна ---------------------------------------------------
    def _build_window(self) -> None:
        GLib.set_prgname("deepseek-peak-widget")
        Gdk.set_program_class("DeepSeekPeakWidget")

        self.window = Gtk.Window(title="DeepSeek Peak Widget")
        self.window.get_style_context().add_class("deepseek-widget")
        self.window.set_decorated(False)
        self.window.set_resizable(False)
        self.window.set_app_paintable(True)
        self.window.set_skip_taskbar_hint(True)
        self.window.set_skip_pager_hint(True)
        self.window.set_type_hint(Gdk.WindowTypeHint.DESKTOP)
        self.window.set_accept_focus(False)
        self.window.set_focus_on_map(False)
        self.window.set_keep_below(True)
        self.window.set_gravity(Gdk.Gravity.NORTH_WEST)

        screen = self.window.get_screen()
        visual = screen.get_rgba_visual()
        if visual is not None and screen.is_composited():
            self.window.set_visual(visual)

        self.window.connect("draw", self._on_window_draw)
        self.window.connect("button-press-event", self._on_window_button_press)
        self.window.connect("motion-notify-event", self._on_window_motion)
        self.window.connect("button-release-event", self._on_window_button_release)
        self.window.add_events(
            Gdk.EventMask.BUTTON_PRESS_MASK
            | Gdk.EventMask.BUTTON_RELEASE_MASK
            | Gdk.EventMask.POINTER_MOTION_MASK
            | Gdk.EventMask.BUTTON1_MOTION_MASK
        )
        self.window.connect("destroy", self._on_destroy)
        self.window.connect("map-event", self._on_window_map_event)
        self.window.stick()

    def _build_ui(self) -> None:
        # Отступы PAD задаются через внешние поля content (карточка рисуется
        # в draw-обработчике окна под виджетами).
        self.content = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        self.content.get_style_context().add_class("content")
        for side in ("top", "bottom", "start", "end"):
            getattr(self.content, f"set_margin_{side}")(PAD)
        self.window.add(self.content)

        # --- Заголовок
        self.header = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=10)
        self.header.set_valign(Gtk.Align.CENTER)

        self.logo = BrandLogo(38, self.pal, False)
        self.logo.set_valign(Gtk.Align.CENTER)
        self.header.pack_start(self.logo, False, False, 0)

        self.title_block = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=1)
        self.title_block.set_valign(Gtk.Align.CENTER)
        self.title_block.set_hexpand(True)

        self.title_label = Gtk.Label(label=TITLE)
        self.title_label.get_style_context().add_class("title")
        self.title_label.set_xalign(0.0)
        self.title_label.set_halign(Gtk.Align.START)

        self.subtitle_label = Gtk.Label(label=SUBTITLE_BASE)
        self.subtitle_label.get_style_context().add_class("subtitle")
        self.subtitle_label.set_xalign(0.0)
        self.subtitle_label.set_halign(Gtk.Align.START)
        self.subtitle_label.set_ellipsize(Pango.EllipsizeMode.END)
        set_tabular(self.subtitle_label)

        self.title_block.pack_start(self.title_label, False, False, 0)
        self.title_block.pack_start(self.subtitle_label, False, False, 0)
        self.header.pack_start(self.title_block, True, True, 0)

        self.status_pill = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=6)
        self.status_pill.get_style_context().add_class("status-pill")
        self.status_pill.set_valign(Gtk.Align.CENTER)
        self.status_dot = StatusDot(self.pal)
        self.status_label = Gtk.Label(label="НЕ ПИК")
        self.status_label.get_style_context().add_class("status-text")
        self.status_label.set_valign(Gtk.Align.CENTER)
        self.status_pill.pack_start(self.status_dot, False, False, 0)
        self.status_pill.pack_start(self.status_label, False, False, 0)
        self.header.pack_end(self.status_pill, False, False, 0)

        self.content.pack_start(self.header, False, False, 0)

        # --- Обратный отсчёт
        self.countdown_block = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)

        self.caption_row = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=8)
        self.caption_label = Gtk.Label(label="До пикового времени")
        self.caption_label.get_style_context().add_class("caption")
        self.caption_label.set_xalign(0.0)
        self.caption_label.set_hexpand(True)
        self.caption_label.set_ellipsize(Pango.EllipsizeMode.END)

        self.detail_label = Gtk.Label(label="")
        self.detail_label.get_style_context().add_class("detail")
        self.detail_label.set_xalign(1.0)
        self.detail_label.set_halign(Gtk.Align.END)
        self.detail_label.set_valign(Gtk.Align.END)
        set_tabular(self.detail_label)

        self.caption_row.pack_start(self.caption_label, True, True, 0)
        self.caption_row.pack_end(self.detail_label, False, False, 0)
        self.countdown_block.pack_start(self.caption_row, False, False, 0)

        self.tiles_row = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL)
        self.tiles_row.set_homogeneous(True)

        self.tile_boxes: list[Gtk.Box] = []
        self.tile_numbers: list[Gtk.Label] = []
        self.tile_units: list[Gtk.Label] = []
        for unit in ("ч", "мин", "сек"):
            tile = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=0)
            tile.get_style_context().add_class("tile")
            num = Gtk.Label(label="00")
            num.get_style_context().add_class("tile-number")
            num.set_halign(Gtk.Align.CENTER)
            num.set_xalign(0.5)
            set_tabular(num)
            unit_label = Gtk.Label(label=unit)
            unit_label.get_style_context().add_class("tile-unit")
            unit_label.set_halign(Gtk.Align.CENTER)
            unit_label.set_xalign(0.5)
            tile.pack_start(num, False, False, 0)
            tile.pack_start(unit_label, False, False, 0)
            self.tiles_row.pack_start(tile, True, True, 0)
            self.tile_boxes.append(tile)
            self.tile_numbers.append(num)
            self.tile_units.append(unit_label)

        self.countdown_block.pack_start(self.tiles_row, False, False, 0)
        self.content.pack_start(self.countdown_block, False, False, 0)

        # --- Баланс DeepSeek API
        self.balance_label = Gtk.Label(label="")
        self.balance_label.get_style_context().add_class("balance-label")
        self.balance_label.set_xalign(0.0)
        self.balance_label.set_halign(Gtk.Align.START)
        self.balance_label.set_ellipsize(Pango.EllipsizeMode.END)
        set_tabular(self.balance_label)
        self.balance_label.set_no_show_all(True)
        self.balance_label.set_visible(False)
        self.content.pack_start(self.balance_label, False, False, 0)

        # --- Расписание
        self.schedule_block = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        self.schedule_title = Gtk.Label(label="Пиковые часы · МСК")
        self.schedule_title.get_style_context().add_class("timeline-head")
        self.schedule_title.set_xalign(0.0)
        self.schedule_title.set_halign(Gtk.Align.START)
        self.schedule_block.pack_start(self.schedule_title, False, False, 0)

        self.timeline_area = TimelineArea(self)
        self.schedule_block.pack_start(self.timeline_area, False, False, 0)

        self.chips_grid = Gtk.Grid()
        self.chips_grid.set_column_spacing(6)
        self.chips_grid.set_row_spacing(6)
        self.chips_grid.set_halign(Gtk.Align.START)
        self.schedule_block.pack_start(self.chips_grid, False, False, 0)
        self.content.pack_start(self.schedule_block, False, False, 0)

        # --- Нижняя строка
        self.footer = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=8)
        self.footer.set_valign(Gtk.Align.CENTER)
        self.footer_label = Gtk.Label(label="")
        self.footer_label.get_style_context().add_class("footer-note")
        self.footer_label.set_xalign(0.0)
        self.footer_label.set_halign(Gtk.Align.FILL)
        self.footer_label.set_hexpand(True)
        self.footer_label.set_ellipsize(Pango.EllipsizeMode.END)
        self.footer.pack_start(self.footer_label, True, True, 0)

        self.gear_button = Gtk.Button()
        self.gear_button.get_style_context().add_class("gear-button")
        self.gear_button.set_relief(Gtk.ReliefStyle.NONE)
        self.gear_button.set_can_focus(False)
        self.gear_button.set_focus_on_click(False)
        self.gear_button.set_valign(Gtk.Align.CENTER)
        self.gear_button.set_tooltip_text("Настройки виджета")
        self.gear_image = Gtk.Image.new_from_icon_name("emblem-system-symbolic", Gtk.IconSize.MENU)
        self.gear_button.add(self.gear_image)
        self.gear_button.connect("clicked", lambda *_: self._open_settings())
        self.footer.pack_end(self.gear_button, False, False, 0)
        self.content.pack_start(self.footer, False, False, 0)

        self._build_context_menu()

    def _build_context_menu(self) -> None:
        self.menu = Gtk.Menu()
        item = Gtk.MenuItem(label="Настройки…")
        item.connect("activate", lambda *_: self._open_settings())
        self.menu.append(item)
        self.menu.show_all()

    # -- CSS и конфигурация ------------------------------------------------
    def _load_css(self) -> None:
        css = build_css(self.pal, self.metrics)
        try:
            self._css_provider.load_from_data(css.encode("utf-8"))
        except GLib.Error as exc:
            log(f"Ошибка CSS: {exc.message}\n{css}")

    def _apply_config(self, raw_cfg: dict, initial: bool = False) -> None:
        cfg = config_mod.normalize_config(raw_cfg)
        self.cfg = cfg
        self.pal = PALETTES[cfg["theme"]]
        m = SCALE_METRICS[cfg["scale"]]
        self.metrics = m

        self._load_css()

        # Метрики масштаба
        self.logo.set_state(m["logo"], self.pal, bool(self.state and self.state.is_peak))
        self._set_flag_css(self.status_pill, "status-pill")
        self.status_dot.set_state(self.pal, self._current_mode(), m["dot"])
        self.gear_button.set_size_request(m["gear"], m["gear"])
        self.gear_image.set_pixel_size(m["gear_icon"])
        self.timeline_area.set_size_request(-1, m["timeline_h"])
        self.timeline_area.set_visible(bool(cfg["show_timeline"]))
        self.schedule_block.set_spacing(m["gap_small"])
        self.header.set_spacing(10 if cfg["scale"] != "large" else 12)
        self.header.set_margin_bottom(m["gap_header"])
        self.countdown_block.set_spacing(m["gap_tile"])
        self.countdown_block.set_margin_bottom(m["gap_small"] + 3)
        self.schedule_block.set_margin_bottom(m["gap_small"])
        self.tiles_row.set_spacing(m["gap_tile"])
        self.footer.set_spacing(8)
        self.chips_grid.set_column_spacing(6)
        self.chips_grid.set_row_spacing(6)

        # Видимость блока секунд
        self.tile_boxes[2].set_visible(bool(cfg["show_seconds"]))

        # Прозрачность окна
        self.window.set_opacity(max(0.45, min(1.0, cfg["opacity"] / 100.0)))

        # Баланс DeepSeek
        show_balance = bool(cfg.get("show_balance"))
        self.balance_label.set_visible(show_balance)
        self.balance_label.set_margin_bottom(m["gap_small"] + 2 if show_balance else 0)
        self._balance_interval = max(60.0, float(cfg.get("balance_refresh_min", 5)) * 60.0)
        if cfg.get("api_key", "") != self._balance_key:
            self._balance_key = cfg.get("api_key", "")
            self._balance_result = None
            self._balance_next_fetch = 0.0

        self._rebuild_chips()
        self._update_today_signature(force=True)
        self._refresh(force=True)
        if not initial:
            self._schedule_geometry()

    def _set_flag_css(self, widget: Gtk.Widget, base: str, *flags: str) -> None:
        ctx = widget.get_style_context()
        for cls in ("peak", "offpeak", "off"):
            ctx.remove_class(cls)
        for flag in flags:
            if flag:
                ctx.add_class(flag)

    def _rebuild_chips(self) -> None:
        m = self.metrics
        try:
            windows = logic.parse_windows(self.cfg.get("windows", []))
        except ValueError:
            windows = []
        tz = self.cfg.get("timezone", logic.DEFAULT_TIMEZONE)
        ref_date = self.state.now_msk.date() if self.state is not None else None
        displays = logic.convert_windows_display(windows, tz, ref_date)
        key = (
            tuple((w.label, d.label) for w, d in zip(windows, displays)),
            self.cfg["scale"],
            tz,
        )
        if key == self._chips_key:
            return
        self._chips_key = key
        for child in list(self.chips_grid.get_children()):
            self.chips_grid.remove(child)
            child.destroy()
        self._chip_widgets = []

        if not windows:
            placeholder = Gtk.Label(label="Пиковые окна не заданы")
            placeholder.get_style_context().add_class("window-chip")
            placeholder.get_style_context().add_class("placeholder")
            placeholder.set_xalign(0.0)
            self.chips_grid.attach(placeholder, 0, 0, 1, 1)
            placeholder.show()
            return

        cols = m.get("chip_cols", 3)
        for idx, (window, display) in enumerate(zip(windows, displays)):
            label = Gtk.Label(label=display.label)
            label.get_style_context().add_class("window-chip")
            label.set_xalign(0.0)
            if tz == logic.DEFAULT_TIMEZONE:
                tip = f"Пиковое окно: {window.label} по МСК"
            else:
                tip = f"Пиковое окно: {display.label} ({tz}), по МСК: {window.label}"
            label.set_tooltip_text(tip)
            row = idx // cols
            col = idx % cols
            self.chips_grid.attach(label, col, row, 1, 1)
            label.show()
            self._chip_widgets.append((window, label))

    def _update_today_signature(self, force: bool = False) -> None:
        if self.state is None:
            return
        sig = (self.state.now_msk.date(), self.state.today_has_peak,
               self.state.today_is_holiday, self.cfg.get("days"),
               self.cfg.get("windows"), self.cfg.get("honor_cn_holidays"))
        if not force and sig == self._last_today_signature:
            return
        self._last_today_signature = sig

    # -- фоновая отрисовка карточки ----------------------------------------
    def _on_window_draw(self, widget, cr):
        w = widget.get_allocated_width()
        h = widget.get_allocated_height()
        self._paint_card(cr, w, h)
        return False

    def _paint_card(self, cr: cairo.Context, w: int, h: int) -> None:
        pal = self.pal
        m = self.metrics
        is_peak = bool(self.state and self.state.is_peak)

        # Очистка в прозрачный цвет
        cr.save()
        cr.set_operator(cairo.OPERATOR_SOURCE)
        cr.set_source_rgba(0, 0, 0, 0)
        cr.paint()
        cr.restore()

        x = PAD
        y = PAD
        cw = w - 2 * PAD
        ch = h - 2 * PAD
        if cw <= 4 or ch <= 4:
            return
        radius = m["radius"]

        # Мягкая тень
        shadow_alpha = pal.get("shadow_alpha", 0.6)
        for i in range(12, 0, -1):
            grow = i * 0.92
            alpha = shadow_alpha * (1.0 - i / 13.0) ** 2 * 0.18
            if alpha <= 0.002:
                continue
            rounded_rect(cr, x - grow, y + 4 - grow, cw + 2 * grow, ch + 2 * grow, radius + grow)
            cr.set_source_rgba(0, 0, 0, alpha)
            cr.fill()

        # Карточка с клипом
        cr.save()
        rounded_rect(cr, x, y, cw, ch, radius)
        cr.clip()

        # Основной градиент
        bg = cairo.LinearGradient(x, y, x + cw, y + ch)
        bg.add_color_stop_rgba(0.0, *_c(pal["bg1"], 1.0))
        bg.add_color_stop_rgba(0.52, *_c(pal["bg2"], 1.0))
        bg.add_color_stop_rgba(1.0, *_c(pal["bg3"], 1.0))
        cr.set_source(bg)
        cr.paint()

        # Верхний блик
        sheen = cairo.LinearGradient(x, y, x + cw * 0.55, y + ch * 0.65)
        sheen_alpha = 0.14 if pal["light"] else 0.075
        sheen.add_color_stop_rgba(0.0, 1, 1, 1, sheen_alpha)
        sheen.add_color_stop_rgba(0.45, 1, 1, 1, 0.015)
        sheen.add_color_stop_rgba(1.0, 1, 1, 1, 0.0)
        cr.set_source(sheen)
        cr.paint()

        # Верхнее правое свечение (цвет зависит от режима)
        glow_color = pal["peak"] if is_peak else pal["glow1"]
        glow_alpha = 0.50 if is_peak else 0.46
        r1 = max(cw * 0.62, 200.0)
        gx1, gy1 = x + cw * 0.86, y + ch * 0.02
        rg1 = cairo.RadialGradient(gx1, gy1, 0, gx1, gy1, r1)
        rg1.add_color_stop_rgba(0.0, *_c(glow_color, glow_alpha))
        rg1.add_color_stop_rgba(0.35, *_c(glow_color, glow_alpha * 0.42))
        rg1.add_color_stop_rgba(0.70, *_c(glow_color, glow_alpha * 0.10))
        rg1.add_color_stop_rgba(1.0, *_c(glow_color, 0.0))
        cr.set_source(rg1)
        cr.rectangle(x, y, cw, ch)
        cr.fill()

        # Нижнее левое свечение
        r2 = max(cw * 0.58, 180.0)
        gx2, gy2 = x + cw * 0.03, y + ch * 0.98
        rg2 = cairo.RadialGradient(gx2, gy2, 0, gx2, gy2, r2)
        g2_alpha = 0.20 if pal["light"] else 0.30
        rg2.add_color_stop_rgba(0.0, *_c(pal["glow2"], g2_alpha))
        rg2.add_color_stop_rgba(0.45, *_c(pal["glow2"], g2_alpha * 0.35))
        rg2.add_color_stop_rgba(1.0, *_c(pal["glow2"], 0.0))
        cr.set_source(rg2)
        cr.rectangle(x, y, cw, ch)
        cr.fill()

        # Декоративные тонкие окружности в правом верхнем углу
        ring_alpha = 0.10 if pal["light"] else 0.085
        cr.set_line_width(1.0)
        for rr, aa in ((cw * 0.27, ring_alpha), (cw * 0.40, ring_alpha * 0.55)):
            cr.arc(gx1, gy1, rr, 0, 2 * math.pi)
            cr.set_source_rgba(*_c(pal["text"] if pal["light"] else glow_color,
                                   aa if pal["light"] else aa * 1.1))
            cr.stroke()

        cr.restore()  # снять клип карточки

        # Градиентная рамка
        rounded_rect(cr, x + 0.5, y + 0.5, cw - 1, ch - 1, radius - 0.5)
        border = cairo.LinearGradient(x, y, x + cw, y + ch)
        if pal["light"]:
            border.add_color_stop_rgba(0.0, 1, 1, 1, 0.98)
            border.add_color_stop_rgba(0.45, 1, 1, 1, 0.55)
            border.add_color_stop_rgba(1.0, 0.08, 0.18, 0.37, 0.16)
        else:
            border.add_color_stop_rgba(0.0, 1, 1, 1, 0.42)
            border.add_color_stop_rgba(0.4, 1, 1, 1, 0.16)
            border.add_color_stop_rgba(1.0, 1, 1, 1, 0.06)
        cr.set_source(border)
        cr.set_line_width(1.15)
        cr.stroke()

    # -- состояние и обновление --------------------------------------------
    def _now(self) -> datetime:
        if self._fake_now is not None:
            return self._fake_now
        return datetime.now(timezone.utc)

    def _current_mode(self) -> str:
        if self.state is None:
            return "offpeak"
        if self.state.disabled:
            return "off"
        return "peak" if self.state.is_peak else "offpeak"

    def _refresh(self, force: bool = False) -> None:
        now = self._now()
        try:
            state = logic.get_state(now, self.cfg)
        except Exception as exc:  # pragma: no cover - защита от неожиданностей
            log(f"Ошибка расчёта состояния: {exc}")
            return
        self.state = state
        self._rebuild_chips()
        mode = "off" if state.disabled else ("peak" if state.is_peak else "offpeak")
        m = self.metrics
        pal = self.pal

        # Статус-пилюля
        if force or mode != self._last_mode:
            self._last_mode = mode
            self._set_flag_css(self.status_pill, "status-pill", mode)
            self._set_flag_css(self.status_label, "status-text", mode)
            self.status_label.set_text("ВЫКЛ" if state.disabled else ("ПИК" if state.is_peak else "НЕ ПИК"))
            self.status_dot.set_state(pal, mode, m["dot"])
            self.logo.set_state(m["logo"], pal, state.is_peak)
            self.status_pill.set_tooltip_text(
                "Расписание отключено" if state.disabled else
                ("Сейчас пиковое время DeepSeek" if state.is_peak else "Сейчас непиковое время DeepSeek")
            )
            for tile in self.tile_boxes:
                self._set_flag_css(tile, "tile", mode)
            for num in self.tile_numbers:
                self._set_flag_css(num, "tile-number", mode)
            self.window.queue_draw()

        # Заголовок и подзаголовок
        local_now = state.now_local
        tz = state.timezone
        if tz == logic.DEFAULT_TIMEZONE:
            zone_short = "МСК"
        elif tz == "UTC":
            zone_short = "UTC"
        else:
            zone_short = local_now.tzname() or logic.timezone_short(tz)
        subtitle_time = local_now.strftime("%H:%M:%S" if self.cfg["show_seconds"] else "%H:%M")
        subtitle = f"{SUBTITLE_BASE} · {subtitle_time} {zone_short}"
        if force or subtitle != self._last_subtitle:
            self._last_subtitle = subtitle
            self.subtitle_label.set_text(subtitle)

        if tz == logic.DEFAULT_TIMEZONE:
            schedule_title = "Пиковые часы · МСК"
        else:
            zone_city = logic.timezone_label(tz)
            schedule_title = f"Пиковые часы · {zone_city} · {zone_short}"
        if self.schedule_title.get_text() != schedule_title:
            self.schedule_title.set_text(schedule_title)

        # Подписи и цифры
        if state.disabled:
            caption = "Расписание не задано"
            detail = "откройте настройки"
            digits = ("--", "--", "--")
        else:
            if state.is_peak:
                caption = "До окончания пикового времени"
            else:
                caption = "До пикового времени"
            detail = state.detail_text
            parts = logic.countdown_parts(state.remaining_seconds, bool(self.cfg["show_seconds"]))
            digits = tuple(v for _, v in parts)
            if len(digits) == 2:
                digits = (digits[0], digits[1], "")

        if force or caption != self._last_caption:
            self._last_caption = caption
            self.caption_label.set_text(caption)
        if force or detail != self._last_detail:
            self._last_detail = detail
            self.detail_label.set_text(detail)
        if force or digits != self._last_digits:
            self._last_digits = digits
            for label, value in zip(self.tile_numbers, digits):
                if value:
                    label.set_text(value)

        # Чипы пиковых окон
        chip_windows = [w for w, _ in self._chip_widgets]
        chip_displays = logic.convert_windows_display(chip_windows, tz, state.now_msk.date())
        for (window, label), disp in zip(self._chip_widgets, chip_displays):
            active = state.is_peak and state.current_window == window
            ctx = label.get_style_context()
            if active:
                ctx.add_class("active")
                text = f"● {disp.label}"
            else:
                ctx.remove_class("active")
                text = disp.label
            if label.get_text() != text:
                label.set_text(text)

        # Нижняя подпись
        note = logic.footer_note(self.cfg) if not state.disabled else "Расписание отключено — задайте окна и дни"
        if self.footer_label.get_text() != note:
            self.footer_label.set_text(note)

        self._update_balance()

        # Шкала суток
        if self.cfg["show_timeline"]:
            self.timeline_area.queue_draw()

    # -- баланс DeepSeek ---------------------------------------------------
    def _set_balance_text(self, result: balance_mod.BalanceResult | None) -> None:
        ctx = self.balance_label.get_style_context()
        ctx.remove_class("ok")
        ctx.remove_class("error")
        if result is None:
            text = "Баланс DeepSeek: загрузка…"
            ctx.add_class("error")
        else:
            text = result.display()
            if result.status == "ok":
                if not result.is_available:
                    text += " · недоступен"
                ctx.add_class("ok")
            else:
                ctx.add_class("error")
        if self.balance_label.get_text() != text:
            self.balance_label.set_text(text)

    def _update_balance(self) -> None:
        if not self.cfg.get("show_balance"):
            return
        key = (self.cfg.get("api_key") or "").strip()
        if not key:
            self._balance_result = balance_mod.no_key_result()
            self._set_balance_text(self._balance_result)
            return
        if self._balance_key != key or self._balance_result is None:
            self._balance_key = key
            self._balance_result = balance_mod.load_cached_result(key)
            self._balance_next_fetch = 0.0
        if self._balance_result is not None:
            self._set_balance_text(self._balance_result)
        now = datetime.now(timezone.utc).timestamp()
        if self._balance_thread is not None and self._balance_thread.is_alive():
            return
        if now < self._balance_next_fetch:
            return
        self._balance_thread = threading.Thread(
            target=self._balance_worker, args=(key,), daemon=True
        )
        self._balance_thread.start()

    def _balance_worker(self, key: str) -> None:
        try:
            result = balance_mod.fetch_balance(key)
        except Exception as exc:  # pragma: no cover
            result = balance_mod.BalanceResult(
                ok=False, status="error", error=str(exc),
                fetched_at=datetime.now(timezone.utc).timestamp(),
            )
        GLib.idle_add(self._on_balance_fetched, result, key)

    def _on_balance_fetched(self, result: balance_mod.BalanceResult, key: str) -> bool:
        self._balance_thread = None
        if not self.cfg.get("show_balance"):
            return False
        if (self.cfg.get("api_key") or "").strip() != key:
            return False
        result = balance_mod.apply_daily_change(result, key)
        self._balance_result = result
        self._set_balance_text(result)
        balance_mod.save_cache(result, key)
        self._balance_next_fetch = (
            datetime.now(timezone.utc).timestamp() + self._balance_interval
        )
        return False

    def _on_tick(self):
        if self._quitting:
            return False
        self._refresh()
        self._tick_counter += 1
        if self._tick_counter % 20 == 0:  # раз в 5 секунд проверяем позицию
            self._position_current()
        return True

    # -- геометрия и позиционирование -------------------------------------
    def _schedule_geometry(self) -> None:
        GLib.idle_add(self._resize_and_position)
        GLib.timeout_add(80, lambda: (self._resize_and_position(), False)[1])

    def _resize_and_position(self) -> bool:
        total_w = self.metrics["card_w"] + 2 * PAD
        self.window.set_size_request(total_w, -1)
        try:
            # get_preferred_height_for_width уже включает внешние поля content (PAD).
            _min_h, nat_h = self.content.get_preferred_height_for_width(self.metrics["card_w"])
            total_h = int(math.ceil(nat_h))
        except Exception:
            total_h = -1
        if total_h > 0:
            self.window.resize(total_w, total_h)
            self._position_window(total_w, total_h)
        else:
            self.window.queue_resize()
        return False

    def _get_workarea(self) -> Gdk.Rectangle:
        display = Gdk.Display.get_default()
        if display is not None:
            monitor = display.get_primary_monitor() or display.get_monitor(0)
            if monitor is not None:
                wa = monitor.get_workarea()
                if wa.width > 0 and wa.height > 0:
                    return wa
        screen = Gdk.Screen.get_default()
        return Gdk.Rectangle(0, 0, screen.get_width(), screen.get_height())

    def _position_window(self, total_w: int, total_h: int) -> None:
        wa = self._get_workarea()
        cfg = self.cfg
        margin = int(cfg["margin"])
        card_w = total_w - 2 * PAD
        card_h = total_h - 2 * PAD
        position = cfg["position"]

        if position == "free" and cfg.get("custom_x") is not None and cfg.get("custom_y") is not None:
            win_x = int(cfg["custom_x"])
            win_y = int(cfg["custom_y"])
        else:
            if position.endswith("left"):
                win_x = wa.x + margin - PAD
            else:
                win_x = wa.x + wa.width - margin - card_w - PAD
            if position.startswith("top"):
                win_y = wa.y + margin - PAD
            else:
                win_y = wa.y + wa.height - margin - card_h - PAD

        # Не даём карточке уйти за пределы рабочей области
        min_x = wa.x + 4 - PAD
        max_x = wa.x + wa.width - 4 - PAD - card_w
        min_y = wa.y + 4 - PAD
        max_y = wa.y + wa.height - 4 - PAD - card_h
        if max_x >= min_x:
            win_x = max(min_x, min(max_x, win_x))
        else:
            win_x = wa.x + (wa.width - total_w) // 2
        if max_y >= min_y:
            win_y = max(min_y, min(max_y, win_y))
        else:
            win_y = wa.y + (wa.height - total_h) // 2

        geometry = (int(win_x), int(win_y))
        try:
            cur = self.window.get_position()
        except Exception:
            cur = None
        if geometry != cur:
            self.window.move(*geometry)
            self._last_geometry = geometry
        elif geometry != self._last_geometry:
            self.window.move(*geometry)
            self._last_geometry = geometry

    def _position_current(self) -> None:
        try:
            w, h = self.window.get_size()
            if w > 0 and h > 0:
                self._position_window(w, h)
        except Exception:
            pass

    # -- файл настроек -----------------------------------------------------
    def _setup_file_monitor(self) -> None:
        try:
            if not self.config_path.exists():
                config_mod.save_config(self.cfg, self.config_path)
            self._arm_monitor()
        except Exception as exc:
            log(f"Не удалось настроить слежение за конфигом: {exc}")

    def _arm_monitor(self) -> None:
        try:
            if self._monitor is not None:
                self._monitor.cancel()
                self._monitor = None
            gfile = Gio.File.new_for_path(str(self.config_path))
            self._monitor = gfile.monitor_file(Gio.FileMonitorFlags.WATCH_MOVES, None)
            self._monitor.connect("changed", self._on_config_changed)
        except Exception as exc:
            log(f"Ошибка мониторинга конфигурации: {exc}")

    def _on_config_changed(self, *_args) -> None:
        if self._pending_reload is not None:
            return
        self._pending_reload = GLib.timeout_add(220, self._reload_config)

    def _reload_config(self) -> bool:
        self._pending_reload = None
        try:
            new_cfg = config_mod.load_config(self.config_path)
        except Exception as exc:
            log(f"Ошибка загрузки настроек: {exc}")
            self._arm_monitor()
            return False
        if new_cfg != self.cfg:
            log("Настройки изменены — применяю")
            self._apply_config(new_cfg)
        self._arm_monitor()
        return False

    # -- действия ----------------------------------------------------------
    def _open_settings(self) -> None:
        script = Path(__file__).resolve().with_name("settings.py")
        if not script.exists():
            log(f"Файл настроек не найден: {script}")
            return
        env = os.environ.copy()
        env.pop("GDK_BACKEND", None)  # настройки — обычное окно, пусть будет Wayland
        env["DEEPSEEK_WIDGET_CONFIG"] = str(self.config_path)
        try:
            subprocess.Popen(
                [sys.executable, str(script)],
                env=env,
                start_new_session=True,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
        except Exception as exc:
            log(f"Не удалось запустить настройки: {exc}")

    def _event_on_button(self, event) -> bool:
        try:
            widget = Gtk.get_event_widget(event)
        except Exception:
            widget = None
        while widget is not None:
            if isinstance(widget, Gtk.Button):
                return True
            widget = widget.get_parent()
        return False

    def _on_window_button_press(self, _widget, event):
        if event.button == 3:
            self.menu.popup_at_pointer(event)
            return True
        if event.button == 1 and not self._event_on_button(event):
            x, y = self.window.get_position()
            self._drag_start = (event.x_root, event.y_root, x, y)
            self._drag_origin = (x, y)
            self._dragging = False
            return True
        return False

    def _on_window_motion(self, _widget, event):
        if self._drag_start is None:
            return False
        sx, sy, ox, oy = self._drag_start
        dx = event.x_root - sx
        dy = event.y_root - sy
        if abs(dx) >= 3 or abs(dy) >= 3:
            self._dragging = True
        if self._dragging:
            nx = int(round(ox + dx))
            ny = int(round(oy + dy))
            if self._last_geometry != (nx, ny):
                self.window.move(nx, ny)
                self._last_geometry = (nx, ny)
            return True
        return False

    def _on_window_button_release(self, _widget, event):
        if event.button != 1 or self._drag_start is None:
            return False
        was_dragging = self._dragging
        self._drag_start = None
        self._drag_origin = None
        self._dragging = False
        if was_dragging:
            x, y = self.window.get_position()
            self._save_free_position(x, y)
        return True

    def _save_free_position(self, x: int, y: int) -> None:
        new_cfg = config_mod.normalize_config(
            dict(self.cfg, position="free", custom_x=int(x), custom_y=int(y))
        )
        self.cfg = new_cfg
        self._last_geometry = (int(x), int(y))
        try:
            config_mod.save_config(new_cfg, self.config_path)
        except Exception as exc:
            log(f"Не удалось сохранить позицию виджета: {exc}")
        self._position_current()

    def _on_window_map_event(self, *_args) -> bool:
        try:
            self.window.set_urgency_hint(False)
        except Exception:
            pass
        return False

    def _on_destroy(self, *_args) -> None:
        self._quitting = True
        if getattr(self, "_tick_id", None):
            GLib.source_remove(self._tick_id)
            self._tick_id = None
        if self._monitor is not None:
            try:
                self._monitor.cancel()
            except Exception:
                pass
            self._monitor = None
        Gtk.main_quit()

    def quit(self) -> None:
        self.window.destroy()

    def show(self) -> None:
        self.window.show_all()
        # show_all мог показать скрытые элементы — применим видимость ещё раз
        self.timeline_area.set_visible(bool(self.cfg["show_timeline"]))
        self.tile_boxes[2].set_visible(bool(self.cfg["show_seconds"]))
        self._schedule_geometry()

    # -- снимок для визуальной проверки -----------------------------------
    def _take_snapshot(self) -> bool:
        path = self._snapshot_path
        try:
            gw = self.window.get_window()
            if gw is None:
                log("Снимок: окно ещё не реализовано")
                self.window.destroy()
                return False
            w = gw.get_width()
            h = gw.get_height()
            pb = Gdk.pixbuf_get_from_window(gw, 0, 0, w, h)
            if pb is None:
                log("Снимок: pixbuf пуст")
            else:
                pb.savev(path, "png", [], [])
                print(f"snapshot: {path} {w}x{h}", flush=True)
        except Exception as exc:
            log(f"Ошибка снимка: {exc}\n{traceback.format_exc()}")
        self.window.destroy()
        return False


def _parse_fake_now(value: str) -> datetime:
    value = value.strip()
    if value.endswith("Z"):
        value = value[:-1] + "+00:00"
    dt = datetime.fromisoformat(value)
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=logic.MSK)
    return dt


def _acquire_lock() -> object | None:
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    lock_file = CACHE_DIR / "widget.lock"
    fh = open(lock_file, "w", encoding="utf-8")
    try:
        fcntl.flock(fh.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        fh.close()
        return None
    fh.write(str(os.getpid()))
    fh.flush()
    return fh


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="DeepSeek Peak Widget")
    parser.add_argument("--config", help="путь к файлу настроек")
    parser.add_argument("--snapshot", help="сохранить PNG-снимок окна и выйти")
    parser.add_argument("--fake-now", help="зафиксировать время (ISO 8601) для проверки")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    opts = parse_args(argv)
    if opts.config:
        config_path = Path(opts.config).expanduser()
    else:
        config_path = config_mod.config_path()

    lock = None
    if not opts.snapshot:
        lock = _acquire_lock()
        if lock is None:
            log("Виджет уже запущен — выхожу")
            return 0

    def excepthook(exc_type, exc, tb):
        log("Необработанное исключение:\n" + "".join(traceback.format_exception(exc_type, exc, tb)))
        sys.__excepthook__(exc_type, exc, tb)

    sys.excepthook = excepthook

    try:
        cfg = config_mod.load_config(config_path)
        if not opts.snapshot:
            if not config_path.exists():
                config_mod.save_config(cfg, config_path)
            log(f"Запуск виджета, конфиг: {config_path}")
        app = DeepSeekWidget(cfg, config_path, opts)
        app.show()
        GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGINT, lambda: (app.quit(), False)[1])
        GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, signal.SIGTERM, lambda: (app.quit(), False)[1])
        Gtk.main()
        return 0
    except Exception:
        log("Критическая ошибка:\n" + traceback.format_exc())
        return 1


if __name__ == "__main__":
    sys.exit(main())
