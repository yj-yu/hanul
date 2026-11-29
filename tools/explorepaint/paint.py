#!/usr/bin/env python3
"""Paints the wide-world sheet: the places a wanderer finds out in the fields (ruins, shrines, caves, lairs, hidden
villages, wonders, star-shard pillars, tombs, springs, standing stones, a great ruined hall) and the small things of a
road (milestone, campfire, bridge, ferry boat, cairn), into client/assets/explore/sites.png with a sites.json atlas
in the same shape as the town sheet. Pixel art in the game's chibi key: dark outline, two tones per surface.

    python3 tools/explorepaint/paint.py --out client/assets/explore
"""
import argparse
import json
import math
import pathlib
import random

from PIL import Image, ImageDraw

OUTLINE = (34, 26, 30)
PIECES = {}

STONE = (150, 146, 136)
STONE_DK = (104, 100, 96)
MOSS = (96, 138, 74)
ROCK = (122, 110, 98)
ROCK_DK = (82, 72, 66)
WOOD = (128, 86, 52)
THATCH = (198, 164, 92)
RED = (186, 58, 46)
GOLD = (236, 196, 84)
STAR = (150, 214, 255)
STAR_HI = (226, 246, 255)
WATER = (70, 130, 176)
WATER_HI = (150, 200, 230)


def rect(d, x, y, w, h, fill, outline=None):
    d.rectangle([x, y, x + w - 1, y + h - 1], fill=fill, outline=outline)


def shade(c, k):
    return tuple(max(0, min(255, int(v * k))) for v in c)


def blob(d, x, y, w, h, c, rnd, outline=OUTLINE):
    """A lumpy mound: an ellipse with a lit top-left and a dark foot."""
    d.ellipse([x, y, x + w - 1, y + h * 2 - 1], fill=c, outline=outline)
    d.rectangle([x, y + h, x + w, y + h * 2], fill=(0, 0, 0, 0))
    d.line([x + 1, y + h - 1, x + w - 2, y + h - 1], fill=outline)
    for _ in range(w // 3):
        px = x + 3 + rnd.randrange(max(1, w - 6))
        py = y + 3 + rnd.randrange(max(1, h - 5))
        d.point((px, py), fill=shade(c, rnd.choice([0.8, 1.15])))
    d.arc([x + 3, y + 2, x + w - 4, y + h * 2 - 6], 200, 280, fill=shade(c, 1.25))


def column(d, x, y, h, broken=0):
    top = y + broken
    rect(d, x, top, 6, y + h - top, STONE, OUTLINE)
    d.line([x + 1, top + 1, x + 1, y + h - 2], fill=shade(STONE, 1.15))
    d.line([x + 4, top + 1, x + 4, y + h - 2], fill=STONE_DK)
    if broken:
        d.line([x, top, x + 2, top - 2], fill=OUTLINE)
        d.line([x + 2, top - 2, x + 5, top], fill=OUTLINE)
        d.point((x + 2, top - 1), fill=STONE)
    else:
        rect(d, x - 1, y, 8, 3, STONE, OUTLINE)
    rect(d, x - 1, y + h - 3, 8, 3, STONE_DK, OUTLINE)


def rubble(d, x, y, n, rnd, c=STONE):
    for _ in range(n):
        w = rnd.randrange(3, 6)
        px, py = x + rnd.randrange(-6, 7), y + rnd.randrange(-2, 2)
        rect(d, px, py, w, 3, rnd.choice([c, shade(c, 0.85)]), OUTLINE)


def moss(d, x, y, w, rnd):
    for _ in range(w // 2):
        d.point((x + rnd.randrange(w), y + rnd.randrange(2)), fill=rnd.choice([MOSS, shade(MOSS, 1.2)]))


def tiled_roof(d, x, y, w, h, tile):
    lo, hi = shade(tile, 0.72), shade(tile, 1.18)
    rect(d, x, y, w, h, tile, OUTLINE)
    for row in range(y + 2, y + h - 1, 3):
        d.line([x + 1, row, x + w - 2, row], fill=lo)
    d.line([x + 1, y + 1, x + w - 2, y + 1], fill=hi)
    for i in range(3):
        d.point((x - i, y + h - 1 - i), fill=OUTLINE)
        d.point((x + w - 1 + i, y + h - 1 - i), fill=OUTLINE)


class Sheet:
    def __init__(self):
        self.im = Image.new("RGBA", (512, 192), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)
        self.cx, self.cy, self.rowh = 1, 1, 0

    def place(self, name, w, h, painter, feet=None, door=None):
        if self.cx + w + 4 > self.im.width:
            self.cx, self.cy = 1, self.cy + self.rowh + 2
            self.rowh = 0
        x, y = self.cx + 2, self.cy
        painter(self.d, x, y, w, h)
        PIECES[name] = {"x": x, "y": y, "w": w, "h": h, "feet": h if feet is None else feet, "door": w // 2 if door is None else door}
        self.cx += w + 5
        self.rowh = max(self.rowh, h)


def paint_ruin(d, x, y, w, h):
    rnd = random.Random("ruin")
    rect(d, x + 2, y + h - 6, w - 4, 4, STONE_DK, OUTLINE)
    rect(d, x + 4, y + h - 8, w - 8, 3, STONE, OUTLINE)
    column(d, x + 6, y + 6, h - 14, broken=0)
    column(d, x + 17, y + 6, h - 14, broken=9)
    column(d, x + 28, y + 6, h - 14, broken=4)
    rect(d, x + 4, y + 4, 18, 4, STONE, OUTLINE)
    d.line([x + 22, y + 4, x + 24, y + 8], fill=OUTLINE)
    moss(d, x + 5, y + 4, 16, rnd)
    rubble(d, x + 32, y + h - 3, 3, rnd)
    rubble(d, x + 4, y + h - 3, 2, rnd)


def paint_great_ruin(d, x, y, w, h):
    rnd = random.Random("great")
    rect(d, x + 2, y + h - 7, w - 4, 5, STONE_DK, OUTLINE)
    rect(d, x + 6, y + h - 10, w - 12, 4, STONE, OUTLINE)
    for i, broken in enumerate((0, 0, 7, 0, 14, 3)):
        column(d, x + 8 + i * 9, y + 16, h - 26, broken=broken)
    tiled_roof(d, x + 6, y + 6, 34, 10, (92, 104, 120))
    d.line([x + 40, y + 6, x + 44, y + 16], fill=OUTLINE)
    rect(d, x + 18, y + 1, 10, 6, (92, 104, 120), OUTLINE)
    moss(d, x + 7, y + 6, 32, rnd)
    rubble(d, x + 50, y + h - 3, 4, rnd)
    rubble(d, x + 8, y + h - 3, 3, rnd)
    d.point((x + 22, y + 10), fill=GOLD)


def paint_shrine(d, x, y, w, h):
    rect(d, x + 4, y + h - 5, w - 8, 4, STONE, OUTLINE)
    rect(d, x + 9, y + 12, w - 18, h - 17, (226, 214, 186), OUTLINE)
    rect(d, x + 13, y + h - 13, 6, 8, (96, 62, 40), OUTLINE)
    d.point((x + 16, y + h - 10), fill=GOLD)
    tiled_roof(d, x + 5, y + 6, w - 10, 7, (70, 96, 86))
    d.line([x + w // 2, y + 1, x + w // 2, y + 5], fill=OUTLINE)
    d.point((x + w // 2, y + 1), fill=GOLD)
    for lx in (x + 2, x + w - 5):
        rect(d, lx, y + h - 12, 3, 7, STONE_DK, OUTLINE)
        d.point((lx + 1, y + h - 10), fill=(255, 200, 120))
    for i in range(3):
        d.line([x + 2 + i * 2, y + h - 15, x + 3 + i * 2, y + h - 18], fill=RED)


def paint_cave(d, x, y, w, h):
    rnd = random.Random("cave")
    blob(d, x, y, w, h, ROCK, rnd)
    d.ellipse([x + w // 2 - 8, y + h - 16, x + w // 2 + 7, y + h + 6], fill=(22, 18, 24), outline=OUTLINE)
    d.rectangle([x + w // 2 - 9, y + h - 1, x + w // 2 + 8, y + h + 6], fill=(0, 0, 0, 0))
    d.line([x + w // 2 - 8, y + h - 1, x + w // 2 + 7, y + h - 1], fill=OUTLINE)
    for i in range(3):
        d.point((x + w // 2 - 4 + i * 4, y + h - 12), fill=ROCK_DK)
    moss(d, x + 6, y + 3, w - 12, rnd)


def paint_lair(d, x, y, w, h):
    rnd = random.Random("lair")
    blob(d, x, y, w, h, ROCK_DK, rnd)
    d.ellipse([x + w // 2 - 9, y + h - 15, x + w // 2 + 8, y + h + 7], fill=(18, 12, 16), outline=OUTLINE)
    d.rectangle([x + w // 2 - 10, y + h - 1, x + w // 2 + 9, y + h + 7], fill=(0, 0, 0, 0))
    d.line([x + w // 2 - 9, y + h - 1, x + w // 2 + 8, y + h - 1], fill=OUTLINE)
    d.point((x + w // 2 - 3, y + h - 8), fill=(255, 70, 50))
    d.point((x + w // 2 + 2, y + h - 8), fill=(255, 70, 50))
    for bx in (x + 4, x + w - 10):
        d.line([bx, y + h - 2, bx + 5, y + h - 4], fill=(236, 228, 206))
        d.point((bx, y + h - 3), fill=(236, 228, 206))
        d.point((bx + 5, y + h - 5), fill=(236, 228, 206))
    rect(d, x + w - 8, y + h - 9, 4, 4, (236, 228, 206), OUTLINE)
    d.point((x + w - 7, y + h - 8), fill=OUTLINE)


def paint_village(d, x, y, w, h):
    for hx, hw in ((x + 2, 18), (x + 24, 16)):
        rect(d, hx + 2, y + h - 12, hw - 4, 10, (204, 178, 136), OUTLINE)
        rect(d, hx + hw // 2 - 2, y + h - 8, 4, 6, (96, 62, 40), OUTLINE)
        d.polygon([(hx, y + h - 11), (hx + hw // 2, y + h - 22), (hx + hw - 1, y + h - 11)], fill=THATCH, outline=OUTLINE)
        d.line([hx + 3, y + h - 13, hx + hw - 4, y + h - 13], fill=shade(THATCH, 0.8))
    d.line([x + 20, y + h - 22, x + 20, y + h - 16], fill=(160, 160, 160))
    d.point((x + 19, y + h - 24), fill=(200, 200, 200))
    for fx in range(x + 1, x + w - 1, 4):
        d.line([fx, y + h - 5, fx, y + h - 1], fill=WOOD)
    d.line([x + 1, y + h - 4, x + w - 2, y + h - 4], fill=WOOD)


def paint_wonder(d, x, y, w, h):
    rnd = random.Random("wonder")
    cx = x + w // 2
    d.ellipse([x + 2, y + h - 8, x + w - 3, y + h - 1], fill=ROCK, outline=OUTLINE)
    d.polygon([(cx - 7, y + h - 5), (cx - 4, y + 4), (cx, y), (cx + 4, y + 4), (cx + 7, y + h - 5)], fill=(176, 170, 196), outline=OUTLINE)
    d.line([cx - 3, y + 6, cx - 5, y + h - 7], fill=(214, 210, 230))
    d.line([cx + 3, y + 6, cx + 5, y + h - 7], fill=(128, 122, 150))
    for i in range(5):
        gy = y + 8 + i * ((h - 18) // 5)
        d.line([cx - 1, gy, cx + 1, gy], fill=GOLD)
    for _ in range(8):
        a = rnd.random() * math.tau
        r = rnd.randrange(8, w // 2)
        d.point((int(cx + math.cos(a) * r), int(y + 12 + math.sin(a) * r * 0.6)), fill=GOLD)


def paint_shard(d, x, y, w, h):
    cx = x + w // 2
    d.ellipse([x + 1, y + h - 6, x + w - 2, y + h - 1], fill=STONE_DK, outline=OUTLINE)
    d.polygon([(cx - 5, y + h - 4), (cx - 3, y + 6), (cx + 1, y), (cx + 5, y + 8), (cx + 4, y + h - 4)], fill=STAR, outline=OUTLINE)
    d.line([cx - 2, y + 7, cx - 3, y + h - 6], fill=STAR_HI)
    d.line([cx + 3, y + 9, cx + 3, y + h - 6], fill=shade(STAR, 0.7))
    d.polygon([(x + 2, y + h - 4), (x + 3, y + h - 13), (x + 6, y + h - 4)], fill=STAR, outline=OUTLINE)
    d.polygon([(x + w - 7, y + h - 4), (x + w - 4, y + h - 11), (x + w - 2, y + h - 4)], fill=STAR, outline=OUTLINE)
    for sx, sy in ((cx - 7, y + 4), (cx + 8, y + 12), (cx - 8, y + 18)):
        d.point((sx, sy), fill=STAR_HI)
        d.point((sx - 1, sy), fill=STAR)
        d.point((sx + 1, sy), fill=STAR)
        d.point((sx, sy - 1), fill=STAR)
        d.point((sx, sy + 1), fill=STAR)


def paint_tomb(d, x, y, w, h):
    rnd = random.Random("tomb")
    d.ellipse([x + 1, y + 6, x + w - 2, y + h * 2 - 10], fill=(110, 140, 80), outline=OUTLINE)
    d.rectangle([x, y + h - 3, x + w, y + h * 2], fill=(0, 0, 0, 0))
    d.line([x + 2, y + h - 4, x + w - 3, y + h - 4], fill=OUTLINE)
    for _ in range(10):
        d.point((x + 5 + rnd.randrange(w - 10), y + 9 + rnd.randrange(h - 16)), fill=rnd.choice([(130, 166, 92), (90, 120, 66)]))
    rect(d, x + w // 2 - 4, y + h - 16, 8, 13, STONE, OUTLINE)
    rect(d, x + w // 2 - 5, y + h - 4, 10, 3, STONE_DK, OUTLINE)
    for i in range(3):
        d.line([x + w // 2 - 2, y + h - 13 + i * 3, x + w // 2 + 1, y + h - 13 + i * 3], fill=STONE_DK)


def paint_spring(d, x, y, w, h):
    rnd = random.Random("spring")
    d.ellipse([x + 1, y + h - 13, x + w - 2, y + h - 1], fill=STONE, outline=OUTLINE)
    d.ellipse([x + 4, y + h - 11, x + w - 5, y + h - 3], fill=WATER, outline=shade(WATER, 0.7))
    d.line([x + 8, y + h - 7, x + 14, y + h - 7], fill=WATER_HI)
    d.line([x + w - 14, y + h - 5, x + w - 9, y + h - 5], fill=WATER_HI)
    for sx in (x + 10, x + w // 2, x + w - 11):
        for i in range(4):
            d.point((sx + (1 if i % 2 else -1), y + h - 14 - i * 2), fill=(236, 240, 244))
    for _ in range(4):
        d.point((x + 2 + rnd.randrange(w - 4), y + h - 2), fill=MOSS)


def paint_relic(d, x, y, w, h):
    rect(d, x + 4, y + 6, w - 8, h - 9, STONE, OUTLINE)
    d.line([x + 5, y + 7, x + 5, y + h - 5], fill=shade(STONE, 1.15))
    d.line([x + 5, y + 6, x + w - 6, y + 6], fill=OUTLINE)
    d.polygon([(x + 4, y + 6), (x + w // 2, y + 1), (x + w - 5, y + 6)], fill=STONE, outline=OUTLINE)
    for i in range(3):
        d.point((x + w // 2, y + 10 + i * 4), fill=GOLD)
    rect(d, x + 2, y + h - 4, w - 4, 3, STONE_DK, OUTLINE)
    d.line([x + w - 3, y + 2, x + w - 3, y + h - 4], fill=WOOD)
    d.polygon([(x + w - 3, y + 2), (x + w + 2, y + 4), (x + w - 3, y + 7)], fill=RED, outline=OUTLINE)


def paint_milestone(d, x, y, w, h):
    rect(d, x + 2, y + 3, w - 4, h - 5, STONE, OUTLINE)
    d.polygon([(x + 2, y + 3), (x + w // 2, y), (x + w - 3, y + 3)], fill=STONE, outline=OUTLINE)
    for i in range(3):
        d.line([x + 4, y + 6 + i * 3, x + w - 5, y + 6 + i * 3], fill=STONE_DK)
    rect(d, x, y + h - 3, w, 3, STONE_DK, OUTLINE)


def paint_campfire(d, x, y, w, h):
    d.line([x + 2, y + h - 2, x + w - 3, y + h - 5], fill=WOOD, width=2)
    d.line([x + 2, y + h - 5, x + w - 3, y + h - 2], fill=WOOD, width=2)
    d.polygon([(x + 4, y + h - 4), (x + w // 2, y + 1), (x + w - 5, y + h - 4)], fill=(240, 120, 40), outline=(160, 50, 30))
    d.polygon([(x + 6, y + h - 4), (x + w // 2, y + 5), (x + w - 7, y + h - 4)], fill=(255, 210, 90))
    for sx in (x, x + w - 3):
        rect(d, sx, y + h - 3, 3, 3, STONE_DK, OUTLINE)


def paint_bridge(d, x, y, w, h):
    rect(d, x, y + 4, w, h - 8, (150, 108, 66), OUTLINE)
    for px in range(x + 3, x + w - 2, 4):
        d.line([px, y + 5, px, y + h - 6], fill=shade((150, 108, 66), 0.8))
    for py in (y, y + h - 4):
        d.line([x + 1, py + 2, x + w - 2, py + 2], fill=WOOD)
        for px in range(x + 1, x + w, 6):
            rect(d, px, py, 2, 4, WOOD, OUTLINE)


def paint_boat(d, x, y, w, h):
    d.polygon([(x, y + h - 9), (x + w - 1, y + h - 9), (x + w - 5, y + h - 2), (x + 4, y + h - 2)], fill=(120, 80, 48), outline=OUTLINE)
    d.line([x + 3, y + h - 7, x + w - 4, y + h - 7], fill=shade((120, 80, 48), 1.25))
    d.line([x + w // 2, y + 1, x + w // 2, y + h - 9], fill=WOOD)
    d.polygon([(x + w // 2 + 1, y + 2), (x + w - 4, y + h - 12), (x + w // 2 + 1, y + h - 11)], fill=(236, 226, 200), outline=OUTLINE)


def paint_cairn(d, x, y, w, h):
    rnd = random.Random("cairn")
    for i, (cw, cy) in enumerate(((w - 2, h - 5), (w - 5, h - 9), (w - 8, h - 13), (w - 11, h - 16))):
        cx = x + (w - cw) // 2 + rnd.randrange(-1, 2)
        d.ellipse([cx, y + cy, cx + cw - 1, y + cy + 4], fill=shade(STONE, 1 - i * 0.06), outline=OUTLINE)


def paint_town_wall(d, x, y, w, h):
    rect(d, x, y + 4, w, h - 4, (176, 160, 130), OUTLINE)
    for px in range(x + 1, x + w - 1, 6):
        rect(d, px, y, 4, 5, (176, 160, 130), OUTLINE)
    for row in range(y + 8, y + h - 1, 4):
        d.line([x + 1, row, x + w - 2, row], fill=(150, 134, 108))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="client/assets/explore")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    s = Sheet()
    s.place("ruin", 40, 34, paint_ruin)
    s.place("great_ruin", 64, 50, paint_great_ruin)
    s.place("shrine", 34, 34, paint_shrine)
    s.place("cave", 46, 26, paint_cave)
    s.place("lair", 48, 26, paint_lair)
    s.place("village", 44, 26, paint_village)
    s.place("wonder", 30, 56, paint_wonder)
    s.place("shard", 24, 42, paint_shard)
    s.place("tomb", 40, 26, paint_tomb)
    s.place("spring", 38, 20, paint_spring)
    s.place("relic", 18, 30, paint_relic)
    s.place("milestone", 10, 16, paint_milestone)
    s.place("campfire", 14, 14, paint_campfire)
    s.place("bridge", 30, 22, paint_bridge)
    s.place("boat", 28, 22, paint_boat)
    s.place("cairn", 16, 20, paint_cairn)
    s.place("town_wall", 48, 16, paint_town_wall)
    s.im.save(out / "sites.png")
    (out / "sites.json").write_text(json.dumps({"version": 1, "pieces": PIECES}, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"painted {len(PIECES)} pieces to {out}")


if __name__ == "__main__":
    main()
