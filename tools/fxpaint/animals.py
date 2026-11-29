"""Town animals: chickens that peck, cats that sit and wash and pad about, dogs that trot and wag, and an ox that hauls a
cart on turning wheels. Bodies are drawn as chunky chibi silhouettes from text grids, lit from the top-left by stepping
along a hue-shifted ramp (no pillow shading), then wrapped in a selective outline so they sit with the townsfolk.
Every animal faces right; the client mirrors them.
"""
from __future__ import annotations

import math

from PIL import Image

from pixel import INK, ramp, selout

# Coats come in a few colours so a yard of animals does not look stamped out.
CHICKENS = [
    {"W": (244, 238, 222), "R": (214, 58, 52), "Y": (236, 160, 52)},
    {"W": (196, 120, 62), "R": (214, 58, 52), "Y": (236, 160, 52)},
]
CATS = [
    {"o": (224, 146, 72), "O": (246, 214, 170)},
    {"o": (132, 136, 150), "O": (210, 212, 220)},
    {"o": (58, 52, 60), "O": (236, 232, 224)},
]
DOGS = [
    {"d": (204, 160, 104), "D": (142, 96, 60)},
    {"d": (236, 228, 210), "D": (150, 110, 80)},
    {"d": (96, 70, 52), "D": (62, 44, 36)},
]
EYE = (30, 22, 28)
NOSE = (40, 30, 34)
TONGUE = (226, 108, 122)


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def from_grid(rows: list[str], palette: dict[str, tuple[int, int, int]], lit: str = "") -> Image.Image:
    """Paints a grid; letters in `lit` are top-lit: a light step where open sky is above, a dark step where it is below."""
    h = len(rows)
    w = max(len(r) for r in rows)
    img = new(w + 2, h + 2)

    def solid(x: int, y: int) -> bool:
        return 0 <= y < h and 0 <= x < len(rows[y]) and rows[y][x] != "."

    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch == ".":
                continue
            c = palette[ch]
            if ch in lit:
                if not solid(x, y - 1):
                    c = ramp(c, 0.22)
                elif not solid(x, y + 1) or not solid(x, y + 2) and y > h // 2:
                    c = ramp(c, -0.22)
            img.putpixel((x + 1, y + 1), (*c, 255))
    return selout(img)


# ------------------------------------------------------------------ chickens

CHICKEN_BODY = [
    "......RR..",
    ".....RWWW.",
    ".....WWkWY",
    ".W...WWWR.",
    "WWW..WWW..",
    "WWWWWWWW..",
    ".WWWWWWW..",
    "..WWWWW...",
]
CHICKEN_PECK = [
    "..........",
    "..........",
    "..........",
    ".W........",
    "WWW.......",
    "WWWWWWWRR.",
    ".WWWWWWWWk",
    "..WWWWW.RY",
]
CHICKEN_LEGS = {
    "stand": ["...Y.Y....", "..YY.YY..."],
    "a": ["...Y..Y...", "..YY...YY."],
    "b": ["....YY....", "...YYY...."],
}


def chicken(coat: int) -> dict[str, tuple[list[Image.Image], int]]:
    pal = dict(CHICKENS[coat])
    pal["k"] = EYE
    body = lambda rows, legs: from_grid(rows + CHICKEN_LEGS[legs], pal, lit="W")  # noqa: E731
    return {
        f"chicken{coat}_idle": ([body(CHICKEN_BODY, "stand"), body(CHICKEN_PECK, "stand"), body(CHICKEN_PECK, "stand"),
                                 body(CHICKEN_BODY, "stand")], 4),
        f"chicken{coat}_walk": ([body(CHICKEN_BODY, "a"), body(CHICKEN_BODY, "b")], 8),
    }


# ------------------------------------------------------------------ cats

CAT_WALK_BODY = [
    "..........o..o",
    "o.........oooo",
    "o.........okoO",
    ".o.......ooooo",
    ".oooooooooooo.",
    "..oooooooooo..",
    "..oooooooooo..",
]
CAT_SIT = [
    "....o..o.",
    "....oooo.",
    "....okoO.",
    "....oOOo.",
    "...ooOo..",
    "..oooOo..",
    "..oooooo.",
    "..oooooo.",
    ".ooooooo.",
]


def legs(rows: list[str], width: int, pairs: list[tuple[int, int]], ch: str, foot: str | None = None) -> list[str]:
    """Two rows of legs: each leg is (hip column, foot column); a leg that swings steps across between the rows."""
    top = ["."] * width
    bottom = ["."] * width
    for hip, toe in pairs:
        top[hip] = ch
        bottom[toe] = foot or ch
    return rows + ["".join(top), "".join(bottom)]


def cat(coat: int) -> dict[str, tuple[list[Image.Image], int]]:
    pal = dict(CATS[coat])
    pal["k"] = EYE if coat != 2 else (226, 206, 92)
    gaits = [
        [(3, 2), (5, 6), (9, 8), (11, 12)],
        [(3, 3), (5, 5), (9, 9), (11, 11)],
        [(3, 4), (5, 4), (9, 10), (11, 10)],
        [(3, 3), (5, 5), (9, 9), (11, 11)],
    ]
    walk = [from_grid(legs(CAT_WALK_BODY, 14, g, "o"), pal, lit="o") for g in gaits]
    blink = [r.replace("k", "o") for r in CAT_SIT]
    flick = [r for r in CAT_SIT]
    flick[8] = "oooooooo."
    flick[7] = "..oooooo."
    sit_tail = CAT_SIT[:8] + ["oooooooo."]
    sit = [from_grid(CAT_SIT, pal, lit="o"), from_grid(CAT_SIT, pal, lit="o"), from_grid(blink, pal, lit="o"),
           from_grid(sit_tail, pal, lit="o"), from_grid(CAT_SIT, pal, lit="o"), from_grid(flick, pal, lit="o")]
    return {f"cat{coat}_walk": (walk, 8), f"cat{coat}_idle": (sit, 3)}


# ------------------------------------------------------------------ dogs

DOG_BODY = [
    "...........DD..",
    "..........DddD.",
    "..........ddkdd",
    "..........ddddn",
    ".....dddddddd..",
    "....dddddddddd.",
    "....dddddddddd.",
]


def dog(coat: int) -> dict[str, tuple[list[Image.Image], int]]:
    pal = dict(DOGS[coat])
    pal["k"] = EYE
    pal["n"] = NOSE
    pal["t"] = TONGUE

    def with_tail(rows: list[str], up: bool) -> list[str]:
        rows = list(rows)
        if up:
            rows[2] = "..d" + rows[2][3:]
            rows[3] = "...d" + rows[3][4:]
            rows[4] = "...." + rows[4][4:]
            rows[4] = rows[4][:4] + "d" + rows[4][5:]
        else:
            rows[4] = ".dd.d" + rows[4][5:]
        return rows

    def pant(rows: list[str]) -> list[str]:
        rows = list(rows)
        rows[4] = rows[4][:12] + "t" + rows[4][13:]
        return rows

    gaits = [
        [(4, 3), (6, 7), (11, 10), (13, 14)],
        [(4, 4), (6, 6), (11, 11), (13, 13)],
        [(4, 5), (6, 5), (11, 12), (13, 12)],
        [(4, 4), (6, 6), (11, 11), (13, 13)],
    ]
    walk = [from_grid(legs(with_tail(DOG_BODY, i % 2 == 0), 15, g, "d"), pal, lit="dD") for i, g in enumerate(gaits)]
    still = gaits[1]
    idle = [from_grid(legs(pant(with_tail(DOG_BODY, up)), 15, still, "d"), pal, lit="dD") for up in (True, False, True, False)]
    idle.append(from_grid(legs(with_tail(DOG_BODY, True), 15, still, "d"), pal, lit="dD"))
    return {f"dog{coat}_walk": (walk, 10), f"dog{coat}_idle": (idle, 6)}


# ------------------------------------------------------------------ ox cart

OX = (128, 92, 66)
HORN = (232, 220, 190)
WOOD = (150, 104, 62)
WOOD_DARK = ramp(WOOD, -0.35)
WOOD_LIGHT = ramp(WOOD, 0.25)
IRON = (86, 82, 92)
HAY = (222, 186, 92)
SACK = (200, 178, 136)


def put(img: Image.Image, x: int, y: int, c) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, 255))


def ox_cart(frame: int, load: int) -> Image.Image:
    """An ox in front hauling a two-wheeled cart; the wheel's spokes turn and the ox's legs swing over four frames."""
    img = new(42, 26)
    # Cart bed and rails behind (left), the load heaped on top.
    for x in range(3, 21):
        for y in range(11, 16):
            c = WOOD_LIGHT if y == 11 else WOOD_DARK if y == 15 else WOOD
            if (x - 3) % 6 == 5 and 12 <= y <= 14:
                c = WOOD_DARK
            put(img, x, y, c)
    if load == 0:
        for x in range(4, 20):
            top = 7 - round(2.2 * math.sin((x - 4) / 15 * math.pi))
            for y in range(top, 11):
                c = ramp(HAY, 0.25) if y == top else ramp(HAY, -0.2) if y >= 9 else HAY
                if (x * 3 + y * 5) % 7 == 0 and y > top:
                    c = ramp(HAY, -0.12)
                put(img, x, y, c)
    else:
        for sx, sw, sh in ((4, 6, 5), (9, 6, 6), (14, 6, 5)):
            for x in range(sx, sx + sw):
                for y in range(11 - sh, 11):
                    edge = x in (sx, sx + sw - 1) and y == 11 - sh
                    if edge:
                        continue
                    c = ramp(SACK, 0.2) if y == 11 - sh or (y == 12 - sh and x in (sx, sx + sw - 1)) else SACK
                    if x == sx + sw - 1 or y == 10:
                        c = ramp(SACK, -0.25)
                    put(img, x, y, c)
            put(img, sx + sw // 2, 11 - sh, ramp(SACK, -0.35))
    # Shafts out to the ox's yoke.
    for x in range(20, 29):
        put(img, x, 14, WOOD_DARK)
    # Wheel: rim, hub and four spokes that turn 22.5 degrees a frame.
    cx, cy, r = 12, 17, 6
    for a in range(0, 360, 4):
        t = math.radians(a)
        put(img, round(cx + r * math.cos(t)), round(cy + r * math.sin(t)), IRON if a % 90 else ramp(IRON, 0.2))
        put(img, round(cx + (r - 1) * math.cos(t)), round(cy + (r - 1) * math.sin(t)), WOOD_DARK)
    for k in range(2):
        t = math.radians(frame * 22.5 + k * 90)
        for s in range(1, r - 1):
            put(img, round(cx + s * math.cos(t)), round(cy + s * math.sin(t)), WOOD)
            put(img, round(cx - s * math.cos(t)), round(cy - s * math.sin(t)), WOOD)
    put(img, cx, cy, IRON)
    # Ox: a rounded body, a heavy head with horns down in front, and four legs.
    swing = [(-1, 1), (0, 0), (1, -1), (0, 0)][frame]
    for leg, (lx, d) in enumerate(((26, swing[0]), (28, swing[1]), (35, swing[1]), (37, swing[0]))):
        for y in range(18, 23):
            x = lx + (d if y >= 21 else 0)
            put(img, x, y, ramp(OX, -0.3) if leg % 2 else ramp(OX, -0.15))
        put(img, lx + d, 23, INK)
    for x in range(24, 39):
        for y in range(10, 19):
            dx = (x - 31) / 7.5
            dy = (y - 14) / 4.6
            if dx * dx + dy * dy <= 1.0:
                c = ramp(OX, 0.2) if dy < -0.55 else ramp(OX, -0.22) if dy > 0.5 else OX
                put(img, x, y, c)
    bob = [0, 1, 0, 1][frame]
    # A heavy head carried low, a pale muzzle, an ear and a horn sweeping forward and up.
    for x in range(35, 42):
        for y in range(13 + bob, 20 + bob):
            if (x, y - bob) in ((41, 13), (41, 19), (35, 19), (35, 13)):
                continue
            c = ramp(OX, 0.15) if y == 13 + bob else ramp(OX, -0.2) if y >= 18 + bob else OX
            if x >= 40 and y >= 16 + bob:
                c = ramp(OX, 0.45) if y < 19 + bob else ramp(OX, 0.2)
            put(img, x, y, c)
    put(img, 38, 15 + bob, EYE)
    put(img, 41, 17 + bob, ramp(OX, -0.4))
    put(img, 35, 14 + bob, ramp(OX, -0.35))
    put(img, 34, 14 + bob, ramp(OX, -0.2))
    put(img, 37, 12 + bob, HORN)
    put(img, 38, 11 + bob, HORN)
    put(img, 39, 10 + bob, ramp(HORN, -0.3))
    # A hump over the shoulders.
    for x in range(30, 35):
        put(img, x, 9, ramp(OX, 0.2))
    # The yoke over the neck.
    for y in range(9, 14):
        put(img, 34, y, WOOD_DARK)
    put(img, 33, 9, WOOD)
    put(img, 35, 9, WOOD)
    out = selout(img)
    return out


def build() -> dict[str, tuple[list[Image.Image], int]]:
    anims: dict[str, tuple[list[Image.Image], int]] = {}
    for coat in range(len(CHICKENS)):
        anims.update(chicken(coat))
    for coat in range(len(CATS)):
        anims.update(cat(coat))
    for coat in range(len(DOGS)):
        anims.update(dog(coat))
    for load in range(2):
        anims[f"oxcart{load}_walk"] = ([ox_cart(f, load) for f in range(4)], 6)
    return anims


def preview(path: str, scale: int = 6) -> None:
    """A contact sheet of every animation, for looking at the drawing at size."""
    anims = build()
    rows = list(anims.values())
    w = max(sum(f.width + 2 for f in frames) for frames, _ in rows)
    h = sum(max(f.height for f in frames) + 2 for frames, _ in rows)
    sheet = Image.new("RGBA", (w, h), (120, 150, 96, 255))
    y = 0
    for frames, _ in rows:
        x = 0
        for f in frames:
            sheet.alpha_composite(f, (x, y))
            x += f.width + 2
        y += max(f.height for f in frames) + 2
    sheet.resize((w * scale, h * scale), Image.NEAREST).save(path)


if __name__ == "__main__":
    import sys

    preview(sys.argv[1] if len(sys.argv) > 1 else "/tmp/animals.png")
