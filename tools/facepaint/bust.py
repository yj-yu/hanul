"""Grown people's portraits: a 64x64 head-and-shoulders bust with real proportions (a tapering jaw and chin, a slim
neck, shoulders and a collar), larger eyes with lids, irises and catch-lights, hair built from locks with a ring of
light, and clothes, crowns and beards drawn to the same scale. Children keep the round 32-pixel faces of paint.py.

Every part is drawn by code from shapes and small grids, then shaded (light from the upper left) and outlined, so
the parts fit each other and the file is the same on every run. Parts use the role letters of paint.py, plus:

  o  deep skin shade (under the chin, nostrils)      n  skin light (nose tip, cheek)
  y  deep hair shade (inside of locks)                L  soft lash (lash beside the skin)

The composer draws these layers as "bust_<layer>" and, for women, "bust_f_<layer>" first.
"""
from __future__ import annotations

import math

B = 64
CX = 31.5  # the vertical axis; x mirrors to B - 1 - x


class Canvas:
    def __init__(self) -> None:
        self.px = [["."] * B for _ in range(B)]

    def get(self, x: int, y: int) -> str:
        return self.px[y][x] if 0 <= x < B and 0 <= y < B else "."

    def set(self, x: int, y: int, c: str) -> None:
        if 0 <= x < B and 0 <= y < B:
            self.px[y][x] = c

    def setm(self, x: int, y: int, c: str) -> None:
        """Sets a pixel and its mirror image."""
        self.set(x, y, c)
        self.set(B - 1 - x, y, c)

    def put(self, x0: int, y0: int, rows: list[str], mirror: bool = False) -> "Canvas":
        for dy, row in enumerate(rows):
            for dx, c in enumerate(row):
                if c != ".":
                    (self.setm if mirror else self.set)(x0 + dx, y0 + dy, c)
        return self

    def fill(self, test, c: str, only: str | None = None) -> "Canvas":
        for y in range(B):
            for x in range(B):
                if test(x, y) and (only is None or self.px[y][x] in only):
                    self.px[y][x] = c
        return self

    def outline(self, fill: str, o: str, skip=None) -> "Canvas":
        add = []
        for y in range(B):
            for x in range(B):
                if self.px[y][x] != ".":
                    continue
                if skip is not None and skip(x, y):
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    if self.get(x + dx, y + dy) in fill:
                        add.append((x, y))
                        break
        for x, y in add:
            self.set(x, y, o)
        return self

    def shade_right(self, base: str, shade: str, width: int, keep: str = "") -> "Canvas":
        """Shades the right-hand rim of the base letter's area, as wide as given (light from the upper left)."""
        marks = []
        for y in range(B):
            for x in range(B):
                if self.px[y][x] != base:
                    continue
                if any(self.get(x + k, y) not in base + shade + keep for k in range(1, width + 1)):
                    marks.append((x, y))
        for x, y in marks:
            self.set(x, y, shade)
        return self

    def shade_bottom(self, base: str, shade: str, depth: int = 1, keep: str = "") -> "Canvas":
        marks = []
        for y in range(B):
            for x in range(B):
                if self.px[y][x] != base:
                    continue
                if any(self.get(x, y + k) not in base + shade + keep for k in range(1, depth + 1)):
                    marks.append((x, y))
        for x, y in marks:
            self.set(x, y, shade)
        return self

    def part(self, name: str) -> dict:
        ys = [y for y in range(B) if any(c != "." for c in self.px[y])]
        if not ys:
            return {"name": name, "x": 0, "y": 0, "rows": []}
        xs = [x for x in range(B) for y in ys if self.px[y][x] != "."]
        x0, x1, y0, y1 = min(xs), max(xs), ys[0], ys[-1]
        return {"name": name, "x": x0, "y": y0, "rows": ["".join(self.px[y][x0:x1 + 1]) for y in range(y0, y1 + 1)]}


def dx(x: int) -> float:
    return x - CX


# ------------------------------------------------------------------------------------------------ face and neck

FACE_TOP = 15
# half width at the cheeks, the row where the jaw starts to turn in, the chin row, the chin's half width
FACES = {
    "round": (13.5, 36, 47, 4.5),
    "oval": (12.5, 35, 47, 3.5),
    "square": (13.5, 39, 47, 6.5),
    "heart": (13.5, 32, 47, 2.5),
    "long": (12.0, 38, 48, 3.5),
    "broad": (14.5, 38, 47, 6.5),
}


def face_hw(shape: tuple, y: int, female: bool = False) -> float:
    w, jaw, chin, chin_w = shape
    if female:
        w, chin_w = w - 0.5, max(2.0, chin_w - 1.0)
    if y < FACE_TOP or y > chin:
        return -1.0
    top = y - FACE_TOP
    if top < 4:
        return w - (4 - top) * 0.8
    if y <= jaw:
        return w
    t = (y - jaw) / (chin - jaw)
    return chin_w + (w - chin_w) * (1 - t ** 1.7)


def in_face(shape: tuple, x: int, y: int, female: bool = False) -> bool:
    hw = face_hw(shape, y, female)
    return hw >= 0 and abs(dx(x)) <= hw


def neck(g: Canvas, female: bool) -> None:
    hw = 5.0 if female else 6.0
    # the neck stops where the clothes start; a collar's opening is drawn by the clothes
    for y in range(38, 49):
        for x in range(B):
            if abs(dx(x)) <= hw:
                g.set(x, y, "s")


def face(shape: tuple, female: bool) -> Canvas:
    g = Canvas()
    neck(g, female)
    chin = shape[2]
    g.fill(lambda x, y: in_face(shape, x, y, female), "s")
    # the skull above the brow, which shows on the shaven and the bald
    g.fill(lambda x, y: 7 <= y < FACE_TOP + 4 and abs(dx(x)) <= dome_hw(y, shape[0] + 0.5, 16, 23), "s")
    # light from the upper left: the right cheek and jaw turn into shade
    g.shade_right("s", "S", 3)
    for y in range(FACE_TOP, chin + 1):
        hw = face_hw(shape, y, female)
        if y > shape[1]:
            # the lower rim of the jaw
            for x in range(B):
                if g.get(x, y) == "s" and not in_face(shape, x, y + 1, female) and abs(dx(x)) <= hw:
                    g.set(x, y, "S")
    # the chin throws a shadow onto the neck, and the neck is a step darker than the face
    for y in range(chin - 6, 49):
        for x in range(B):
            if g.get(x, y) == "s" and not in_face(shape, x, y, female):
                g.set(x, y, "o" if y <= chin + 2 or dx(x) > 1 else "S")
    # a soft light on the upper left cheek
    for x, y in ((21, 34), (22, 34), (21, 35)):
        if g.get(x, y) == "s":
            g.set(x, y, "n")
    g.outline("sSon", "k", skip=lambda x, y: y >= 48)
    return g


# ------------------------------------------------------------------------------------------------ ears

def ears(kind: str) -> Canvas:
    g = Canvas()
    if kind == "none":
        return g
    if kind == "human":
        g.put(13, 28, [
            ".kkk....",
            "kssskk..",
            "ksSSsss.",
            "ksSsssss",
            "ksSsssss",
            "kssSssss",
            ".ksssss.",
            ".kkss...",
            "..kk....",
        ], mirror=True)
    elif kind == "small":
        g.put(15, 30, [
            ".kk...",
            "kssss.",
            "kSssss",
            "kSssss",
            ".kssss",
            "..kk..",
        ], mirror=True)
    elif kind == "pointed":
        g.put(6, 22, [
            "k.........",
            "skk.......",
            ".sSkk.....",
            ".ksSSkk...",
            "..ksSSsk..",
            "..kssSssss",
            "...ksSssss",
            "...kssSsss",
            "....kssSss",
            "....ksssss",
            ".....ksss.",
            ".....kkk..",
        ], mirror=True)
    elif kind == "fin":
        g.put(9, 25, [
            "kk........",
            "kvvk......",
            ".kvvvk....",
            ".kvSvvvk..",
            "..kvvSvvss",
            "..kvvvSsss",
            "...kvvvsss",
            "...kvvSsss",
            "....kkvss.",
            "......kk..",
        ], mirror=True)
    return g


# ------------------------------------------------------------------------------------------------ eyes

EYE_X, EYE_Y = 21, 28  # the left eye's box is 7x6 from here; col 0 is the outer corner

EYES_M = {
    "round": [".......", ".lllll.", "lWwEEW.", ".WeeEW.", "..eee..", "......."],
    "bright": [".......", ".lllll.", "lWwEEWl", ".WeeEW.", "..eee..", "......."],
    "gentle": [".......", ".......", "lllllll", ".WwEEW.", "..eeS..", "......."],
    "sharp": ["l......", ".llllll", "..WwEEl", "...eeS.", ".......", "......."],
    "narrow": [".......", ".......", "lllllll", "..wEE..", ".......", "......."],
    "sleepy": [".......", ".......", "lllllll", ".WEEEW.", "...S...", "......."],
    "wide": [".lllll.", "lWwEEWl", ".WeeEW.", ".WeeeW.", "..SSS..", "......."],
    "almond": [".......", "..lllll", ".lWwEEW", "lWeeEW.", "..eee..", "......."],
    "dot": [".......", ".lllll.", "..wEE..", "..eeE..", ".......", "......."],
    "smiling": [".......", ".......", "..lll..", ".l...l.", "l.....l", "......."],
}

EYES_F = {
    "round": [".lllll.", "lWwEEW.", ".WeeEW.", ".WeewW.", "..SSS..", "......."],
    "bright": [".llllll", "lWwEEEl", ".WeeeEW", ".WeewEW", "..SSS..", "......."],
    "gentle": [".......", ".lllll.", "lWwEEW.", ".WeewW.", "..SSS..", "......."],
    "sharp": ["ll.....", ".llllll", ".WwEEWl", "..eewW.", "...SS..", "......."],
    "narrow": [".......", ".......", "lllllll", ".WwEEW.", "..eeS..", "......."],
    "sleepy": [".......", ".......", ".llllll", "lWwEEW.", "..eee..", "......."],
    "wide": [".lllll.", "lWwEEWl", "lWeeEWl", ".WeewW.", ".SSSSS.", "......."],
    "almond": [".......", "..lllll", ".lWwEEW", "lWeewW.", "..SSS..", "......."],
    "dot": [".......", ".lllll.", ".lwEEl.", "..eeE..", "...S...", "......."],
    "smiling": [".......", ".......", "..lll..", ".l...l.", "l.....l", "......."],
}


def eye(rows: list[str]) -> Canvas:
    return Canvas().put(EYE_X, EYE_Y, rows, mirror=True)


def lashes() -> Canvas:
    """A grown woman's lashes: a wing at the outer corner of each eye, and a soft lower lash."""
    return Canvas().put(18, 27, ["l..", ".ll"], mirror=True)


# ------------------------------------------------------------------------------------------------ brows

BROW_X, BROW_Y = 20, 23

BROWS_M = {
    "thin": [".........", ".jjjjjjj.", "........."],
    "thick": [".jjjjjjj.", "jjjjjjjj.", "........."],
    "angled": ["jjjj.....", ".jjjjjjj.", "......jj."],
    "soft": ["....jjjj.", "jjjj.....", "........."],
    "short": [".........", "..jjjjj..", "........."],
    "bushy": ["jjjjjjjj.", "jjjjjjjjj", ".j.j.j..."],
    "arched": ["..jjjj...", ".j....jj.", "j........"],
}

BROWS_F = {
    "thin": ["...jjjj..", ".jj......", "........."],
    "thick": ["..jjjjj..", ".jj...jj.", "........."],
    "angled": [".....jjj.", "..jjj....", ".j......."],
    "soft": ["....jjj..", "..jj.....", "........."],
    "short": [".........", "...jjjj..", "........."],
    "bushy": ["..jjjjjj.", ".jjjjjj..", "........."],
    "arched": ["...jjj...", "..j...jj.", ".j......."],
}


def brow(rows: list[str]) -> Canvas:
    return Canvas().put(BROW_X, BROW_Y, rows, mirror=True)


# ------------------------------------------------------------------------------------------------ nose and mouth

NOSES = {
    # the bridge is a shadow down its right side, the tip has a light on the left and a shadow underneath
    "line": (31, 30, ["..S", "..S", "..S", "..S", "..S", "..S", "n.S", "SSo"]),
    "small": (31, 33, ["..S", "..S", "..S", "n.S", "SSo"]),
    "dot": (31, 36, ["n.S", ".So"]),
    "button": (30, 35, ["..S.", ".n.S", "S.So"]),
    "hook": (31, 30, ["..S", "..S", "...S", "...S", "...S", "..S", "n.S", "SSo"]),
    "snout": (28, 35, ["..xxxx..", ".nxxxxn.", "nnnxxnnn", ".nnnnnn."]),
    "slits": (29, 36, ["k....k", "k....k"]),
}

MOUTHS_M = {
    "smile": (28, 41, ["k......k", ".kkkkkk.", "...SS..."]),
    "small": (30, 42, ["kkkk", ".SS."]),
    "flat": (28, 42, [".kkkkkk.", "...SS..."]),
    "frown": (28, 42, ["..kkkk..", ".k....k."]),
    "open": (29, 41, [".kkkk.", "kRRRRk", ".rrrr."]),
    "smirk": (28, 41, [".......k", ".kkkkkk.", "...SS..."]),
    "cat": (28, 42, ["k..kk..k", ".kk..kk."]),
    "grin": (28, 41, ["kkkkkkkk", "kXXXXXXk", ".kRRRRk."]),
    "fangs": (28, 41, ["kkkkkkkk", ".X....X."]),
    "pout": (30, 42, ["kkkk", ".rr."]),
}

MOUTHS_F = {
    # a darker upper lip and a fuller, lighter lower lip
    "smile": (28, 41, ["r......r", ".rrrrrr.", "..pppp.."]),
    "small": (30, 42, ["rrrr", ".pp."]),
    "flat": (29, 42, ["rrrrrr", ".pppp."]),
    "frown": (29, 42, [".rrrr.", "r.pp.r"]),
    "open": (29, 41, [".rrrr.", "rRRRRr", ".pppp."]),
    "smirk": (29, 41, [".....r", "rrrrr.", ".pppp."]),
    "cat": (28, 42, ["r..rr..r", ".rr..rr."]),
    "grin": (28, 41, ["rrrrrrrr", "rXXXXXXr", ".rpppp r".replace(" ", "r")]),
    "fangs": (29, 42, ["rrrrrr", ".X..X."]),
    "pout": (30, 41, [".rr.", "rRRr", ".pp."]),
}


def small(x: int, y: int, rows: list[str]) -> Canvas:
    return Canvas().put(x, y, rows)


# ------------------------------------------------------------------------------------------------ hair

HAIR_TOP = 6


def dome_hw(y: int, rx: float, ry: float, cy: float) -> float:
    """Half width of the hair over the crown at a row: an ellipse above its middle, straight below."""
    if y >= cy:
        return rx
    t = (cy - y) / ry
    return rx * math.sqrt(1 - t * t) if t < 1 else -1.0


def lock_profile(locks: list[tuple[float, int, float]], base: int):
    """Fringe depth per column from locks (centre dx, tip row, half width): each lock is a pointed tongue of hair."""
    def depth(x: int) -> int:
        d = base
        for c, tip, hw in locks:
            off = abs(dx(x) - c)
            if off < hw:
                d = max(d, int(round(tip - (off / hw) ** 1.4 * (tip - base))))
        return d
    return depth


FRINGES = {
    "locks": lock_profile([(-9, 25, 3.5), (-4.5, 27, 3.5), (0, 24, 3.2), (4.5, 26, 3.5), (9, 23, 3.5)], 18),
    "short_locks": lock_profile([(-8, 21, 3.5), (-3, 22, 3.5), (2, 21, 3.5), (7, 20, 3.5)], 17),
    "sharp_locks": lock_profile([(-10, 26, 2.5), (-6, 28, 2.5), (-2, 24, 2.5), (2, 27, 2.5), (6, 25, 2.5),
                                 (10, 27, 2.5)], 18),
    "wild_locks": lock_profile([(-10, 27, 3.0), (-5, 23, 3.0), (-1, 28, 3.0), (4, 24, 3.0), (8.5, 27, 3.0)], 18),
    "swept": lambda x: int(min(28, max(17, 27 - (dx(x) + 10) * 0.62))) if dx(x) < 9 else 17,
    "part": lambda x: int(min(29, 17 + abs(dx(x) - 1) * 0.9)),
    "straight": lambda x: 25 if abs(dx(x)) < 12 else 26,
    "slick": lock_profile([(-7, 20, 3.0)], 17),
    "none": lambda x: 16,
}

# dome half width, dome half height, fringe, side length (row the side locks reach), back length or 0, extras
HAIRS = {
    "short": (16.5, 21, "locks", 32, 0, ()),
    "crop": (15.5, 19, "short_locks", 29, 0, ()),
    "topknot": (15.5, 20, "slick", 30, 0, ("topknot",)),
    "spiky": (17.0, 21, "sharp_locks", 33, 0, ("spikes",)),
    "bald": (0, 0, "none", 0, 0, ("tufts",)),
    "side_part": (16.5, 21, "swept", 32, 0, ("parting",)),
    "steppe": (0, 0, "none", 0, 0, ("patch", "braid_left")),
    "long_tied": (16.0, 21, "part", 34, 50, ("tie",)),
    "long": (17.0, 21, "locks", 56, 60, ()),
    "hime": (17.0, 21, "straight", 44, 60, ("hime",)),
    "bob": (18.0, 21, "locks", 44, 44, ("curl_in",)),
    "wavy": (18.0, 21, "part", 54, 60, ("waves",)),
    "ponytail": (16.5, 21, "swept", 33, 0, ("ponytail",)),
    "twin_buns": (16.5, 21, "locks", 32, 0, ("buns",)),
    "braids": (16.5, 21, "part", 30, 0, ("braids",)),
    "curly": (19.0, 22, "wild_locks", 40, 44, ("curls",)),
    "mane": (19.5, 22, "wild_locks", 46, 58, ("mane",)),
    "crest": (0, 0, "none", 0, 0, ("crest",)),
    "shaggy": (18.0, 21, "wild_locks", 40, 0, ("rough",)),
}

SIDE_INNER = 11.0  # side locks cover the face from this half width outwards


def finish_hair(g: Canvas, shine: bool, rx: float = 16.0) -> Canvas:
    # strands: a darker line up from each dip between locks
    marks = []
    for x in range(1, B - 1):
        col = [y for y in range(B) if g.get(x, y) == "h"]
        if not col:
            continue
        bottom = max(col)
        left = max([y for y in range(B) if g.get(x - 1, y) == "h"], default=-1)
        right = max([y for y in range(B) if g.get(x + 1, y) == "h"], default=-1)
        if 18 <= bottom <= 30 and bottom < left and bottom < right:
            for y in range(bottom - 4, bottom + 1):
                marks.append((x, y))
    for x, y in marks:
        if g.get(x, y) == "h":
            g.set(x, y, "H")
    g.shade_right("h", "H", 3, keep="iy")
    g.shade_bottom("h", "H", 1, keep="iy")
    # the inner edge of the hair next to the face is in its own shade
    for y in range(B):
        for x in range(B):
            if g.get(x, y) == "H" and g.get(x, y + 1) == "." and 18 <= y <= 34 and abs(dx(x)) < 12:
                g.set(x, y, "y")
    if shine:
        # the ring of light: a band following the crown a few rows under its top, strongest on the lit left
        for x in range(B):
            top = next((y for y in range(B) if g.get(x, y) in "hH"), None)
            if top is None or top > 16 or dx(x) > rx * 0.55 or dx(x) < -rx + 2:
                continue
            for y in (top + 3, top + 4):
                if g.get(x, y) == "h" and (x * 3 + y) % 11 != 0:
                    g.set(x, y, "i")
            if dx(x) < -rx * 0.35 and g.get(x, top + 5) == "h" and x % 2 == 0:
                g.set(x, top + 5, "i")
    g.outline("hHiy", "j")
    # where the fringe ends on the forehead it throws a shadow on the skin instead of a hard dark line
    for y in range(18, 34):
        for x in range(B):
            if g.get(x, y) == "j" and g.get(x, y - 1) in "hHy" and abs(dx(x)) < 11:
                g.set(x, y, "S")
    return g


def hair(style: str) -> tuple[Canvas, Canvas]:
    """The back of the hair (behind head and body) and the front (over the face)."""
    rx, ry, fringe_name, side, back_len, extras = HAIRS[style]
    back, front = Canvas(), Canvas()
    cy = HAIR_TOP + ry
    fringe = FRINGES[fringe_name]
    if rx > 0:
        for x in range(B):
            d = abs(dx(x))
            for y in range(HAIR_TOP, B):
                hw = dome_hw(y, rx, ry, cy)
                if hw < 0 or d > hw:
                    continue
                if d < SIDE_INNER:
                    if y <= fringe(x):
                        front.set(x, y, "h")
                else:
                    # the side locks hang beside the face and taper at their ends
                    end = side - int(max(0.0, d - SIDE_INNER - 2) * 0.9)
                    if y <= end:
                        front.set(x, y, "h")
    if back_len:
        brx = rx + 1.5
        for x in range(B):
            d = abs(dx(x))
            for y in range(HAIR_TOP + 4, back_len + 1):
                hw = dome_hw(y, brx, ry, cy)
                if hw >= 0 and d <= hw and not (y > back_len - 3 and d > hw - (y - back_len + 3) * 2):
                    back.set(x, y, "h")
    if "topknot" in extras:
        front.fill(lambda x, y: (dx(x) / 4.5) ** 2 + ((y - 4) / 3.5) ** 2 <= 1, "h")
        front.fill(lambda x, y: y == 8 and abs(dx(x)) < 3.5, "g")
    if "spikes" in extras:
        for c in (-12, -7, -2, 3, 8, 13):
            for k in range(6):
                for x in range(B):
                    if abs(dx(x) - c - k * 0.4) <= (6 - k) * 0.45:
                        front.set(x, 9 - k + (1 if abs(c) > 10 else 0), "h")
    if "tufts" in extras:
        front.fill(lambda x, y: 12 <= abs(dx(x)) <= 15 and 25 <= y <= 32 + (1 if abs(dx(x)) < 14 else 0), "h")
    if "parting" in extras:
        for y in range(HAIR_TOP + 1, 17):
            front.set(36, y, "H")
    if "patch" in extras:
        front.fill(lambda x, y: (dx(x) / 7.5) ** 2 + ((y - 12) / 7) ** 2 <= 1 and y <= 17, "h")
        front.fill(lambda x, y: abs(dx(x) + 1) < 2.5 and 17 <= y <= 21 - int(abs(dx(x) + 1)), "h")
    if "braid_left" in extras or "braids" in extras:
        sides = (-1, 1) if "braids" in extras else (-1,)
        for s in sides:
            bx = CX + s * (14.5 if "braids" in extras else 16.0)
            for y in range(24, 59):
                for x in range(B):
                    off = x - bx
                    if abs(off) <= 2.2:
                        front.set(x, y, "h" if (y + (1 if off < 0 else 0)) % 3 else "H")
            for x in range(B):
                if abs(x - bx) <= 2.2:
                    front.set(x, 59, "g")
                    front.set(x, 60, "g")
    if "tie" in extras:
        back.fill(lambda x, y: abs(dx(x)) <= 4 and 50 <= y <= 58, "h")
        back.fill(lambda x, y: abs(dx(x)) <= 4 and y == 49, "t")
    if "hime" in extras:
        # the hime cut: side locks cut straight at the jaw, framing the face
        front.fill(lambda x, y: SIDE_INNER - 1 <= abs(dx(x)) <= 14 and 26 <= y <= 44, "h")
    if "curl_in" in extras:
        for x in range(B):
            if 12 <= abs(dx(x)) <= 17:
                front.set(x, 45, "h" if abs(dx(x)) < 16 else ".")
    if "waves" in extras:
        for y in range(30, 56):
            shift = 1 if (y // 4) % 2 else 0
            for x in range(B):
                if 11 <= abs(dx(x)) <= 17 + shift:
                    front.set(x, y, "h")
    if "ponytail" in extras:
        def tail(x: int, y: int) -> bool:
            if not 8 <= y <= 52:
                return False
            centre = 47 + int(4 * math.sin((y - 8) / 14))
            width = 4.5 - max(0, y - 34) * 0.17
            return abs(x - centre) <= width
        back.fill(tail, "h")
        front.fill(lambda x, y: 44 <= x <= 49 and 8 <= y <= 10, "t")
    if "buns" in extras:
        for s in (-1, 1):
            front.fill(lambda x, y, s=s: ((x - CX - s * 13) / 5.5) ** 2 + ((y - 8) / 5) ** 2 <= 1, "h")
    if "curls" in extras or "mane" in extras or "rough" in extras:
        for g in (front, back):
            drop = []
            for y in range(B):
                for x in range(B):
                    if g.get(x, y) != "h":
                        continue
                    edge = sum(1 for ex, ey in ((1, 0), (-1, 0), (0, -1), (0, 1)) if g.get(x + ex, y + ey) == ".")
                    if edge and (x * 5 + y * 3) % 4 == 0 and abs(dx(x)) > 8:
                        drop.append((x, y))
            for x, y in drop:
                g.set(x, y, ".")
    if "curls" in extras:
        for y in range(10, 44, 4):
            for x in range(B):
                if front.get(x, y) == "h" and (x + y // 4) % 4 == 0:
                    front.set(x, y, "H")
                    front.set(x + 1, y + 1, "H")
    if "mane" in extras:
        back.fill(lambda x, y: (dx(x) / 24) ** 2 + ((y - 34) / 26) ** 2 <= 1 and y >= 12, "h")
        drop = [(x, y) for y in range(B) for x in range(B)
                if back.get(x, y) == "h" and (x * 7 + y * 5) % 5 == 0
                and any(back.get(x + ex, y + ey) == "." for ex, ey in ((1, 0), (-1, 0), (0, 1)))]
        for x, y in drop:
            back.set(x, y, ".")
    if "crest" in extras:
        front.fill(lambda x, y: abs(dx(x)) <= 3.5 - max(0, 4 - y) * 0.5 and 1 <= y <= 18, "h")
        for y in range(2, 18, 3):
            front.set(32, y, "H")
    finish_hair(back, shine=False, rx=rx or 8)
    finish_hair(front, shine=rx > 0, rx=rx or 8)
    return back, front


# ------------------------------------------------------------------------------------------------ beards

def beard(kind: str) -> Canvas:
    g = Canvas()
    shape = FACES["round"]
    if kind == "none":
        return g
    if kind == "stubble":
        for y in range(36, 49):
            for x in range(B):
                hw = face_hw(shape, y)
                if hw > 0 and abs(dx(x)) <= hw - 0.5 and (abs(dx(x)) > hw - 4 or y >= 44) and (x * 2 + y) % 5 == 0:
                    if not (39 <= y <= 43 and abs(dx(x)) < 5):
                        g.set(x, y, "H")
        return g
    moustache = ["..hhhh", ".hhhhh", "hh...."]
    if kind in ("moustache", "goatee", "full", "long", "braided"):
        g.put(26, 39, moustache, mirror=True)
    if kind == "goatee":
        g.fill(lambda x, y: abs(dx(x)) <= 3.5 - max(0, y - 47) * 0.6 and 44 <= y <= 51, "h")
    if kind in ("full", "long", "braided"):
        length = {"full": 52, "long": 60, "braided": 52}[kind]
        for y in range(36, length + 1):
            for x in range(B):
                hw = face_hw(shape, min(y, 47))
                wide = hw + 1.5 if y < 45 else 8.0 - (y - 45) * (0.3 if kind == "long" else 1.2)
                if abs(dx(x)) <= wide and (abs(dx(x)) >= hw - 3.5 or y >= 40):
                    g.set(x, y, "h")
        # the mouth shows through
        g.fill(lambda x, y: abs(dx(x)) <= 3.5 and 41 <= y <= 42, ".")
        g.put(26, 39, moustache, mirror=True)
    if kind == "braided":
        for y in range(52, 61):
            for x in range(B):
                if abs(dx(x)) <= 2.2:
                    g.set(x, y, "h" if (y + (1 if dx(x) < 0 else 0)) % 3 else "H")
        g.fill(lambda x, y: abs(dx(x)) <= 2.2 and y in (61, 62), "g")
    if kind == "chops":
        for y in range(25, 45):
            for x in range(B):
                hw = face_hw(shape, y)
                if hw - 3.5 <= abs(dx(x)) <= hw + 1 and y <= 44 - max(0, int(14 - abs(dx(x)))):
                    g.set(x, y, "h")
        g.put(26, 39, moustache, mirror=True)
    # strands down the beard
    for y in range(B):
        for x in range(B):
            if g.get(x, y) == "h" and y > 47 and x % 3 == 0:
                g.set(x, y, "H")
    g.shade_right("h", "H", 2, keep="g")
    g.shade_bottom("h", "H", 1, keep="g")
    g.outline("hH", "j")
    return g


# ------------------------------------------------------------------------------------------------ marks, scars, trinkets

def mark(kind: str) -> Canvas:
    g = Canvas()
    if kind == "freckles":
        g.put(19, 35, ["S.S.S", ".S.S."], mirror=True)
    elif kind == "mole":
        g.set(40, 39, "k")
    elif kind == "beauty_mark":
        g.set(37, 44, "k")
    elif kind == "rosy":
        g.put(20, 36, [".ppp.", "ppppp"], mirror=True)
    elif kind == "face_paint":
        g.put(18, 34, ["aa...", ".aa..", "..aa.", "a..a."], mirror=True)
    elif kind == "forehead_gem":
        g.put(30, 19, [".gg.", "gaag", ".gg."])
    elif kind == "brow_scar":
        g.put(39, 21, ["k..", ".k.", ".pk", "..k"])
    return g


def scar(kind: str) -> Canvas:
    g = Canvas()
    if kind == "eyepatch":
        g.put(19, 27, ["..xxxxxx.", ".xxxxxxxx", "xxxxxxxxx", "xxxxxxxx.", ".xxxxxx..", "..xxx...."])
        for x in range(27, 48):
            g.set(x, 27 - (x - 27) // 4, "x")
        for x in range(12, 19):
            g.set(x, 29 - (19 - x) // 4, "x")
    elif kind == "face_scar":
        for i in range(12):
            g.set(37 + i // 2 + (i % 2), 26 + i, "k")
        g.set(38, 27, "p"); g.set(42, 35, "p")
    elif kind == "wrinkles":
        g.put(17, 29, ["S.", ".S", "S."], mirror=True)
        g.put(26, 38, ["S", "S", ".S"], mirror=True)
        g.put(28, 20, ["SSSS"], mirror=False)
    elif kind == "shadows":
        g.put(21, 34, [".SSSS."], mirror=True)
    elif kind == "sparkle":
        g.set(EYE_X + 2, EYE_Y + 2, "w")
        g.set(B - 1 - (EYE_X + 5), EYE_Y + 2, "w")
    elif kind == "lashes":
        return lashes()
    elif kind == "blush":
        g.put(19, 36, [".pppp", "ppp.."], mirror=True)
    return g


def trinket(kind: str) -> Canvas:
    g = Canvas()
    if kind == "earring":
        g.put(15, 37, ["g", "G", "g"], mirror=True)
    elif kind == "hairpin":
        g.put(40, 8, [".....g", "....gG", "...g..", "..g...", ".g....", "a.....", "aa...."])
    elif kind == "headband":
        for x in range(B):
            if abs(dx(x)) <= 17:
                g.set(x, 17 - (0 if abs(dx(x)) < 12 else 1), "t")
                g.set(x, 18 - (0 if abs(dx(x)) < 12 else 1), "T")
    elif kind == "flower":
        g.put(42, 10, ["..p..", ".ppp.", "ppgpp", ".ppp.", "..p.."])
    elif kind == "feather":
        g.put(44, 0, ["....u", "...uu", "..uU.", ".uU..", ".U...", "U....", "U....", "a....", "a...."])
    elif kind == "beads":
        g.put(12, 30, ["g", "a", "g", "a", "g"], mirror=True)
    return g


# ------------------------------------------------------------------------------------------------ peoples

def feature(kind: str) -> Canvas:
    g = Canvas()
    if kind == "fox_ears":
        g.put(12, 0, [
            "j.......",
            "hj......",
            "hhj.....",
            "hphj....",
            "hpphj...",
            "hppphj..",
            "hpppphj.",
            "hhhhhhhj",
        ], mirror=True)
    elif kind == "jackal_ears":
        g.put(12, -3, [
            "j.......",
            "hj......",
            "hhj.....",
            "hphj....",
            "hpphj...",
            "hpphhj..",
            "hppphhj.",
            "hppphhhj",
            "hhhhhhhh",
            "hhhhhhhh",
        ], mirror=True)
    elif kind == "horns":
        g.put(16, 2, [
            "b.....",
            "bb....",
            ".bB...",
            ".bbB..",
            "..bbB.",
            "..bbbB",
            "...bbB",
            "...bbB",
        ], mirror=True)
        g.outline("bB", "x")
    elif kind == "stone":
        g.put(20, 37, ["v..", ".v.", ".vv", "..v"])
        g.put(40, 20, ["v.", ".v", ".v", "v."])
    elif kind == "veins":
        g.put(18, 36, ["v...", ".v..", ".vv.", "...v"], mirror=True)
    elif kind == "scales":
        for x, y in ((19, 34), (21, 36), (20, 38), (18, 32), (22, 39), (30, 18), (33, 18), (31, 20)):
            g.set(x, y, "v")
            g.set(B - 1 - x, y, "v")
    elif kind == "gills":
        g.put(26, 46, ["v", ".", "v", ".", "v"], mirror=True)
    elif kind == "frost":
        g.put(30, 18, ["v.v", ".v.", "v.v"])
    return g


# ------------------------------------------------------------------------------------------------ clothes

def shoulder_hw(y: int) -> float:
    return [7, 8, 10, 13, 17, 22, 26, 28, 29.5][max(0, y - 48)] if y < 57 else 31.0


def shoulders(g: Canvas, c: str = "c") -> None:
    g.fill(lambda x, y: y >= 48 and abs(dx(x)) <= shoulder_hw(y), c)


def chest(g: Canvas, depth: int, width: float) -> None:
    """An open neckline: the skin of the chest in a V, shaded under the collar bones."""
    collar_v(g, depth, width, "s")
    for y in range(48, depth + 1):
        for x in range(B):
            if g.get(x, y) == "s" and (dx(x) > 0 or y < 50):
                g.set(x, y, "S")


def collar_v(g: Canvas, depth: int, width: float, c: str, top: int = 48) -> None:
    """A V opening at the neck down to the given row."""
    g.fill(lambda x, y: top <= y <= depth and abs(dx(x)) <= width * (depth - y) / (depth - top) + 0.5, c)


def garb(kind: str) -> Canvas:
    g = Canvas()
    shoulders(g)
    if kind == "wrap":
        # crossed collars: the right panel over the left, a light lining at the neck
        collar_v(g, 63, 7.0, "u")
        for y in range(49, B):
            for x in range(B):
                t = 7.0 * (63 - y) / 14
                if t - 0.5 <= abs(dx(x)) - 0 <= t + 3 and abs(dx(x)) <= shoulder_hw(min(y, 63)) and y >= 50:
                    g.set(x, y, "t")
        g.fill(lambda x, y: y >= 58 and 0 < dx(x) <= 3 and g.get(x, y) == "u", "t")
    elif kind == "robe":
        g.fill(lambda x, y: 48 <= y <= 52 and abs(dx(x)) <= 8.5, "t")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 5.5, "u")
        g.fill(lambda x, y: y >= 53 and abs(dx(x) + 0.5) <= 0.6, "T")
        g.put(28, 55, ["g......g"])
    elif kind == "cloak":
        g.fill(lambda x, y: y >= 50 and abs(dx(x)) <= shoulder_hw(y) and (abs(dx(x)) > 6 or y < 53), "a")
        g.fill(lambda x, y: y >= 53 and abs(dx(x)) <= 6, "c")
        g.put(28, 51, [".gggg.", "gGaaGg", ".gggg."])
    elif kind == "fur":
        g.fill(lambda x, y: 48 <= y <= 55 and abs(dx(x)) <= 14 - max(0, y - 52) * 1.5 + (y - 48) * 0.6, "F")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 5, "u")
        for y in range(48, 57):
            for x in range(B):
                if g.get(x, y) == "F" and (x * 3 + y * 5) % 7 == 0:
                    g.set(x, y, "f")
    elif kind == "sash":
        chest(g, 56, 4.5)
        g.fill(lambda x, y: y >= 50 and -4 <= (x - 8) - (y - 50) * 2.2 <= 4, "t")
    elif kind == "drape":
        g.fill(lambda x, y: y >= 50 and dx(x) < (y - 50) * 1.6 - 4 and abs(dx(x)) <= shoulder_hw(y), "a")
        chest(g, 55, 4.5)
        g.put(24, 53, ["g.g.g.g.g"])
    elif kind == "armour":
        g.fill(lambda x, y: 48 <= y <= 53 and abs(dx(x)) <= 8.5, "m")
        g.fill(lambda x, y: y >= 54 and abs(dx(x)) <= 14, "c")
        g.fill(lambda x, y: y == 56 and abs(dx(x)) <= 14, "t")
        # round pauldrons
        for s in (-1, 1):
            g.fill(lambda x, y, s=s: ((x - CX - s * 21) / 11) ** 2 + ((y - 58) / 7) ** 2 <= 1 and y >= 51, "m")
            g.fill(lambda x, y, s=s: ((x - CX - s * 21) / 11) ** 2 + ((y - 61) / 4) ** 2 <= 1 and y >= 58, "M")
        g.put(16, 56, ["g.......g"], mirror=True)
        g.put(28, 50, ["gggggggg"])
    elif kind == "layered":
        collar_v(g, 63, 8.0, "a")
        collar_v(g, 62, 6.0, "t")
        collar_v(g, 60, 4.0, "u")
    elif kind == "hide":
        g.fill(lambda x, y: y >= 50 and abs((x - 14) - (y - 50) * 1.8) <= 2, "a")
        g.fill(lambda x, y: y >= 50 and abs((x - 49) + (y - 50) * 1.8) <= 2, "a")
        g.put(23, 50, ["b.......b"], mirror=True)
        g.put(25, 52, [".b.....b"], mirror=True)
        chest(g, 54, 4.5)
        g.put(28, 54, ["b.gg.b"])
    elif kind == "mantle":
        g.fill(lambda x, y: 49 <= y <= 58 and abs(dx(x)) <= shoulder_hw(min(max(y, 50), 63)) + 1, "a")
        g.fill(lambda x, y: 49 <= y <= 51 and abs(dx(x)) <= 7, "A")
        for x0 in (12, 20, 43, 51):
            g.fill(lambda x, y, x0=x0: x == x0 and 53 <= y <= 58, "A")
        g.put(30, 52, ["gg", "GG"])
    elif kind == "rags":
        chest(g, 55, 5.0)
        g.put(12, 57, ["CC.", "CCC", ".C."])
        g.put(45, 55, ["CC", "CC"])
        for x in range(B):
            if g.get(x, 63) == "c" and x % 4 == 0:
                g.set(x, 63, ".")
    elif kind == "scale_mail":
        shoulders(g, "m")
        for y in range(51, B):
            for x in range(B):
                if g.get(x, y) == "m" and (x + (y // 2) * 2) % 4 == 0 and y % 2 == 0:
                    g.set(x, y, "M")
                if g.get(x, y) == "m" and (x + (y // 2) * 2) % 4 in (1, 3) and y % 2 == 1:
                    g.set(x, y, "M")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 8.5, "t")
    else:
        raise ValueError(kind)
    g.shade_right("c", "C", 4)
    g.shade_right("a", "A", 3)
    g.shade_right("t", "T", 1)
    g.shade_right("u", "U", 1)
    g.shade_right("m", "M", 2)
    g.shade_right("F", "f", 2)
    # the shoulders turn away at the top edge
    for x in range(B):
        for y in range(B):
            if g.get(x, y) == "c" and g.get(x, y - 1) == "." and abs(dx(x)) > 10:
                g.set(x, y, "C")
    g.outline("cCtTaAuUmMgGFfbB", "d", skip=lambda x, y: y >= B - 1)
    return g


# ------------------------------------------------------------------------------------------------ crowns

def crown(kind: str) -> Canvas:
    g = Canvas()

    def band(y: int, c: str, hw: float = 17.0) -> None:
        for x in range(B):
            if abs(dx(x)) <= hw:
                g.set(x, y + (1 if abs(dx(x)) > hw - 4 else 0), c)

    if kind == "circlet":
        band(16, "g", 17)
        g.put(30, 15, [".aa.", "gaag"])
    elif kind == "crown":
        g.fill(lambda x, y: 10 <= y <= 13 and abs(dx(x)) <= 14, "g")
        for c in (-12, -6, 0, 6, 12):
            for k in range(6):
                g.fill(lambda x, y, c=c, k=k: y == 9 - k and abs(dx(x) - c) <= (5 - k) * 0.45, "g")
        g.put(30, 11, [".aa.", ".aa."])
        g.put(18, 11, ["a"], mirror=True)
        g.shade_right("g", "G", 1)
        g.outline("gGa", "x")
    elif kind == "guan":
        # a tall black horsehair hat over the topknot, a gold pin through it
        g.fill(lambda x, y: 0 <= y <= 14 and abs(dx(x)) <= 7.5 + (0 if y < 12 else 1), "x")
        g.fill(lambda x, y: y == 12 and abs(dx(x)) <= 8.5, "g")
        g.put(20, 9, ["gggg"], mirror=False)
        g.outline("xg", "k")
    elif kind == "court_cap":
        g.fill(lambda x, y: ((dx(x) / 15) ** 2 + ((y - 15) / 12) ** 2 <= 1) and y <= 15, "x")
        g.fill(lambda x, y: ((dx(x) / 7) ** 2 + ((y - 6) / 5) ** 2 <= 1), "x")
        for s in (-1, 1):
            g.fill(lambda x, y, s=s: 8 <= y <= 11 and 16 <= s * dx(x) <= 26, "x")
        g.fill(lambda x, y: y == 13 and abs(dx(x)) <= 14, "G")
    elif kind == "wrap_hat":
        g.fill(lambda x, y: (dx(x) / 19) ** 2 + ((y - 15) / 12) ** 2 <= 1 and y <= 19, "u")
        for y in range(3, 20):
            for x in range(B):
                if g.get(x, y) == "u" and (x + y * 2) % 7 == 0:
                    g.set(x, y, "U")
                    g.set(x + 1, y, "U")
        g.put(29, 9, [".aa.", "aaaa", ".gg.", "..g."])
        g.shade_right("u", "U", 2)
        g.outline("uUag", "d")
    elif kind == "fur_hat":
        g.fill(lambda x, y: (dx(x) / 13) ** 2 + ((y - 11) / 9) ** 2 <= 1 and y <= 12, "c")
        g.fill(lambda x, y: 11 <= y <= 18 and abs(dx(x)) <= 18.5 - (1 if y in (11, 18) else 0), "F")
        for y in range(11, 19):
            for x in range(B):
                if g.get(x, y) == "F" and (x * 3 + y * 7) % 5 == 0:
                    g.set(x, y, "f")
        g.shade_right("c", "C", 3)
        g.outline("cCFf", "d")
    elif kind == "jewel_band":
        band(16, "g", 17.5)
        for c in (-12, -6, 6, 12):
            g.set(int(CX + c), 16, "a")
        g.put(30, 17, [".gg.", "gaag", ".aa.", "..a."][:4])
    elif kind == "horn_helm":
        g.fill(lambda x, y: (dx(x) / 18) ** 2 + ((y - 19) / 14) ** 2 <= 1 and y <= 19, "m")
        g.fill(lambda x, y: 17 <= y <= 19 and abs(dx(x)) <= 18, "M")
        g.fill(lambda x, y: abs(dx(x)) <= 1 and 6 <= y <= 19, "M")
        g.put(8, 1, [
            "b........",
            "bb.......",
            "bb.......",
            ".bb......",
            ".bbB.....",
            "..bbB....",
            "..bbbB...",
            "...bbbBB.",
            "....bbbBB",
        ], mirror=True)
        g.shade_right("m", "M", 3)
        g.outline("mMb", "x")
    elif kind == "sun_crown":
        band(14, "g", 16)
        for c in range(-14, 15, 4):
            length = 6 - abs(c) // 4
            for k in range(length):
                g.set(int(round(CX + c + c * k * 0.08)), 13 - k, "g" if k < length - 1 else "G")
        g.put(30, 11, [".aa.", "aaaa"])
    elif kind == "tiara":
        g.put(20, 14, ["g........", ".g..g..g.", "..gggggg.", "........."], mirror=True)
        g.put(30, 11, [".gg.", "gaag", ".gg."])
    return g


# ------------------------------------------------------------------------------------------------ all parts

def parts(face_shapes: list[str], ears_kinds: list[str], hairs: list[str], beards: list[str], marks: list[str],
          trinkets: list[str], features: list[str], scars: list[str], garbs: list[str],
          crowns: list[str]) -> dict[str, list[dict]]:
    out: dict[str, list[dict]] = {
        "bust_face": [face(FACES[k], False).part(k) for k in face_shapes],
        "bust_f_face": [face(FACES[k], True).part(k) for k in face_shapes],
        "bust_ears": [ears(k).part(k) for k in ears_kinds],
        "bust_eyes": [eye(v).part(k) for k, v in EYES_M.items()],
        "bust_f_eyes": [eye(v).part(k) for k, v in EYES_F.items()],
        "bust_brows": [brow(v).part(k) for k, v in BROWS_M.items()],
        "bust_f_brows": [brow(v).part(k) for k, v in BROWS_F.items()],
        "bust_nose": [small(*v).part(k) for k, v in NOSES.items()],
        "bust_mouth": [small(*v).part(k) for k, v in MOUTHS_M.items()],
        "bust_f_mouth": [small(*v).part(k) for k, v in MOUTHS_F.items()],
        "bust_hair_back": [],
        "bust_hair_front": [],
        "bust_beard": [beard(k).part(k) for k in beards],
        "bust_mark": [mark(k).part(k) for k in marks],
        "bust_trinket": [trinket(k).part(k) for k in trinkets],
        "bust_feature": [feature(k).part(k) for k in features],
        "bust_scar": [scar(k).part(k) for k in scars + ["lashes", "blush"]],
        "bust_garb": [garb(k).part(k) for k in garbs],
        "bust_crown": [crown(k).part(k) for k in crowns],
    }
    for style in hairs:
        back, front = hair(style)
        out["bust_hair_back"].append(back.part(style))
        out["bust_hair_front"].append(front.part(style))
    return out
