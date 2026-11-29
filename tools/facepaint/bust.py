"""Grown people's portraits: a 64x80 half-body bust, the head turned three-quarters to the viewer's right, with real
proportions (a tapering jaw and chin, a slim neck, shoulders, arms and a waist), larger eyes with lids, irises and
catch-lights, hair built from locks with a ring of light, and clothes, crowns and beards drawn to the same scale.
Children keep the round 32-pixel faces of paint.py.

Every part is drawn by code from shapes and small grids, then shaded (light from the upper left) and outlined, so
the parts fit each other and the file is the same on every run. Parts use the role letters of paint.py, plus:

  o  deep skin shade (under the chin, nostrils)      n  skin light (nose tip, cheek)
  y  deep hair shade (inside of locks)                L  soft lash (lash beside the skin)

The composer draws these layers as "bust_<layer>" and, for women, "bust_f_<layer>" first.
"""
from __future__ import annotations

import math

B = 64  # width
H = 80  # height: head, shoulders and the body down to the waist
CX = 31.5  # the vertical axis; x mirrors to B - 1 - x

# The head is turned a little to the viewer's right (a three-quarter view): it is drawn front-on and then wrapped
# round a cylinder of radius R and turned by THETA, so the features slide towards the far cheek, the far eye narrows
# and the jaw and chin swing round. The turn fades out below the chin, so the body stays square to the viewer.
R = 13.5
THETA = math.radians(20)
TURN_FULL, TURN_NONE = 44, 52


def turn_at(y: int) -> float:
    if y <= TURN_FULL:
        return THETA
    if y >= TURN_NONE:
        return 0.0
    return THETA * (TURN_NONE - y) / (TURN_NONE - TURN_FULL)


def fwd(d: float, th: float) -> float | None:
    """Where a point at d from the axis of the front-on head lands once turned, or None when it turns out of sight."""
    if th == 0:
        return d
    if d > R:
        return d
    if d < -R:
        return d + R * (1 - math.cos(th))
    phi = math.asin(d / R)
    if phi + th > math.pi / 2:
        return None
    return R * math.sin(phi + th)


def inv(d: float, th: float) -> float:
    """The front-on point that lands at d once turned."""
    if th == 0 or d > R:
        return d
    if d >= -R * math.cos(th):
        return R * math.sin(math.asin(max(-1.0, min(1.0, d / R))) - th)
    return d - R * (1 - math.cos(th))


def turned(g: "Canvas") -> "Canvas":
    """A filled part turned: each pixel takes the front-on pixel that lands on it."""
    out = Canvas()
    for y in range(H):
        th = turn_at(y)
        for x in range(B):
            sx = int(math.floor(CX + inv(x - CX, th) + 0.5))
            out.px[y][x] = g.get(sx, y)
    return out


def turned_dots(g: "Canvas") -> "Canvas":
    """A sparse part (marks, scars, small trinkets) turned point by point, so no dot is lost where the face narrows."""
    out = Canvas()
    for y in range(H):
        th = turn_at(y)
        for x in range(B):
            c = g.get(x, y)
            if c == ".":
                continue
            d = fwd(x - CX, th)
            if d is not None:
                out.set(int(math.floor(CX + d + 0.5)), y, c)
    return out


def at(d: float, y: int = 30) -> int:
    """The column a front-on offset from the axis lands on."""
    v = fwd(d, turn_at(y))
    return int(math.floor(CX + (v if v is not None else d) + 0.5))


class Canvas:
    def __init__(self) -> None:
        self.px = [["."] * B for _ in range(H)]

    def get(self, x: int, y: int) -> str:
        return self.px[y][x] if 0 <= x < B and 0 <= y < H else "."

    def set(self, x: int, y: int, c: str) -> None:
        if 0 <= x < B and 0 <= y < H:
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
        for y in range(H):
            for x in range(B):
                if test(x, y) and (only is None or self.px[y][x] in only):
                    self.px[y][x] = c
        return self

    def outline(self, fill: str, o: str, skip=None) -> "Canvas":
        add = []
        for y in range(H):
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
        for y in range(H):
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
        for y in range(H):
            for x in range(B):
                if self.px[y][x] != base:
                    continue
                if any(self.get(x, y + k) not in base + shade + keep for k in range(1, depth + 1)):
                    marks.append((x, y))
        for x, y in marks:
            self.set(x, y, shade)
        return self

    def part(self, name: str) -> dict:
        ys = [y for y in range(H) if any(c != "." for c in self.px[y])]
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


def face(shape: tuple, female: bool) -> Canvas:
    jaw, chin = shape[1], shape[2]
    head = Canvas()
    head.fill(lambda x, y: in_face(shape, x, y, female), "s")
    # the skull above the brow, which shows on the shaven and the bald
    head.fill(lambda x, y: 7 <= y < FACE_TOP + 4 and abs(dx(x)) <= dome_hw(y, shape[0] + 0.5, 16, 23), "s")
    head = turned(head)
    # light from the upper left: the far cheek and the lower rim of the jaw turn into shade
    head.shade_right("s", "S", 2)
    for y in range(jaw, chin + 1):
        for x in range(B):
            if head.get(x, y) == "s" and head.get(x, y + 1) == ".":
                head.set(x, y, "S")
    # the near cheekbone catches the light; a soft shadow sits under it
    cheek = at(-7.5, 34)
    for x, y in ((cheek - 1, 33), (cheek, 33), (cheek - 1, 34)):
        if head.get(x, y) == "s":
            head.set(x, y, "n")
    # the neck, square to the viewer, a step darker than the face and in the chin's shadow at the top
    hw = 4.5 if female else 5.5
    g = Canvas()
    for y in range(36, 49):
        for x in range(B):
            d = dx(x) - 1.0
            if abs(d) <= hw:
                g.set(x, y, "o" if y <= chin + 1 or d > hw - 2 else "S")
    for y in range(H):
        for x in range(B):
            if head.get(x, y) != ".":
                g.set(x, y, head.get(x, y))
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
    # turned, only the near ear shows; the far one is behind the head
    g = turned(g)
    g.fill(lambda x, y: x > CX, ".")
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


def pair(rows: list[str], x0: int, y0: int) -> Canvas:
    """A left and right feature (eyes, brows) on the turned head: the near one at full width where its centre lands,
    the far one mirrored, narrowed by its outer column and moved to where its centre lands."""
    g = Canvas()
    w = len(rows[0])
    centre = x0 + (w - 1) / 2 - CX
    near = at(centre, y0) - (w - 1) // 2
    g.put(near, y0, rows)
    far_rows = [r[::-1][:-1] for r in rows]
    fw = w - 1
    far = at(-centre, y0) - (fw - 1) // 2
    g.put(far, y0, far_rows)
    return g


def eye(rows: list[str]) -> Canvas:
    return pair(rows, EYE_X, EYE_Y)


def lashes() -> Canvas:
    """A grown woman's lashes: a wing at the outer corner of each eye."""
    g = Canvas()
    near = at(EYE_X + 3 - CX) - 3
    g.put(near - 3, EYE_Y - 1, ["l..", ".ll"])
    far_end = at(CX - EYE_X - 3) - 2 + 5
    g.put(far_end + 1, EYE_Y - 1, ["..l", "ll."])
    return g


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
    return pair(rows, BROW_X, BROW_Y)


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
    """A nose or mouth moved with the turn: its centre goes where the turned face puts it."""
    centre = x + (len(rows[0]) - 1) / 2 - CX
    shift = at(centre, y) - int(math.floor(CX + centre + 0.5))
    return Canvas().put(x + shift, y, rows)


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
        col = [y for y in range(H) if g.get(x, y) == "h"]
        if not col:
            continue
        bottom = max(col)
        left = max([y for y in range(H) if g.get(x - 1, y) == "h"], default=-1)
        right = max([y for y in range(H) if g.get(x + 1, y) == "h"], default=-1)
        if 18 <= bottom <= 30 and bottom < left and bottom < right:
            for y in range(bottom - 4, bottom + 1):
                marks.append((x, y))
    for x, y in marks:
        if g.get(x, y) == "h":
            g.set(x, y, "H")
    g.shade_right("h", "H", 3, keep="iy")
    g.shade_bottom("h", "H", 1, keep="iy")
    # the inner edge of the hair next to the face is in its own shade
    for y in range(H):
        for x in range(B):
            if g.get(x, y) == "H" and g.get(x, y + 1) == "." and 18 <= y <= 34 and abs(dx(x)) < 12:
                g.set(x, y, "y")
    if shine:
        # the ring of light: a band following the crown a few rows under its top, strongest on the lit left
        for x in range(B):
            top = next((y for y in range(H) if g.get(x, y) in "hH"), None)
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
            for y in range(HAIR_TOP, H):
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
            for y in range(H):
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
        drop = [(x, y) for y in range(H) for x in range(B)
                if back.get(x, y) == "h" and (x * 7 + y * 5) % 5 == 0
                and any(back.get(x + ex, y + ey) == "." for ex, ey in ((1, 0), (-1, 0), (0, 1)))]
        for x, y in drop:
            back.set(x, y, ".")
    if "crest" in extras:
        front.fill(lambda x, y: abs(dx(x)) <= 3.5 - max(0, 4 - y) * 0.5 and 1 <= y <= 18, "h")
        for y in range(2, 18, 3):
            front.set(32, y, "H")
    back, front = turned(back), turned(front)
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
        return turned_dots(g)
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
    g = turned(g)
    # strands down the beard
    for y in range(H):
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

SHOULDERS_M = [6, 9, 12, 15, 17.5, 19.5, 21, 21.8, 22, 22, 22, 22]
SHOULDERS_F = [5.5, 8, 10.5, 13, 15, 16.5, 17.6, 18.2, 18.5, 18.5, 18.5, 18.5]


def body_hw(y: int, female: bool) -> tuple[float, float, float]:
    """Half widths at a row: the torso, the inside of the arms and the outside of the arms. Above the armpits the
    shoulders are one shape (all three equal); below, the arms hang beside the torso and a woman's waist narrows away
    from them, so the figure shows."""
    if y < 60:
        w = (SHOULDERS_F if female else SHOULDERS_M)[max(0, y - 48)]
        return w, w, w
    if female:
        if y <= 62:
            torso = 13.5
        elif y <= 72:
            torso = 13.5 - 3.5 * math.sin((y - 62) / 10 * math.pi / 2)
        else:
            torso = 10.0 + (y - 72) * 0.4
        return torso, 13.5 + (y - 60) * 0.06, 18.5 - (y - 60) * 0.06
    torso = 16.0 - 2.5 * math.sin(min(1.0, (y - 60) / 14) * math.pi / 2)
    return torso, torso - 1.0, 22.0 - (y - 60) * 0.06


def body(g: Canvas, female: bool, c: str = "c") -> None:
    """The figure in its cloth: shoulders, the torso, and the two arms hanging beside it."""
    for y in range(48, H):
        torso, inner, outer = body_hw(y, female)
        for x in range(B):
            d = abs(dx(x))
            if d <= torso or inner + 1 <= d <= outer:
                g.set(x, y, c)


def arms_shade(g: Canvas, female: bool) -> None:
    """The far arm and the far side of the torso fall into shade; a fold runs down the near sleeve."""
    for y in range(52, H):
        torso, inner, outer = body_hw(y, female)
        for x in range(B):
            d = dx(x)
            if g.get(x, y) != "c":
                continue
            far_arm = y >= 60 and d >= inner + 1
            far_side = torso - 3.0 < d <= torso
            near_fold = y >= 62 and abs(d + (inner + outer) / 2 - 1) < 0.6
            arm_edge = y >= 60 and abs(abs(d) - (inner + 1)) < 0.6
            if far_arm or far_side or near_fold or arm_edge:
                g.set(x, y, "C")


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


def belt(g: Canvas, female: bool, y0: int, c: str = "t", knot: bool = True) -> None:
    for y in range(y0, y0 + 3):
        torso = body_hw(y, female)[0]
        g.fill(lambda x, yy, y=y, torso=torso: yy == y and abs(dx(x)) <= torso + 0.5, c)
    if knot:
        g.put(34, y0 - 1, [".tt.", "tTTt", ".tt.", ".tT.", ".t.T", ".t.T"][:H - y0 + 1])


def soft_figure(g: Canvas, female: bool) -> None:
    """A woman's figure in her clothes: a soft fold under the bust; a man's: the line of the chest."""
    if female:
        for x, y in ((24, 63), (25, 64), (26, 64), (27, 64), (28, 63), (35, 63), (36, 64), (37, 64), (38, 64), (39, 63)):
            if g.get(x, y) in "ca":
                g.set(x, y, "C" if g.get(x, y) == "c" else "A")
    else:
        for x in range(24, 40):
            if g.get(x, 62) in "c" and x not in (31, 32):
                g.set(x, 62, "C") if x % 3 else None


def garb(kind: str, female: bool) -> Canvas:
    g = Canvas()
    body(g, female)
    waist = 71 if female else 73
    if kind == "wrap":
        # crossed collars down to a sash: the right panel over the left, a light lining at the neck
        collar_v(g, 55, 3.5, "u")
        for y in range(48, waist + 1):
            t = 6.5 * (waist - y) / (waist - 48)
            for x in range(B):
                d = dx(x)
                if t - 0.5 <= d <= t + 2.5 or (y < 56 and -t - 2.5 <= d <= -t + 0.5):
                    g.set(x, y, "t")
        soft_figure(g, female)
        belt(g, female, waist, "a")
    elif kind == "robe":
        g.fill(lambda x, y: 48 <= y <= 52 and abs(dx(x)) <= 8.5, "t")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 5.5, "u")
        g.fill(lambda x, y: y >= 53 and abs(dx(x) + 0.5) <= 0.6, "T")
        for y in range(56, H, 5):
            g.set(29, y, "g")
            g.set(34, y, "g")
        soft_figure(g, female)
        belt(g, female, waist, "t", knot=False)
    elif kind == "cloak":
        soft_figure(g, female)
        belt(g, female, waist, "t", knot=False)
        # the cloak over both shoulders and arms, open down the front
        for y in range(49, H):
            torso, _, arm = body_hw(y, female)
            for x in range(B):
                d = abs(dx(x))
                if d <= arm + (1 if y > 56 else 0) and (d > 7 + (y - 49) * 0.25 or y < 52):
                    g.set(x, y, "a")
        g.put(28, 51, [".gggg.", "gGaaGg", ".gggg."])
    elif kind == "fur":
        soft_figure(g, female)
        belt(g, female, waist, "t")
        g.fill(lambda x, y: 48 <= y <= 56 and abs(dx(x)) <= 14 - max(0, y - 52) * 1.8 + (y - 48) * 0.7, "F")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 5, "u")
        for y in range(48, 58):
            for x in range(B):
                if g.get(x, y) == "F" and (x * 3 + y * 5) % 7 == 0:
                    g.set(x, y, "f")
    elif kind == "sash":
        chest(g, 56, 4.5)
        soft_figure(g, female)
        g.fill(lambda x, y: y >= 50 and -3.5 <= (x - 12) - (y - 50) * 1.2 <= 3.5 and g.get(x, y) in "cC", "t")
        belt(g, female, waist, "a", knot=False)
    elif kind == "drape":
        chest(g, 55, 4.5)
        soft_figure(g, female)
        g.fill(lambda x, y: y >= 49 and dx(x) < (y - 49) * 1.1 - 6 and g.get(x, y) in "cCd", "a")
        g.put(23, 53, ["g.g.g.g.g"])
        belt(g, female, waist, "g", knot=False)
    elif kind == "armour":
        # a breastplate over the chest, round pauldrons on the shoulders, a belt and the tunic below
        for y in range(49, waist):
            torso = body_hw(y, female)[0]
            g.fill(lambda x, yy, y=y, torso=torso: yy == y and abs(dx(x)) <= min(torso, 14) - (1 if yy > waist - 3 else 0), "m")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 7.5, "M")
        g.fill(lambda x, y: 52 <= y < waist and 0.5 <= dx(x) <= 1.5, "M")
        for s_ in (-1, 1):
            g.fill(lambda x, y, s_=s_: ((x - CX - s_ * (17.5 if not female else 15)) / 7.5) ** 2 + ((y - 56) / 6) ** 2 <= 1, "m")
            g.fill(lambda x, y, s_=s_: ((x - CX - s_ * (17.5 if not female else 15)) / 7.5) ** 2 + ((y - 59) / 3) ** 2 <= 1 and y >= 58, "M")
        g.put(14 if not female else 16, 56, ["g", ".", "g"])
        g.put(48 if not female else 46, 56, ["g", ".", "g"])
        belt(g, female, waist, "t", knot=False)
        g.put(29, waist, ["gggg", "gGGg", "gggg"])
    elif kind == "layered":
        collar_v(g, waist, 10.0, "a")
        collar_v(g, waist - 1, 7.5, "t")
        collar_v(g, waist - 3, 5.0, "u")
        soft_figure(g, female)
        belt(g, female, waist, "a")
    elif kind == "hide":
        chest(g, 54, 4.5)
        soft_figure(g, female)
        g.fill(lambda x, y: y >= 50 and abs((x - 14) - (y - 50) * 0.9) <= 1.5 and g.get(x, y) in "cC", "a")
        g.fill(lambda x, y: y >= 50 and abs((x - 49) + (y - 50) * 0.9) <= 1.5 and g.get(x, y) in "cC", "a")
        g.put(23, 51, ["b.......b"], mirror=True)
        g.put(25, 53, [".b.....b"], mirror=True)
        g.put(29, 55, ["b.gg.b"])
        belt(g, female, waist, "a", knot=False)
    elif kind == "mantle":
        soft_figure(g, female)
        belt(g, female, waist, "t")
        for y in range(49, 62):
            arm = body_hw(y, female)[2]
            g.fill(lambda x, yy, y=y, arm=arm: yy == y and abs(dx(x)) <= arm + 1 - (1 if (x + y) % 6 == 0 and y > 59 else 0), "a")
        g.fill(lambda x, y: 49 <= y <= 51 and abs(dx(x)) <= 7, "A")
        for x0 in (16, 22, 41, 47):
            g.fill(lambda x, y, x0=x0: x == x0 and 54 <= y <= 61, "A")
        g.put(30, 52, ["gg", "GG"])
    elif kind == "rags":
        chest(g, 55, 5.0)
        soft_figure(g, female)
        g.put(14, 60, ["CC.", "CCC", ".C."])
        g.put(44, 66, ["CC", "CC"])
        belt(g, female, waist, "u", knot=False)
        for x in range(B):
            if g.get(x, H - 1) == "c" and x % 4 == 0:
                g.set(x, H - 1, ".")
    elif kind == "scale_mail":
        g.fill(lambda x, y: g.get(x, y) == "c", "m")
        for y in range(51, H):
            for x in range(B):
                if g.get(x, y) == "m" and (x + (y // 2) * 2) % 4 == 0 and y % 2 == 0:
                    g.set(x, y, "M")
                if g.get(x, y) == "m" and (x + (y // 2) * 2) % 4 in (1, 3) and y % 2 == 1:
                    g.set(x, y, "M")
        g.fill(lambda x, y: 48 <= y <= 51 and abs(dx(x)) <= 8.5, "t")
        belt(g, female, waist, "t", knot=False)
    else:
        raise ValueError(kind)
    arms_shade(g, female)
    g.shade_right("a", "A", 3)
    g.shade_right("t", "T", 1)
    g.shade_right("u", "U", 1)
    g.shade_right("m", "M", 2)
    g.shade_right("F", "f", 2)
    # the shoulders turn away at the top edge
    for x in range(B):
        for y in range(H):
            if g.get(x, y) == "c" and g.get(x, y - 1) == "." and abs(dx(x)) > 9:
                g.set(x, y, "C")
    g.outline("cCtTaAuUmMgGFfbB", "d", skip=lambda x, y: y >= H - 1)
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
        "bust_mark": [turned_dots(mark(k)).part(k) for k in marks],
        "bust_trinket": [turned_dots(trinket(k)).part(k) for k in trinkets],
        "bust_feature": [(turned(feature(k)) if k in ("fox_ears", "jackal_ears", "horns") else turned_dots(feature(k))).part(k)
                         for k in features],
        "bust_scar": [(lashes() if k == "lashes" else turned(scar(k)) if k == "eyepatch" else turned_dots(scar(k))).part(k)
                      for k in scars + ["lashes", "blush"]],
        "bust_garb": [garb(k, False).part(k) for k in garbs],
        "bust_f_garb": [garb(k, True).part(k) for k in garbs],
        "bust_crown": [turned(crown(k)).part(k) for k in crowns],
    }
    for style in hairs:
        back, front = hair(style)
        out["bust_hair_back"].append(back.part(style))
        out["bust_hair_front"].append(front.part(style))
    return out
