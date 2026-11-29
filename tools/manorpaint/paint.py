#!/usr/bin/env python3
"""Paints the manor sheet: every estate building of the content (homes, stores, fields, workshops, comforts, barracks,
walls, gates and towers) at its footprint size, plus ground tiles and a building-site overlay, into
client/assets/manor/manor.png with a manor.json atlas. Same chibi key as the town sheet: dark outline, two tones
per surface, 16-px tiles. A piece may rise above its footprint (roofs, towers); its bottom sits on the footprint's.

    python3 tools/manorpaint/paint.py --content content --out client/assets/manor
"""
import argparse
import importlib.util
import json
import pathlib
import random

from PIL import Image, ImageDraw

HERE = pathlib.Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("townpaint", HERE.parent / "townpaint" / "paint.py")
town = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(town)
OUTLINE, rect, shade, roof, wall, door, window, lantern, post = (
    town.OUTLINE, town.rect, town.shade, town.roof, town.wall, town.door, town.window, town.lantern, town.post)

T = 16
PIECES = {}
THATCH = (204, 168, 96)
TILE = (70, 86, 112)
TIMBER = (150, 104, 64)
PLASTER = (236, 224, 196)
STONE = (160, 156, 148)
GRASS = (104, 158, 74)
SOIL = (122, 86, 56)


class Sheet:
    def __init__(self, width=640, height=512):
        self.im = Image.new("RGBA", (width, height), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)
        self.cx, self.cy, self.rowh = 1, 1, 0

    def place(self, name, w, h, rise, painter):
        """A piece w x h tiles whose picture is `rise` pixels taller than its footprint."""
        pw, ph = w * T, h * T + rise
        if self.cx + pw + 1 > self.im.width:
            self.cx, self.cy = 1, self.cy + self.rowh + 1
            self.rowh = 0
        x, y = self.cx, self.cy
        painter(self.d, x, y, pw, ph)
        PIECES[name] = {"x": x, "y": y, "w": pw, "h": ph, "rise": rise}
        self.cx += pw + 1
        self.rowh = max(self.rowh, ph)


def ground_patch(d, x, y, w, h, c=GRASS, seed=1):
    rnd = random.Random(seed)
    rect(d, x, y, w, h, c)
    for _ in range(w * h // 24):
        px, py = x + rnd.randrange(w), y + rnd.randrange(h)
        d.point((px, py), fill=shade(c, rnd.choice((0.82, 1.15))))


def house(d, x, y, w, h, roof_c, body=PLASTER, thatch=False):
    base = y + h
    wall(d, x + 3, base - 15, w - 6, 13, body)
    if thatch:
        # a rounded straw roof with a dark under-edge
        d.rounded_rectangle([x + 1, y + 2, x + w - 2, base - 13], radius=6, fill=roof_c, outline=OUTLINE)
        for row in range(y + 5, base - 14, 3):
            d.line([x + 4, row, x + w - 5, row], fill=shade(roof_c, 0.84))
        d.line([x + 3, base - 14, x + w - 4, base - 14], fill=shade(roof_c, 0.6))
    else:
        roof(d, x + 1, y + 3, w - 2, base - y - 15, roof_c)
    door(d, x + w // 2 - 3, base - 12, 6, 10)
    if w >= 32:
        window(d, x + 6, base - 11, 5, 5)
        window(d, x + w - 11, base - 11, 5, 5)


def sign(d, x, y, c=(240, 220, 160)):
    rect(d, x, y, 6, 5, c, OUTLINE)


def paint_hall(d, x, y, w, h):
    base = y + h
    rect(d, x + 1, base - 7, w - 2, 6, STONE, OUTLINE)
    d.line([x + 2, base - 4, x + w - 3, base - 4], fill=shade(STONE, 0.8))
    wall(d, x + 6, base - 24, w - 12, 18, PLASTER)
    for px in range(x + 8, x + w - 8, 12):
        rect(d, px, base - 24, 3, 18, (176, 58, 48), OUTLINE)
    roof(d, x + 1, y + 14, w - 2, base - y - 37, TILE)
    roof(d, x + 12, y + 3, w - 24, 12, TILE)
    wall(d, x + 16, y + 14, w - 32, 4, (176, 58, 48))
    door(d, x + w // 2 - 6, base - 20, 12, 14, (120, 50, 40))
    window(d, x + 14, base - 19, 7, 7)
    window(d, x + w - 21, base - 19, 7, 7)
    rect(d, x + w // 2 - 8, base - 6, 16, 5, shade(STONE, 1.1), OUTLINE)
    lantern(d, x + 10, base - 30)
    lantern(d, x + w - 13, base - 30)
    # the lord's banner
    post(d, x + w - 6, y, 18)
    rect(d, x + w - 13, y + 1, 7, 9, (208, 60, 52), OUTLINE)


def paint_house(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)


def paint_tile_house(d, x, y, w, h):
    house(d, x, y, w, h, TILE)


def paint_granary(d, x, y, w, h):
    base = y + h
    for px in range(x + 4, x + w - 4, 9):
        post(d, px, base - 9, 8, (110, 80, 50))
    rect(d, x + 3, base - 22, w - 6, 13, TIMBER, OUTLINE)
    for px in range(x + 6, x + w - 6, 5):
        d.line([px, base - 21, px, base - 10], fill=shade(TIMBER, 0.8))
    d.rounded_rectangle([x + 1, y + 2, x + w - 2, base - 21], radius=7, fill=THATCH, outline=OUTLINE)
    for row in range(y + 6, base - 22, 3):
        d.line([x + 4, row, x + w - 5, row], fill=shade(THATCH, 0.84))
    for i in range(3):
        d.ellipse([x + 6 + i * 6, base - 7, x + 11 + i * 6, base - 2], fill=(222, 200, 140), outline=OUTLINE)


def paint_stockpile(d, x, y, w, h):
    base = y + h
    ground_patch(d, x + 1, base - 18, w - 2, 16, (150, 120, 84), 3)
    post(d, x + 2, y + 8, h - 10)
    post(d, x + w - 4, y + 8, h - 10)
    roof(d, x, y + 4, w, 9, (120, 84, 54), curve=False)
    for i in range(4):
        rect(d, x + 5, base - 6 - i * 3, 16, 3, (170, 118, 70), OUTLINE)
        d.point((x + 6, base - 5 - i * 3), fill=(220, 180, 120))
    for i, (sx, sy) in enumerate([(26, 6), (32, 6), (29, 10), (36, 6)]):
        rect(d, x + sx, base - sy - 4, 6, 4, STONE, OUTLINE)


def paint_armoury(d, x, y, w, h):
    house(d, x, y, w, h, (80, 80, 92), body=STONE)
    for i in range(3):
        d.line([x + 6 + i * 3, y + h - 12, x + 6 + i * 3, y + h - 3], fill=(130, 100, 60))
        d.point((x + 6 + i * 3, y + h - 13), fill=(220, 220, 230))


def field(d, x, y, w, h, crop, seed):
    ground_patch(d, x, y, w, h, SOIL, seed)
    rnd = random.Random(seed)
    for row in range(y + 3, y + h - 2, 4):
        d.line([x + 2, row, x + w - 3, row], fill=shade(SOIL, 0.75))
        for col in range(x + 3, x + w - 3, 3):
            d.line([col, row - 2, col, row - 1], fill=crop if rnd.random() < 0.85 else shade(crop, 0.8))
            d.point((col, row - 3), fill=shade(crop, 1.18))
    # a low fence around it
    d.rectangle([x, y, x + w - 1, y + h - 1], outline=(110, 80, 50))


def paint_grain_farm(d, x, y, w, h):
    field(d, x, y, w, h, (226, 190, 80), 7)
    # a scarecrow
    post(d, x + w - 10, y + h - 18, 14)
    d.line([x + w - 15, y + h - 14, x + w - 4, y + h - 14], fill=(110, 80, 50))
    d.ellipse([x + w - 12, y + h - 22, x + w - 6, y + h - 17], fill=(220, 190, 110), outline=OUTLINE)
    rect(d, x + w - 14, y + h - 24, 10, 3, (170, 60, 50), OUTLINE)


def tree(d, cx, by, leaf=(70, 140, 62), fruit=None, r=8):
    rect(d, cx - 1, by - 6, 3, 6, (110, 76, 46), OUTLINE)
    d.ellipse([cx - r, by - 6 - r * 2 + 2, cx + r, by - 4], fill=leaf, outline=OUTLINE)
    d.ellipse([cx - r + 3, by - 6 - r * 2 + 4, cx, by - r - 2], fill=shade(leaf, 1.2))
    if fruit:
        for fx, fy in ((-4, -12), (3, -9), (-1, -15), (5, -14)):
            d.point((cx + fx, by + fy), fill=fruit)
            d.point((cx + fx + 1, by + fy), fill=shade(fruit, 0.8))


def paint_orchard(d, x, y, w, h):
    ground_patch(d, x, y, w, h, GRASS, 9)
    for cx, by in ((12, 20), (34, 18), (14, 42), (36, 44)):
        tree(d, x + cx, y + by, fruit=(240, 140, 40))


def paint_pasture(d, x, y, w, h):
    ground_patch(d, x, y, w, h, (120, 172, 82), 11)
    for px in range(x, x + w, 8):
        post(d, px, y + 2, 6)
        post(d, px, y + h - 8, 6)
    d.line([x, y + 4, x + w - 1, y + 4], fill=(120, 86, 52))
    d.line([x, y + h - 5, x + w - 1, y + h - 5], fill=(120, 86, 52))
    # a pig and a cow
    d.ellipse([x + 10, y + 20, x + 22, y + 28], fill=(236, 170, 170), outline=OUTLINE)
    d.point((x + 21, y + 23), fill=OUTLINE)
    rect(d, x + 34, y + 16, 16, 9, (246, 240, 230), OUTLINE)
    rect(d, x + 38, y + 18, 5, 4, (60, 50, 50))
    rect(d, x + 49, y + 14, 5, 6, (246, 240, 230), OUTLINE)
    for lx in (35, 39, 45, 48):
        d.line([x + lx, y + 25, x + lx, y + 28], fill=OUTLINE)
    rect(d, x + 22, y + 34, 12, 5, (150, 110, 60), OUTLINE)


def paint_fishery(d, x, y, w, h):
    rect(d, x, y, w, h, (70, 130, 170), OUTLINE)
    for row in range(y + 3, y + h - 2, 5):
        d.line([x + 3, row, x + 8, row], fill=(150, 200, 230))
        d.line([x + 18, row + 2, x + 24, row + 2], fill=(150, 200, 230))
    for i in range(5):
        post(d, x + 4 + i * 6, y + 8 + (i % 2) * 6, 10, (120, 86, 52))
    d.line([x + 4, y + 14, x + 28, y + 20], fill=(210, 200, 170))
    d.ellipse([x + 20, y + 22, x + 26, y + 25], fill=(220, 220, 230), outline=OUTLINE)


def paint_mill(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)
    cx, cy = x + 6, y + h - 9
    d.ellipse([cx - 6, cy - 6, cx + 6, cy + 6], fill=(150, 110, 70), outline=OUTLINE)
    for a in range(4):
        dx, dy = [(6, 0), (0, 6), (-6, 0), (0, -6)][a]
        d.line([cx, cy, cx + dx, cy + dy], fill=OUTLINE)
    d.ellipse([cx - 1, cy - 1, cx + 1, cy + 1], fill=(90, 60, 40))


def paint_bakery(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)
    rect(d, x + w - 9, y, 4, 8, (150, 110, 90), OUTLINE)
    for i, (px, py) in enumerate([(x + w - 7, y - 2), (x + w - 5, y - 4)]):
        d.point((px, py), fill=(236, 236, 240))
    for i in range(3):
        d.ellipse([x + 4 + i * 4, y + h - 5, x + 7 + i * 4, y + h - 2], fill=(248, 238, 220), outline=OUTLINE)


def onggi(d, x, y):
    d.ellipse([x, y, x + 6, y + 7], fill=(120, 72, 50), outline=OUTLINE)
    d.line([x + 2, y + 1, x + 4, y + 1], fill=(170, 110, 80))


def paint_brewery(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)
    for i in range(3):
        onggi(d, x + 2 + i * 8, y + h - 8)


def paint_tavern(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)
    lantern(d, x + 8, y + h - 20)
    lantern(d, x + w - 11, y + h - 20)
    post(d, x + w - 4, y + 2, 16)
    rect(d, x + w - 12, y + 3, 8, 6, (240, 230, 210), OUTLINE)
    d.line([x + w - 10, y + 6, x + w - 6, y + 6], fill=(60, 40, 40))
    onggi(d, x + 3, y + h - 8)


def paint_woodcutter(d, x, y, w, h):
    house(d, x, y, w - 8, h, THATCH, thatch=True)
    for i in range(3):
        rect(d, x + w - 12, y + h - 5 - i * 3, 11, 3, (170, 118, 70), OUTLINE)
        d.point((x + w - 11, y + h - 4 - i * 3), fill=(220, 180, 120))
    rect(d, x + w - 8, y + h - 16, 5, 4, (140, 100, 60), OUTLINE)
    d.line([x + w - 6, y + h - 22, x + w - 5, y + h - 16], fill=(150, 120, 80))
    rect(d, x + w - 8, y + h - 23, 4, 2, (200, 200, 210), OUTLINE)


def paint_quarry(d, x, y, w, h):
    ground_patch(d, x, y, w, h, (150, 140, 120), 13)
    d.polygon([(x + 4, y + h - 4), (x + 10, y + 6), (x + w - 12, y + 4), (x + w - 4, y + h - 4)], fill=(120, 116, 110), outline=OUTLINE)
    for i, (sx, sy) in enumerate([(10, 8), (18, 6), (26, 9), (30, 5)]):
        rect(d, x + sx, y + h - sy - 6, 7, 5, STONE, OUTLINE)
        d.line([x + sx + 1, y + h - sy - 5, x + sx + 5, y + h - sy - 5], fill=shade(STONE, 1.15))
    d.line([x + 14, y + 10, x + 20, y + 16], fill=OUTLINE)


def paint_mine(d, x, y, w, h):
    d.polygon([(x + 1, y + h - 1), (x + 12, y + 2), (x + w - 14, y + 1), (x + w - 2, y + h - 1)], fill=(126, 112, 96), outline=OUTLINE)
    d.polygon([(x + 12, y + 2), (x + 20, y + 8), (x + 8, y + 14)], fill=(150, 138, 118))
    rect(d, x + w // 2 - 7, y + h - 18, 14, 17, (30, 24, 26), OUTLINE)
    rect(d, x + w // 2 - 8, y + h - 19, 16, 3, (130, 90, 56), OUTLINE)
    post(d, x + w // 2 - 8, y + h - 17, 16, (130, 90, 56))
    post(d, x + w // 2 + 6, y + h - 17, 16, (130, 90, 56))
    rect(d, x + w - 12, y + h - 8, 9, 5, (90, 70, 60), OUTLINE)
    d.point((x + w - 9, y + h - 9), fill=(160, 110, 90))
    d.point((x + w - 6, y + h - 9), fill=(110, 90, 90))


def paint_smelter(d, x, y, w, h):
    base = y + h
    rect(d, x + 6, y + 4, 20, base - y - 6, STONE, OUTLINE)
    for row in range(y + 8, base - 2, 5):
        d.line([x + 7, row, x + 24, row], fill=shade(STONE, 0.8))
    rect(d, x + 12, base - 12, 8, 8, (240, 120, 40), OUTLINE)
    d.point((x + 15, base - 9), fill=(255, 230, 120))
    for px, py in ((x + 14, y + 1), (x + 17, y - 1), (x + 20, y - 3)):
        d.point((px, py), fill=(190, 190, 196))
    for i in range(2):
        rect(d, x + 1, base - 5 - i * 3, 5, 3, (170, 118, 70), OUTLINE)


def workshop(d, x, y, w, h, mark):
    house(d, x, y, w, h, (110, 92, 80), body=(206, 170, 124))
    mark(d, x + w - 9, y + h - 15)


def paint_spear_shop(d, x, y, w, h):
    def m(d, sx, sy):
        for i in range(2):
            d.line([sx + 2 + i * 3, sy, sx + 2 + i * 3, sy + 12], fill=(140, 100, 60))
            d.point((sx + 2 + i * 3, sy - 1), fill=(220, 220, 230))
    workshop(d, x, y, w, h, m)


def paint_bowyer(d, x, y, w, h):
    def m(d, sx, sy):
        d.arc([sx - 2, sy, sx + 6, sy + 12], 270, 90, fill=(150, 100, 50))
        d.line([sx + 2, sy, sx + 2, sy + 12], fill=(230, 230, 230))
    workshop(d, x, y, w, h, m)


def paint_smithy(d, x, y, w, h):
    def m(d, sx, sy):
        rect(d, sx - 2, sy + 6, 8, 3, (90, 90, 100), OUTLINE)
        rect(d, sx, sy + 9, 4, 3, (90, 90, 100), OUTLINE)
    workshop(d, x, y, w, h, m)
    rect(d, x + 3, y, 4, 8, (110, 90, 80), OUTLINE)
    d.point((x + 5, y - 2), fill=(200, 200, 205))
    rect(d, x + 6, y + h - 8, 5, 4, (240, 120, 40), OUTLINE)


def paint_armourer(d, x, y, w, h):
    def m(d, sx, sy):
        rect(d, sx - 1, sy + 2, 7, 8, (110, 120, 140), OUTLINE)
        d.line([sx, sy + 5, sx + 4, sy + 5], fill=(170, 180, 200))
    workshop(d, x, y, w, h, m)


def paint_barracks(d, x, y, w, h):
    house(d, x, y, w, h, TILE, body=(206, 180, 140))
    post(d, x + 2, y, 16)
    rect(d, x + 4, y + 1, 8, 6, (60, 90, 150), OUTLINE)
    for i in range(4):
        d.line([x + w - 14 + i * 3, y + h - 12, x + w - 14 + i * 3, y + h - 2], fill=(140, 100, 60))
        d.point((x + w - 14 + i * 3, y + h - 13), fill=(220, 220, 230))


def paint_market(d, x, y, w, h):
    ground_patch(d, x, y, w, h, (196, 170, 120), 17)
    colours = [((210, 70, 60), (244, 232, 210)), ((60, 120, 160), (244, 232, 210)), ((200, 150, 50), (244, 232, 210)), ((90, 150, 90), (244, 232, 210))]
    for i, (a, b) in enumerate(colours):
        sx = x + 2 + (i % 2) * 23
        sy = y + 2 + (i // 2) * 22
        for col in range(20):
            d.line([sx + col, sy, sx + col, sy + 5], fill=a if (col // 3) % 2 == 0 else b)
        d.rectangle([sx, sy, sx + 19, sy + 5], outline=OUTLINE)
        post(d, sx, sy + 6, 12)
        post(d, sx + 18, sy + 6, 12)
        rect(d, sx + 2, sy + 12, 16, 5, (150, 110, 70), OUTLINE)
        for k in range(3):
            d.ellipse([sx + 3 + k * 5, sy + 9, sx + 6 + k * 5, sy + 12], fill=[(220, 90, 60), (120, 170, 80), (230, 190, 90)][(k + i) % 3], outline=OUTLINE)


def paint_shrine(d, x, y, w, h):
    ground_patch(d, x, y, w, h, GRASS, 19)
    tree(d, x + 16, y + h - 6, leaf=(60, 120, 64), r=11)
    for i, c in enumerate([(220, 60, 60), (240, 220, 80), (80, 130, 220), (250, 250, 250)]):
        d.line([x + 9 + i * 4, y + h - 20, x + 9 + i * 4, y + h - 13], fill=c)
    for i, (sx, sy) in enumerate([(3, 5), (6, 8), (9, 5), (6, 11)]):
        d.ellipse([x + sx, y + h - sy - 3, x + sx + 5, y + h - sy + 1], fill=STONE, outline=OUTLINE)


def paint_temple(d, x, y, w, h):
    base = y + h
    rect(d, x + 2, base - 8, w - 4, 7, STONE, OUTLINE)
    wall(d, x + 8, base - 22, w - 16, 14, (196, 64, 52))
    for px in (x + 10, x + w - 13):
        rect(d, px, base - 22, 3, 14, (150, 40, 40), OUTLINE)
    roof(d, x + 1, base - 34, w - 2, 13, (60, 96, 110))
    wall(d, x + 12, base - 39, w - 24, 6, (196, 64, 52))
    roof(d, x + 8, base - 50, w - 16, 12, (60, 96, 110))
    door(d, x + w // 2 - 4, base - 19, 8, 11, (80, 44, 40))
    rect(d, x + 4, base - 16, 4, 8, STONE, OUTLINE)
    rect(d, x + 3, base - 18, 6, 3, shade(STONE, 1.1), OUTLINE)


def paint_well(d, x, y, w, h):
    base = y + h
    d.ellipse([x + 2, base - 9, x + 13, base - 2], fill=STONE, outline=OUTLINE)
    d.ellipse([x + 4, base - 8, x + 11, base - 4], fill=(70, 120, 170))
    post(d, x + 2, y + 2, base - y - 7)
    post(d, x + 12, y + 2, base - y - 7)
    rect(d, x + 1, y + 1, 14, 4, (110, 80, 60), OUTLINE)


def paint_garden(d, x, y, w, h):
    ground_patch(d, x, y, w, h, (110, 166, 82), 23)
    d.ellipse([x + 4, y + 10, x + 22, y + 24], fill=(80, 140, 190), outline=OUTLINE)
    d.ellipse([x + 8, y + 13, x + 13, y + 16], fill=(150, 200, 230))
    rnd = random.Random(5)
    for _ in range(14):
        px, py = x + rnd.randrange(2, w - 2), y + rnd.randrange(2, h - 2)
        if not (x + 3 < px < x + 23 and y + 9 < py < y + 25):
            d.point((px, py), fill=rnd.choice([(240, 120, 160), (250, 230, 110), (250, 250, 250)]))
    d.ellipse([x + 22, y + 18, x + 30, y + 26], fill=STONE, outline=OUTLINE)


def paint_school(d, x, y, w, h):
    house(d, x, y, w, h, TILE)
    rect(d, x + w - 7, y + h - 15, 4, 9, (250, 245, 225), OUTLINE)
    d.line([x + w - 5, y + h - 13, x + w - 5, y + h - 8], fill=(60, 50, 60))


def paint_herbalist(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)
    for i in range(4):
        d.line([x + 5 + i * 3, y + h - 17, x + 5 + i * 3, y + h - 13], fill=(90, 150, 70))
    d.line([x + 4, y + h - 17, x + 16, y + h - 17], fill=(110, 80, 50))


def paint_palisade(d, x, y, w, h):
    base = y + h
    for i in range(4):
        px = x + i * 4
        top = y + 2 + (i % 2) * 2
        rect(d, px, top, 4, base - top - 1, (150, 104, 60), OUTLINE)
        d.line([px + 1, top + 1, px + 1, base - 3], fill=(186, 140, 90))
        d.point((px + 1, top - 1), fill=OUTLINE)
    d.line([x, base - 8, x + w - 1, base - 8], fill=(100, 70, 44))


def paint_stone_wall(d, x, y, w, h):
    base = y + h
    rect(d, x, y + 6, w, base - y - 7, STONE, OUTLINE)
    for row in range(y + 10, base - 2, 4):
        d.line([x + 1, row, x + w - 2, row], fill=shade(STONE, 0.78))
        off = 4 if (row // 4) % 2 else 0
        for col in range(x + 2 + off, x + w - 1, 8):
            d.line([col, row - 3, col, row - 1], fill=shade(STONE, 0.78))
    for col in range(x, x + w, 6):
        rect(d, col, y + 2, 4, 5, shade(STONE, 1.08), OUTLINE)


def paint_gate(d, x, y, w, h):
    base = y + h
    rect(d, x, y + 2, w, 5, (120, 84, 54), OUTLINE)
    rect(d, x + 1, y + 7, w - 2, base - y - 8, (150, 104, 60), OUTLINE)
    d.line([x + w // 2, y + 8, x + w // 2, base - 2], fill=OUTLINE)
    for row in (y + 11, base - 6):
        d.line([x + 2, row, x + w - 3, row], fill=(90, 70, 60))
    d.point((x + w // 2 - 2, base - 9), fill=(230, 200, 120))
    d.point((x + w // 2 + 1, base - 9), fill=(230, 200, 120))


def paint_stone_gate(d, x, y, w, h):
    base = y + h
    rect(d, x, y + 4, w, base - y - 5, STONE, OUTLINE)
    roof(d, x - 1, y, w + 2, 6, TILE, curve=False)
    rect(d, x + 3, y + 11, w - 6, base - y - 12, (130, 84, 50), OUTLINE)
    d.line([x + w // 2, y + 12, x + w // 2, base - 2], fill=OUTLINE)
    for row in range(y + 13, base - 2, 4):
        d.line([x + 4, row, x + w - 5, row], fill=(90, 90, 100))


def paint_tower(d, x, y, w, h):
    base = y + h
    post(d, x + 1, y + 10, base - y - 11, (130, 90, 56))
    post(d, x + 13, y + 10, base - y - 11, (130, 90, 56))
    d.line([x + 2, y + 14, x + 13, base - 4], fill=(110, 76, 46))
    d.line([x + 13, y + 14, x + 2, base - 4], fill=(110, 76, 46))
    rect(d, x, y + 6, w, 6, (160, 112, 66), OUTLINE)
    roof(d, x - 1, y, w + 2, 7, THATCH, curve=False)
    d.point((x + 5, y + 8), fill=(40, 30, 30))
    d.point((x + 10, y + 8), fill=(40, 30, 30))


def paint_stone_tower(d, x, y, w, h):
    base = y + h
    rect(d, x + 1, y + 8, w - 2, base - y - 9, STONE, OUTLINE)
    for row in range(y + 12, base - 2, 4):
        d.line([x + 2, row, x + w - 3, row], fill=shade(STONE, 0.78))
    roof(d, x - 1, y, w + 2, 9, TILE, curve=False)
    rect(d, x + 6, y + 13, 3, 4, (40, 30, 30))


def paint_generic(d, x, y, w, h):
    house(d, x, y, w, h, THATCH, thatch=True)


def tile_grass(seed):
    def p(d, x, y, w, h):
        ground_patch(d, x, y, w, h, GRASS, seed)
        rnd = random.Random(seed * 7)
        for _ in range(3):
            px, py = x + rnd.randrange(1, w - 2), y + rnd.randrange(2, h - 1)
            d.line([px, py, px, py - 2], fill=shade(GRASS, 1.25))
        if seed % 3 == 0:
            d.point((x + rnd.randrange(w), y + rnd.randrange(h)), fill=(250, 240, 140))
    return p


def tile_path(d, x, y, w, h):
    ground_patch(d, x, y, w, h, (190, 160, 112), 31)


def tile_site(d, x, y, w, h):
    # scaffold poles and a rope: a building still going up
    for px in (x + 2, x + w - 4):
        post(d, px, y + 1, h - 2, (170, 130, 80))
    d.line([x + 2, y + 4, x + w - 3, y + h - 4], fill=(200, 170, 110))
    d.line([x + 2, y + h - 5, x + w - 3, y + 3], fill=(200, 170, 110))


PAINTERS = {name[len("paint_"):]: fn for name, fn in globals().items() if name.startswith("paint_")}
RISE = {"hall": 14, "house": 6, "tile_house": 6, "granary": 6, "armoury": 6, "mill": 6, "bakery": 8, "brewery": 6, "tavern": 6,
        "woodcutter": 6, "smelter": 6, "spear_shop": 6, "bowyer": 6, "smithy": 8, "armourer": 6, "barracks": 6, "temple": 4,
        "school": 6, "herbalist": 6, "palisade": 6, "stone_wall": 6, "gate": 8, "stone_gate": 10, "tower": 18, "stone_tower": 18,
        "well": 4, "shrine": 12, "orchard": 4}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    parser.add_argument("--out", default="client/assets/manor")
    args = parser.parse_args()
    estates = []
    for pack in sorted(pathlib.Path(args.content).iterdir()):
        folder = pack / "estates"
        if folder.is_dir():
            for f in sorted(folder.glob("*.json")):
                estates.append(json.loads(f.read_text(encoding="utf-8")))
    sheet = Sheet(640, 256)
    for e in estates:
        art = e.get("art") or e["id"].split("/")[1]
        if art in PIECES:
            continue
        w, h = e["size"]
        sheet.place(art, w, h, RISE.get(art, 0), PAINTERS.get(art, paint_generic))
    for i in range(4):
        sheet.place(f"grass_{i}", 1, 1, 0, tile_grass(i + 1))
    sheet.place("path", 1, 1, 0, tile_path)
    sheet.place("site", 1, 1, 0, tile_site)
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    sheet.im.save(out / "manor.png")
    (out / "manor.json").write_text(json.dumps({"tile": T, "pieces": PIECES}, indent=1, sort_keys=True) + "\n")
    print(f"painted {len(PIECES)} pieces into {out}")


if __name__ == "__main__":
    main()
