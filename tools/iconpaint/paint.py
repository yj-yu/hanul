"""Paints the 32 px item icons that the painted Higgsfield atlas (client/assets/icons/items.png) does not have.

Every icon is drawn as flat material shapes on a 30x30 field (scrolls, books, rings, lanterns, blades, cloaks ...),
then lit from the top left: each material gets a highlight on its upper-left edge, a shade on its lower-right edge and a
deeper core shade, all along hue-shifted ramps; shiny materials get a glint. A selective outline closes the shape.
Writes client/assets/icons/forged.png and forged.json in the same index format; ItemIcons prefers the painted atlas and
falls back to these by name.

    python3 tools/iconpaint/paint.py --content content --out client/assets/icons
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys

from PIL import Image, ImageDraw

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "fxpaint"))
from pixel import ramp, selout  # noqa: E402

CELL = 32
FIELD = 30

# Materials: base colour and whether the surface is polished (glints).
MATERIALS: dict[str, tuple[tuple[int, int, int], bool]] = {
    "paper": ((226, 208, 164), False),
    "parchment": ((206, 176, 120), False),
    "wood": ((150, 96, 56), False),
    "darkwood": ((96, 60, 40), False),
    "bamboo": ((190, 172, 92), False),
    "iron": ((150, 154, 170), True),
    "steel": ((196, 204, 218), True),
    "bronze": ((184, 128, 66), True),
    "gold": ((232, 184, 64), True),
    "silver": ((206, 210, 222), True),
    "jade": ((92, 178, 132), True),
    "pale_jade": ((170, 214, 180), True),
    "red": ((196, 52, 48), False),
    "crimson": ((150, 30, 46), False),
    "blue": ((60, 96, 170), False),
    "navy": ((44, 56, 104), False),
    "teal": ((54, 140, 150), False),
    "green": ((80, 132, 70), False),
    "purple": ((120, 70, 150), False),
    "black": ((52, 48, 58), False),
    "leather": ((132, 84, 52), False),
    "fur": ((150, 132, 112), False),
    "grey_fur": ((140, 140, 150), False),
    "bone": ((230, 220, 188), False),
    "ivory": ((240, 232, 210), True),
    "pearl": ((236, 228, 238), True),
    "shell": ((236, 176, 150), True),
    "glow": ((255, 214, 120), False),
    "shade_glow": ((150, 120, 220), False),
    "flame": ((255, 150, 60), False),
    "ice": ((170, 220, 240), True),
    "scale_green": ((96, 150, 96), True),
    "scale_blue": ((110, 160, 200), True),
    "scale_green_dark": ((52, 92, 70), False),
    "white": ((236, 236, 236), False),
    "ink": ((40, 34, 44), False),
    "lacquer": ((160, 36, 40), True),
    "oilcloth": ((112, 104, 70), False),
    "rope": ((200, 160, 100), False),
    "brown": ((110, 74, 50), False),
    "horn": ((206, 178, 130), True),
    "water": ((70, 140, 180), False),
}


class Icon:
    """A material map for one icon: shapes drawn in order, later ones on top."""

    def __init__(self) -> None:
        self.names: list[str] = [""]
        self.layer = Image.new("L", (FIELD, FIELD), 0)
        self.draw = ImageDraw.Draw(self.layer)
        self.flat: set[int] = set()

    def _id(self, material: str, flat: bool = False) -> int:
        key = material + ("#flat" if flat else "")
        if key not in self.names:
            self.names.append(key)
            if flat:
                self.flat.add(len(self.names) - 1)
        return self.names.index(key)

    def poly(self, points: list[tuple[float, float]], material: str, flat: bool = False) -> None:
        self.draw.polygon(points, fill=self._id(material, flat))

    def rect(self, x0: int, y0: int, x1: int, y1: int, material: str, flat: bool = False) -> None:
        self.draw.rectangle((x0, y0, x1, y1), fill=self._id(material, flat))

    def ellipse(self, x0: int, y0: int, x1: int, y1: int, material: str, flat: bool = False) -> None:
        self.draw.ellipse((x0, y0, x1, y1), fill=self._id(material, flat))

    def line(self, points: list[tuple[float, float]], width: int, material: str, flat: bool = False) -> None:
        self.draw.line(points, fill=self._id(material, flat), width=width)

    def dot(self, x: int, y: int, material: str) -> None:
        self.draw.point((x, y), fill=self._id(material, True))

    def arc(self, box: tuple[int, int, int, int], start: float, end: float, width: int, material: str) -> None:
        self.draw.arc(box, start, end, fill=self._id(material), width=width)

    def render(self) -> Image.Image:
        """Lights every material region from the top left and closes the shape with a selective outline."""
        ids = self.layer.load()
        out = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
        px = out.load()

        def same(x: int, y: int, m: int) -> bool:
            return 0 <= x < FIELD and 0 <= y < FIELD and ids[x, y] == m

        for y in range(FIELD):
            for x in range(FIELD):
                m = ids[x, y]
                if m == 0:
                    continue
                name = self.names[m].split("#")[0]
                base, shiny = MATERIALS[name]
                colour = base
                if m not in self.flat:
                    lit = not same(x, y - 1, m) or not same(x - 1, y, m)
                    dark = not same(x, y + 1, m) or not same(x + 1, y, m)
                    deep = not same(x + 2, y + 2, m)
                    if dark:
                        colour = ramp(base, -0.32)
                    elif lit:
                        colour = ramp(base, 0.28)
                    elif deep:
                        colour = ramp(base, -0.14)
                    if shiny and lit and not dark and same(x + 1, y + 1, m) and not same(x - 1, y - 1, m):
                        if (x + y) % 5 == 0:
                            colour = ramp(base, 0.7)
                px[x + 1, y + 1] = (*colour, 255)
        return selout(out)


# --- archetypes -------------------------------------------------------------------------------------------------


def scroll_map(sea: str, land: str, seal: str) -> Icon:
    """A rolled chart, half open: two wooden rollers, a paper sheet with a coast and a red route."""
    i = Icon()
    i.poly([(4, 6), (25, 4), (26, 23), (5, 25)], "parchment")
    i.poly([(7, 9), (22, 8), (23, 20), (8, 21)], sea, flat=True)
    i.poly([(8, 9), (15, 9), (17, 13), (13, 16), (16, 20), (9, 21)], land, flat=True)
    i.line([(10, 18), (13, 14), (18, 12), (21, 15)], 1, "red", flat=True)
    i.dot(21, 15, "red")
    i.line([(3, 5), (6, 27)], 3, "darkwood")
    i.line([(24, 3), (27, 25)], 3, "darkwood")
    i.ellipse(17, 19, 21, 23, seal)
    return i


def book(cover: str, emblem: str, trim: str = "gold") -> Icon:
    """A bound book seen at a slant: page block, cover, a strap and an emblem on the front."""
    i = Icon()
    i.poly([(7, 5), (24, 3), (25, 24), (8, 27)], "paper")
    i.poly([(4, 6), (21, 4), (22, 25), (5, 27)], cover)
    i.line([(5, 7), (5, 26)], 2, trim)
    i.ellipse(10, 11, 17, 18, emblem)
    i.line([(20, 13), (25, 12)], 2, trim)
    return i


def ring(band: str, stone: str) -> Icon:
    i = Icon()
    i.ellipse(5, 9, 24, 27, band)
    i.draw.ellipse((9, 13, 20, 23), fill=0)
    i.ellipse(10, 2, 19, 11, stone)
    i.rect(12, 10, 17, 12, band)
    return i


def bell(metal: str, rope: str) -> Icon:
    i = Icon()
    i.line([(15, 1), (15, 6)], 2, rope)
    i.ellipse(11, 4, 19, 10, metal)
    i.poly([(10, 8), (20, 8), (24, 21), (6, 21)], metal)
    i.ellipse(4, 19, 26, 25, metal)
    i.ellipse(13, 22, 18, 27, "darkwood")
    i.line([(9, 14), (21, 14)], 1, "bronze", flat=True)
    return i


def lantern(frame: str, paper: str, glow: str) -> Icon:
    i = Icon()
    i.line([(15, 0), (15, 4)], 1, frame)
    i.rect(10, 3, 20, 5, frame)
    i.ellipse(6, 5, 24, 25, paper)
    i.ellipse(10, 9, 20, 21, glow, flat=True)
    i.line([(15, 5), (15, 25)], 1, frame)
    i.rect(10, 24, 20, 26, frame)
    i.line([(15, 27), (15, 29)], 1, "red")
    return i


def blade(metal: str, grip: str, guard: str, curve: float = 0.0, length: int = 22, wide: int = 2) -> Icon:
    """A sword laid corner to corner: point at the top right, grip at the bottom left; curve bows the edge."""
    i = Icon()
    pts = []
    for k in range(length + 1):
        t = k / length
        x = 7 + t * (length - 1)
        y = 22 - t * (length - 1)
        bow = math.sin(t * math.pi * 0.9) * curve
        pts.append((x + bow, y + bow))
    i.line(pts, wide + 1, metal)
    if wide >= 3:
        i.line([(p[0] - 1, p[1] + 1) for p in pts[2:-3]], 1, "white", flat=True)
    i.line([(3, 24), (8, 19)], 3, guard)
    i.line([(1, 29), (6, 24)], 3, grip)
    i.ellipse(0, 27, 3, 30, guard)
    return i


def dagger(metal: str, grip: str, guard: str, curve: float) -> Icon:
    i = Icon()
    pts = [(10 + k * 0.9 + math.sin(k / 14 * math.pi) * curve, 20 - k * 0.9 + math.sin(k / 14 * math.pi) * curve) for k in range(18)]
    i.line(pts, 4, metal)
    i.line([(6, 20), (12, 26)], 3, guard)
    i.line([(3, 27), (8, 22)], 3, grip)
    i.ellipse(1, 26, 5, 30, guard)
    return i


def glaive(metal: str, shaft: str) -> Icon:
    i = Icon()
    i.line([(2, 28), (20, 10)], 2, shaft)
    i.poly([(18, 13), (16, 6), (20, 1), (27, 1), (29, 5), (24, 4), (21, 7), (22, 12)], metal)
    i.rect(17, 10, 21, 14, "bronze")
    return i


def bow(wood: str, string: str) -> Icon:
    i = Icon()
    i.arc((-14, 2, 26, 42), 270, 360, 3, wood)
    i.line([(6, 2), (26, 22)], 1, string, flat=True)
    i.rect(14, 10, 18, 14, "leather")
    i.line([(4, 28), (24, 8)], 1, "wood")
    i.poly([(24, 8), (27, 4), (28, 9)], "iron")
    i.poly([(4, 28), (2, 25), (6, 25)], "white")
    return i


def club(wood: str, studs: str) -> Icon:
    i = Icon()
    i.line([(3, 28), (13, 18)], 3, "leather")
    i.poly([(11, 16), (20, 4), (27, 3), (28, 10), (16, 21)], wood)
    for x, y in ((19, 8), (23, 7), (21, 12), (25, 11), (17, 15)):
        i.ellipse(x - 1, y - 1, x + 1, y + 1, studs)
    return i


def cloak(cloth: str, collar: str, clasp: str) -> Icon:
    i = Icon()
    i.poly([(10, 4), (20, 4), (27, 27), (3, 27)], cloth)
    i.poly([(14, 8), (16, 8), (19, 27), (11, 27)], cloth)
    i.line([(13, 10), (10, 26)], 1, "black", flat=True)
    i.line([(17, 10), (20, 26)], 1, "black", flat=True)
    i.ellipse(6, 1, 24, 9, collar)
    i.ellipse(13, 6, 17, 10, clasp)
    return i


def pelt(fur: str, stripe: str) -> Icon:
    i = Icon()
    i.poly([(6, 4), (11, 7), (19, 7), (24, 4), (23, 11), (28, 14), (24, 18), (25, 27), (19, 23), (11, 23), (5, 27), (6, 18), (2, 14), (7, 11)], fur)
    for y in (10, 14, 18):
        i.line([(12, y), (18, y + 1)], 1, stripe, flat=True)
    i.ellipse(12, 1, 18, 7, fur)
    i.dot(13, 4, "ink")
    i.dot(16, 4, "ink")
    return i


def vest(scales: str, trim: str) -> Icon:
    i = Icon()
    i.poly([(5, 5), (11, 3), (15, 7), (19, 3), (25, 5), (24, 27), (6, 27)], scales)
    for y in range(9, 26, 3):
        for x in range(7 + (y % 2) * 2, 24, 4):
            i.draw.arc((x, y, x + 3, y + 3), 0, 180, fill=i._id(scales + "_dark", True))
    i.line([(15, 7), (15, 27)], 1, trim)
    i.rect(6, 25, 24, 27, trim)
    return i


def helm(shell: str, trim: str, crest: str) -> Icon:
    i = Icon()
    i.ellipse(5, 5, 25, 25, shell)
    i.rect(5, 15, 25, 25, shell)
    i.poly([(2, 20), (28, 20), (26, 27), (4, 27)], trim)
    i.rect(6, 15, 24, 17, trim)
    i.poly([(12, 6), (15, 0), (18, 6)], crest)
    return i


def cup(body: str, rim: str) -> Icon:
    i = Icon()
    i.poly([(5, 7), (25, 7), (21, 20), (9, 20)], body)
    i.ellipse(5, 4, 25, 10, rim)
    i.ellipse(8, 5, 22, 9, "water", flat=True)
    i.rect(13, 20, 17, 24, body)
    i.ellipse(8, 23, 22, 28, body)
    return i


def dice(face: str, pip: str) -> Icon:
    i = Icon()
    i.poly([(3, 12), (13, 9), (17, 14), (16, 26), (6, 28), (2, 22)], face)
    i.poly([(14, 6), (24, 3), (28, 8), (27, 19), (18, 22), (16, 14)], face)
    for x, y in ((8, 16), (11, 22), (6, 22), (20, 9), (24, 13), (22, 17)):
        i.rect(x, y, x + 1, y + 1, pip, flat=True)
    return i


def conch(body: str, inner: str) -> Icon:
    i = Icon()
    i.poly([(4, 22), (8, 10), (16, 4), (26, 6), (28, 14), (22, 24), (12, 28)], body)
    for k in range(3):
        i.arc((8 + k * 3, 8 + k * 2, 26 - k * 2, 22 - k * 2), 200, 330, 1, "brown")
    i.ellipse(4, 17, 14, 27, inner)
    i.ellipse(7, 19, 11, 24, "pearl")
    return i


def hairpin(metal: str, flower: str) -> Icon:
    i = Icon()
    i.line([(4, 28), (20, 10)], 2, metal)
    for a in range(5):
        ang = a * 2 * math.pi / 5 - math.pi / 2
        cx, cy = 21 + 5 * math.cos(ang), 8 + 5 * math.sin(ang)
        i.ellipse(int(cx) - 3, int(cy) - 3, int(cx) + 3, int(cy) + 3, flower)
    i.ellipse(18, 5, 24, 11, "gold")
    i.line([(17, 14), (17, 22)], 1, "pearl")
    i.ellipse(15, 21, 19, 25, "pearl")
    return i


def cord(colour: str) -> Icon:
    i = Icon()
    i.ellipse(6, 3, 24, 17, colour)
    i.draw.ellipse((10, 7, 20, 13), fill=0)
    i.ellipse(12, 13, 18, 19, colour)
    i.line([(13, 18), (8, 28)], 2, colour)
    i.line([(17, 18), (22, 28)], 2, colour)
    i.rect(6, 26, 10, 29, "gold")
    i.rect(20, 26, 24, 29, "gold")
    return i


def belt(leather: str, buckle: str) -> Icon:
    i = Icon()
    i.ellipse(2, 6, 28, 26, leather)
    i.draw.ellipse((6, 10, 24, 22), fill=0)
    i.rect(10, 20, 20, 28, buckle)
    i.rect(13, 22, 17, 26, leather)
    return i


def cards(back: str, face: str) -> Icon:
    i = Icon()
    for k, (dx, dy) in enumerate(((0, 4), (5, 2), (10, 0))):
        i.poly([(3 + dx, 8 + dy), (13 + dx, 5 + dy), (17 + dx, 24 + dy - 2), (7 + dx, 27 + dy - 2)], back if k < 2 else face)
    i.ellipse(17, 10, 21, 14, "red", flat=True)
    i.ellipse(19, 17, 22, 20, "ink", flat=True)
    return i


def sticks(wood: str, mark: str) -> Icon:
    i = Icon()
    for k in range(4):
        i.line([(5 + k * 5, 27), (9 + k * 5, 3)], 3, wood)
        for n in range(k + 1):
            i.dot(7 + k * 5 + n % 2, 22 - n * 4 - k, mark)
    i.line([(3, 15), (27, 13)], 2, "rope")
    return i


def fan(paper: str, ribs: str, art: str) -> Icon:
    i = Icon()
    i.draw.pieslice((1, 1, 29, 29), 190, 350, fill=i._id(paper))
    i.draw.pieslice((10, 10, 20, 20), 190, 350, fill=0)
    for a in range(200, 350, 25):
        r = math.radians(a)
        i.line([(15 + 5 * math.cos(r), 15 + 5 * math.sin(r)), (15 + 14 * math.cos(r), 15 + 14 * math.sin(r))], 1, ribs, flat=True)
    i.ellipse(17, 4, 22, 9, art)
    i.line([(15, 15), (15, 27)], 3, ribs)
    i.line([(8, 17), (15, 27)], 2, ribs)
    i.line([(22, 17), (15, 27)], 2, ribs)
    i.ellipse(13, 25, 17, 29, "red")
    return i


def chopsticks(metal: str) -> Icon:
    i = Icon()
    i.line([(4, 27), (26, 3)], 2, metal)
    i.line([(8, 28), (28, 7)], 2, metal)
    i.rect(5, 22, 9, 26, "red")
    return i


def brush(handle: str, tip: str) -> Icon:
    i = Icon()
    i.line([(22, 2), (11, 19)], 3, handle)
    i.rect(9, 17, 13, 21, "gold")
    i.poly([(8, 20), (13, 21), (7, 29), (5, 27)], tip)
    i.ellipse(21, 0, 26, 5, "red")
    i.ellipse(17, 22, 27, 28, "ink")
    return i


def crown(metal: str, gem: str, weed: str) -> Icon:
    i = Icon()
    i.poly([(3, 12), (8, 17), (11, 7), (15, 15), (19, 7), (22, 17), (27, 12), (25, 25), (5, 25)], metal)
    i.rect(5, 21, 25, 25, metal)
    for x in (9, 15, 21):
        i.ellipse(x - 2, 20, x + 1, 23, gem)
    i.line([(5, 25), (3, 29)], 1, weed)
    i.line([(24, 25), (27, 29)], 1, weed)
    i.line([(14, 25), (13, 29)], 1, weed)
    return i


def tally(metal: str) -> Icon:
    """A tiger-shaped tally: crouching body, stripes, a seam down the middle where the halves join."""
    i = Icon()
    i.poly([(3, 18), (6, 12), (12, 10), (20, 10), (24, 6), (28, 9), (27, 15), (25, 22), (21, 22), (20, 18), (10, 18), (9, 23), (5, 23)], metal)
    for x in (10, 14, 18):
        i.line([(x, 11), (x + 1, 16)], 1, "brown", flat=True)
    i.dot(25, 9, "ink")
    i.line([(3, 16), (27, 14)], 1, "brown", flat=True)
    return i


def keepsake(cloth: str, metal: str) -> Icon:
    i = Icon()
    i.line([(9, 2), (15, 10), (21, 2)], 1, "rope")
    i.ellipse(8, 9, 22, 25, metal)
    i.ellipse(11, 12, 19, 22, cloth)
    i.line([(15, 25), (12, 29)], 2, "red")
    i.line([(15, 25), (18, 29)], 2, "red")
    return i


def drinking_horn(horn: str, band: str) -> Icon:
    i = Icon()
    i.poly([(3, 7), (11, 3), (16, 12), (22, 19), (28, 27), (24, 25), (15, 21), (7, 15)], horn)
    i.ellipse(2, 3, 12, 10, band)
    i.ellipse(4, 4, 10, 8, "glow", flat=True)
    i.line([(12, 9), (8, 14)], 2, band)
    i.line([(20, 16), (17, 20)], 2, band)
    return i


def lamp(metal: str, glow: str) -> Icon:
    i = Icon()
    i.poly([(9, 4), (21, 4), (24, 8), (6, 8)], metal)
    i.rect(8, 8, 22, 22, glow, flat=True)
    i.line([(8, 8), (8, 22)], 2, metal)
    i.line([(22, 8), (22, 22)], 2, metal)
    i.line([(15, 8), (15, 22)], 1, metal)
    i.ellipse(13, 12, 17, 19, "flame")
    i.poly([(6, 22), (24, 22), (21, 27), (9, 27)], metal)
    i.arc((10, -4, 20, 6), 180, 360, 1, metal)
    return i


def sphere_atlas(cover: str) -> Icon:
    i = book(cover, "gold", "silver")
    for x, y in ((11, 13), (15, 15), (13, 17), (16, 12)):
        i.dot(x, y, "white")
    return i


def scale(colour: str) -> Icon:
    i = Icon()
    i.poly([(15, 2), (26, 10), (24, 22), (15, 28), (6, 22), (4, 10)], colour)
    i.line([(15, 4), (15, 26)], 1, "white", flat=True)
    i.arc((7, 8, 23, 24), 200, 340, 1, colour)
    return i


def war_banner() -> Icon:
    i = Icon()
    i.line([(5, 27), (8, 3)], 2, "darkwood")
    i.ellipse(6, 1, 10, 5, "gold")
    i.poly([(8, 6), (14, 7), (22, 5), (27, 6), (25, 22), (19, 20),
            (13, 22), (6, 20)], "gold")
    i.poly([(9, 7), (15, 9), (22, 6), (25, 7), (24, 20), (18, 18),
            (13, 20), (8, 19)], "crimson")
    i.poly([(8, 14), (13, 15), (20, 14), (25, 11), (24, 20),
            (18, 18), (13, 20), (8, 19)], "red")
    i.poly([(17, 9), (21, 14), (16, 17), (12, 13)], "gold")
    i.poly([(17, 11), (19, 14), (16, 15), (14, 13)], "crimson", flat=True)
    for x, y in ((12, 10), (21, 9), (11, 17), (22, 16)):
        i.dot(x, y, "pale_jade")
    i.line([(24, 21), (25, 25)], 1, "gold")
    i.dot(24, 26, "red")
    return i


ICONS = {
    "crafted_war_banner": war_banner,
    "banquet_jade_cup": lambda: cup("jade", "gold"),
    "bone_dice": lambda: dice("bone", "ink"),
    "camel_bell": lambda: bell("bronze", "red"),
    "chart_baramseom": lambda: scroll_map("water", "green", "red"),
    "chart_byeot": lambda: scroll_map("parchment", "bronze", "gold"),
    "chart_hanul": lambda: scroll_map("teal", "green", "red"),
    "chart_kkeut": lambda: scroll_map("water", "bamboo", "crimson"),
    "chart_saebyeok": lambda: scroll_map("pale_jade", "green", "purple"),
    "chart_seori": lambda: scroll_map("ice", "white", "blue"),
    "chronicler_brush": lambda: brush("darkwood", "black"),
    "comrade_keepsake": lambda: keepsake("crimson", "iron"),
    "drowned_bell": lambda: bell("teal", "rope"),
    "drowned_crown": lambda: crown("gold", "teal", "green"),
    "first_stars_atlas": lambda: sphere_atlas("navy"),
    "frost_wyrm_scale": lambda: scale("ice"),
    "gamblers_jade_ring": lambda: ring("gold", "jade"),
    "goblin_club": lambda: club("wood", "iron"),
    "golden_tiger_tally": lambda: tally("gold"),
    "guide_antiquary": lambda: book("brown", "bronze"),
    "guide_dawn_wonders": lambda: book("pale_jade", "red"),
    "guide_frost_wonders": lambda: book("blue", "ice", "silver"),
    "guide_hunter": lambda: book("leather", "iron", "iron"),
    "guide_pilgrim": lambda: book("bamboo", "red", "rope"),
    "guide_sun_wonders": lambda: book("red", "gold"),
    "guide_wonders": lambda: book("purple", "gold"),
    "harvest_sickle_blade": lambda: glaive("steel", "darkwood"),
    "house_seal_ring": lambda: ring("silver", "crimson"),
    "hunters_longbow": lambda: bow("wood", "white"),
    "iris_hairpin": lambda: hairpin("silver", "purple"),
    "lacquered_helm": lambda: helm("lacquer", "black", "gold"),
    "lantern_of_wishes": lambda: lantern("darkwood", "red", "glow"),
    "mead_horn": lambda: drinking_horn("horn", "bronze"),
    "mountain_lord_pelt": lambda: pelt("fur", "brown"),
    "ninth_star_blade": lambda: blade("steel", "navy", "gold", curve=0.0, length=22, wide=3),
    "oiled_travel_cloak": lambda: cloak("oilcloth", "brown", "bronze"),
    "pearl_conch": lambda: conch("shell", "pearl"),
    "rebound_manuscript": lambda: book("green", "parchment", "rope"),
    "serpent_queen_fang": lambda: dagger("ivory", "scale_green", "gold", 2.5),
    "serpent_scale_vest": lambda: vest("scale_green", "leather"),
    "shade_lantern": lambda: lantern("black", "purple", "shade_glow"),
    "silver_chopsticks": lambda: chopsticks("silver"),
    "tavern_tally_sticks": lambda: sticks("bamboo", "ink"),
    "toastmaster_fan": lambda: fan("paper", "darkwood", "red"),
    "tower_keeper_lamp": lambda: lamp("bronze", "glow"),
    "vow_cord": lambda: cord("red"),
    "wolf_king_cloak": lambda: cloak("navy", "grey_fur", "silver"),
    "worm_tooth_dagger": lambda: dagger("bone", "leather", "iron", -1.5),
    "worn_card_deck": lambda: cards("crimson", "paper"),
    "wrestlers_belt": lambda: belt("leather", "gold"),
}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--content", default="content")
    parser.add_argument("--out", default="client/assets/icons")
    args = parser.parse_args()

    painted = json.load(open(os.path.join(args.out, "items.json"), encoding="utf-8"))["pieces"]
    items = sorted(n[:-5] for n in os.listdir(os.path.join(args.content, "core", "items")) if n.endswith(".json"))
    wanted = [n for n in items if n not in painted]
    unknown = [n for n in wanted if n not in ICONS]
    if unknown:
        sys.exit(f"iconpaint: no recipe for {', '.join(unknown)}; add one to ICONS")

    columns = 8
    rows = (len(wanted) + columns - 1) // columns
    sheet = Image.new("RGBA", (columns * (CELL + 1) + 1, rows * (CELL + 1) + 1), (0, 0, 0, 0))
    pieces = {}
    for k, name in enumerate(wanted):
        x, y = 1 + (k % columns) * (CELL + 1), 1 + (k // columns) * (CELL + 1)
        sheet.alpha_composite(ICONS[name]().render(), (x, y))
        pieces[name] = {"x": x, "y": y, "w": CELL, "h": CELL}

    sheet.save(os.path.join(args.out, "forged.png"))
    with open(os.path.join(args.out, "forged.json"), "w", encoding="utf-8") as f:
        json.dump({"version": 1, "source": "tools/iconpaint/paint.py", "pieces": pieces}, f, indent=1)
        f.write("\n")
    with open(os.path.join(args.out, "forged.png.import"), "w", encoding="utf-8") as f:
        f.write('[remap]\n\nimporter="keep"\n')
    print(f"iconpaint: {len(pieces)} icons -> {args.out}/forged.png")


if __name__ == "__main__":
    main()
