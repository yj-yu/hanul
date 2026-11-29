#!/usr/bin/env python3
"""Paints the parts of the generals' faces (용모) as text grids on a 32x32 canvas and writes them, with the
culture face styles from content/<pack>/sprites/faces.json, to client/assets/faces/faces.json. The client's
face composer layers the parts a person's genes and life pick (face shape, ears, eyes, brows, nose, mouth, hair,
beard, marks, scars, clothes, crowns, the peoples' horns and ears) and colours them from the style's ramps.

Every part is drawn by code from masks, then outlined and shaded the same way, so the parts match each other and
the file is the same on every run. Grids use role letters; the composer maps each to a colour:

  s S k     skin, skin shade, skin outline          p        cheek blush
  h H j i   hair, hair shade, hair outline, shine   e E W w  iris, iris shade, eye white, highlight
  l         eye line / lash                         r R X    lips, inner mouth, teeth
  c C d     cloth, cloth shade, cloth outline       t T      trim (accent 1), trim shade
  a A       accent 2, shade                         u U      under-garment (culture light), shade
  g G       gold, gold shade                        m M      metal, metal shade
  F f       fur, fur shade                          b B      bone / horn, shade
  v         people mark (vein, scale, crack)        x        near black

Usage:  python3 tools/facepaint/paint.py --content content --out client/assets/faces
"""
from __future__ import annotations

import argparse
import json
import pathlib

N = 32
FACE_TOP = 8  # first row of the face mask


class Grid:
    def __init__(self) -> None:
        self.px = [["."] * N for _ in range(N)]

    def get(self, x: int, y: int) -> str:
        return self.px[y][x] if 0 <= x < N and 0 <= y < N else "."

    def set(self, x: int, y: int, c: str) -> None:
        if 0 <= x < N and 0 <= y < N:
            self.px[y][x] = c

    def put(self, x0: int, y0: int, rows: list[str], mirror: bool = False) -> "Grid":
        """Stamps a small grid ('.' is skipped); with mirror, also its mirror image on the other half."""
        for dy, row in enumerate(rows):
            for dx, c in enumerate(row):
                if c != ".":
                    self.set(x0 + dx, y0 + dy, c)
                    if mirror:
                        self.set(N - 1 - (x0 + dx), y0 + dy, c)
        return self

    def fill_rows(self, top: int, lefts: list[int], c: str, rights: list[int] | None = None) -> "Grid":
        for i, left in enumerate(lefts):
            right = (N - 1 - left) if rights is None else rights[i]
            for x in range(left, right + 1):
                self.set(x, top + i, c)
        return self

    def outline(self, fill: str, o: str) -> "Grid":
        """Puts the outline letter on every empty cell beside a filled one (4-neighbours)."""
        add = []
        for y in range(N):
            for x in range(N):
                if self.px[y][x] != ".":
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    if self.get(x + dx, y + dy) in fill:
                        add.append((x, y))
                        break
        for x, y in add:
            self.set(x, y, o)
        return self

    def shade(self, base: str, shade: str, right: int = 2, bottom: bool = True) -> "Grid":
        """Shades the right-hand edge and the lower edge of the base letter's area (light from the upper left)."""
        marks = []
        for y in range(N):
            for x in range(N):
                if self.px[y][x] != base:
                    continue
                edge_r = any(self.get(x + k, y) not in base + shade for k in range(1, right + 1))
                edge_b = bottom and self.get(x, y + 1) not in base + shade
                if edge_r or edge_b:
                    marks.append((x, y))
        for x, y in marks:
            self.set(x, y, shade)
        return self

    def erase_where(self, other: "Grid") -> "Grid":
        for y in range(N):
            for x in range(N):
                if other.px[y][x] != ".":
                    self.px[y][x] = "."
        return self

    def part(self, name: str) -> dict:
        ys = [y for y in range(N) if any(c != "." for c in self.px[y])]
        if not ys:
            return {"name": name, "x": 0, "y": 0, "rows": []}
        xs = [x for x in range(N) for y in ys if self.px[y][x] != "."]
        x0, x1, y0, y1 = min(xs), max(xs), ys[0], ys[-1]
        return {"name": name, "x": x0, "y": y0, "rows": ["".join(self.px[y][x0:x1 + 1]) for y in range(y0, y1 + 1)]}


def mirror_lefts(lefts):
    return lefts


# ------------------------------------------------------------------------------------------------ faces

FACES = {
    # left edge of the face for rows 8..23; the right edge mirrors it
    "round": [9, 7, 6, 5, 5, 5, 5, 5, 5, 5, 5, 6, 6, 7, 8, 10],
    "oval": [10, 8, 7, 6, 6, 6, 6, 6, 6, 6, 6, 6, 7, 8, 9, 11],
    "square": [9, 7, 6, 5, 5, 5, 5, 5, 5, 5, 5, 5, 6, 6, 7, 8],
    "heart": [9, 7, 6, 5, 5, 5, 5, 5, 5, 6, 6, 7, 8, 9, 11, 12],
    "long": [10, 8, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 8, 8, 9, 11],
    "broad": [8, 6, 5, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 5, 6, 8],
}


def face(lefts) -> Grid:
    g = Grid()
    # neck first, so the chin sits over it
    for y in range(22, 27):
        for x in range(13, 19):
            g.set(x, y, "S")
    g.fill_rows(FACE_TOP, lefts, "s")
    g.shade("s", "S", right=2, bottom=False)
    # a soft shadow under the chin falls on the neck
    bottom = FACE_TOP + len(lefts) - 1
    for x in range(lefts[-1], N - lefts[-1]):
        g.set(x, bottom, "S")
    g.outline("sS", "k")
    return g


EARS = {
    # the left ear, drawn before the face so the face's outline closes its inner side; the right mirrors it
    "human": (14, [".kk", "kss", "kSs", "kss", ".kk"]),
    "pointed": (10, ["k....", "sk...", "ssk..", "kssk.", ".kSss", ".ksss", "..kss", "...kk"]),
    "fin": (12, ["kk..", "vvk.", "kvvs", "vvSs", "kvss", ".kks"]),
    "small": (14, [".k", "ks", "kS", ".k"]),
}


def ears(kind: str) -> Grid:
    g = Grid()
    if kind == "none":
        return g
    top, rows = EARS[kind]
    g.put(4 - len(rows[0]) + 1, top, rows, mirror=True)
    return g


# ------------------------------------------------------------------------------------------------ eyes, brows

# left eye at x 9..12, rows 14..17; the right is its mirror
EYES = {
    "round": [".ll.", "lwel", "leEl", ".ll."],
    "bright": ["llll", "lwe.", ".eE.", ".EE."],
    "gentle": ["....", ".lll", "lwe.", ".eE."],
    "sharp": ["...l", ".lll", "lweE", "..E."],
    "narrow": ["....", "....", "llll", ".eE."],
    "sleepy": ["....", "llll", "lweE", "...."],
    "wide": ["llll", "lwel", "leEl", "lEEl"],
    "almond": ["....", ".lll", "lweE", ".ll."],
    "dot": ["....", ".ll.", ".we.", ".EE."],
    "smiling": ["....", ".ll.", "l..l", "...."],
}


def eyes(kind: str) -> Grid:
    g = Grid()
    g.put(9, 14, EYES[kind], mirror=True)
    return g


BROWS = {
    "thin": [".jjj", "...."],
    "thick": ["jjjj", ".jjj"],
    "angled": ["jj..", ".jjj"],
    "soft": ["..jj", "jj.."],
    "short": [".jj.", "...."],
    "bushy": ["jjjj", "jjjj"],
    "arched": [".jj.", "j..j"],
}


def brows(kind: str) -> Grid:
    g = Grid()
    rows = BROWS[kind]
    g.put(9, 12, rows, mirror=True)
    return g


NOSES = {
    "dot": (15, 18, ["S"]),
    "small": (15, 18, [".S", "SS"]),
    "line": (16, 16, ["S", "S", "S"]),
    "button": (14, 18, ["S..S"]),
    "hook": (15, 16, [".S", ".S", "SS"]),
    "snout": (13, 17, [".uuuu.", "uuxxuu", ".uuuu."]),
    "slits": (14, 18, ["k..k"]),
}


def nose(kind: str) -> Grid:
    x, y, rows = NOSES[kind]
    return Grid().put(x, y, rows)


MOUTHS = {
    "smile": (13, 20, ["r....r", ".rrrr."]),
    "small": (15, 21, ["rr"]),
    "flat": (14, 21, ["kkkk"]),
    "frown": (13, 20, [".kkkk.", "k....k"]),
    "open": (13, 20, ["rrrrrr", ".rRRr."]),
    "smirk": (14, 20, ["....r", "rrrr."]),
    "cat": (13, 20, ["k.kk.k", ".k..k."]),
    "grin": (13, 20, ["rrrrrr", ".XXXX.", "..rr.."]),
    "fangs": (13, 20, [".kkkk.", ".X..X."]),
    "pout": (15, 20, ["rr", "RR"]),
}


def mouth(kind: str) -> Grid:
    x, y, rows = MOUTHS[kind]
    return Grid().put(x, y, rows)


# ------------------------------------------------------------------------------------------------ hair

CAP = [13, 10, 8, 6, 5, 5, 4, 4, 4, 3, 3]  # left edge for rows 2..12: a round crown over the head


def cap(g: Grid, lefts=CAP, top=2) -> Grid:
    """The crown only, down to row 7; the fringe and side locks decide how the hair falls below it."""
    return g.fill_rows(top, lefts[:8 - top], "h")


def bangs(g: Grid, bottom: dict[int, int]) -> None:
    """Fills hair down to the given bottom row per column (x -> last row), over the forehead."""
    for x, last in bottom.items():
        for y in range(3, last + 1):
            if g.get(x, y) == "." and y >= 6:
                g.set(x, y, "h")


def straight_fringe(g: Grid, row: int, x0=5, x1=26) -> None:
    bangs(g, {x: row for x in range(x0, x1 + 1)})
    # a few strand lines so a straight cut still reads as hair
    for x in range(x0 + 2, x1, 4):
        g.set(x, row - 1, "H")


def jagged_fringe(g: Grid, base: int, pattern: list[int], x0=5) -> None:
    """Locks hanging over the forehead: the pattern gives each column's extra length; dips get a strand line."""
    depth = {x0 + i: base + pattern[i % len(pattern)] for i in range(N - 2 * x0)}
    bangs(g, depth)
    for x, d in depth.items():
        left, right = depth.get(x - 1, d), depth.get(x + 1, d)
        if d < left and d < right or (d < left and d == right) or (d == left and d < right):
            for y in (d - 1, d - 2):
                if g.get(x, y) == "h" and y >= 6:
                    g.set(x, y, "H")


def roughen(g: Grid, period: int = 3, rows: range = range(0, 32)) -> None:
    """Breaks a smooth outer edge into tufts: every few edge pixels on the outside are dropped."""
    drop = []
    for y in rows:
        for x in range(N):
            if g.get(x, y) not in "hH":
                continue
            outside = sum(1 for dx, dy in ((1, 0), (-1, 0), (0, -1)) if g.get(x + dx, y + dy) == ".")
            if outside and (x * 7 + y * 3) % period == 0:
                drop.append((x, y))
    for x, y in drop:
        g.set(x, y, ".")


def part_line(g: Grid, x: int, y0: int, y1: int) -> None:
    """A parting: a shaded line down the crown."""
    for y in range(y0, y1 + 1):
        if g.get(x, y) == "h":
            g.set(x, y, "H")


def side_locks(g: Grid, x0: int, x1: int, y0: int, y1: int, taper: bool = False) -> None:
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            if taper and y > y1 - 2 and x == x1:
                continue
            g.set(x, y, "h")
            g.set(N - 1 - x, y, "h")


def finish_hair(g: Grid, shine: bool = True) -> Grid:
    g.shade("h", "H", right=1, bottom=True)
    if shine:
        for x, y in ((7, 7), (8, 6), (9, 5), (10, 5), (11, 4), (12, 4), (20, 4), (21, 5)):
            if g.get(x, y) == "h":
                g.set(x, y, "i")
    g.outline("hHi", "j")
    if shine:
        # where the fringe ends on the forehead the hair casts a shadow on the skin instead of a dark line
        for y in range(8, 14):
            for x in range(8, 24):
                if g.get(x, y) == "j" and g.get(x, y - 1) in "hHi":
                    g.set(x, y, "S")
    return g


def hair_parts(style: str) -> tuple[Grid, Grid]:
    """The back of the hair (behind head and body) and the front (over the face)."""
    back, front = Grid(), Grid()
    tight = [13, 10, 8, 7, 6, 5, 5, 5, 5, 5, 5]
    wide = [12, 9, 7, 5, 4, 3, 3, 2, 2, 2, 2]
    if style == "short":
        cap(front)
        jagged_fringe(front, 8, [1, 3, 4, 2, 0, 2, 3, 4, 1, 0, 2, 4, 3, 1])
        side_locks(front, 4, 5, 7, 15, taper=True)
    elif style == "crop":
        cap(front, tight)
        jagged_fringe(front, 7, [0, 1, 2, 1, 0, 1, 2, 2, 0])
        side_locks(front, 5, 5, 7, 13)
    elif style == "topknot":
        cap(front, tight)
        bangs(front, {x: (8 if x < 15 else 7) for x in range(6, 26)})
        side_locks(front, 5, 5, 7, 14)
        front.fill_rows(-1, [13, 13, 13, 14], "h", [18, 18, 18, 17])
        for x in range(13, 19):
            front.set(x, 3, "g")
    elif style == "spiky":
        cap(front)
        for i, x in enumerate(range(6, 26, 3)):
            front.set(x, 1, "h"); front.set(x + 1, 0 + (i % 2), "h"); front.set(x + 1, 1, "h")
        jagged_fringe(front, 8, [4, 1, 2, 5, 0, 3, 4, 1])
        side_locks(front, 3, 4, 7, 15, taper=True)
        roughen(front, 4, range(0, 4))
    elif style == "bald":
        side_locks(front, 4, 5, 12, 15)
    elif style == "side_part":
        cap(front)
        bangs(front, {x: 13 - (x - 5) * 5 // 21 for x in range(5, 27)})
        for x in range(7, 24, 4):
            front.set(x, 13 - (x - 5) * 5 // 21 - 1, "H")
        side_locks(front, 3, 4, 7, 15)
    elif style == "steppe":
        front.fill_rows(1, [12, 11, 11, 11, 11, 11, 11, 12], "h", [19, 20, 20, 20, 20, 20, 20, 19])
        bangs(front, {x: 9 for x in range(12, 20)})
        for y in range(12, 26):
            front.set(4, y, "h" if y % 3 else "H"); front.set(5, y, "h" if y % 3 else "H")
        front.set(4, 26, "g"); front.set(5, 26, "g")
    elif style == "long_tied":
        cap(front, tight)
        bangs(front, {x: (9 if x < 15 else 8) for x in range(5, 27)})
        side_locks(front, 4, 4, 7, 14)
        back.fill_rows(10, [27] * 12, "h", [29] * 12)
    elif style == "long":
        cap(front)
        jagged_fringe(front, 8, [2, 4, 3, 1, 0, 1, 3, 4, 2, 0, 2, 4])
        side_locks(front, 3, 5, 7, 24, taper=True)
        back.fill_rows(8, [3] * 20, "h")
    elif style == "hime":
        cap(front)
        straight_fringe(front, 12, 6, 25)
        side_locks(front, 4, 6, 7, 21)
        back.fill_rows(8, [2] * 21, "h")
    elif style == "bob":
        cap(front, wide)
        jagged_fringe(front, 8, [3, 4, 4, 3, 1, 0, 2, 4, 4, 3])
        side_locks(front, 2, 5, 7, 21)
        for x in range(2, 6):
            front.set(x, 22, "h" if x > 3 else ".")
            front.set(N - 1 - x, 22, "h" if x > 3 else ".")
    elif style == "wavy":
        cap(front, wide)
        jagged_fringe(front, 8, [1, 3, 4, 3, 1, 0, 2, 4, 3])
        for y in range(10, 27):
            w = 2 + (1 if (y // 3) % 2 else 0)
            for x in range(w, w + 3):
                front.set(x, y, "h"); front.set(N - 1 - x, y, "h")
        back.fill_rows(8, [2] * 22, "h")
        roughen(back, 3, range(20, 32))
    elif style == "ponytail":
        cap(front)
        bangs(front, {x: (10 if x < 12 else 9 if x < 20 else 8) for x in range(5, 27)})
        for x in (8, 12, 17, 22):
            front.set(x, 8, "H")
        side_locks(front, 3, 4, 7, 14)
        back.fill_rows(4, [24, 24, 25, 25, 26, 26, 26, 27, 27, 27, 27, 28, 28, 28, 28, 28, 28, 28],
                       "h", [27, 28, 29, 29, 29, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 29, 29, 29])
    elif style == "twin_buns":
        cap(front)
        jagged_fringe(front, 8, [1, 3, 4, 2, 0, 3, 4, 2, 0, 2, 4, 3])
        side_locks(front, 3, 4, 7, 13)
        for y, (lo, hi) in enumerate([(5, 8), (4, 9), (4, 9), (5, 8)]):
            for x in range(lo, hi + 1):
                front.set(x, 0 + y, "h"); front.set(N - 1 - x, 0 + y, "h")
    elif style == "braids":
        cap(front)
        bangs(front, {x: (10 if x not in (15, 16) else 7) for x in range(5, 27)})
        part_line(front, 15, 2, 7)
        for y in range(12, 29):
            for x in (5, 6):
                front.set(x, y, "h" if (y + x) % 3 else "H"); front.set(N - 1 - x, y, "h" if (y + x) % 3 else "H")
        for x in (5, 6):
            front.set(x, 29, "g"); front.set(N - 1 - x, 29, "g")
    elif style == "curly":
        cap(front, [10, 7, 5, 3, 2, 2, 1, 1, 1, 1, 2], top=1)
        jagged_fringe(front, 8, [1, 2, 3, 2, 1, 2, 3, 2])
        side_locks(front, 1, 4, 7, 17)
        for x in range(4, 28, 3):
            for y in range(3, 16, 3):
                if front.get(x, y + (x % 2)) == "h" and y > 8:
                    front.set(x, y + (x % 2), "H")
        roughen(front, 3, range(0, 6))
    elif style == "mane":
        back.fill_rows(2, [9, 6, 4, 3, 2, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 3, 4, 6, 8, 10, 12],
                       "h")
        roughen(back, 2)
        cap(front, wide)
        jagged_fringe(front, 8, [3, 0, 2, 4, 1, 0, 3, 4, 2])
        side_locks(front, 2, 4, 7, 19, taper=True)
        roughen(front, 3, range(0, 5))
    elif style == "crest":
        front.fill_rows(0, [14, 13, 13, 13, 13, 14, 14], "h", [17, 18, 18, 18, 18, 17, 17])
        for y in (1, 3, 5):
            front.set(15, y, "H"); front.set(16, y, "H")
    elif style == "shaggy":
        cap(front, wide)
        jagged_fringe(front, 8, [2, 4, 1, 3, 5, 2, 0, 3, 5, 1])
        side_locks(front, 2, 4, 7, 18, taper=True)
        roughen(front, 3)
    else:
        raise ValueError(style)
    finish_hair(back, shine=False)
    finish_hair(front)
    return back, front


HAIRS = ["short", "crop", "topknot", "spiky", "bald", "side_part", "steppe", "long_tied", "long", "hime", "bob",
         "wavy", "ponytail", "twin_buns", "braids", "curly", "mane", "crest", "shaggy"]


# ------------------------------------------------------------------------------------------------ beards, marks

def beard(kind: str) -> Grid:
    g = Grid()
    if kind == "stubble":
        for x, y in ((8, 21), (10, 22), (12, 23), (14, 23), (9, 20), (11, 22)):
            g.set(x, y, "H"); g.set(N - 1 - x, y, "H")
        return g
    if kind == "moustache":
        g.put(12, 19, ["hhhh", "h..."], mirror=True)
    elif kind == "goatee":
        g.put(13, 19, ["hhh"], mirror=True)
        g.fill_rows(22, [14, 14, 15], "h")
    elif kind == "full":
        g.put(12, 19, ["hhhh"], mirror=True)
        g.fill_rows(20, [5, 6, 7, 8, 10], "h")
        for x in range(13, 19):
            g.set(x, 20, "."); g.set(x, 21, ".")
        g.put(12, 19, ["hhhh"], mirror=True)
    elif kind == "long":
        g.put(12, 19, ["hhhh"], mirror=True)
        g.fill_rows(20, [6, 7, 8, 9, 10, 11, 12, 13, 14], "h")
        for x in range(13, 19):
            g.set(x, 20, "."); g.set(x, 21, ".")
    elif kind == "braided":
        g.put(12, 19, ["hhhh"], mirror=True)
        g.fill_rows(20, [6, 7, 8, 10], "h")
        for x in range(13, 19):
            g.set(x, 20, ".")
        for y in range(24, 30):
            for x in (12, 13):
                g.set(x, y, "h" if y % 2 else "H"); g.set(N - 1 - x, y, "h" if y % 2 else "H")
        g.put(12, 30, ["gg"], mirror=True)
    elif kind == "chops":
        g.fill_rows(15, [5, 5, 5, 5, 6, 6, 7], "h", [7, 7, 7, 8, 9, 10, 11])
        for y in range(15, 22):
            for x in range(N - 12, N - 5):
                if g.get(N - 1 - x, y) != ".":
                    g.set(x, y, "h")
    g.shade("h", "H", right=1, bottom=True)
    g.outline("hH", "j")
    return g


BEARDS = ["none", "stubble", "moustache", "goatee", "full", "long", "braided", "chops"]


def mark(kind: str) -> Grid:
    g = Grid()
    if kind == "freckles":
        g.put(8, 18, ["S.S", ".S."], mirror=True)
    elif kind == "mole":
        g.set(20, 19, "k")
    elif kind == "beauty_mark":
        g.set(19, 22, "k")
    elif kind == "rosy":
        g.put(8, 18, ["ppp"], mirror=True)
    elif kind == "face_paint":
        g.put(7, 16, ["a..", "aa.", ".a."], mirror=True)
    elif kind == "forehead_gem":
        g.put(15, 10, ["gg"])
    elif kind == "brow_scar":
        g.put(20, 11, ["k", ".k"])
    return g


MARKS = ["none", "freckles", "mole", "beauty_mark", "rosy", "face_paint", "forehead_gem", "brow_scar"]


def trinket(kind: str) -> Grid:
    g = Grid()
    if kind == "earring":
        g.set(3, 19, "g"); g.set(28, 19, "g")
    elif kind == "hairpin":
        g.put(20, 4, ["...g", "..g.", ".g..", "a..."])
    elif kind == "headband":
        for x in range(4, 28):
            g.set(x, 9, "t")
        g.set(5, 10, "t"); g.set(4, 11, "t")
    elif kind == "flower":
        g.put(22, 5, [".p.", "pgp", ".p."])
    elif kind == "feather":
        g.put(24, 1, ["..u", ".uu", "uU.", "U..", "U..", "a.."])
    elif kind == "beads":
        g.put(4, 16, ["g", "a", "g"], mirror=True)
    return g


TRINKETS = ["none", "earring", "hairpin", "headband", "flower", "feather", "beads"]


# ------------------------------------------------------------------------------------------------ peoples

def feature(kind: str) -> Grid:
    g = Grid()
    if kind == "fox_ears":
        g.put(6, 0, ["hj....", "hhj...", "hphj..", "hpphj.", "hhhhhj"], mirror=True)
    elif kind == "jackal_ears":
        g.put(6, -1, ["j.....", "hj....", "hhj...", "hphj..", "hpphj.", "hpphhj", "hhhhhh"], mirror=True)
    elif kind == "horns":
        g.put(8, 1, ["..b", ".bB", ".bB", "bB.", "bB."], mirror=True)
        g.outline("bB", "x")
    elif kind == "stone":
        g.put(7, 17, ["v.", ".v", ".v"]); g.put(22, 12, ["v", "v.", ".v"][::1])
        g.set(22, 13, "v"); g.set(23, 14, "v")
    elif kind == "veins":
        g.put(7, 17, ["v..", ".v.", ".vv"], mirror=True)
    elif kind == "scales":
        for x, y in ((7, 17), (9, 18), (8, 19), (6, 15), (10, 20), (15, 9), (16, 10), (14, 10)):
            g.set(x, y, "v"); g.set(N - 1 - x, y, "v")
    elif kind == "gills":
        g.put(13, 24, ["v", ".", "v"], mirror=True)
    elif kind == "frost":
        g.put(15, 10, ["vv", ".v"])
    return g


FEATURES = ["fox_ears", "jackal_ears", "horns", "stone", "veins", "scales", "gills", "frost"]


# ------------------------------------------------------------------------------------------------ scars and age

def scar(kind: str) -> Grid:
    g = Grid()
    if kind == "eyepatch":
        g.put(8, 13, [".xxxxx", "xxxxx.", "xxxxx.", ".xxx.."])
        for x in range(13, 28):
            y = 13 - (x - 13) // 5
            g.set(x, y, "x")
        for x in range(4, 8):
            g.set(x, 14, "x")
    elif kind == "face_scar":
        for i in range(6):
            g.set(19 + i, 15 + i, "k")
        g.set(20, 15, "p"); g.set(23, 19, "p")
    elif kind == "wrinkles":
        # crow's feet at the eye corners and lines from nose to mouth
        g.put(7, 14, ["S", ".", "S"], mirror=True)
        g.put(12, 19, ["S", "S"], mirror=True)
    elif kind == "shadows":
        g.put(9, 18, [".SS."], mirror=True)
    elif kind == "sparkle":
        g.put(9, 15, ["w"], mirror=False)
        g.set(20, 15, "w")
    return g


SCARS = ["eyepatch", "face_scar", "wrinkles", "shadows", "sparkle"]


# ------------------------------------------------------------------------------------------------ garb

def shoulders() -> Grid:
    g = Grid()
    g.fill_rows(25, [9, 6, 4, 3, 3, 2, 2], "c")
    return g


def garb(kind: str) -> Grid:
    g = shoulders()
    if kind == "wrap":
        # a crossed collar: the right panel over the left, a light lining at the neck
        for i in range(7):
            y = 25 + i
            for x in range(12 + i // 2, 14 + i // 2):
                g.set(x, y, "t")
            for x in range(19 - i // 2 - 1, 20 - i // 2 - 1 + 1):
                g.set(x, y, "t")
        for y in range(25, 28):
            for x in range(14, 18):
                g.set(x, y, "u")
    elif kind == "robe":
        g.fill_rows(24, [11, 10, 10], "t", [20, 21, 21])
        for y in range(24, 27):
            for x in range(13, 19):
                g.set(x, y, "t" if y == 24 else "u" if x in (15, 16) else "t")
        for y in range(27, 32):
            g.set(15, y, "T"); g.set(16, y, "t")
        g.set(14, 28, "g"); g.set(17, 28, "g")
    elif kind == "cloak":
        g.fill_rows(25, [9, 6, 4, 3, 3, 2, 2], "a")
        for y in range(27, 32):
            for x in range(9, 23):
                g.set(x, y, "c")
        g.put(14, 26, ["gggg", ".GG."])
    elif kind == "fur":
        g.fill_rows(24, [10, 7, 5, 5], "F", [21, 24, 26, 26])
        for x in range(5, 27, 2):
            g.set(x, 28, "F")
        for x in range(14, 18):
            g.set(x, 24, "u"); g.set(x, 25, "u")
        g.set(15, 30, "t"); g.set(16, 30, "t")
    elif kind == "sash":
        for i in range(8):
            for x in (8 + i * 2, 9 + i * 2, 10 + i * 2):
                g.set(x, 25 + i, "t")
        g.fill_rows(24, [12, 11], "u", [19, 20])
    elif kind == "drape":
        g.fill_rows(25, [9, 6, 4, 3, 3, 2, 2], "c", [15, 15, 16, 17, 18, 19, 20])
        for i in range(7):
            y = 25 + i
            for x in range(16 + i, 22 + i):
                if g.get(x, y) == "c":
                    g.set(x, y, "a")
        g.put(12, 25, ["g.g.g.g", ".a...a."])
    elif kind == "armour":
        g.fill_rows(25, [9, 6, 4, 3, 3, 2, 2], "m")
        g.fill_rows(26, [5, 3, 2], "M", [9, 9, 9])
        g.fill_rows(26, [22, 22, 22], "M", [26, 28, 29])
        for y in range(27, 32):
            for x in range(10, 22):
                g.set(x, y, "c")
        for x in range(10, 22):
            g.set(x, 27, "t")
        g.set(12, 29, "g"); g.set(19, 29, "g")
        g.fill_rows(24, [12], "d", [19])
    elif kind == "layered":
        for i in range(7):
            y = 25 + i
            for x in range(11 + i // 2, 13 + i // 2):
                g.set(x, y, "a")
            for x in range(13 + i // 2, 15 + i // 2):
                g.set(x, y, "t")
            for x in range(20 - i // 2 - 1, 21 - i // 2):
                g.set(x, y, "a")
            for x in range(18 - i // 2 - 1, 19 - i // 2):
                g.set(x, y, "t")
        for y in range(25, 27):
            for x in range(14, 18):
                g.set(x, y, "u")
    elif kind == "hide":
        for i in range(7):
            g.set(10 + i * 2, 25 + i, "a"); g.set(11 + i * 2, 25 + i, "a")
        g.put(11, 25, ["b.b.b.b.b.b"[:11]])
        g.put(12, 26, [".b...b...."])
    elif kind == "mantle":
        g.fill_rows(24, [11, 8, 6, 5, 5], "a", [20, 23, 25, 26, 26])
        for x in range(13, 19):
            g.set(x, 24, "A")
        g.put(15, 28, ["gg"])
    elif kind == "rags":
        g.set(8, 29, "C"); g.set(9, 29, "C"); g.set(8, 30, "C"); g.set(23, 28, "C")
        g.fill_rows(24, [13], "u", [18])
    elif kind == "scale_mail":
        g.fill_rows(25, [9, 6, 4, 3, 3, 2, 2], "m")
        for y in range(26, 32):
            for x in range(3 + (y % 2), 29, 2):
                if g.get(x, y) == "m":
                    g.set(x, y, "M")
        g.fill_rows(24, [12], "t", [19])
    else:
        raise ValueError(kind)
    g.shade("c", "C", right=2, bottom=False)
    g.shade("a", "A", right=2, bottom=False)
    g.shade("t", "T", right=1, bottom=False)
    g.outline("cCtTaAuUmMgGFfb", "d")
    # the bottom row runs off the frame; drop the outline there
    return g


GARBS = ["wrap", "robe", "cloak", "fur", "sash", "drape", "armour", "layered", "hide", "mantle", "rags",
         "scale_mail"]


# ------------------------------------------------------------------------------------------------ crowns

def crown(kind: str) -> Grid:
    g = Grid()
    if kind == "circlet":
        for x in range(6, 26):
            g.set(x, 7, "g")
        g.put(15, 6, ["aa"])
        g.set(15, 7, "a"); g.set(16, 7, "a")
    elif kind == "crown":
        g.fill_rows(5, [7, 7], "g", [24, 24])
        g.put(7, 2, ["g...g...", "g..ggg..", "gggggggg"], mirror=True)
        g.set(15, 2, "a"); g.set(16, 2, "a"); g.set(15, 6, "a"); g.set(16, 6, "a")
        g.shade("g", "G", right=1, bottom=False)
        g.outline("gGa", "x")
    elif kind == "guan":
        g.fill_rows(0, [11, 11, 11, 11, 10, 10], "x", [20, 20, 20, 20, 21, 21])
        for x in range(10, 22):
            g.set(x, 5, "g")
        g.put(14, 1, ["gggg"])
        g.outline("xg", "k")
    elif kind == "court_cap":
        g.fill_rows(1, [12, 11, 10, 10], "x", [19, 20, 21, 21])
        g.put(13, 0, ["xxxxxx"])
        g.put(17, 0, ["..x", ".x.", ".x."])
    elif kind == "wrap_hat":
        g.fill_rows(1, [10, 7, 6, 5, 5, 5, 6], "u")
        for y in range(2, 8):
            for x in range(5, 27):
                if g.get(x, y) == "u" and (x + y) % 4 == 0:
                    g.set(x, y, "U")
        g.put(15, 4, ["aa", "gg"])
        g.outline("uUag", "d")
    elif kind == "fur_hat":
        g.fill_rows(0, [12, 10, 10], "c", [19, 21, 21])
        g.fill_rows(3, [6, 5, 5, 5], "F")
        for x in range(5, 27, 2):
            g.set(x, 6, "f")
        g.outline("cFf", "d")
    elif kind == "jewel_band":
        for x in range(5, 27):
            g.set(x, 8, "g")
        for x in (8, 12, 19, 23):
            g.set(x, 8, "a")
        g.put(14, 5, [".gg.", "gaag", ".gg."])
    elif kind == "horn_helm":
        g.fill_rows(2, [9, 7, 6, 5, 5, 5], "m")
        g.put(2, 0, ["b...", "bb..", ".bb.", "..bb"], mirror=True)
        g.shade("m", "M", right=2, bottom=False)
        g.outline("mMb", "x")
    elif kind == "sun_crown":
        for x in range(6, 26):
            g.set(x, 7, "g")
        for x in range(7, 25, 3):
            g.set(x, 6, "g"); g.set(x, 5, "g" if x % 2 else "G")
        g.put(14, 3, [".gg.", "gaag"])
    elif kind == "tiara":
        g.put(9, 6, ["g.....", ".g.g.g", "..gggg"], mirror=True)
        g.set(15, 5, "a"); g.set(16, 5, "a")
    return g


CROWNS = ["circlet", "crown", "guan", "court_cap", "wrap_hat", "fur_hat", "jewel_band", "horn_helm", "sun_crown",
          "tiara"]


# ------------------------------------------------------------------------------------------------ write

# ------------------------------------------------------------------------------------------------ grown faces
#
# Grown people (15 and over) get their own face, eyes, brows, nose and mouth under the same names, so a child's
# features grow into the grown ones: a narrower face with a real chin and jaw, eyes with whites and lids, a nose
# bridge in shadow and quieter lips. The composer looks for "adult_<layer>" first and falls back to the child part.

ADULT_FACES = {
    "round": [9, 7, 6, 5, 5, 5, 5, 5, 5, 6, 6, 7, 8, 9, 11, 13],
    "oval": [10, 8, 7, 6, 6, 6, 6, 6, 6, 6, 7, 7, 8, 10, 11, 13],
    "square": [9, 7, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 7, 8, 9, 11],
    "heart": [9, 7, 6, 6, 6, 6, 6, 6, 6, 7, 8, 9, 10, 11, 12, 14],
    "long": [10, 8, 7, 7, 7, 7, 7, 7, 7, 7, 7, 8, 9, 10, 11, 13],
    "broad": [8, 6, 5, 4, 4, 4, 4, 4, 4, 4, 5, 5, 6, 7, 9, 11],
}


def adult_face(lefts) -> Grid:
    g = Grid()
    for y in range(21, 27):
        for x in range(14, 18):
            g.set(x, y, "S")
    g.fill_rows(FACE_TOP, lefts, "s")
    g.shade("s", "S", right=2, bottom=False)
    bottom = FACE_TOP + len(lefts) - 1
    # the jaw: a shadow along the lower edge and under the chin, so the face has a shape and not a ball
    for i, left in enumerate(lefts):
        y = FACE_TOP + i
        if y >= 19:
            g.set(left, y, "S")
    for x in range(lefts[-1], N - lefts[-1]):
        g.set(x, bottom, "S")
    # cheekbones catch a little shadow below the outer eye
    g.set(lefts[10] + 1, FACE_TOP + 10, "S")
    g.outline("sS", "k")
    return g


def adult_ears(kind: str) -> Grid:
    g = Grid()
    if kind == "none":
        return g
    top, rows = EARS[kind]
    g.put(5 - len(rows[0]) + 1, top, rows, mirror=True)
    return g


# the left eye at x 8..12, rows 13..16; the right is its mirror
ADULT_EYES = {
    # an iris two pixels tall with a catch-light, a dark upper lid and a white at the outer corner
    "round": [".lll.", "lWwEl", ".WeE.", "....."],
    "bright": ["lllll", "lWwEW", ".WeE.", "....."],
    "gentle": [".....", ".llll", "lWwE.", "l.eE."],
    "sharp": ["l....", ".llll", ".WwEl", "..eE."],
    "narrow": [".....", ".....", "lllll", ".WeE."],
    "sleepy": [".....", "lllll", ".WeE.", "....."],
    "wide": [".lll.", "lWwEl", "lWeEl", ".lll."],
    "almond": [".....", ".llll", "lWwEl", "..eE."],
    "dot": [".....", ".lll.", "..wE.", "..EE."],
    "smiling": [".....", ".....", ".lll.", "l...l"],
}

ADULT_BROWS = {
    "thin": [".jjj.", "j...."],
    "thick": ["jjjj.", ".jjjj"],
    "angled": ["jjj..", "...jj"],
    "soft": ["...jj", "jjj.."],
    "short": [".jjj.", "....."],
    "bushy": ["jjjjj", "jjjj."],
    "arched": [".jjj.", "j...j"],
}

ADULT_NOSES = {
    "dot": (16, 18, ["S", "SS"]),
    "small": (16, 17, ["S", "S", "SS"]),
    "line": (16, 15, ["S", "S", "S", "SS"]),
    "button": (14, 18, ["..S.", "S..S"]),
    "hook": (16, 15, ["S", "S", ".S", "SS"]),
    "snout": NOSES["snout"],
    "slits": NOSES["slits"],
}

ADULT_MOUTHS = {
    "smile": (14, 21, ["r..r", ".rr."]),
    "small": (15, 21, ["rr", "pp"]),
    "flat": (14, 21, ["rrrr"]),
    "frown": (14, 21, [".rr.", "r..r"]),
    "open": (14, 21, ["rRRr", ".rr."]),
    "smirk": (14, 21, ["...r", "rrr."]),
    "cat": (14, 21, ["r..r", ".rr."]),
    "grin": (13, 21, ["rXXXXr", ".rrrr."]),
    "fangs": (14, 21, ["rrrr", "X..X"]),
    "pout": (15, 21, ["rr", "pp"]),
}


def lashes() -> Grid:
    """A grown woman's lashes: a flick at the outer corner of each eye."""
    return Grid().put(7, 13, ["l", "l"], mirror=True)


def adult_parts() -> dict[str, list[dict]]:
    return {
        "adult_face": [adult_face(v).part(k) for k, v in ADULT_FACES.items()],
        "adult_ears": [adult_ears(k).part(k) for k in ["human", "pointed", "fin", "small", "none"]],
        "adult_eyes": [Grid().put(8, 13, v, mirror=True).part(k) for k, v in ADULT_EYES.items()],
        "adult_brows": [Grid().put(8, 11, v, mirror=True).part(k) for k, v in ADULT_BROWS.items()],
        "adult_nose": [Grid().put(x, y, rows).part(k) for k, (x, y, rows) in ADULT_NOSES.items()],
        "adult_mouth": [Grid().put(x, y, rows).part(k) for k, (x, y, rows) in ADULT_MOUTHS.items()],
        "adult_scar": [lashes().part("lashes")],
    }


def build() -> dict:
    parts: dict[str, list[dict]] = {
        "face": [face(v).part(k) for k, v in FACES.items()],
        "ears": [ears(k).part(k) for k in ["human", "pointed", "fin", "small", "none"]],
        "eyes": [eyes(k).part(k) for k in EYES],
        "brows": [brows(k).part(k) for k in BROWS],
        "nose": [nose(k).part(k) for k in NOSES],
        "mouth": [mouth(k).part(k) for k in MOUTHS],
        "hair_back": [],
        "hair_front": [],
        "beard": [beard(k).part(k) for k in BEARDS],
        "mark": [mark(k).part(k) for k in MARKS],
        "trinket": [trinket(k).part(k) for k in TRINKETS],
        "feature": [feature(k).part(k) for k in FEATURES],
        "scar": [scar(k).part(k) for k in SCARS],
        "garb": [garb(k).part(k) for k in GARBS],
        "crown": [crown(k).part(k) for k in CROWNS],
    }
    parts.update(adult_parts())
    for style in HAIRS:
        back, front = hair_parts(style)
        parts["hair_back"].append(back.part(style))
        parts["hair_front"].append(front.part(style))
    return parts


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--content", default="content")
    ap.add_argument("--out", default="client/assets/faces")
    args = ap.parse_args()
    styles = {}
    for pack in sorted(pathlib.Path(args.content).iterdir()):
        path = pack / "sprites" / "faces.json"
        if path.is_file():
            data = json.loads(path.read_text(encoding="utf-8"))
            for key in ("colours", "default"):
                if key in data:
                    styles.setdefault(key, {}).update(data[key])
            styles.setdefault("cultures", {}).update(data.get("cultures", {}))
    book = {"size": N, "parts": build(), **styles}
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    text = json.dumps(book, ensure_ascii=False, indent=1, sort_keys=False)
    (out / "faces.json").write_text(text + "\n", encoding="utf-8")
    print(f"wrote {out / 'faces.json'}: {sum(len(v) for v in book['parts'].values())} parts")


if __name__ == "__main__":
    main()
