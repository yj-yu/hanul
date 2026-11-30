"""Shared pixel-art helpers for the painters, following /docs pixel rules: hue-shifted ramps and selective outlines."""
from __future__ import annotations

import colorsys

from PIL import Image

INK = (34, 26, 30)


def ramp(rgb: tuple[int, int, int], amount: float) -> tuple[int, int, int]:
    """A step along a hue-shifted ramp: darker turns to blue-violet and gains saturation, lighter turns warm and pales."""
    r, g, b = (c / 255 for c in rgb)
    h, s, v = colorsys.rgb_to_hsv(r, g, b)
    hue = h * 360
    t = abs(amount)
    target = 245 if amount < 0 else 50
    turn = (28 if amount < 0 else 18) * t * min(1.0, s * 3)
    diff = ((target - hue + 540) % 360) - 180
    hue = (hue + max(-turn, min(turn, diff))) % 360
    if amount < 0:
        v *= 1 - t
        s = min(1.0, s + 0.12 * t)
    else:
        v += (1 - v) * t
        s *= 1 - 0.45 * t
    r, g, b = colorsys.hsv_to_rgb(hue / 360, s, v)
    return (round(r * 255), round(g * 255), round(b * 255))


def mix(a: tuple[int, int, int], b: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))  # type: ignore[return-value]


def selout(img: Image.Image) -> Image.Image:
    """Adds a one-pixel outline: dark steps of the colour it wraps on the lit top and left, ink on the bottom and right."""
    out = img.copy()
    p = img.load()
    w, h = img.size
    for y in range(h):
        for x in range(w):
            if p[x, y][3]:
                continue
            below = y + 1 < h and p[x, y + 1][3]
            above = y > 0 and p[x, y - 1][3]
            left = x > 0 and p[x - 1, y][3]
            right = x + 1 < w and p[x + 1, y][3]
            if not (below or above or left or right):
                continue
            if above or left:
                # The open pixel sits under or right of the shape: the shadow side, full ink.
                out.putpixel((x, y), (*INK, 255))
                continue
            src = p[x, y + 1] if below else p[x + 1, y]
            step = ramp(src[:3], -0.5)
            out.putpixel((x, y), (*mix(step, INK, 0.25), 255))
    return out
