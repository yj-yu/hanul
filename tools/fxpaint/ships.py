"""Ships for the campaign map: three hull families (a battened junk, a shield-railed longship, a lateen dhow), each a
war hull that carries an army and a small trader for the sea lanes. Every ship comes as two layers: the hull, rigging
and crew painted in full colour, and the sail painted in a pale ramp so the client can dye it with the faction's
colour. Two frames each: the sail fills and slackens on the swell. Feet (bottom-centre) sit on the waterline.
"""
from __future__ import annotations

import random

from PIL import Image

from pixel import ramp, selout

HULL = (118, 78, 46)
HULL_DARK = ramp(HULL, -0.35)
HULL_LIGHT = ramp(HULL, 0.25)
DECK = (164, 122, 78)
RED = (168, 52, 40)
GOLD = (222, 178, 74)
ROPE = (196, 170, 112)
MAST = (92, 62, 38)
SHIELD = [(176, 58, 46), (214, 186, 96), (64, 98, 140)]
SAIL = (236, 232, 222)
SAIL_SHADE = ramp(SAIL, -0.18)
SAIL_DEEP = ramp(SAIL, -0.32)
WATER = (220, 236, 240)

# Which hull each culture sails; cultures not listed take the junk.
FAMILIES = {
    "junk": ["cheonwon", "hanmoe", "amanagi", "misttower", "untamed", "yeoubi_markets", "haein_tidecourt", "black_sails"],
    "longship": ["eldmark", "seorihol", "barga_clans", "hornwind", "dolme_deephold", "solbaram_greatwood"],
    "dhow": ["karamsar", "mahadipa", "jargai", "garam_thrones", "moraeiri_pack", "byeotnuri", "dueok_fireisles"],
}


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def px(img: Image.Image, x: int, y: int, c) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, 255))


def box(img: Image.Image, x: int, y: int, w: int, h: int, c) -> None:
    for yy in range(y, y + h):
        for xx in range(x, x + w):
            px(img, xx, yy, c)


def hull(img: Image.Image, left: int, right: int, deck: int, keel: int, bow_rise: int, stern_rise: int) -> None:
    """A curved hull facing right: the sheer line rises to the bow and stern, planks run along it, the keel rounds off."""
    length = right - left
    for x in range(left, right + 1):
        t = (x - left) / length
        rise = round(bow_rise * max(0, t - 0.7) / 0.3) if t > 0.7 else round(stern_rise * max(0, 0.25 - t) / 0.25)
        top = deck - rise
        # the belly narrows towards both ends
        inset = round(((abs(t - 0.45) / 0.55) ** 2) * (keel - deck - 1))
        bottom = keel - inset
        for y in range(top, bottom + 1):
            c = HULL
            if y == top:
                c = HULL_LIGHT
            elif y >= bottom - 1:
                c = HULL_DARK
            elif (y - top) % 3 == 2:
                c = ramp(HULL, -0.18)
            px(img, x, y, c)


def junk(sail_frame: int) -> tuple[Image.Image, Image.Image, int]:
    w, h = 52, 44
    body, sail = new(w, h), new(w, h)
    hull(body, 6, 46, 33, 41, 5, 7)
    box(body, 6, 26, 6, 7, HULL)          # stern castle
    box(body, 6, 26, 6, 1, HULL_LIGHT)
    box(body, 7, 28, 1, 2, GOLD)
    box(body, 9, 28, 1, 2, GOLD)
    box(body, 22, 4, 2, 30, MAST)
    box(body, 37, 14, 1, 20, MAST)
    for x in range(12, 44, 4):
        px(body, x, 33, RED)
    # battened sails: ribbed panels with a curved leech
    def panel(img: Image.Image, x0: int, y0: int, width: int, height: int, belly: int) -> None:
        for y in range(height):
            curve = round(belly * (1 - ((y - height / 2) / (height / 2)) ** 2))
            for x in range(width + curve):
                c = SAIL if x < width // 2 else SAIL_SHADE
                if y % 4 == 3:
                    c = SAIL_DEEP
                px(img, x0 + x, y0 + y, c)
    belly = 2 if sail_frame == 0 else 1
    panel(sail, 12, 5, 11, 24, belly)
    panel(sail, 26, 15, 9, 14, belly)
    return selout(body), selout(sail), 41


def longship(sail_frame: int) -> tuple[Image.Image, Image.Image, int]:
    w, h = 52, 44
    body, sail = new(w, h), new(w, h)
    hull(body, 4, 46, 33, 40, 9, 8)
    # dragon prow and tail
    box(body, 45, 22, 2, 4, HULL)
    box(body, 46, 21, 3, 2, HULL)
    px(body, 48, 21, GOLD)
    box(body, 4, 24, 2, 3, HULL)
    for i, x in enumerate(range(10, 42, 4)):
        box(body, x, 30, 3, 3, SHIELD[i % 3])
        px(body, x + 1, 31, GOLD)
    box(body, 25, 6, 2, 26, MAST)
    box(body, 15, 6, 22, 1, MAST)
    # square sail with two stripes, bellied forward
    belly = 2 if sail_frame == 0 else 1
    for y in range(7, 27):
        bulge = round(belly * (1 - ((y - 17) / 10) ** 2))
        for x in range(15, 37 + bulge):
            c = SAIL if x < 28 else SAIL_SHADE
            if 20 <= x - (0 if x < 28 else 0) <= 23 or 29 <= x <= 32:
                c = SAIL_DEEP
            px(sail, x, y, c)
    return selout(body), selout(sail), 40


def dhow(sail_frame: int) -> tuple[Image.Image, Image.Image, int]:
    w, h = 52, 44
    body, sail = new(w, h), new(w, h)
    hull(body, 5, 47, 33, 40, 6, 5)
    box(body, 46, 26, 1, 6, HULL)
    box(body, 6, 28, 7, 5, HULL)
    box(body, 6, 28, 7, 1, HULL_LIGHT)
    px(body, 8, 30, GOLD)
    px(body, 11, 30, GOLD)
    box(body, 28, 10, 2, 24, MAST)
    # long yard leaning forward and a lateen triangle under it
    for i in range(30):
        px(body, 12 + i, 26 - round(i * 0.75), MAST)
    # the lateen sail hangs from the yard down to the deck by the mast: a triangle, bellied on the leech
    belly = 2 if sail_frame == 0 else 1
    a, b, c = (41, 5), (13, 26), (31 + belly, 29)

    def inside(x: int, y: int) -> bool:
        def side(p, q):
            return (q[0] - p[0]) * (y - p[1]) - (q[1] - p[1]) * (x - p[0])
        d1, d2, d3 = side(a, b), side(b, c), side(c, a)
        return not ((d1 < 0 or d2 < 0 or d3 < 0) and (d1 > 0 or d2 > 0 or d3 > 0))

    for y in range(4, 31):
        for x in range(12, 44):
            if inside(x, y):
                shade = SAIL if (x - 13) * 0.75 + (y - 5) < 26 else SAIL_SHADE
                if (x - y) % 8 == 0:
                    shade = SAIL_DEEP
                px(sail, x, y, shade)
    return selout(body), selout(sail), 40


def trader(family: str, frame: int) -> tuple[Image.Image, Image.Image, int]:
    """A small merchant for the sea lanes, 16x14, the same family's sail in plain canvas."""
    w, h = 16, 14
    body, sail = new(w, h), new(w, h)
    hull(body, 1, 14, 10, 13, 2, 2)
    box(body, 7, 2, 1, 9, MAST)
    belly = 1 if frame == 0 else 0
    if family == "dhow":
        for y in range(2, 9):
            for x in range(3, 3 + (y - 1) + belly):
                px(sail, x, y, SAIL if x < 7 else SAIL_SHADE)
    elif family == "longship":
        box(sail, 3, 3, 8 + belly, 6, SAIL)
        box(sail, 7, 3, 1, 6, SAIL_DEEP)
    else:
        for y in range(2, 9):
            for x in range(3, 7 + belly):
                px(sail, x, y, SAIL_DEEP if y % 3 == 1 else SAIL)
    return selout(body), selout(sail), 13


def build() -> tuple[dict[str, tuple[list[Image.Image], int]], dict]:
    """Returns the animations (hull and sail layers per family, war ships and traders) and the ships atlas section."""
    anims: dict[str, tuple[list[Image.Image], int]] = {}
    waterlines: dict[str, int] = {}
    for family, paint in (("junk", junk), ("longship", longship), ("dhow", dhow)):
        frames = [paint(f) for f in range(2)]
        anims[f"ship_{family}"] = ([f[0] for f in frames], 2)
        anims[f"ship_{family}_sail"] = ([f[1] for f in frames], 2)
        waterlines[family] = frames[0][2]
        small = [trader(family, f) for f in range(2)]
        anims[f"trader_{family}"] = ([s[0] for s in small], 2)
        anims[f"trader_{family}_sail"] = ([s[1] for s in small], 2)
    cultures = {f"core:culture/{c}": family for family, names in FAMILIES.items() for c in names}
    return anims, {"cultures": dict(sorted(cultures.items())), "default": "junk", "waterline": waterlines}
