#!/usr/bin/env python3
"""Paints the campaign map's close-up detail sheet: six seamless 64x64 tiles of pixel-scale texture the terrain shader
lays over the painted relief once the player zooms in far enough that one map texel covers several screen pixels.

This is detail mapping, the old trick of real-time terrain: the painted picture gives the large forms and colours, and
a small repeating texture adds the grain the picture is too coarse to hold. The tiles store light, not colour: the red
channel is 128 where the tile leaves the ground as painted, brighter where it lights it (toward a warm highlight) and
darker where it shades it (toward a cool shadow), so one tile serves every season and biome.

Tiles, left to right: grass (tufts), woods (a canopy of round crowns lit from the top left), rock (strata and scree),
sand (wind ripples), snow (drifts and sparkle), fields (furrows).

Usage:  python3 tools/mappaint/detail.py --out client/assets/maps
"""
from __future__ import annotations

import argparse
import pathlib

import numpy as np
from PIL import Image

T = 64
TILES = ["grass", "woods", "rock", "sand", "snow", "fields"]

# light levels: 128 neutral; the painters use a few fixed steps, never a smooth ramp, so the grain stays pixel art
DEEP, SHADE, DIM, FLAT, LIT, BRIGHT = 40, 78, 104, 128, 158, 190


def put(a: np.ndarray, x: int, y: int, v: int) -> None:
    a[y % T, x % T] = v


def grass(rng: np.random.Generator) -> np.ndarray:
    a = np.full((T, T), FLAT, dtype=np.uint8)
    # soft clumps first: a few darker patches so the lawn is not a uniform speckle
    for _ in range(14):
        cx, cy, r = rng.integers(0, T), rng.integers(0, T), rng.integers(3, 7)
        for y in range(-r, r + 1):
            for x in range(-r, r + 1):
                if x * x + y * y * 1.6 <= r * r and rng.random() < 0.85:
                    put(a, cx + x, cy + y, DIM)
    # tufts: a lit blade with its shadow just below and right
    for _ in range(150):
        x, y = rng.integers(0, T), rng.integers(0, T)
        put(a, x, y, LIT)
        if rng.random() < 0.5:
            put(a, x + 1, y - 1, LIT)
        put(a, x, y + 1, SHADE)
        if rng.random() < 0.3:
            put(a, x - 1, y, LIT)
    return a


def woods(rng: np.random.Generator) -> np.ndarray:
    """Crowns packed on a jittered grid, drawn back to front so lower crowns overlap higher ones like a real canopy."""
    a = np.full((T, T), DEEP, dtype=np.uint8)
    crowns = []
    step = 7
    for gy in range(0, T, step):
        for gx in range(0, T, step):
            crowns.append((gx + rng.integers(-2, 3) + (step // 2 if (gy // step) % 2 else 0), gy + rng.integers(-2, 3),
                           int(rng.integers(3, 6))))
    crowns.sort(key=lambda c: c[1])
    for cx, cy, r in crowns:
        for y in range(-r, r + 1):
            for x in range(-r, r + 1):
                d = x * x + y * y
                if d > r * r + r * 0.6:
                    continue
                # light from the top left: lit cap, flat body, shaded lower right rim (sel-out, not a black ring)
                lean = (x + y) / (r * 1.6)
                if d >= (r - 1) * (r - 1) and lean > 0.25:
                    v = SHADE
                elif lean < -0.55 and d < (r - 1) * (r - 1):
                    v = BRIGHT
                elif lean < -0.05:
                    v = LIT
                elif lean < 0.45:
                    v = FLAT
                else:
                    v = DIM
                put(a, cx + x, cy + y, v)
    return a


def rock(rng: np.random.Generator) -> np.ndarray:
    a = np.full((T, T), FLAT, dtype=np.uint8)
    # strata: slanted ledges, lit on top, shaded underneath, broken into lengths
    for _ in range(26):
        x, y = rng.integers(0, T), rng.integers(0, T)
        length = int(rng.integers(5, 14))
        for i in range(length):
            yy = y + (i // 4)
            put(a, x + i, yy, LIT)
            put(a, x + i, yy + 1, SHADE)
            if rng.random() < 0.25:
                put(a, x + i, yy + 2, DIM)
    # scree: small stones with a shadow
    for _ in range(70):
        x, y = rng.integers(0, T), rng.integers(0, T)
        put(a, x, y, BRIGHT if rng.random() < 0.3 else LIT)
        put(a, x + 1, y + 1, SHADE)
    # cracks
    for _ in range(8):
        x, y = int(rng.integers(0, T)), int(rng.integers(0, T))
        for _ in range(int(rng.integers(4, 10))):
            put(a, x, y, DEEP)
            x += int(rng.integers(0, 2))
            y += 1
    return a


def sand(rng: np.random.Generator) -> np.ndarray:
    """Wind ripples: wavy lines across the tile, each a lit crest over a shaded lee, wrapping seamlessly."""
    a = np.full((T, T), FLAT, dtype=np.uint8)
    for row in range(0, T, 6):
        phase = rng.uniform(0, 2 * np.pi)
        amp = rng.uniform(0.8, 1.8)
        for x in range(T):
            y = row + int(round(amp * np.sin(2 * np.pi * x / T * 2 + phase)))
            if rng.random() < 0.9:
                put(a, x, y, LIT)
                put(a, x, y + 1, DIM)
            if rng.random() < 0.15:
                put(a, x, y - 1, LIT)
    for _ in range(40):
        put(a, int(rng.integers(0, T)), int(rng.integers(0, T)), DIM)
    return a


def snow(rng: np.random.Generator) -> np.ndarray:
    a = np.full((T, T), FLAT, dtype=np.uint8)
    # drifts: long soft dunes of snow, a shaded hollow behind a bright lip
    for _ in range(16):
        x, y = rng.integers(0, T), rng.integers(0, T)
        length = int(rng.integers(8, 20))
        for i in range(length):
            put(a, x + i, y + int(round(np.sin(i / 3.0))), BRIGHT if i % 5 else LIT)
            put(a, x + i, y + 1 + int(round(np.sin(i / 3.0))), DIM)
    for _ in range(30):
        put(a, int(rng.integers(0, T)), int(rng.integers(0, T)), 230)
    return a


def fields(rng: np.random.Generator) -> np.ndarray:
    a = np.full((T, T), FLAT, dtype=np.uint8)
    for y in range(T):
        if y % 3 == 0:
            a[y, :] = LIT
        elif y % 3 == 2:
            a[y, :] = DIM
    # stooks and weeds break the rows up a little
    for _ in range(30):
        x, y = int(rng.integers(0, T)), int(rng.integers(0, T))
        put(a, x, y, BRIGHT)
        put(a, x + 1, y + 1, SHADE)
    return a


def paint() -> Image.Image:
    rng = np.random.default_rng(20261130)
    painters = {"grass": grass, "woods": woods, "rock": rock, "sand": sand, "snow": snow, "fields": fields}
    sheet = np.zeros((T, T * len(TILES), 4), dtype=np.uint8)
    for i, name in enumerate(TILES):
        tile = painters[name](rng)
        sheet[:, i * T:(i + 1) * T, 0] = tile
        sheet[:, i * T:(i + 1) * T, 1] = tile
        sheet[:, i * T:(i + 1) * T, 2] = tile
        sheet[:, i * T:(i + 1) * T, 3] = 255
    return Image.fromarray(sheet, "RGBA")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default="client/assets/maps")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    paint().save(out / "detail.png", optimize=True)
    keep = out / "detail.png.import"
    if not keep.exists():
        keep.write_text('[remap]\n\nimporter="keep"\n')
    print(f"detail: {len(TILES)} tiles of {T}x{T} -> {out / 'detail.png'}")


if __name__ == "__main__":
    main()
