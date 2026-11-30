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

# The face looks to the viewer's right, three-quarters on: the features move as if the head were a cylinder of radius
# R turned by THETA, so the eyes, nose and mouth slide towards the far cheek and the far eye and brow are narrower;
# the jaw is drawn for the turn (see face_edges): a long clean line on the near side down to a chin that has moved
# with the features, and a short steep curve on the far side.
R = 13.5
THETA = math.radians(14)
TURN_FULL, TURN_NONE = 48, 54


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
    "round": (13.0, 35, 47, 3.5),
    "oval": (12.5, 33, 47, 2.5),
    "square": (13.0, 37, 47, 4.5),
    "heart": (13.0, 31, 47, 2.0),
    "long": (12.0, 35, 48, 2.5),
    "broad": (13.5, 36, 47, 4.5),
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
    # a slim V: the jaw runs almost straight from the cheek to a narrow, softly rounded chin
    t = (y - jaw) / (chin - jaw)
    return chin_w + (w - chin_w) * (1 - t ** 1.25)


def chin_shift() -> float:
    """How far the middle of the face (the nose, mouth and chin) has moved to the right with the turn."""
    return R * math.sin(THETA)


def face_edges(shape: tuple, y: int, female: bool = False) -> tuple[float, float] | None:
    """The left and right edge of the turned face at a row, as offsets from the axis, or None off the face. Above the
    jaw the near cheek shows a little more; below it the near jaw runs almost straight to the chin, which has moved
    with the features, and the far jaw stays out under the cheekbone and then turns in steeply."""
    w, jaw, chin, chin_w = shape
    if female:
        w, chin_w = w - 0.5, max(2.0, chin_w - 1.0)
    hw = face_hw(shape, y, female)
    if hw < 0:
        return None
    # the chin moves only part of the way the features do, so the jaw turns without the face looking twisted
    c = chin_shift() * 0.45
    near_w = w + 0.5
    near_jaw, far_jaw = jaw, jaw + 1
    if y <= near_jaw:
        left = -hw - 0.5
    else:
        # a full, rounded cheek on the near side that turns into the jaw lower down
        t = (y - near_jaw) / (chin - near_jaw)
        left = -near_w + (near_w + c - chin_w) * t ** 1.45
    if y <= far_jaw:
        right = hw - 0.5
    else:
        t = (y - far_jaw) / (chin - far_jaw)
        right = (w - 0.5) - (w - 0.5 - c - chin_w) * t ** 1.5
    return left, right


def in_face(shape: tuple, x: int, y: int, female: bool = False) -> bool:
    e = face_edges(shape, y, female)
    return e is not None and e[0] <= dx(x) <= e[1]


def skull_turn(g: Canvas) -> Canvas:
    """The hair outside the face moved for the turn: beyond the cheeks the near side spreads out (the back of the
    head comes into view) and the far side is drawn in, while what lies over the face stays put."""
    def move(d: float) -> float:
        if d < -12:
            return -12 + (d + 12) * 1.3
        if d > 12:
            return 12 + (d - 12) * 0.6
        return d
    out = Canvas()
    for y in range(H):
        for x in range(B):
            c = g.get(x, y)
            if c != ".":
                out.set(int(math.floor(CX + move(dx(x)) + 0.5)), y, c)
    for y in range(H):
        for x in range(1, B - 1):
            if out.get(x, y) == "." and out.get(x - 1, y) != "." and out.get(x + 1, y) != "." and dx(x) < -11:
                out.set(x, y, out.get(x - 1, y))
    return out


def lean(g: Canvas, c: float) -> Canvas:
    """A part (the hair over the face) turned a little with the head: each row keeps its outer edges, and what lies
    between them slides so the middle moves by c, the near half stretched and the far half squeezed."""
    out = Canvas()
    for y in range(H):
        xs = [x for x in range(B) if g.get(x, y) != "."]
        if not xs:
            continue
        half = max(abs(dx(xs[0])), abs(dx(xs[-1]))) + 0.5
        if half <= abs(c) + 1:
            for x in xs:
                out.set(x, y, g.get(x, y))
            continue
        for x in xs:
            d = dx(x)
            nd = c + d * ((half + c) / half if d < 0 else (half - c) / half)
            out.set(int(math.floor(CX + nd + 0.5)), y, g.get(x, y))
        for x in range(1, B - 1):
            if out.get(x, y) == "." and out.get(x - 1, y) != "." and out.get(x + 1, y) != "." and g.get(x, y) != ".":
                out.set(x, y, out.get(x - 1, y))
    return out


def to_face(g: Canvas, shape: tuple, female: bool = False) -> Canvas:
    """A part drawn on the front-on face (a beard, stubble) moved onto the turned one: each row's left half is
    stretched from the near edge to the turned middle and its right half squeezed from there to the far edge."""
    out = Canvas()
    jaw, chin = shape[1], shape[2]
    for y in range(H):
        row = min(y, chin)
        # the middle follows the mouth down to the jaw, then eases to where the chin has turned
        t = min(1.0, max(0.0, (row - jaw) / (chin - jaw)))
        c = R * math.sin(turn_at(row)) * (1 - t) + chin_shift() * 0.45 * t
        hw = face_hw(shape, row, female)
        e = face_edges(shape, row, female)
        for x in range(B):
            col = g.get(x, y)
            if col == ".":
                continue
            d = dx(x)
            if e is None or hw <= 0:
                nd = d + c
            elif d < 0:
                nd = c + d * (c - e[0]) / hw
            else:
                nd = c + d * (e[1] - c) / hw
            out.set(int(math.floor(CX + nd + 0.5)), y, col)
    # fill the one-pixel gaps the stretch leaves where the source had something
    for y in range(H):
        for x in range(1, B - 1):
            if out.get(x, y) == "." and out.get(x - 1, y) != "." and out.get(x + 1, y) != "." and g.get(x, y) != ".":
                out.set(x, y, out.get(x - 1, y))
    return out


def face(shape: tuple, female: bool) -> Canvas:
    jaw, chin = shape[1], shape[2]
    head = Canvas()
    head.fill(lambda x, y: in_face(shape, x, y, female), "s")
    # the skull above the brow, which shows on the shaven and the bald
    head.fill(lambda x, y: 7 <= y < FACE_TOP + 4 and abs(dx(x)) <= dome_hw(y, shape[0] + 0.5, 16, 23), "s")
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
            d = dx(x)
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
    g = ears_front(kind)
    if kind in ("human", "small"):
        # the far ear is hidden behind the turned head
        g.fill(lambda x, y: x > CX, ".")
    return g


def ears_front(kind: str) -> Canvas:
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

EYE_X, EYE_Y = 20, 28  # the left eye's box is 8x6 from here; col 0 is the outer corner

# Drawn in the manner of illustrated comics: a heavy upper lid line that thickens at the outer corner, a tall iris
# that is dark under the lid and lighter at the bottom (z), a bright catch light, and only a hint of a lower lid.
EYES_M = {
    "round": ["........", ".llllll.", "lllEEEl.", ".WwEeW..", "..ezz...", "........"],
    "bright": ["........", ".llllll.", "llwEEEl.", ".WeEzeW.", "..zze...", "........"],
    "gentle": ["........", "........", ".llllll.", ".lwEEeW.", "..ezz...", "........"],
    "sharp": ["l.......", ".lllllll", "..lwEEl.", "..WezW..", "........", "........"],
    "narrow": ["........", "........", "lllllll.", ".lwEEzl.", "........", "........"],
    "sleepy": ["........", "........", ".llllll.", ".lwEEzW.", "...SS...", "........"],
    "wide": ["..lllll.", ".llEEEl.", ".WwEeeW.", ".WezzeW.", "..SSS...", "........"],
    "almond": ["........", "...lllll", "..llEEEl", ".lWwEzW.", "..zz....", "........"],
    "dot": ["........", "..llll..", "..wEEl..", "...ez...", "........", "........"],
    "smiling": ["........", "........", "..llll..", ".l....l.", "l......l", "........"],
}

EYES_F = {
    "round": [".llllll.", "lllEEEll", ".WwEEeW.", ".WeezeW.", "..ezze..", "...LL..."],
    "bright": ["..llllll", ".lllEEEl", "lWwEEEeW", ".WeEzzeW", "..ezzeW.", "...LLL.."],
    "gentle": ["........", "..llllll", ".llEEEll", ".WwEezW.", "..ezze..", "...LL..."],
    "sharp": ["ll......", ".lllllll", "..lwEEll", "..WEezW.", "...zze..", "....LL.."],
    "narrow": ["........", "........", "llllllll", ".WwEEeW.", "..ezze..", "...LL..."],
    "sleepy": ["........", "........", "..llllll", ".llwEEe.", "..WezzW.", "...LL..."],
    "wide": [".llllll.", "lllEEEll", "lWwEEeW.", ".WeezeW.", ".WezzeW.", "..LLLL.."],
    "almond": ["...lllll", "..lllEEl", ".lWwEEeW", "lWeEzeW.", "..ezze..", "...LL..."],
    "dot": ["........", "..lllll.", "..lwEEl.", "...ezE..", "...zz...", "........"],
    "smiling": ["........", "........", "..llll..", ".l....l.", "l......l", "........"],
}


def pair(rows: list[str], x0: int, y0: int) -> Canvas:
    """A left and right feature (eyes, brows) on the turned head: the near one at full width where its centre lands,
    the far one mirrored, narrowed by its outer column and moved to where its centre lands."""
    g = Canvas()
    w = len(rows[0])
    centre = x0 + (w - 1) / 2 - CX
    near = at(centre, y0) - (w - 1) // 2
    g.put(near, y0, rows)
    trim = 2  # the far feature is foreshortened by the turn
    far_rows = [r[::-1][:-trim] for r in rows]
    fw = w - trim
    far = at(-centre, y0) - (fw - 1) // 2
    g.put(far, y0, far_rows)
    return g


def eye(rows: list[str]) -> Canvas:
    return pair(rows, EYE_X, EYE_Y)


def lashes() -> Canvas:
    """A grown woman's lashes: a wing flicking out from the outer corner of each eye."""
    g = Canvas()
    near = at(EYE_X + 3.5 - CX) - 3
    g.put(near - 3, EYE_Y - 1, ["l..", ".l."])
    far = at(CX - EYE_X - 3.5, EYE_Y) - 2  # as pair() places the far eye, six columns wide
    g.put(far + 4, EYE_Y - 1, ["..l", ".l."])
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
    # brows lie on the brow ridge, so they turn point by point like the forehead: the near brow stretches a little,
    # the far one shortens and moves with the far eye
    front = Canvas().put(BROW_X, BROW_Y, rows, mirror=True)
    g = turned_dots(front)
    for y in range(H):
        for x in range(1, B - 1):
            if g.get(x, y) == "." and g.get(x - 1, y) != "." and g.get(x + 1, y) != ".":
                g.set(x, y, g.get(x - 1, y))
    return g


# ------------------------------------------------------------------------------------------------ nose and mouth

NOSES = {
    # little more than the shadow under the tip and a touch down the far side of the bridge
    "line": (31, 33, ["..S", "..S", ".So"]),
    "small": (31, 35, ["..S", ".So"]),
    "dot": (31, 36, [".So"]),
    "button": (30, 35, ["...S", ".n.S", "..So"]),
    "hook": (31, 32, ["..S", "...S", "...S", "..So"]),
    "snout": (28, 35, ["..xxxx..", ".nxxxxn.", "nnnxxnnn", ".nnnnnn."]),
    "slits": (29, 36, ["k....k", "k....k"]),
}

MOUTHS_M = {
    "smile": (29, 41, ["k....k", ".kkkk."]),
    "small": (30, 41, ["kkk."]),
    "flat": (29, 41, [".kkkk."]),
    "frown": (29, 41, [".kkkk.", "k....k"]),
    "open": (30, 40, [".kk.", "kRRk", ".rr."]),
    "smirk": (29, 41, [".....k", ".kkkk."]),
    "cat": (29, 41, ["k.kk.k", ".k..k."]),
    "grin": (29, 40, ["kkkkkk", "kXXXXk", ".kkkk."]),
    "fangs": (29, 41, ["kkkkkk", ".X..X."]),
    "pout": (30, 41, ["kkk.", ".rr."]),
}

MOUTHS_F = {
    # small and soft: a short line of the lip colour, a lighter lower lip under it
    "smile": (29, 41, ["r....r", ".rrrr.", "..pp.."]),
    "small": (30, 41, [".rr.", ".pp."]),
    "flat": (30, 41, ["rrrr", ".pp."]),
    "frown": (30, 41, [".rr.", "r..r"]),
    "open": (30, 40, [".rr.", "rRRr", ".pp."]),
    "smirk": (30, 41, ["...r", "rrr.", ".pp."]),
    "cat": (29, 41, ["r.rr.r", ".r..r."]),
    "grin": (29, 40, ["rrrrrr", "rXXXXr", ".rppr."]),
    "fangs": (29, 41, ["rrrrrr", ".X..X."]),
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
    "wolf": (18.0, 21, "sharp_locks", 42, 48, ("rough",)),
    "swept_back": (16.0, 20, "slick", 30, 54, ()),
    "half_up": (17.0, 21, "part", 50, 62, ("half_knot",)),
    "side_long": (17.0, 21, "swept", 56, 62, ()),
    "updo": (16.5, 21, "part", 30, 0, ("updo", "loose_strands")),
    "twin_tails": (16.5, 21, "locks", 32, 0, ("twin_tails",)),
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
    # flowing strands: long dark lines down the hair, staggered, and short light ones on the lit side
    tops = {x: next((y for y in range(H) if g.get(x, y) == "h"), None) for x in range(B)}
    for x in range(B):
        top = tops[x]
        if top is None:
            continue
        for y in range(top + 5, H):
            if g.get(x, y) != "h":
                continue
            if (x * 7 + (y // 6) * 3) % 5 == 0:
                g.set(x, y, "H")
            elif dx(x) < 2 and (x * 3 + (y // 4) * 2) % 5 == 0 and y < top + 34:
                g.set(x, y, "i")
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
    if "half_knot" in extras:
        # the upper half of the hair gathered into a small knot at the back of the crown, tied with a ribbon
        front.fill(lambda x, y: ((x - (CX - 13)) / 4.5) ** 2 + ((y - 9) / 3.8) ** 2 <= 1, "h")
        front.fill(lambda x, y: abs(x - (CX - 10)) <= 0.6 and 7 <= y <= 12, "t")
    if "updo" in extras:
        # the hair swept up into a full bun on the crown, set a little towards the back
        front.fill(lambda x, y: ((x - (CX - 3)) / 7.5) ** 2 + ((y - 5) / 4.8) ** 2 <= 1, "h")
        front.fill(lambda x, y: abs(dx(x) + 3) <= 7 and y == 9, "H")
    if "loose_strands" in extras:
        # two loose strands falling by the cheeks
        for side in (-1, 1):
            for y in range(24, 45):
                x = int(CX + side * (12.5 + 0.6 * math.sin((y - 24) / 4)))
                front.set(x, y, "h")
    if "twin_tails" in extras:
        # two long tails tied high on each side, hanging and swinging out a little
        for side in (-1, 1):
            def tail(x, y, side=side):
                if not 10 <= y <= 62:
                    return False
                centre = CX + side * (18 + 3 * math.sin((y - 10) / 16))
                width = 4.0 - max(0, y - 40) * 0.12
                return abs(x - centre) <= width
            back.fill(tail, "h")
            front.fill(lambda x, y, side=side: abs(x - (CX + side * 16)) <= 1.5 and 10 <= y <= 12, "t")
    if "crest" in extras:
        front.fill(lambda x, y: abs(dx(x)) <= 3.5 - max(0, 4 - y) * 0.5 and 1 <= y <= 18, "h")
        for y in range(2, 18, 3):
            front.set(32, y, "H")
    # the hair turns with the head: more of the back of the head shows on the near side and the far side tucks in
    # behind the cheek, and the fringe and parting slide as far as the eyes and nose do
    back, front = skull_turn(back), lean(skull_turn(front), R * math.sin(THETA))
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
        return to_face(g, shape)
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
    for y in range(H):
        for x in range(B):
            if g.get(x, y) == "h" and y > 47 and x % 3 == 0:
                g.set(x, y, "H")
    g.shade_right("h", "H", 2, keep="g")
    g.shade_bottom("h", "H", 1, keep="g")
    g.outline("hH", "j")
    return to_face(g, shape)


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

SHOULDERS_M = [7, 11, 15, 18.5, 21.5, 23.5, 24.8, 25.5, 26, 26, 26, 26]
SHOULDERS_F = [6.5, 10, 13.5, 16.5, 18.8, 20.6, 21.8, 22.6, 23, 23, 23, 23]
BUST_Y = 62  # the fullest row of a woman's chest


def body_hw(y: int, female: bool) -> tuple[float, float, float]:
    """Half widths at a row: the torso, the inside of the arms and the outside of the arms. Above the armpits the
    shoulders are one shape (all three equal); below, the arms hang beside the torso and a woman's waist narrows away
    from them, so the figure shows."""
    if y < 60:
        w = (SHOULDERS_F if female else SHOULDERS_M)[max(0, y - 48)]
        return w, w, w
    if female:
        if y <= 66:
            torso = 15.0 + 0.9 * math.cos((y - BUST_Y) / 4 * math.pi / 2) if abs(y - BUST_Y) <= 4 else 15.0
        elif y <= 73:
            torso = 15.0 - 4.0 * math.sin((y - 66) / 7 * math.pi / 2)
        else:
            torso = 11.0 + (y - 73) * 0.45
        return torso, 14.4 + (y - 60) * 0.03, 23.0 - (y - 60) * 0.03
    torso = 17.5 - 2.5 * math.sin(min(1.0, (y - 60) / 14) * math.pi / 2)
    return torso, torso - 1.0, 26.0 - (y - 60) * 0.04


def body(g: Canvas, female: bool, c: str = "c") -> None:
    """The figure in its cloth: shoulders, the torso, and the two arms hanging beside it."""
    for y in range(48, H):
        torso, inner, outer = body_hw(y, female)
        for x in range(B):
            d = abs(dx(x))
            if d <= torso or inner + 1 <= d <= outer:
                g.set(x, y, c)


def arms_shade(g: Canvas, female: bool) -> None:
    """Light from the upper left: a light along the near shoulder and down the front of the near arm, the far side
    of the torso and the far arm in shade, and a dark crease where each arm meets the body."""
    for y in range(50, H):
        torso, inner, outer = body_hw(y, female)
        for x in range(B):
            d = dx(x)
            if g.get(x, y) != "c":
                continue
            if y >= 60 and abs(abs(d) - max(torso, inner + 0.5) - 0.5) < 0.6:
                g.set(x, y, "d")
            elif y >= 60 and d >= inner + 1:
                g.set(x, y, "C" if d < outer - 1 else "c")
            elif torso - 3.0 < d <= torso:
                g.set(x, y, "C")
            elif y >= 60 and -outer + 1 <= d <= -outer + 2.5:
                g.set(x, y, "q")
            elif y < 60 and d < -6 and g.get(x, y - 2) == ".":
                g.set(x, y, "q")


def soft_figure(g: Canvas, female: bool) -> None:
    """The form under the clothes. A woman's chest is two soft rounded shapes, lit on the upper left and shaded
    underneath, with a fold between; a man's chest is a broad plane with a shadow under it."""
    def cloth(x: int, y: int) -> bool:
        return g.get(x, y) in "cCq"

    if female:
        for side in (-1, 1):
            cx = CX + side * 6.5
            for y in range(BUST_Y - 5, BUST_Y + 5):
                for x in range(B):
                    u, v = (x - cx) / 6.0, (y - BUST_Y) / 4.5
                    if u * u + v * v > 1 or not cloth(x, y):
                        continue
                    if v > 0.55:
                        g.set(x, y, "C")
                    elif u < -0.1 and v < -0.2 and u * u + v * v > 0.25:
                        g.set(x, y, "q")
        for y in range(BUST_Y - 2, BUST_Y + 3):
            if cloth(31, y):
                g.set(31, y, "C")
            if cloth(32, y):
                g.set(32, y, "C")
    else:
        for x in range(B):
            if 4 < abs(dx(x)) < 13 and cloth(x, 64):
                g.set(x, 64, "C")
        for y in range(58, 64):
            if cloth(31, y) and y % 2 == 0:
                g.set(31, y, "C")


# ------------------------------------------------------------------------------------------------ poses
#
# A pose is drawn over the clothes: the forearms and hands, in the sleeve's cloth, so the same garb is worn crossed
# arms, a hand on a sword's hilt, hands folded at the waist or a hand on the heart.

def forearm(g: Canvas, pts: list[tuple[float, float]], width: float, female: bool, cuff: bool = False,
            hand: str = "fist") -> None:
    """A sleeve along a polyline, as wide as given, with a fold down its middle, optionally a cuff in the trim colour,
    and a hand beyond it: a small fist with a lit top, knuckles and a shaded underside."""
    total = sum(math.hypot(x1 - x0, y1 - y0) for (x0, y0), (x1, y1) in zip(pts, pts[1:]))
    run = 0.0
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        seg = math.hypot(x1 - x0, y1 - y0)
        steps = int(seg * 2) + 1
        for i in range(steps + 1):
            t = i / steps
            px, py = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            along = run + seg * t
            for y in range(int(py - width) - 1, int(py + width) + 2):
                for x in range(int(px - width) - 1, int(px + width) + 2):
                    dd = (x - px) ** 2 + (y - py) ** 2
                    if dd <= width * width:
                        near_end = cuff and total - 3.2 < along < total - 2.0
                        g.set(x, y, "t" if near_end else ("C" if dd < 0.5 and 3 < along < total - 4 and int(along) % 5 < 2 else "c"))
        run += seg
    hx, hy = pts[-1]
    (px, py) = pts[-2]
    hand_at(g, hx, hy, hand, rightward=hx >= px, female=female)


HANDS = {
    # a closed hand seen from the back: lit knuckle ridge, finger lines, the thumb folded under on the near side
    "fist": [
        ".nnss.",
        "nsssss",
        "sSsSsS",
        "ssssSS",
        "SsssS.",
        ".SSS..",
    ],
    # an open hand laid flat, fingers together and pointing the way the arm goes, the thumb along the top
    "open": [
        "..nn....",
        ".nsssss.",
        "nsssssss",
        "ssSsSsS.",
        "sssssss.",
        ".SSSS...",
    ],
    # a hand closed round a shaft or a fan's ribs: fingers wrapped over the front, the thumb on top
    "grip": [
        ".nn...",
        "nsssS.",
        "sSsSsS",
        "sSsSsS",
        "sssssS",
        ".SSSS.",
    ],
}


def hand_at(g: Canvas, hx: float, hy: float, kind: str, rightward: bool, female: bool) -> None:
    """A hand from the HANDS sheet centred on a point, turned to the way the arm reaches; women's are a column
    narrower at the fingers, so the hands read slender but not thin."""
    rows = HANDS[kind]
    if female:
        rows = [r[:-1] if kind == "open" else r for r in rows]
    if not rightward:
        rows = [r[::-1] for r in rows]
    w, h = len(rows[0]), len(rows)
    g.put(int(round(hx - w / 2)), int(round(hy - h / 2)), rows)


def rod(g: Canvas, x0: float, y0: float, x1: float, y1: float, r: float, paint) -> None:
    """A straight round thing (a shaft, a grip, a scroll) from one point to another, painted per pixel."""
    n = int(max(abs(x1 - x0), abs(y1 - y0)) * 2) + 1
    for i in range(n + 1):
        t = i / n
        px, py = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
        for y in range(int(py - r) - 1, int(py + r) + 2):
            for x in range(int(px - r) - 1, int(px + r) + 2):
                if (x - px) ** 2 + (y - py) ** 2 <= r * r:
                    g.set(x, y, paint(x, y))


def pose(kind: str, female: bool) -> Canvas:
    g = Canvas()
    w = 4.2 if female else 4.4
    ac = 19.0 if female else 21.5  # the middle of an arm, where the elbow bends
    folded: list[tuple[int, int]] = []  # (side, elbow row): arms bent at the elbow, whose hanging part goes
    if kind == "rest":
        return g
    if kind == "crossed":
        forearm(g, [(CX + ac, 69), (CX - 9, 66)], w, female)
        forearm(g, [(CX - ac, 70), (CX + 9, 68)], w, female)
        folded = [(-1, 70), (1, 69)]
    elif kind == "hilt":
        # a sword worn at the near hip: a wrapped grip, a gold guard and a lacquered scabbard, the hand on the grip
        rod(g, CX - 9, 69, CX - 4, H + 2, 1.6, lambda x, y: "M" if x + y * 0 < CX - 9 + (y - 69) * 5 / 11 - 0.5 else "x")
        rod(g, CX - 15, 58, CX - 10, 67, 1.3, lambda x, y: "F" if (x + y) % 3 == 0 else "d")
        for y in range(66, 71):
            for x in range(int(CX - 13), int(CX - 6)):
                if ((x - (CX - 9.5)) / 3.0) ** 2 + ((y - 68) / 1.6) ** 2 <= 1:
                    g.set(x, y, "g" if y < 68 else "G")
        forearm(g, [(CX - ac, 67), (CX - 13, 62)], w, female, hand="grip")
        folded = [(-1, 67)]
    elif kind == "clasped":
        forearm(g, [(CX - ac, 66), (CX - 2, 74)], w, female, hand="open")
        forearm(g, [(CX + ac, 66), (CX + 2, 74)], w, female, hand="open")
        folded = [(-1, 66), (1, 66)]
    elif kind == "spear":
        # a spear held upright at the near side, the head above the shoulder
        sx = CX - ac - 1
        rod(g, sx, 30, sx, H + 2, 0.9, lambda x, y: "f" if x < sx else "F")
        for y in range(22, 31):
            half = max(0.0, 2.2 - abs(y - 27) * 0.55) if y >= 25 else (y - 22) * 0.6
            for x in range(B):
                if abs(x - sx) <= half:
                    g.set(x, y, "m" if x <= sx else "M")
        for x in range(int(sx) - 2, int(sx) + 3):
            g.set(x, 31, "t")
            g.set(x, 32, "T")
        forearm(g, [(CX - ac, 72), (sx + 0.5, 64)], w, female, hand="grip")
        folded = [(-1, 72)]
    elif kind == "fan":
        # an open folding fan held before the chest, its ribs fanning up from a gold pivot
        px, py = CX - 4, 68
        for y in range(56, 69):
            for x in range(B):
                ddx, ddy = x - px, y - py
                rr = math.hypot(ddx, ddy)
                ang = math.degrees(math.atan2(-ddy, ddx))
                if 3 <= rr <= 10 and 25 <= ang <= 140:
                    rib = int((ang - 25) / 13)
                    g.set(x, y, ("u" if rib % 2 == 0 else "U") if rr < 9.2 else "t")
                elif rr < 3 and 25 <= ang <= 140:
                    g.set(x, y, "B")
        g.set(int(px), py, "g")
        forearm(g, [(CX - ac, 70), (px - 1, py + 1)], w, female, hand="grip")
        forearm(g, [(CX + ac, 68), (CX + 4, 73)], w, female, hand="open")
        folded = [(-1, 70), (1, 68)]
    elif kind == "scroll":
        # a rolled letter or decree held across the body in both hands
        rod(g, CX - 9, 70, CX + 9, 70, 1.7, lambda x, y: "b" if y <= 69 else "B")
        for end in (CX - 10, CX + 10):
            g.fill(lambda x, y, end=end: abs(x - end) < 1 and 68 <= y <= 72, "G")
        g.fill(lambda x, y: 0 <= x - CX - 1 <= 1 and 71 <= y <= 75, "t")
        forearm(g, [(CX - ac, 66), (CX - 7, 71)], w, female, hand="grip")
        forearm(g, [(CX + ac, 66), (CX + 7, 71)], w, female, hand="grip")
        folded = [(-1, 66), (1, 66)]
    elif kind == "heart":
        forearm(g, [(CX - ac, 69), (CX - 3, 60)], w, female, hand="open")
        folded = [(-1, 69)]
    else:
        raise ValueError(kind)
    # shade: the far half of each sleeve, the underside, and an outline in the dark of the cloth
    for y in range(H):
        for x in range(B):
            if g.get(x, y) == "c" and (g.get(x, y + 1) == "." or g.get(x + 1, y + 1) == "."):
                g.set(x, y, "C")
    g.outline("cCsSnmMgGtTuUbBfF", "d")
    # a bent arm no longer hangs: below the elbow the sleeve of the garb is painted back to the backdrop ("_"),
    # with a dark hem where the upper arm ends
    for side, elbow in folded:
        for y in range(elbow + 2, H):
            torso, inner, outer = body_hw(y, female)
            for x in range(B):
                d = dx(x) * side
                if max(torso, inner) + 0.5 < d <= outer + 1.5 and g.get(x, y) == ".":
                    g.set(x, y, "d" if y == elbow + 2 else "_")
    return g


POSES = ["rest", "crossed", "hilt", "clasped", "heart", "spear", "fan", "scroll"]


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


BROCADE = ["......", ".q....", "q.q...", "......", "....q.", "...q.q"]


def brocade(g: Canvas) -> None:
    """A small woven cloud figure, tone on tone, over the plain cloth below the collar, so fine clothes read as
    silk rather than a flat colour."""
    for y in range(54, H):
        for x in range(B):
            if BROCADE[y % 6][x % 6] == "q":
                if g.get(x, y) == "c":
                    g.set(x, y, "q")
                elif g.get(x, y) == "C":
                    g.set(x, y, "c")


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
    if kind not in ("rags", "hide", "scale_mail", "fur"):
        brocade(g)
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
        "bust_trinket": [trinket(k).part(k) for k in trinkets],
        "bust_feature": [feature(k).part(k) for k in features],
        "bust_scar": [(lashes() if k == "lashes" else turned_dots(scar(k))).part(k)
                      for k in scars + ["lashes", "blush"]],
        "bust_garb": [garb(k, False).part(k) for k in garbs],
        "bust_f_garb": [garb(k, True).part(k) for k in garbs],
        "bust_crown": [crown(k).part(k) for k in crowns],
        "bust_pose": [pose(k, False).part(k) for k in POSES],
        "bust_f_pose": [pose(k, True).part(k) for k in POSES],
    }
    for style in hairs:
        back, front = hair(style)
        out["bust_hair_back"].append(back.part(style))
        out["bust_hair_front"].append(front.part(style))
    return out
