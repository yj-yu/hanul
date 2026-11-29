"""Weather particles: rain streaks with a bright head and a fading tail, crown splashes, snowflakes of several shapes,
soft fog banks dithered at their edges (no smooth gradients), forked lightning with a glow, and the map's falling
petals and turning leaves. Particles carry no outline; their light comes from the colour ramp and from alpha.
"""
from __future__ import annotations

import math
import random

from PIL import Image

from pixel import ramp

RAIN = (206, 222, 246)
RAIN_HEAD = (240, 246, 255)
SNOW = (250, 251, 255)
SNOW_SHADE = ramp(SNOW, -0.16)
FOG = (222, 226, 232)
BOLT = (250, 248, 255)
BOLT_GLOW = (170, 186, 255)
PETAL = (243, 183, 198)
PETAL_LIGHT = ramp(PETAL, 0.3)
PETAL_DARK = ramp(PETAL, -0.2)
LEAF = [(217, 139, 58), (185, 97, 42), (226, 176, 74)]

BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def put(img: Image.Image, x: int, y: int, c, a: int = 255) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, a))


def drop(length: int, width: int) -> Image.Image:
    """A slanting streak, its head at the bottom: brightest and most opaque at the head, thinning up the tail."""
    img = new(width + length // 5 + 1, length)
    for i in range(length):
        t = i / (length - 1)          # 0 at tail (top), 1 at head (bottom)
        x = round((length - 1 - i) / 5)
        a = round(40 + 200 * t * t)
        c = RAIN_HEAD if i >= length - 2 else RAIN
        for w in range(width):
            put(img, x + w, i, c, a if w == 0 else a // 2)
    return img


def splash(frame: int) -> Image.Image:
    """A crown splash in four frames: a ring of droplets thrown up and out, then falling back."""
    img = new(9, 6)
    rise = [1, 3, 3, 1][frame]
    spread = [1, 2, 3, 4][frame]
    a = [230, 210, 150, 80][frame]
    put(img, 4 - spread, 5 - max(0, rise - 1), RAIN_HEAD, a)
    put(img, 4 + spread, 5 - max(0, rise - 1), RAIN_HEAD, a)
    put(img, 4 - spread // 2 - 1, 5 - rise, RAIN, a)
    put(img, 4 + spread // 2 + 1, 5 - rise, RAIN, a)
    for x in range(4 - spread, 5 + spread):
        put(img, x, 5, RAIN, a // 2)
    return img


def flake(kind: int) -> Image.Image:
    """Snowflakes: a dot, a soft plus, a sparkle and a big soft near flake out of focus."""
    if kind == 0:
        img = new(2, 2)
        put(img, 0, 0, SNOW)
        put(img, 1, 0, SNOW, 160)
        put(img, 0, 1, SNOW, 160)
        put(img, 1, 1, SNOW_SHADE, 120)
        return img
    if kind == 1:
        img = new(3, 3)
        put(img, 1, 1, SNOW)
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            put(img, 1 + dx, 1 + dy, SNOW, 150)
        return img
    if kind == 2:
        img = new(5, 5)
        put(img, 2, 2, SNOW)
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            put(img, 2 + dx, 2 + dy, SNOW_SHADE, 220)
            put(img, 2 + 2 * dx, 2 + 2 * dy, SNOW, 140)
        for dx, dy in ((1, 1), (-1, -1), (1, -1), (-1, 1)):
            put(img, 2 + dx, 2 + dy, SNOW, 90)
        return img
    # A near flake, out of focus: a soft round blob, brightest at its upper left.
    img = new(4, 4)
    for y in range(4):
        for x in range(4):
            corner = (x in (0, 3)) and (y in (0, 3))
            if corner:
                continue
            edge = x in (0, 3) or y in (0, 3)
            put(img, x, y, SNOW if (x + y) < 4 else SNOW_SHADE, 130 if edge else 235)
    return img


def fog(seed: int) -> Image.Image:
    """A fog bank: overlapping soft lobes, filled by an ordered (Bayer) dither so the edge breaks into pixels."""
    rng = random.Random(seed)
    w, h = 128, 48
    img = new(w, h)
    lobes = [(rng.uniform(24, w - 24), rng.uniform(18, h - 14), rng.uniform(18, 34), rng.uniform(10, 16)) for _ in range(6)]
    for y in range(h):
        for x in range(w):
            d = max(0.0, max(1 - ((x - cx) / rx) ** 2 - ((y - cy) / ry) ** 2 for cx, cy, rx, ry in lobes))
            if d <= 0:
                continue
            level = d * 16
            if level <= BAYER[y % 4][x % 4]:
                continue
            shade = FOG if y < h * 0.55 else ramp(FOG, -0.08)
            put(img, x, y, shade, round(70 + 90 * min(1.0, d * 1.6)))
    return img


def bolt(seed: int) -> Image.Image:
    """A forked lightning bolt, a white core with a blue glow, zig-zagging down with a branch or two."""
    rng = random.Random(seed)
    w, h = 40, 140
    img = new(w, h)

    def walk(x: float, y: int, end: int, branch: bool) -> None:
        while y < end:
            step = rng.randint(4, 9)
            nx = max(3, min(w - 4, x + rng.uniform(-5, 5)))
            for k in range(step):
                t = k / step
                px, py = round(x + (nx - x) * t), y + k
                for gx in (-1, 1):
                    put(img, px + gx, py, BOLT_GLOW, 150 if not branch else 90)
                put(img, px, py, BOLT, 255 if not branch else 200)
            x, y = nx, y + step
            if not branch and rng.random() < 0.18 and y < end - 30:
                walk(x, y, min(end, y + rng.randint(18, 34)), True)

    walk(w / 2, 0, h, False)
    return img


def petal(frame: int) -> Image.Image:
    """A blossom petal turning as it falls: broad, edge-on, broad the other way."""
    img = new(4, 3)
    if frame == 1:
        put(img, 0, 1, PETAL_DARK)
        put(img, 1, 1, PETAL)
        put(img, 2, 1, PETAL_LIGHT)
        return img
    put(img, 1, 0, PETAL_LIGHT if frame == 0 else PETAL)
    put(img, 0, 1, PETAL)
    put(img, 1, 1, PETAL_LIGHT)
    put(img, 2, 1, PETAL)
    put(img, 1, 2, PETAL_DARK)
    put(img, 2, 0 if frame == 0 else 2, PETAL_DARK)
    return img


def leaf(colour: tuple[int, int, int], frame: int) -> Image.Image:
    """An autumn leaf with a stem, turning over in three frames."""
    img = new(4, 4)
    dark = ramp(colour, -0.3)
    light = ramp(colour, 0.25)
    shapes = [[(1, 0), (0, 1), (1, 1), (2, 1), (1, 2)], [(1, 1), (2, 1), (1, 2)], [(2, 0), (1, 1), (2, 1), (3, 1), (2, 2)]]
    for i, (x, y) in enumerate(shapes[frame]):
        put(img, x, y, light if i == 0 else colour)
    put(img, 0 if frame != 2 else 3, 3, dark)
    return img


def build() -> dict[str, tuple[list[Image.Image], int]]:
    return {
        "drop": ([drop(6, 1), drop(8, 1), drop(10, 1)], 0),
        "splash": ([splash(f) for f in range(4)], 20),
        "flake": ([flake(k) for k in range(4)], 0),
        "fog": ([fog(s) for s in (3, 7, 11)], 0),
        "bolt": ([bolt(s) for s in (5, 9)], 0),
        "petal": ([petal(f) for f in range(3)], 6),
        "leaf": ([leaf(c, f) for c in LEAF for f in range(3)], 6),
    }
