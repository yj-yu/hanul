#!/usr/bin/env python3
"""Paints the town sheet: the buildings of a 저잣거리 (tavern, market, smithy, temple, school, yard, office, harbour,
alley, homes, gate, barracks), ground tiles and small decorations, into client/assets/town/town.png with a town.json atlas.
Pixel art in the game's chibi key: dark outline, two tones per surface, 16-px rhythm.

    python3 tools/townpaint/paint.py --out client/assets/town
"""
import argparse
import json
import pathlib
import random

from PIL import Image, ImageDraw

OUTLINE = (34, 26, 30)
PIECES = {}


def rect(d, x, y, w, h, fill, outline=None):
    d.rectangle([x, y, x + w - 1, y + h - 1], fill=fill, outline=outline)


def shade(c, k):
    return tuple(max(0, min(255, int(v * k))) for v in c)


def roof(d, x, y, w, h, tile, ridge=True, curve=True):
    """A tiled roof: dark eave line, rows of tiles, lighter ridge, eaves lifted at the corners."""
    lo, hi = shade(tile, 0.72), shade(tile, 1.18)
    rect(d, x, y, w, h, tile, OUTLINE)
    for row in range(y + 2, y + h - 1, 3):
        d.line([x + 1, row, x + w - 2, row], fill=lo)
        for col in range(x + 2 + ((row // 3) % 2) * 2, x + w - 2, 4):
            d.point((col, row - 1), fill=hi)
    if ridge:
        d.line([x + 1, y + 1, x + w - 2, y + 1], fill=hi)
        d.line([x, y, x + w - 1, y], fill=OUTLINE)
    if curve:
        for i in range(3):
            d.point((x - i, y + h - 1 - i), fill=OUTLINE)
            d.point((x + w - 1 + i, y + h - 1 - i), fill=OUTLINE)
            d.point((x - i + 1, y + h - 2 - i), fill=tile)
            d.point((x + w - 2 + i, y + h - 2 - i), fill=tile)


def wall(d, x, y, w, h, c):
    rect(d, x, y, w, h, c, OUTLINE)
    d.line([x + 1, y + h - 2, x + w - 2, y + h - 2], fill=shade(c, 0.8))
    d.line([x + 1, y + 1, x + 1, y + h - 2], fill=shade(c, 1.1))


def door(d, x, y, w=8, h=11, c=(96, 62, 40)):
    rect(d, x, y, w, h, c, OUTLINE)
    d.line([x + w // 2, y + 1, x + w // 2, y + h - 2], fill=shade(c, 0.75))
    d.point((x + w - 3, y + h // 2), fill=(230, 200, 120))


def window(d, x, y, w=6, h=6, c=(236, 220, 170), lattice=(120, 90, 60)):
    rect(d, x, y, w, h, c, OUTLINE)
    d.line([x + w // 2, y + 1, x + w // 2, y + h - 2], fill=lattice)
    d.line([x + 1, y + h // 2, x + w - 2, y + h // 2], fill=lattice)


def lantern(d, x, y, c=(226, 70, 50)):
    d.line([x + 1, y, x + 1, y + 1], fill=OUTLINE)
    rect(d, x, y + 2, 3, 4, c, OUTLINE)
    d.point((x + 1, y + 3), fill=(255, 190, 120))
    d.point((x + 1, y + 6), fill=(230, 200, 90))


def post(d, x, y, h, c=(110, 80, 50)):
    rect(d, x, y, 2, h, c, OUTLINE)


class Sheet:
    def __init__(self):
        self.im = Image.new("RGBA", (512, 256), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)
        self.cx, self.cy, self.rowh = 1, 1, 0

    def place(self, name, w, h, feet=None, door=None, painter=None):
        if self.cx + w + 1 > self.im.width:
            self.cx, self.cy = 1, self.cy + self.rowh + 1
            self.rowh = 0
        x, y = self.cx, self.cy
        painter(self.d, x, y, w, h)
        PIECES[name] = {"x": x, "y": y, "w": w, "h": h, "feet": h if feet is None else feet, "door": door}
        self.cx += w + 1
        self.rowh = max(self.rowh, h)


def paint_tavern(d, x, y, w, h):
    body = (214, 178, 122)
    roof(d, x + 2, y + 10, w - 4, 12, (120, 80, 60))
    wall(d, x + 6, y + 21, w - 12, h - 23, body)
    door(d, x + w // 2 - 4, y + h - 13)
    window(d, x + 10, y + 26)
    window(d, x + w - 17, y + 26)
    # a gourd sign and a red lantern by the door
    rect(d, x + w // 2 + 7, y + 24, 5, 6, (150, 110, 60), OUTLINE)
    lantern(d, x + w // 2 - 9, y + 24)
    lantern(d, x + w // 2 + 6, y + 31)
    # thatch top ridge
    rect(d, x + 4, y + 7, w - 8, 4, (196, 160, 90), OUTLINE)
    rect(d, x + w // 2 - 6, y + 2, 12, 6, (196, 160, 90), OUTLINE)


def paint_market(d, x, y, w, h):
    for i, (a, b) in enumerate([((210, 70, 60), (240, 230, 210)), ((60, 120, 160), (240, 230, 210)), ((200, 150, 50), (240, 230, 210))]):
        sx = x + 2 + i * 21
        # awning
        for col in range(18):
            c = a if (col // 3) % 2 == 0 else b
            d.line([sx + col, y + 6, sx + col, y + 12], fill=c)
        rect(d, sx, y + 6, 18, 7, None, OUTLINE)
        d.line([sx - 1, y + 13, sx + 18, y + 13], fill=OUTLINE)
        post(d, sx, y + 13, 14)
        post(d, sx + 16, y + 13, 14)
        # counter and wares
        rect(d, sx + 1, y + 20, 16, 6, (150, 110, 70), OUTLINE)
        for k in range(3):
            d.ellipse([sx + 2 + k * 5, y + 17, sx + 5 + k * 5, y + 20], fill=[(220, 90, 60), (120, 170, 80), (230, 190, 90)][(k + i) % 3], outline=OUTLINE)
    rect(d, x + 2, y + 27, 10, 6, (170, 130, 80), OUTLINE)
    rect(d, x + w - 14, y + 26, 11, 7, (170, 130, 80), OUTLINE)


def paint_smithy(d, x, y, w, h):
    roof(d, x + 2, y + 9, w - 4, 10, (70, 70, 80))
    wall(d, x + 4, y + 18, w - 8, h - 20, (120, 96, 80))
    # chimney and smoke
    rect(d, x + w - 14, y + 1, 6, 10, (90, 70, 60), OUTLINE)
    for i, (px, py) in enumerate([(x + w - 12, y - 1), (x + w - 9, y - 3), (x + w - 6, y - 4)]):
        d.point((px, py), fill=(200, 200, 205))
    # open front, glowing forge
    rect(d, x + 8, y + 24, 14, 12, (40, 30, 34), OUTLINE)
    rect(d, x + 11, y + 30, 8, 5, (240, 120, 40), OUTLINE)
    d.point((x + 14, y + 31), fill=(255, 230, 120))
    # anvil
    rect(d, x + w - 18, y + h - 9, 10, 4, (90, 90, 100), OUTLINE)
    rect(d, x + w - 15, y + h - 5, 4, 4, (90, 90, 100), OUTLINE)


def paint_temple(d, x, y, w, h):
    # stone platform
    rect(d, x + 2, y + h - 8, w - 4, 8, (170, 165, 150), OUTLINE)
    d.line([x + 3, y + h - 4, x + w - 4, y + h - 4], fill=(130, 125, 115))
    roof(d, x + 4, y + 2, w - 8, 9, (60, 90, 110))
    roof(d, x + 1, y + 14, w - 2, 10, (60, 90, 110))
    wall(d, x + 8, y + 10, w - 16, 5, (190, 60, 50))
    wall(d, x + 8, y + 23, w - 16, h - 31, (190, 60, 50))
    for px in (x + 11, x + w - 13):
        rect(d, px, y + 23, 3, h - 31, (150, 40, 40), OUTLINE)
    door(d, x + w // 2 - 4, y + h - 19, 8, 11, (70, 40, 40))
    # incense burner
    rect(d, x + w // 2 - 3, y + h - 7, 6, 4, (110, 100, 80), OUTLINE)
    d.point((x + w // 2, y + h - 9), fill=(220, 220, 220))


def paint_school(d, x, y, w, h):
    roof(d, x + 1, y + 6, w - 2, 10, (90, 70, 60))
    wall(d, x + 4, y + 15, w - 8, h - 17, (236, 226, 200))
    for i in range(3):
        window(d, x + 7 + i * 13, y + 20, 7, 8, (250, 245, 225), (160, 130, 90))
    door(d, x + w // 2 - 4, y + h - 13)
    # hanging scroll sign
    rect(d, x + w - 10, y + 17, 4, 12, (250, 245, 225), OUTLINE)
    d.line([x + w - 8, y + 19, x + w - 8, y + 27], fill=(60, 50, 60))


def paint_yard(d, x, y, w, h):
    # fence
    for px in range(x, x + w, 8):
        post(d, px, y + 10, h - 10)
    d.line([x, y + 14, x + w - 1, y + 14], fill=(110, 80, 50))
    d.line([x, y + 22, x + w - 1, y + 22], fill=(110, 80, 50))
    # straw dummies and a spear rack
    for px in (x + 12, x + 30):
        rect(d, px, y + 18, 6, 12, (200, 170, 90), OUTLINE)
        d.ellipse([px, y + 12, px + 5, y + 17], fill=(200, 170, 90), outline=OUTLINE)
        d.line([px - 3, y + 21, px + 8, y + 21], fill=(140, 100, 60))
    for i in range(4):
        d.line([x + w - 16 + i * 3, y + 6, x + w - 16 + i * 3, y + 30], fill=(150, 120, 70))
        d.point((x + w - 16 + i * 3, y + 5), fill=(210, 210, 220))
    rect(d, x + w - 18, y + 28, 14, 3, (110, 80, 50), OUTLINE)
    # banner
    post(d, x + 2, y, 14)
    rect(d, x + 4, y + 1, 8, 6, (200, 60, 50), OUTLINE)


def paint_office(d, x, y, w, h):
    roof(d, x + 6, y + 1, w - 12, 9, (50, 60, 90))
    wall(d, x + 10, y + 9, w - 20, 6, (230, 222, 200))
    roof(d, x, y + 15, w, 11, (50, 60, 90))
    wall(d, x + 5, y + 25, w - 10, h - 27, (230, 222, 200))
    for px in (x + 9, x + w - 13):
        rect(d, px, y + 25, 4, h - 27, (170, 60, 50), OUTLINE)
    door(d, x + w // 2 - 6, y + h - 15, 12, 13, (120, 50, 40))
    window(d, x + 16, y + 30)
    window(d, x + w - 22, y + 30)
    # flags either side
    for px in (x + 2, x + w - 4):
        post(d, px, y + 4, h - 6)
        rect(d, px + 2 if px < x + w // 2 else px - 7, y + 6, 7, 9, (210, 170, 60), OUTLINE)


def paint_harbour(d, x, y, w, h):
    # water
    rect(d, x, y + 12, w, h - 12, (62, 110, 150))
    for row in range(y + 15, y + h, 4):
        for col in range(x + (row % 8) // 2, x + w, 9):
            d.line([col, row, col + 3, row], fill=(120, 170, 200))
    # pier
    rect(d, x + 4, y + 8, w - 30, 10, (150, 115, 70), OUTLINE)
    for col in range(x + 6, x + w - 28, 4):
        d.line([col, y + 9, col, y + 16], fill=(120, 90, 55))
    for px in (x + 6, x + w - 30):
        post(d, px, y + 17, 8)
    post(d, x + 4, y + 2, 8)
    lantern(d, x + 3, y - 3)
    # a boat
    rect(d, x + w - 24, y + 22, 20, 6, (120, 80, 50), OUTLINE)
    d.line([x + w - 24, y + 22, x + w - 26, y + 19], fill=OUTLINE)
    post(d, x + w - 15, y + 10, 12)
    rect(d, x + w - 13, y + 11, 8, 8, (235, 225, 200), OUTLINE)


def paint_alley(d, x, y, w, h):
    wall(d, x, y + 4, 14, h - 4, (96, 82, 90))
    wall(d, x + w - 14, y, 14, h, (84, 72, 82))
    rect(d, x + 14, y + 10, w - 28, h - 10, (50, 40, 50))
    for row in range(y + 14, y + h, 5):
        d.line([x + 15, row, x + w - 16, row], fill=(60, 50, 60))
    lantern(d, x + 14, y + 12, (230, 170, 60))
    rect(d, x + 16, y + h - 8, 6, 6, (120, 90, 60), OUTLINE)
    # a shady figure's shadow
    rect(d, x + w - 20, y + h - 14, 4, 10, (30, 24, 32))


def paint_house(seed):
    def painter(d, x, y, w, h):
        rnd = random.Random(seed)
        tile = rnd.choice([(120, 80, 60), (90, 90, 100), (110, 70, 80)])
        body = rnd.choice([(214, 178, 122), (226, 214, 180), (190, 160, 120)])
        roof(d, x + 1, y + 2, w - 2, 9, tile)
        wall(d, x + 3, y + 10, w - 6, h - 12, body)
        door(d, x + w // 2 - 3, y + h - 11, 6, 9)
        window(d, x + 6, y + 14, 5, 5)
        if w > 28:
            window(d, x + w - 11, y + 14, 5, 5)
    return painter


def paint_gate(d, x, y, w, h):
    roof(d, x, y + 2, w, 8, (80, 70, 70))
    for px in (x + 4, x + w - 10):
        rect(d, px, y + 9, 6, h - 9, (150, 120, 90), OUTLINE)
    rect(d, x + 10, y + 9, w - 20, 5, (150, 120, 90), OUTLINE)
    rect(d, x + w // 2 - 5, y + 10, 10, 3, (200, 60, 50), OUTLINE)


def paint_tree(d, x, y, w, h):
    rect(d, x + w // 2 - 1, y + h - 8, 3, 8, (100, 70, 45), OUTLINE)
    d.ellipse([x, y + 2, x + w - 1, y + h - 6], fill=(70, 130, 80), outline=OUTLINE)
    d.ellipse([x + 3, y, x + w - 4, y + h - 10], fill=(90, 160, 90), outline=OUTLINE)
    d.point((x + 5, y + 4), fill=(140, 200, 120))


def paint_well(d, x, y, w, h):
    rect(d, x + 2, y + 8, w - 4, 7, (150, 150, 140), OUTLINE)
    rect(d, x + 4, y + 10, w - 8, 3, (60, 90, 120))
    post(d, x + 3, y + 1, 8)
    post(d, x + w - 5, y + 1, 8)
    rect(d, x + 1, y, w - 2, 3, (120, 80, 60), OUTLINE)


def paint_lantern_post(d, x, y, w, h):
    post(d, x + 3, y + 4, h - 4)
    d.line([x + 1, y + 4, x + 6, y + 4], fill=OUTLINE)
    lantern(d, x + 2, y - 1)


def paint_fence(d, x, y, w, h):
    for px in range(x, x + w, 6):
        post(d, px, y, h)
    d.line([x, y + 2, x + w - 1, y + 2], fill=(110, 80, 50))
    d.line([x, y + 5, x + w - 1, y + 5], fill=(110, 80, 50))


def paint_crate(d, x, y, w, h):
    rect(d, x, y, w, h, (170, 130, 80), OUTLINE)
    d.line([x + 1, y + 1, x + w - 2, y + h - 2], fill=(120, 90, 55))


def paint_signpost(d, x, y, w, h):
    post(d, x + 4, y + 3, h - 3)
    rect(d, x, y, w, 5, (200, 170, 110), OUTLINE)
    d.line([x + 2, y + 2, x + w - 3, y + 2], fill=(90, 60, 40))


def paint_barracks(d, x, y, w, h):
    """군영: a palisade compound with a gatehouse, a war banner, tents behind the stakes and a war drum."""
    # tents behind the wall
    for i, tx in enumerate((x + 4, x + w - 22)):
        c = (196, 178, 140) if i == 0 else (170, 150, 120)
        d.polygon([(tx, y + 24), (tx + 9, y + 10), (tx + 18, y + 24)], fill=c, outline=OUTLINE)
        d.line([tx + 9, y + 11, tx + 9, y + 23], fill=shade(c, 0.7))
        d.point((tx + 9, y + 9), fill=OUTLINE)
    # palisade of sharpened stakes
    for px in range(x, x + w, 4):
        rect(d, px, y + 22, 4, h - 22, (128, 92, 58), OUTLINE)
        d.point((px + 1, y + 21), fill=OUTLINE)
        d.point((px + 2, y + 21), fill=OUTLINE)
        d.line([px + 1, y + 24, px + 1, y + h - 3], fill=(150, 112, 72))
    d.line([x, y + 30, x + w - 1, y + 30], fill=(92, 64, 40))
    # gatehouse: a small tiled roof over a wide door
    gx = x + w // 2 - 14
    roof(d, gx - 2, y + 12, 32, 8, (110, 46, 40))
    wall(d, gx, y + 19, 28, h - 19, (176, 150, 112))
    door(d, gx + 7, y + h - 15, 14, 13, (90, 56, 36))
    lantern(d, gx + 2, y + 21)
    lantern(d, gx + 23, y + 21)
    # war banner on a tall pole
    post(d, x + 2, y, h - 2)
    rect(d, x + 4, y + 1, 10, 13, (190, 46, 40), OUTLINE)
    d.line([x + 6, y + 4, x + 11, y + 4], fill=(240, 210, 120))
    d.line([x + 6, y + 7, x + 9, y + 10], fill=(240, 210, 120))
    # war drum on a stand at the right
    rect(d, x + w - 12, y + h - 12, 10, 8, (150, 48, 40), OUTLINE)
    d.line([x + w - 11, y + h - 9, x + w - 4, y + h - 9], fill=(230, 210, 170))
    post(d, x + w - 11, y + h - 4, 4)
    post(d, x + w - 5, y + h - 4, 4)


def paint_ground(kind):
    def painter(d, x, y, w, h):
        rnd = random.Random(kind)
        base = {"grass": (104, 148, 78), "dirt": (176, 146, 98), "path": (196, 170, 118), "water": (62, 110, 150), "sand": (214, 196, 150)}[kind]
        rect(d, x, y, w, h, base)
        for _ in range(14):
            px, py = x + rnd.randrange(w), y + rnd.randrange(h)
            d.point((px, py), fill=shade(base, rnd.choice([0.88, 1.1])))
        if kind == "grass":
            for _ in range(4):
                px, py = x + rnd.randrange(w - 1), y + rnd.randrange(h - 2)
                d.line([px, py + 2, px, py], fill=(130, 176, 92))
        if kind == "water":
            for _ in range(3):
                px, py = x + rnd.randrange(w - 4), y + rnd.randrange(h)
                d.line([px, py, px + 3, py], fill=(120, 170, 200))
    return painter


def paint_cobble(d, x, y, w, h):
    """Seamless paving for the high street of a seat or a rich town: rounded setts in offset rows."""
    rect(d, x, y, w, h, (112, 104, 92))
    stones = [(150, 142, 126), (140, 132, 118), (160, 150, 132)]
    rnd = random.Random("cobble")
    for row in range(4):
        oy = y + row * 4
        shift = 2 if row % 2 else 0
        for col in range(-1, 4):
            ox = x + col * 4 + shift + 1
            c = rnd.choice(stones)
            for px in range(ox, ox + 3):
                for py in range(oy + 1, oy + 4):
                    if x <= px < x + w and y <= py < y + h:
                        corner = (px == ox or px == ox + 2) and (py == oy + 1 or py == oy + 3)
                        if not corner:
                            d.point((px, py), fill=shade(c, 1.12) if py == oy + 1 else c)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="client/assets/town")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    s = Sheet()
    s.place("tavern", 56, 44, feet=44, door=28, painter=paint_tavern)
    s.place("market", 66, 34, door=33, painter=paint_market)
    s.place("smithy", 48, 40, door=15, painter=paint_smithy)
    s.place("temple", 56, 50, door=28, painter=paint_temple)
    s.place("school", 50, 40, door=25, painter=paint_school)
    s.place("yard", 64, 32, door=32, painter=paint_yard)
    s.place("office", 72, 48, door=36, painter=paint_office)
    s.place("harbour", 72, 36, door=14, painter=paint_harbour)
    s.place("alley", 42, 40, door=21, painter=paint_alley)
    s.place("gate", 48, 32, door=24, painter=paint_gate)
    for i in range(3):
        s.place(f"house_{i}", 30 + i * 4, 28, door=(30 + i * 4) // 2, painter=paint_house(i + 7))
    s.place("tree", 16, 24, painter=paint_tree)
    s.place("well", 16, 16, painter=paint_well)
    s.place("lantern", 8, 18, painter=paint_lantern_post)
    s.place("fence", 24, 8, painter=paint_fence)
    s.place("crate", 8, 8, painter=paint_crate)
    s.place("signpost", 10, 16, painter=paint_signpost)
    s.place("ground_cobble", 16, 16, painter=paint_cobble)
    for kind in ("grass", "dirt", "path", "water", "sand"):
        s.place("ground_" + kind, 16, 16, painter=paint_ground(kind))
    # Appended last so the pieces above keep their places on the sheet.
    s.place("barracks", 72, 46, door=36, painter=paint_barracks)
    s.im.save(out / "town.png")
    (out / "town.json").write_text(json.dumps({"version": 1, "pieces": PIECES}, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"painted {len(PIECES)} pieces to {out}")


if __name__ == "__main__":
    main()
