#!/usr/bin/env python3
"""Paints the battle effects sheet in the game's pixel style: flames, smoke, dust, hit sparks, embers, arrows,
fire arrows, bolts and stones (and, from siege.py, a second sheet of rams, towers, ladders and wrecks), as short animations on one PNG with a JSON atlas (`fx.json`: name -> frame
rectangles and frames per second). Every pixel comes from a small fixed palette and a seeded generator, so the
sheet is the same on every run.

Usage:  python3 tools/fxpaint/paint.py --out client/assets/fx
"""
from __future__ import annotations

import argparse
import json
import math
import pathlib
import random

from PIL import Image

import animals
import banners
import ships
import skills
import weather
import siege

# warm fire ramp from deep ember to white heart, and grey smoke from soot to pale haze
FIRE = [(122, 30, 18), (190, 58, 22), (234, 108, 34), (250, 166, 58), (255, 220, 120), (255, 248, 214)]
SMOKE = [(54, 52, 56), (82, 80, 84), (112, 110, 112), (146, 144, 144), (184, 182, 178)]
DUST = [(120, 100, 70), (152, 130, 94), (184, 164, 124), (212, 196, 160)]
SPARK = [(255, 250, 220), (255, 222, 120), (246, 160, 60)]
WOOD = (139, 90, 43)
WOOD_DARK = (97, 63, 30)
IRON = (184, 190, 196)
IRON_DARK = (120, 124, 130)
FLETCH = (236, 230, 214)
OUTLINE = (34, 24, 20)
STONE = [(96, 92, 86), (132, 126, 116), (166, 160, 148)]


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def put(img: Image.Image, x: int, y: int, c, a: int = 255) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, a))


def bayer(x: int, y: int) -> float:
    m = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
    return (m[y % 4][x % 4] + 0.5) / 16


def flame(frame: int, frames: int, rng: random.Random) -> Image.Image:
    """A flickering tongue of fire 16x24: hot at the base, licking up in a different shape every frame."""
    img = new(16, 24)
    phase = frame / frames * math.tau
    for y in range(24):
        t = y / 23  # 0 top, 1 base
        sway = math.sin(phase + t * 5.0) * (1 - t) * 2.4
        width = (1.0 + 4.6 * math.sin(min(1.0, t * 1.15) * math.pi * 0.62) ** 1.3) * (1 - max(0.0, t - 0.82) * 1.6)
        lick = 0.9 * math.sin(phase * 2 + y * 0.9)
        cx = 7.5 + sway
        for x in range(16):
            d = abs(x - cx) / max(0.6, width + lick * (1 - t))
            if d > 1:
                continue
            heat = (1 - d) * 0.75 + t * 0.55 - 0.15
            heat += (bayer(x, y + frame) - 0.5) * 0.16
            if heat < 0.12:
                continue
            idx = min(len(FIRE) - 1, int(heat * len(FIRE)))
            put(img, x, y, FIRE[idx])
    # a few loose sparks above the tongue
    for _ in range(2):
        sx, sy = rng.randrange(4, 12), rng.randrange(0, 6)
        put(img, sx, sy, FIRE[4])
    return img


def puff(frame: int, frames: int, ramp, size: int, rng: random.Random, rise: float, spread: float) -> Image.Image:
    """A round cloud that grows, drifts and thins out: smoke when rise is high, dust when it hugs the ground."""
    img = new(size, size)
    t = frame / (frames - 1)
    blobs = [(rng.uniform(-0.35, 0.35), rng.uniform(-0.2, 0.25), rng.uniform(0.55, 0.9)) for _ in range(5)]
    radius = size * (0.2 + spread * t)
    cy0 = size * (0.72 - rise * t)
    cx0 = size / 2 + size * 0.06 * t
    fade = 1 - t ** 1.6
    for y in range(size):
        for x in range(size):
            best = 0.0
            for bx, by, br in blobs:
                dx = (x + 0.5 - (cx0 + bx * radius * 1.5)) / (radius * br)
                dy = (y + 0.5 - (cy0 + by * radius * 1.2)) / (radius * br * 0.85)
                best = max(best, 1 - (dx * dx + dy * dy))
            if best <= 0:
                continue
            light = best * 0.8 + (1 - y / size) * 0.25 + (bayer(x, y) - 0.5) * 0.3
            if best * fade + (bayer(x + 1, y + 2) - 0.5) * 0.35 < 0.18:
                continue
            idx = max(0, min(len(ramp) - 1, int(light * len(ramp))))
            put(img, x, y, ramp[idx], int(255 * (0.55 + 0.45 * fade)))
    return img


def spark(frame: int) -> Image.Image:
    """A hit flash 16x16: a white star that bursts into flying chips."""
    img = new(16, 16)
    c = 7.5
    rays = [(1, 0), (-1, 0), (0, 1), (0, -1), (0.7, 0.7), (-0.7, 0.7), (0.7, -0.7), (-0.7, -0.7)]
    for k, (dx, dy) in enumerate(rays):
        long = k < 4
        start = frame * 1.6
        length = (4.5 if long else 3.0) - frame * 0.8
        for s in range(int(max(0, length)) + 1):
            r = start + s
            put(img, round(c + dx * r), round(c + dy * r), SPARK[min(2, s // 2 + frame // 2)])
    if frame < 2:
        for x in range(6, 10):
            for y in range(6, 10):
                if abs(x - c) + abs(y - c) < 2.6 - frame:
                    put(img, x, y, SPARK[0])
    return img


def ember(frame: int) -> Image.Image:
    img = new(4, 4)
    shapes = [[(1, 1), (2, 1), (1, 2), (2, 2)], [(1, 1), (2, 2), (1, 2)], [(2, 1), (1, 2)]]
    for i, (x, y) in enumerate(shapes[frame]):
        put(img, x, y, FIRE[4 if i == 0 else 3])
    return img


def arrow(fire: bool, frame: int) -> Image.Image:
    """An arrow pointing right, 12x5, its grip-less shaft centred on row 2; a fire arrow trails flame."""
    img = new(12, 5)
    for x in range(2, 9):
        put(img, x, 2, WOOD)
    put(img, 9, 2, IRON)
    put(img, 10, 2, IRON)
    put(img, 9, 1, IRON_DARK)
    put(img, 9, 3, IRON_DARK)
    put(img, 11, 2, IRON_DARK)
    for x in (2, 3):
        put(img, x, 1, FLETCH)
        put(img, x, 3, FLETCH)
    if fire:
        tail = [(8, 1, 4), (9, 1, 3), (7, 1, 3), (8, 3, 3), (7, 3, 2), (6, 1, 2), (6, 3, 1)]
        for x, y, heat in tail:
            if (x + frame) % 3 != 0 or heat >= 3:
                put(img, x, y, FIRE[heat])
        put(img, 9 - frame, 0, FIRE[2])
    return img


def bolt() -> Image.Image:
    img = new(9, 3)
    for x in range(1, 7):
        put(img, x, 1, WOOD_DARK)
    put(img, 7, 1, IRON)
    put(img, 8, 1, IRON_DARK)
    put(img, 1, 0, FLETCH)
    put(img, 1, 2, FLETCH)
    return img


def stone(frame: int) -> Image.Image:
    img = new(5, 5)
    pts = [(1, 1), (2, 1), (3, 1), (1, 2), (2, 2), (3, 2), (1, 3), (2, 3), (3, 3), (2, 0), (0, 2), (4, 2), (2, 4)]
    for i, (x, y) in enumerate(pts):
        if i >= 9 and (i + frame) % 2:
            continue
        put(img, x, y, STONE[(x + y + frame) % 3])
    return img


def outline(img: Image.Image) -> Image.Image:
    """Adds a one-pixel dark outline round the opaque pixels, the same as the unit sprites."""
    out = img.copy()
    px = img.load()
    for y in range(img.height):
        for x in range(img.width):
            if px[x, y][3] != 0:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                X, Y = x + dx, y + dy
                if 0 <= X < img.width and 0 <= Y < img.height and px[X, Y][3] > 200:
                    out.putpixel((x, y), (*OUTLINE, 200))
                    break
    return out


def build() -> tuple[Image.Image, dict]:
    rng = random.Random(20261129)
    anims: dict[str, tuple[list[Image.Image], int]] = {
        "flame": ([flame(i, 6, rng) for i in range(6)], 10),
        "smoke": ([puff(i, 7, SMOKE, 20, random.Random(7), 0.4, 0.2) for i in range(7)], 7),
        "dust": ([puff(i, 5, DUST, 16, random.Random(11), 0.12, 0.2) for i in range(5)], 12),
        "spark": ([spark(i) for i in range(4)], 20),
        "ember": ([ember(i) for i in range(3)], 8),
        "arrow": ([outline(arrow(False, 0))], 1),
        "fire_arrow": ([outline(arrow(True, i)) for i in range(3)], 12),
        "bolt": ([outline(bolt())], 1),
        "stone": ([outline(stone(i)) for i in range(2)], 8),
    }
    # pack each animation on its own row
    width = max(sum(f.width for f in frames) for frames, _ in anims.values())
    height = sum(max(f.height for f in frames) for frames, _ in anims.values())
    sheet = new(width, height)
    atlas: dict[str, dict] = {}
    y = 0
    for name, (frames, fps) in anims.items():
        x = 0
        rects = []
        for f in frames:
            sheet.alpha_composite(f, (x, y))
            rects.append([x, y, f.width, f.height])
            x += f.width
        atlas[name] = {"fps": fps, "frames": rects}
        y += max(f.height for f in frames)
    return sheet, atlas


def pack(anims: dict[str, tuple[list[Image.Image], int]]) -> tuple[Image.Image, dict]:
    """Lays each animation out on its own row and returns the sheet with its atlas."""
    width = max(sum(f.width for f in frames) for frames, _ in anims.values())
    height = sum(max(f.height for f in frames) for frames, _ in anims.values())
    sheet = new(width, height)
    atlas: dict[str, dict] = {}
    y = 0
    for name, (frames, fps) in anims.items():
        x = 0
        rects = []
        for f in frames:
            sheet.alpha_composite(f, (x, y))
            rects.append([x, y, f.width, f.height])
            x += f.width
        atlas[name] = {"fps": fps, "frames": rects}
        y += max(f.height for f in frames)
    return sheet, atlas


def write(out: pathlib.Path, name: str, sheet: Image.Image, atlas: dict) -> None:
    sheet.save(out / f"{name}.png", optimize=True)
    (out / f"{name}.png.import").write_text('[remap]\n\nimporter="keep"\n')
    (out / f"{name}.json").write_text(json.dumps({"sheet": f"{name}.png", "anims": atlas}, indent=2) + "\n")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    sheet, atlas = build()
    write(out, "fx", sheet, atlas)
    siege_sheet, siege_atlas = pack(siege.build())
    write(out, "siege", siege_sheet, siege_atlas)
    weather_sheet, weather_atlas = pack(weather.build())
    write(out, "weather", weather_sheet, weather_atlas)
    animal_sheet, animal_atlas = pack(animals.build())
    skill_sheet, skill_atlas = pack(skills.build())
    write(out, "skills", skill_sheet, skill_atlas)
    write(out, "animals", animal_sheet, animal_atlas)
    banner_sheet, banner_atlas = pack(banners.build())
    write(out, "banners", banner_sheet, banner_atlas)
    ship_anims, ship_info = ships.build()
    ship_sheet, ship_atlas = pack(ship_anims)
    write(out, "ships", ship_sheet, ship_atlas)
    doc = json.loads((out / "ships.json").read_text())
    doc["ships"] = ship_info
    (out / "ships.json").write_text(json.dumps(doc, indent=2) + "\n")
    print(f"fxpaint: {len(atlas)} effects, {len(siege_atlas)} siege engines -> {out}")


if __name__ == "__main__":
    main()
