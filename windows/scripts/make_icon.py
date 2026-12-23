#!/usr/bin/env python3
"""Генерация icon.png (256x256) и icon.ico (16–256) для Windows-виджета.

Повторяет assets/icon.svg: скруглённый квадрат с градиентом, блик, рамка,
четырёхлучевая искра и две точки-спутника. Требуется python3-cairo и Pillow.
"""
from __future__ import annotations

import math
from pathlib import Path

import cairo
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
S = 256
SCALE = 2  # рисуем в 512x512 и уменьшаем для сглаживания


def hex_rgb(value: str) -> tuple[float, float, float]:
    h = value.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))  # type: ignore[return-value]


def rounded_rect(cr: cairo.Context, x: float, y: float, w: float, h: float, r: float) -> None:
    cr.new_sub_path()
    cr.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    cr.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    cr.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    cr.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    cr.close_path()


def render(size: int) -> Image.Image:
    px = size * SCALE
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, px, px)
    cr = cairo.Context(surface)
    cr.scale(SCALE * size / S, SCALE * size / S)  # координаты SVG 256x256
    k = S / 256.0

    # Мягкая тень (несколько полупрозрачных слоёв)
    for i in range(8, 0, -1):
        grow = i * 1.2 * k
        rounded_rect(cr, 18 * k - grow, 18 * k + 6 * k - grow * 0.4,
                     220 * k + 2 * grow, 220 * k + 2 * grow * 0.8, 62 * k + grow)
        cr.set_source_rgba(0.10, 0.06, 0.24, 0.035)
        cr.fill()

    # Основной градиент
    x, y, w, h, r = 18 * k, 18 * k, 220 * k, 220 * k, 62 * k
    rounded_rect(cr, x, y, w, h, r)
    grad = cairo.LinearGradient(x, y, x + w, y + h)
    grad.add_color_stop_rgb(0.0, *hex_rgb("#8E7CFF"))
    grad.add_color_stop_rgb(0.55, *hex_rgb("#5B8CFF"))
    grad.add_color_stop_rgb(1.0, *hex_rgb("#22D3EE"))
    cr.set_source(grad)
    cr.fill()

    # Блик
    cr.save()
    rounded_rect(cr, x, y, w, h, r)
    cr.clip()
    sheen = cairo.LinearGradient(x, y, x + w * 0.65, y + h * 0.8)
    sheen.add_color_stop_rgba(0.0, 1, 1, 1, 0.34)
    sheen.add_color_stop_rgba(0.55, 1, 1, 1, 0.05)
    sheen.add_color_stop_rgba(1.0, 1, 1, 1, 0.0)
    cr.set_source(sheen)
    cr.paint()
    cr.restore()

    # Тонкая рамка
    rounded_rect(cr, 19.5 * k, 19.5 * k, 217 * k, 217 * k, 60.5 * k)
    cr.set_source_rgba(1, 1, 1, 0.35)
    cr.set_line_width(3 * k)
    cr.stroke()

    # Искра (4-лучевая звезда с вогнутыми лучами)
    cr.move_to(116 * k, 58 * k)
    cr.curve_to(121 * k, 92 * k, 132 * k, 103 * k, 162 * k, 110 * k)
    cr.curve_to(132 * k, 117 * k, 121 * k, 128 * k, 116 * k, 162 * k)
    cr.curve_to(111 * k, 128 * k, 100 * k, 117 * k, 70 * k, 110 * k)
    cr.curve_to(100 * k, 103 * k, 111 * k, 92 * k, 116 * k, 58 * k)
    cr.close_path()
    cr.set_source_rgba(1, 1, 1, 0.97)
    cr.fill()

    # Точки-спутники
    cr.arc(174 * k, 166 * k, 14 * k, 0, 2 * math.pi)
    cr.set_source_rgba(1, 1, 1, 0.94)
    cr.fill()
    cr.arc(80 * k, 176 * k, 6 * k, 0, 2 * math.pi)
    cr.set_source_rgba(1, 1, 1, 0.72)
    cr.fill()

    surface.flush()
    raw_tmp = ASSETS / ".icon-render.png"
    surface.write_to_png(str(raw_tmp))
    img = Image.open(raw_tmp).convert("RGBA")
    raw_tmp.unlink(missing_ok=True)
    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    ASSETS.mkdir(parents=True, exist_ok=True)
    big = render(256)
    big.save(ASSETS / "icon.png", "PNG")
    # ICO: 256 + уменьшенные копии (Pillow сам масштабирует из 256x256)
    big.save(ASSETS / "icon.ico", format="ICO", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("OK:", ASSETS / "icon.png", ASSETS / "icon.ico")


if __name__ == "__main__":
    main()
