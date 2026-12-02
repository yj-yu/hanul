#!/usr/bin/env python3
"""Paints one town sheet per culture: every structure of content/core/structures in the culture's materials
(content/core/townstyles: wall, roof, homes, paving, landmark, colours), seen from the high 3/4 angle of the walking
town, in three views (s: door toward the viewer, n: back, e: side; west is the mirror of e). Also the town wall
(wall, tower, gate), street and square tiles, a bridge, and props. Output: client/assets/town/<culture>.png + .json.

Piece contract (shared with the Higgsfield overrides in client/assets/town/hf/<culture>.json):
  name "<structure>:<view>", width = footprint tiles x 16 along the view, feet = the bottom row, height free.

    python3 tools/townpaint/culture.py --content content --out client/assets/town
"""
import argparse
import colorsys
import copy
import json
import math
import pathlib
import random

from PIL import Image, ImageDraw

T = 16
INK = (30, 24, 30)


# ------------------------------------------------------------------------------------------------ colour

def hexrgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def clamp(v):
    return max(0, min(255, int(round(v))))


def tone(c, k, warm=0.0):
    """Lighten (k>1) or darken (k<1) with a hue shift: shadows lean blue-violet, lights lean warm."""
    r, g, b = [v / 255 for v in c[:3]]
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    l = max(0.0, min(1.0, l * k if k < 1 else l + (1 - l) * (k - 1)))
    shift = (k - 1) * 0.04 + warm
    h = (h + (shift if k > 1 else -(1 - k) * 0.06)) % 1.0
    if k < 1:
        s = min(1.0, s * (1 + (1 - k) * 0.25))
    r, g, b = colorsys.hls_to_rgb(h, l, s)
    return (clamp(r * 255), clamp(g * 255), clamp(b * 255))


def mix(a, b, t):
    return tuple(clamp(a[i] + (b[i] - a[i]) * t) for i in range(3))


class Ramp:
    def __init__(self, base):
        self.base = base
        self.d2 = tone(base, 0.45)
        self.d1 = tone(base, 0.72)
        self.l1 = tone(base, 1.18)
        self.l2 = tone(base, 1.36)
        self.ink = mix(tone(base, 0.28), INK, 0.5)


# ------------------------------------------------------------------------------------------------ canvas

class Canvas:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        self.px = self.im.load()
        self.d = ImageDraw.Draw(self.im)
        self.lights = []
        self.door = None
        self.smoke = []
        self.ridge = 0

    def put(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[x, y] = tuple(c[:3]) + (255,)

    def get(self, x, y):
        if 0 <= x < self.w and 0 <= y < self.h:
            return self.px[x, y]
        return (0, 0, 0, 0)

    def rect(self, x, y, w, h, c, ink=None):
        if w <= 0 or h <= 0:
            return
        self.d.rectangle([x, y, x + w - 1, y + h - 1], fill=tuple(c) + (255,), outline=(tuple(ink) + (255,)) if ink else None)

    def hline(self, x0, x1, y, c):
        for x in range(x0, x1 + 1):
            self.put(x, y, c)

    def vline(self, x, y0, y1, c):
        for y in range(y0, y1 + 1):
            self.put(x, y, c)

    def poly(self, pts, c, ink=None):
        self.d.polygon(pts, fill=tuple(c) + (255,), outline=(tuple(ink) + (255,)) if ink else None)

    def ellipse(self, x0, y0, x1, y1, c, ink=None):
        self.d.ellipse([x0, y0, x1, y1], fill=tuple(c) + (255,), outline=(tuple(ink) + (255,)) if ink else None)

    def outline(self, ink):
        """A one-pixel dark edge round everything painted, inside the shape, so pieces read on any ground."""
        a = self.im.split()[3].load()
        edge = []
        for y in range(self.h):
            for x in range(self.w):
                if a[x, y] == 0:
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nx, ny = x + dx, y + dy
                    if not (0 <= nx < self.w and 0 <= ny < self.h) or a[nx, ny] == 0:
                        edge.append((x, y))
                        break
        for x, y in edge:
            self.put(x, y, ink)

    def mirror(self):
        c = Canvas(self.w, self.h)
        c.im = self.im.transpose(Image.FLIP_LEFT_RIGHT)
        c.px = c.im.load()
        c.d = ImageDraw.Draw(c.im)
        return c


# ------------------------------------------------------------------------------------------------ style

class Style:
    def __init__(self, data, culture):
        self.key = data["culture"].split("/")[-1]
        self.layout = data["layout"]
        self.wallkind = data["wall"]
        self.roofkind = data["roof"]
        self.dwelling = data["dwelling"]
        self.street = data["street"]
        self.landmark = data["landmark"]
        col = data["colors"]
        self.wall = Ramp(hexrgb(col["wall"]))
        self.roof = Ramp(hexrgb(col["roof"]))
        self.trim = Ramp(hexrgb(col["trim"]))
        self.accent = Ramp(hexrgb(col["accent"]))
        pal = culture.get("palette", {})
        self.dark = hexrgb(pal.get("dark", "#2a2430"))
        self.ink = mix(self.dark, INK, 0.55)
        self.trees = data.get("trees", ["oak"])
        self.seed = sum(ord(ch) for ch in self.key)
        stone = {"brick": (176, 92, 70), "mud": (196, 150, 104), "rock": (120, 114, 104), "lava": (70, 62, 66), "coral": (226, 150, 140), "snow": (220, 230, 238)}
        self.stone = Ramp(stone.get(self.wallkind, (150, 146, 136)))
        self.wood = Ramp((122, 84, 56) if self.key not in ("black_sails",) else (92, 70, 52))
        self.asian = self.roofkind == "curved_tile"


# ------------------------------------------------------------------------------------------------ materials

def fill_wall(cv, st, x, y, w, h, kind, rnd, wallramp=None):
    """A front wall face in the culture's material."""
    r = wallramp or st.wall
    if kind in ("plaster", "house", "timber", "hanok"):
        cv.rect(x, y, w, h, r.base)
        cv.hline(x, x + w - 1, y, r.d1)
        cv.hline(x, x + w - 1, y + 1, r.d1)
        for _ in range(w * h // 40):
            cv.put(x + rnd.randrange(w), y + 2 + rnd.randrange(max(1, h - 2)), r.l1)
        if kind == "timber":
            for px in range(x, x + w, 7):
                cv.vline(px, y, y + h - 1, st.wood.d1)
            cv.hline(x, x + w - 1, y + h // 2, st.wood.d1)
            for px in range(x, x + w - 7, 14):
                for i in range(min(7, h // 2)):
                    cv.put(px + i, y + h // 2 - i, st.wood.d1)
        else:
            for px in range(x, x + w, 8 if w > 20 else 6):
                cv.vline(px, y, y + h - 1, st.trim.d1 if st.asian else st.wood.base)
                cv.vline(px + 1, y + 2, y + h - 1, st.trim.base if st.asian else st.wood.l1)
            cv.rect(x, y + h - 3, w, 3, st.stone.base)
            cv.hline(x, x + w - 1, y + h - 3, st.stone.l1)
    elif kind in ("brick",):
        cv.rect(x, y, w, h, r.base)
        for row, py in enumerate(range(y + 1, y + h, 3)):
            cv.hline(x, x + w - 1, py, r.d1)
            for px in range(x + (row % 2) * 3, x + w, 6):
                cv.vline(px, py - 2, py - 1, r.d1)
    elif kind in ("stone", "rock", "lava"):
        cv.rect(x, y, w, h, r.base)
        py = y
        while py < y + h:
            bh = 3 + rnd.randrange(2)
            px = x - rnd.randrange(4)
            while px < x + w:
                bw = 4 + rnd.randrange(5)
                cv.hline(max(x, px), min(x + w - 1, px + bw - 1), py, r.l1)
                cv.vline(px + bw - 1, py, min(y + h - 1, py + bh - 1), r.d1)
                px += bw
            cv.hline(x, x + w - 1, min(y + h - 1, py + bh - 1), r.d1)
            py += bh
    elif kind in ("mud", "coral", "snow"):
        cv.rect(x, y, w, h, r.base)
        for _ in range(w * h // 18):
            cv.put(x + rnd.randrange(w), y + rnd.randrange(h), r.d1 if rnd.random() < 0.5 else r.l1)
        cv.hline(x, x + w - 1, y, r.l1)
        if kind == "coral":
            for _ in range(w * h // 50):
                cx, cy = x + rnd.randrange(w), y + rnd.randrange(h)
                cv.put(cx, cy, r.d2)
    elif kind == "limewashed_coral":
        wash = (167, 140, 119)
        cv.rect(x, y, w, h, wash)
        cv.rect(x, y + h - 5, w, 5, (157, 133, 116))
        for _ in range(w * h // 62):
            left = rnd.randrange(max(1, w - 3))
            line = y + rnd.randrange(h)
            end = min(x + w - 1, x + left + rnd.randrange(1, 4))
            cv.hline(x + left, end, line, rnd.choice(((173, 146, 125), (161, 134, 115))))
        for _ in range(w * h // 37):
            cv.put(x + rnd.randrange(w), y + rnd.randrange(h),
                   rnd.choice(((145, 123, 106), (179, 153, 134), (158, 131, 110))))
    elif kind in ("wood", "palisade", "wreck", "cabin"):
        wood = st.wood if kind != "wreck" else Ramp((96, 76, 58))
        cv.rect(x, y, w, h, wood.base)
        if kind == "cabin":
            for py in range(y, y + h, 3):
                cv.hline(x, x + w - 1, py, wood.d1)
                cv.hline(x, x + w - 1, py + 1, wood.l1)
        else:
            for px in range(x, x + w, 3):
                cv.vline(px, y, y + h - 1, wood.d1)
                if rnd.random() < 0.3:
                    cv.vline(px + 1, y + rnd.randrange(h), y + h - 1, wood.l1)
    elif kind in ("reed", "thorn", "hedge"):
        base = {"reed": (196, 172, 110), "thorn": (120, 96, 60), "hedge": (78, 120, 60)}[kind]
        rr = Ramp(base)
        cv.rect(x, y, w, h, rr.base)
        for px in range(x, x + w, 2):
            cv.vline(px, y + rnd.randrange(2), y + h - 1, rr.d1)
        cv.hline(x, x + w - 1, y + h // 2, rr.d2)
    else:
        cv.rect(x, y, w, h, r.base)


def house_wall_kind(st):
    return {
        "plaster": "plaster", "stone": "timber" if st.roofkind == "slate" else "plaster", "brick": "brick", "mud": "mud",
        "rock": "stone", "lava": "stone", "coral": "coral", "reed": "reed", "palisade": "cabin", "wreck": "wreck",
        "snow": "wood", "wagon": "wood", "thorn": "mud", "hedge": "wood",
    }.get(st.wallkind, "plaster")


def roof_texture(cv, st, kind, x0, x1, y, rr, rnd, row):
    """One row of roof surface between x0 and x1 at height y, row counted down from the ridge."""
    for x in range(x0, x1 + 1):
        c = rr.base
        if kind == "curved_tile":
            c = rr.d1 if (x - x0) % 3 == 0 else (rr.l1 if (x - x0) % 3 == 1 and row % 2 == 0 else rr.base)
        elif kind == "slate":
            c = rr.d1 if row % 3 == 2 or ((x + (row // 3) * 2) % 4 == 0 and row % 3 == 1) else rr.base
        elif kind in ("thatch", "reed", "palm", "leaf"):
            c = rr.d1 if rnd.random() < 0.28 else (rr.l1 if rnd.random() < 0.18 else rr.base)
            if row % 4 == 3:
                c = rr.d1
        elif kind == "turf":
            c = rr.l1 if rnd.random() < 0.25 else rr.base
            if rnd.random() < 0.05:
                c = (230, 220, 120)
        elif kind == "sail":
            c = rr.d1 if (x - x0) % 9 == 0 or row % 6 == 5 else rr.base
            if rnd.random() < 0.03:
                c = rr.d2
        elif kind in ("felt", "hide"):
            c = rr.d1 if row % 5 == 4 else rr.base
        elif kind == "shell":
            if st.key == "haein_tidecourt":
                rib = (x - x0 + row // 4 * 3) % 8
                c = mix(rr.base, rr.d1, .39) if rib == 0 else mix(rr.base, rr.l1, .46) if row % 4 == 0 else rr.base
            else:
                c = rr.l1 if (x + row) % 4 == 0 else rr.base
        elif kind == "flat":
            c = rr.l1 if row == 0 else rr.base
        cv.put(x, y, c)


def roof_gable(cv, st, x0, x1, top, eave, rnd, kind=None, rr=None, hip=True, curl=None):
    """A pitched roof seen from the front and above: a thin back slope above the ridge, the front slope below it,
    eaves overhanging the walls and, for curved tile, corners swept up."""
    kind = kind or st.roofkind
    rr = rr or st.roof
    curl = st.asian if curl is None else curl
    depth = eave - top
    ridge = top + max(2, depth // 4)
    inset = max(1, (ridge - top)) if not hip else min(5, max(2, (eave - ridge) // 3))
    # back slope (lighter, faces the sky)
    for y in range(top, ridge):
        k = y - top
        a = x0 + inset + (ridge - y) // 2
        b = x1 - inset - (ridge - y) // 2
        for x in range(a, b + 1):
            cv.put(x, y, rr.l1 if (x - a) % 3 else rr.base)
    # ridge line
    cv.hline(x0 + inset, x1 - inset, ridge, rr.d2)
    cv.hline(x0 + inset, x1 - inset, ridge - 1, rr.l2)
    # front slope widening to the eave
    for y in range(ridge + 1, eave + 1):
        t = (y - ridge) / max(1, eave - ridge)
        a = int(x0 + inset * (1 - t))
        b = int(x1 - inset * (1 - t))
        roof_texture(cv, st, kind, a, b, y, rr, rnd, y - ridge)
        if t > 0.75:
            for x in range(a, b + 1):
                cv.put(x, y, tone(cv.get(x, y), 0.88))
    # eave edge: dark drip line and lighter fascia
    cv.hline(x0, x1, eave, rr.d2)
    cv.hline(x0 + 1, x1 - 1, eave - 1, rr.d1)
    if curl:
        for i in range(1, 4):
            cv.put(x0 - i + 1, eave - i, rr.d2)
            cv.put(x1 + i - 1, eave - i, rr.d2)
            cv.put(x0 - i + 2, eave - i, rr.base)
            cv.put(x1 + i - 2, eave - i, rr.base)
        # ridge ends lift too
        cv.put(x0 + inset - 1, ridge - 2, rr.d2)
        cv.put(x1 - inset + 1, ridge - 2, rr.d2)
        cv.put(x0 + inset - 2, ridge - 3, rr.d2)
        cv.put(x1 - inset + 2, ridge - 3, rr.d2)


def roof_dome(cv, st, x0, x1, base_y, height, rr=None):
    rr = rr or st.roof
    cx = (x0 + x1) / 2
    rx = (x1 - x0) / 2
    for x in range(x0, x1 + 1):
        dx = (x - cx) / max(1, rx)
        hh = int(height * math.sqrt(max(0, 1 - dx * dx)))
        for y in range(base_y - hh, base_y + 1):
            lit = dx < -0.2 and y < base_y - hh * 0.4
            c = rr.l2 if lit else (rr.d1 if dx > 0.45 else rr.base)
            cv.put(x, y, c)
    top = base_y - height
    cv.vline(int(cx), top - 4, top, st.trim.base)
    cv.put(int(cx), top - 5, st.accent.l1)


def roof_cone(cv, st, cx, apex, base_y, half, rr=None, kind=None):
    rr = rr or st.roof
    kind = kind or st.roofkind
    rnd = random.Random(cx * 7 + apex)
    for y in range(apex, base_y + 1):
        t = (y - apex) / max(1, base_y - apex)
        hw = int(half * t + 1)
        for x in range(cx - hw, cx + hw + 1):
            c = rr.base
            if x > cx + hw * 0.45:
                c = rr.d1
            elif x < cx - hw * 0.4:
                c = rr.l1
            if kind in ("thatch", "reed", "leaf", "palm") and rnd.random() < 0.2:
                c = rr.d1
            if kind in ("felt", "hide") and (x - cx) % 5 == 0:
                c = rr.d1
            if kind == "shell" and st.key == "haein_tidecourt":
                rib = ((x - cx) * 14 // hw) % 5
                if rib == 0:
                    c = mix(c, rr.d1, .38)
                elif (y - apex) % 4 == 0:
                    c = mix(c, rr.l1, .43)
            cv.put(x, y, c)
    cv.hline(cx - half - 1, cx + half + 1, base_y, rr.d2)


def door_at(cv, st, x, y, w=6, h=9, color=None, arch=False):
    wood = color or (st.trim.d1 if st.asian else st.wood.d1)
    cv.rect(x - 1, y - 1, w + 2, h + 1, st.wood.d2 if not st.asian else st.trim.d2)
    cv.rect(x, y, w, h, wood)
    cv.vline(x + w // 2, y + 1, y + h - 1, tone(wood, 0.7))
    if arch:
        cv.put(x, y, cv.get(x - 1, y - 2) if False else st.wall.base)
        cv.put(x + w - 1, y, st.wall.base)
    cv.put(x + w - 2, y + h // 2, (230, 200, 120))
    cv.door = x + w // 2


def window_at(cv, st, x, y, w=5, h=5, lit=True):
    if st.asian:
        cv.rect(x, y, w, h, (236, 224, 190), st.trim.d1)
        cv.vline(x + w // 2, y + 1, y + h - 2, (170, 140, 100))
        cv.hline(x + 1, x + w - 2, y + h // 2, (170, 140, 100))
    elif st.roofkind in ("dome", "flat"):
        cv.rect(x, y + 1, w, h - 1, (50, 42, 56))
        cv.hline(x + 1, x + w - 2, y, (50, 42, 56))
        cv.put(x + 1, y + 2, st.accent.l1)
    else:
        cv.rect(x, y, w, h, (70, 90, 120), st.wood.d1)
        cv.put(x + 1, y + 1, (170, 200, 230))
        cv.vline(x + w // 2, y + 1, y + h - 2, st.wood.d1)
    if lit:
        cv.lights.append((x + w // 2, y + h // 2, 1))


def lantern_at(cv, st, x, y, color=None):
    c = color or ((220, 70, 50) if st.asian else st.accent.base)
    cv.vline(x + 1, y - 2, y, st.ink)
    cv.rect(x, y + 1, 3, 4, c)
    cv.put(x + 1, y + 2, (255, 210, 140))
    cv.lights.append((x + 1, y + 3, 2))


def awning(cv, st, x, y, w, h, colors=None):
    a, b = colors or (st.accent.base, (238, 230, 214))
    for i in range(w):
        c = a if (i // 3) % 2 == 0 else b
        for j in range(h):
            cv.put(x + i, y + j, tone(c, 0.85) if j == h - 1 else c)
    for i in range(0, w, 3):
        cv.put(x + i, y + h, a)


# ------------------------------------------------------------------------------------------------ building bodies

def box(cv, st, rnd, fw, fd, storeys=1, view="s", wallkind=None, roof_rise=None, base=2, door=True, windows=True, roofkind=None):
    """A walled building on its footprint with a pitched roof (or a flat roof or dome for those cultures).
    Returns (x0, x1, wall_top, ground) of the front wall for details."""
    W, H = cv.w, cv.h
    ground = H - 1
    storey = 13
    wall_h = storey * storeys - (1 if storeys > 1 else 0)
    wall_top = ground - base - wall_h
    x0, x1 = 2, W - 3
    kind = wallkind or house_wall_kind(st)
    roofkind = roofkind or st.roofkind
    # plinth
    if base:
        cv.rect(x0 - 1, ground - base + 1, x1 - x0 + 3, base, st.stone.d1)
        cv.hline(x0 - 1, x1 + 1, ground - base + 1, st.stone.l1)
    fill_wall(cv, st, x0, wall_top, x1 - x0 + 1, wall_h, kind, rnd)
    # storey band
    for s in range(1, storeys):
        y = wall_top + s * storey - 1
        cv.hline(x0, x1, y, st.wood.d1)
        cv.hline(x0 - 1, x1 + 1, y - 1, st.roof.d1)
    if roofkind == "flat":
        depth = int(fd * T * 0.62)
        top = wall_top - depth
        cv.ridge = top + 4
        cv.rect(x0 - 1, top, x1 - x0 + 3, depth + 1, st.wall.l1)
        for y in range(top + 2, wall_top - 1):
            for x in range(x0 + 1, x1):
                if rnd.random() < 0.05:
                    cv.put(x, y, st.wall.base)
        cv.hline(x0 - 1, x1 + 1, top, st.wall.d1)
        cv.hline(x0 - 1, x1 + 1, wall_top, st.wall.d2)
        cv.hline(x0 - 1, x1 + 1, wall_top - 1, st.wall.d1)
        # crenellated parapet and a few roof things
        for x in range(x0 - 1, x1 + 2, 3):
            cv.rect(x, top - 2, 2, 2, st.wall.l1)
        if fd >= 2:
            cv.rect(x0 + 3, top + 3, 4, 3, st.trim.base)
        return x0, x1, wall_top, ground
    if roofkind == "dome":
        depth = int(fd * T * 0.55)
        top = wall_top - depth
        cv.ridge = top + 4
        cv.rect(x0 - 1, top + 2, x1 - x0 + 3, depth - 1, st.wall.l1)
        cv.hline(x0 - 1, x1 + 1, wall_top, st.wall.d2)
        cv.hline(x0 - 1, x1 + 1, top + 2, st.wall.d1)
        r = min((x1 - x0) // 3, 9)
        cx = (x0 + x1) // 2
        roof_dome(cv, st, cx - r, cx + r, top + depth // 2 + 2, r + 2)
        return x0, x1, wall_top, ground
    rise = roof_rise if roof_rise is not None else int(fd * T * 0.55) + 5
    cv.ridge = max(0, wall_top - rise) + max(2, rise // 4)
    top = wall_top - rise
    roof_gable(cv, st, x0 - 2, x1 + 2, max(0, top), wall_top + 1, rnd, kind=roofkind)
    return x0, x1, wall_top, ground


def front_details(cv, st, rnd, x0, x1, wall_top, ground, storeys=1, door_w=6, view="s", lit=True):
    w = x1 - x0 + 1
    if view == "s":
        dx = (x0 + x1) // 2 - door_w // 2
        door_at(cv, st, dx, ground - 2 - 9, door_w, 9)
        for s in range(storeys):
            wy = wall_top + 3 + s * 13
            if s == storeys - 1 or s > 0:
                pass
            spots = [x0 + 3, x1 - 7] if w >= 24 else ([x0 + 2] if w >= 14 else [])
            if s > 0 and w >= 24:
                spots = list(range(x0 + 3, x1 - 5, 9))
            for sx in spots:
                if s == 0 and abs(sx + 2 - (dx + door_w // 2)) < door_w:
                    continue
                window_at(cv, st, sx, wy, lit=lit)
    elif view == "n":
        for s in range(storeys):
            wy = wall_top + 3 + s * 13
            for sx in range(x0 + 4, x1 - 5, 12):
                window_at(cv, st, sx, wy, lit=False)
    else:
        for s in range(storeys):
            wy = wall_top + 3 + s * 13
            if w >= 14:
                window_at(cv, st, (x0 + x1) // 2 - 2, wy, lit=lit and s == 0)


# ------------------------------------------------------------------------------------------------ dwellings

def dwelling(cv, st, rnd, fw, fd, view, storeys=1, shape="house"):
    kind = st.dwelling
    W, H = cv.w, cv.h
    ground = H - 1
    if kind == "tent" and storeys == 1 and shape in ("house",):
        cx = W // 2
        if st.roofkind == "hide":
            # a hide tent: poles crossing over a cone
            half = W // 2 - 3
            apex = ground - int(half * 1.5) - fd * 3
            roof_cone(cv, st, cx, apex, ground - 1, half)
            for dx in (-2, 0, 2):
                cv.vline(cx + dx, apex - 4, apex + 1, st.wood.d1)
            if view == "s":
                cv.poly([(cx - 3, ground - 1), (cx, ground - 9), (cx + 3, ground - 1)], st.roof.d2)
                cv.door = cx
            return
        # a felt round tent: drum wall and a low cone with a smoke ring
        half = W // 2 - 2
        wall_h = 9
        wall_top = ground - wall_h
        cv.ellipse(2, wall_top - 2, W - 3, ground + 1, st.wall.base)
        for y in range(wall_top, ground):
            cv.put(2, y, st.wall.d1)
            cv.put(W - 3, y, st.wall.d1)
        for x in range(3, W - 3, 4):
            cv.vline(x, wall_top + 1, ground - 2, st.wall.d1 if x % 8 else st.trim.base)
        cv.hline(2, W - 3, wall_top + 3, st.trim.base)
        apex = wall_top - 6 - fd * 2
        roof_cone(cv, st, cx, apex, wall_top, half, kind="felt")
        cv.ellipse(cx - 2, apex - 1, cx + 2, apex + 1, st.roof.d1)
        if view == "s":
            cv.rect(cx - 3, ground - 8, 6, 7, st.trim.base)
            cv.rect(cx - 2, ground - 7, 4, 6, st.accent.base)
            cv.door = cx
        return
    if kind == "round_hut" and shape in ("house",):
        cx = W // 2
        wall_h = 10 if storeys == 1 else 18
        wall_top = ground - wall_h
        half = W // 2 - 2
        kind_w = {"mud": "mud", "coral": "coral", "lava": "stone", "hedge": "wood", "thorn": "mud"}.get(st.wallkind, "mud")
        fill_wall(cv, st, 3, wall_top, W - 6, wall_h, kind_w, rnd)
        for y in range(wall_top, ground):
            cv.put(3, y, st.wall.d1)
            cv.put(W - 4, y, st.wall.d2)
        cv.ellipse(3, ground - 3, W - 4, ground, st.wall.d1)
        cv.rect(4, ground - 4, W - 8, 3, st.wall.base)
        apex = wall_top - 6 - fd * 4
        roof_cone(cv, st, cx, apex, wall_top + 2, half + 2)
        if st.key == "byeotnuri":
            cv.rect(cx - 1, apex - 3, 3, 3, (220, 170, 60))
        if view == "s":
            cv.rect(cx - 3, ground - 9, 6, 8, st.wall.d2)
            cv.door = cx
        return
    if kind == "mound" and shape in ("house",):
        cx = W // 2
        half = W // 2 - 2
        top = ground - 6 - fd * 4
        for x in range(2, W - 2):
            dx = (x - cx) / half
            hh = int((ground - top) * math.sqrt(max(0, 1 - dx * dx)))
            for y in range(ground - hh, ground):
                c = st.wall.l1 if dx < -0.3 else (st.wall.d1 if dx > 0.4 else st.wall.base)
                if rnd.random() < 0.08:
                    c = st.wall.d1
                cv.put(x, y, c)
        if view == "s":
            cv.rect(cx - 3, ground - 8, 7, 8, (40, 30, 30))
            awning(cv, st, cx - 5, ground - 11, 11, 3, (st.roof.base, st.roof.d1))
            cv.door = cx
        return
    if kind == "stilt":
        # a house on poles over the water's edge, with a ladder
        legs = 6
        sub = Canvas(W, H - legs)
        x0, x1, wall_top, g = box(sub, st, rnd, fw, fd, storeys, view, base=0)
        front_details(sub, st, rnd, x0, x1, wall_top, g + 2, storeys, view=view)
        cv.im.alpha_composite(sub.im, (0, 0))
        cv.lights += sub.lights
        for x in range(x0 + 1, x1, 6):
            cv.vline(x, H - legs - 1, H - 1, st.wood.d1)
        cv.hline(x0 - 1, x1 + 1, H - legs - 1, st.wood.base)
        if view == "s":
            cx = (x0 + x1) // 2
            for y in range(H - legs, H, 2):
                cv.hline(cx - 2, cx + 2, y, st.wood.l1)
            cv.door = cx
        return
    if kind == "longhouse":
        x0, x1 = 2, W - 3
        wall_h = 8
        wall_top = ground - wall_h
        fill_wall(cv, st, x0, wall_top, x1 - x0 + 1, wall_h, "cabin", rnd)
        rise = int(fd * T * 0.7) + 8
        roof_gable(cv, st, x0 - 2, x1 + 2, wall_top - rise, wall_top + 2, rnd, kind="turf", hip=False, curl=False)
        # carved beast heads at the gable ends
        cv.put(x0 - 1, wall_top - rise + 1, st.wood.d1)
        cv.put(x1 + 1, wall_top - rise + 1, st.wood.d1)
        if view == "s":
            door_at(cv, st, (x0 + x1) // 2 - 3, ground - 9, 6, 8)
        return
    wk = "cabin" if kind == "cabin" else ("timber" if kind == "timber" else None)
    x0, x1, wall_top, g = box(cv, st, rnd, fw, fd, storeys, view, wallkind=wk)
    front_details(cv, st, rnd, x0, x1, wall_top, g, storeys, view=view)
    if kind == "timber" and view != "n" and fw >= 3:
        # a chimney
        cv.rect(x1 - 6, cv.ridge - 2, 4, 8, st.stone.base)
        cv.smoke.append((x1 - 4, cv.ridge - 3))


# ------------------------------------------------------------------------------------------------ structures

def size_for(fw, fd, view, rise):
    if view == "e":
        fw, fd = fd, fw
    return fw * T, fd * T + rise


def paint_structure(st, sdef, view):
    shape = sdef["shape"]
    fw, fd = sdef["width"], sdef["depth"]
    storeys = sdef.get("storeys", 1)
    if view == "e":
        fw, fd = fd, fw
    rise = {
        "tower": 46 + storeys * 6, "lookout": 52, "landmark": 60, "palace": 34, "temple": 30, "hall": 24, "tavern": 14,
        "townhouse": 14, "mansion": 18, "library": 16, "tree": 22, "statue": 14, "well": 8, "garden": 6, "pond": 2,
        "field": 2, "yard": 10, "stall": 10, "market": 12, "dock": 8, "pavilion": 14, "shrine": 12,
    }.get(shape, 8)
    W, H = fw * T, fd * T + rise + 90
    cv = Canvas(W, H)
    rnd = random.Random(f"{st.key}:{sdef['id']}:{view}")
    fn = PAINTERS.get(shape, paint_house)
    fn(cv, st, rnd, sdef, fw, fd, view, storeys)
    if shape not in ("field", "pond", "garden", "yard"):
        cv.outline(st.ink)
    return crop_top(cv)


def crop_top(cv):
    """Drop the empty rows above the painting; the feet stay on the bottom row."""
    bbox = cv.im.getbbox()
    top = max(0, (bbox[1] if bbox else cv.h - 1) - 1)
    if top == 0:
        return cv
    out = Canvas(cv.w, cv.h - top)
    out.im = cv.im.crop((0, top, cv.w, cv.h))
    out.px = out.im.load()
    out.d = ImageDraw.Draw(out.im)
    out.lights = [(x, y - top, k) for x, y, k in cv.lights]
    out.smoke = [(x, y - top) for x, y in cv.smoke]
    out.door = cv.door
    return out


def paint_house(cv, st, rnd, sdef, fw, fd, view, storeys):
    dwelling(cv, st, rnd, fw, fd, view, storeys, "house")


def paint_townhouse(cv, st, rnd, sdef, fw, fd, view, storeys):
    if st.dwelling in ("tent", "round_hut", "mound"):
        dwelling(cv, st, rnd, fw, fd, view, 1, "house")
        return
    x0, x1, wall_top, g = box(cv, st, rnd, fw, fd, 2, view)
    front_details(cv, st, rnd, x0, x1, wall_top, g, 2, view=view)
    if view == "s":
        # a balcony rail on the upper floor
        y = wall_top + 12
        cv.hline(x0 + 1, x1 - 1, y, st.wood.d1)
        for x in range(x0 + 1, x1, 2):
            cv.put(x, y - 1, st.wood.base)


def paint_mansion(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    # the compound wall in front with a gate, the hall behind it
    hall = Canvas(W - 8, H - 10)
    x0, x1, wt, g = box(hall, st, rnd, fw - 1, fd - 1, 1 if st.asian else 2, view)
    front_details(hall, st, rnd, x0, x1, wt, g, 1 if st.asian else 2, view="n" if view == "n" else "s")
    cv.im.alpha_composite(hall.im, (4, 0))
    cv.lights += [(x + 4, y, k) for x, y, k in hall.lights]
    wy = ground - 9
    fill_wall(cv, st, 1, wy, W - 2, 8, "plaster" if st.asian else house_wall_kind(st), rnd)
    cv.hline(0, W - 1, wy - 1, st.roof.d1)
    cv.hline(0, W - 1, wy - 2, st.roof.base)
    if view == "s":
        cx = W // 2
        cv.rect(cx - 5, wy - 4, 10, 3, st.roof.base)
        door_at(cv, st, cx - 3, ground - 8, 6, 7, st.trim.base)
        lantern_at(cv, st, cx - 8, wy - 1)
        lantern_at(cv, st, cx + 6, wy - 1)
    # garden tree peeking over the wall
    tree(cv, st, rnd, W - 8, wy - 1, small=True)


def paint_shop(cv, st, rnd, sdef, fw, fd, view, storeys):
    if st.dwelling in ("tent", "round_hut", "mound") and view == "s":
        dwelling(cv, st, rnd, fw, fd, view, 1, "house")
        awning(cv, st, 2, cv.h - 15, cv.w - 4, 3)
        goods(cv, st, rnd, 4, cv.h - 5, cv.w - 8)
        return
    x0, x1, wall_top, g = box(cv, st, rnd, fw, fd, storeys, view)
    if view == "s":
        # open shopfront: counter, goods, an awning and a hanging sign
        cv.rect(x0 + 2, wall_top + 4, x1 - x0 - 3, g - wall_top - 6, (54, 42, 46))
        goods(cv, st, rnd, x0 + 3, g - 4, x1 - x0 - 6)
        cv.rect(x0 + 2, g - 4, x1 - x0 - 3, 3, st.wood.base)
        awning(cv, st, x0 - 1, wall_top + 1, x1 - x0 + 3, 3)
        cv.rect(x1 - 3, wall_top + 5, 4, 7, (236, 220, 180), st.wood.d1)
        cv.lights.append(((x0 + x1) // 2, wall_top + 8, 2))
        cv.door = (x0 + x1) // 2
        if sdef["id"].endswith("tea_house"):
            cv.rect(x0 + 1, g - 9, 3, 3, (120, 160, 90))
    else:
        front_details(cv, st, rnd, x0, x1, wall_top, g, storeys, view=view)


def goods(cv, st, rnd, x, y, w):
    palette = [(220, 90, 60), (120, 170, 80), (230, 190, 90), (150, 110, 170), (236, 230, 210), st.accent.base]
    for i in range(0, max(1, w - 2), 4):
        c = rnd.choice(palette)
        cv.ellipse(x + i, y - 3, x + i + 3, y, c)
        cv.put(x + i + 1, y - 3, tone(c, 1.3))


def paint_stall(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    for x in (2, W - 4):
        cv.rect(x, ground - 14, 2, 14, st.wood.base)
    cv.rect(2, ground - 7, W - 4, 4, st.wood.l1)
    cv.hline(2, W - 3, ground - 3, st.wood.d1)
    goods(cv, st, rnd, 4, ground - 7, W - 8)
    colors = rnd.choice([(st.accent.base, (238, 230, 214)), (st.trim.base, (238, 230, 214)), ((200, 70, 60), (240, 220, 180)), ((70, 120, 170), (236, 230, 210))])
    awning(cv, st, 0, ground - 19, W, 5, colors)
    cv.door = W // 2


def paint_tavern(cv, st, rnd, sdef, fw, fd, view, storeys):
    if st.dwelling in ("tent",) :
        # a great feasting tent
        dwelling(cv, st, rnd, fw, fd, view, 1, "house")
        lantern_at(cv, st, 3, cv.h - 16)
        lantern_at(cv, st, cv.w - 6, cv.h - 16)
        return
    x0, x1, wall_top, g = box(cv, st, rnd, fw, fd, 2, view)
    front_details(cv, st, rnd, x0, x1, wall_top, g, 2, door_w=8, view=view)
    if view == "s":
        # gourd sign, red lanterns, a bench and a wine jar
        cx = (x0 + x1) // 2
        lantern_at(cv, st, cx - 9, g - 13)
        lantern_at(cv, st, cx + 7, g - 13)
        cv.rect(x1 - 5, wall_top + 14, 5, 7, st.accent.base, st.wood.d1)
        cv.put(x1 - 3, wall_top + 16, (250, 240, 220))
        cv.rect(x0 + 1, g - 3, 8, 2, st.wood.base)
        cv.ellipse(x1 - 8, g - 5, x1 - 4, g - 1, (150, 100, 60))
        # banner flag on a pole (酒-like sign of the inn)
        cv.vline(x0, wall_top - 8, wall_top + 6, st.wood.d1)
        cv.rect(x0 + 1, wall_top - 7, 5, 8, (240, 232, 210), st.accent.d1)
        cv.hline(x0 + 2, x0 + 4, wall_top - 4, st.accent.d1)


def paint_market(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    # an open hall on pillars with stalls under it
    top = ground - 26
    roof_h = 12
    roof_gable(cv, st, 1, W - 2, top - roof_h + 2, top + 4, rnd, hip=True)
    for x in range(4, W - 4, 12):
        cv.rect(x, top + 5, 2, ground - top - 5, st.trim.base if st.asian else st.wood.base)
    cv.rect(3, top + 5, W - 6, 2, st.wood.d1)
    for i, x in enumerate(range(5, W - 10, 12)):
        cv.rect(x + 2, ground - 7, 9, 4, st.wood.l1)
        goods(cv, st, rnd, x + 3, ground - 7, 8)
        awning(cv, st, x + 1, ground - 14, 11, 3, [(st.accent.base, (238, 230, 214)), ((200, 70, 60), (240, 220, 180)), ((70, 120, 170), (236, 230, 210))][i % 3])
    cv.lights.append((W // 2, top + 9, 2))
    cv.door = W // 2


def paint_hall(cv, st, rnd, sdef, fw, fd, view, storeys, grand=False):
    W, H = cv.w, cv.h
    ground = H - 1
    # a stone platform with steps, a pillared hall and a double roof; flags at the sides
    plat = 5 if not grand else 7
    cv.rect(1, ground - plat + 1, W - 2, plat, st.stone.base)
    cv.hline(1, W - 2, ground - plat + 1, st.stone.l1)
    for i in range(plat):
        cv.hline(1, W - 2, ground - i, st.stone.base if i % 2 else st.stone.d1)
    if view == "s":
        for i in range(plat):
            cv.hline(W // 2 - 6 - i, W // 2 + 5 + i, ground - plat + 1 + i, st.stone.l1 if i % 2 == 0 else st.stone.base)
    body = Canvas(W - 6, H - plat)
    storeys_here = 2 if grand else 1
    if st.dwelling in ("tent",) and not grand:
        dwelling(body, st, rnd, fw, fd, view, 1, "house")
    else:
        x0, x1, wt, g = box(body, st, rnd, fw, fd, storeys_here, view, base=0)
        if view == "s":
            for x in range(x0 + 2, x1 - 1, 7):
                body.rect(x, wt + 1, 2, g - wt - 1, st.trim.base)
                body.vline(x, wt + 1, g - 1, st.trim.l1)
            door_at(body, st, (x0 + x1) // 2 - 5, g - 12, 10, 12, st.trim.d1)
            # a name board under the eave
            body.rect((x0 + x1) // 2 - 6, wt + 2, 12, 4, st.wood.d2)
            body.hline((x0 + x1) // 2 - 4, (x0 + x1) // 2 + 3, wt + 3, st.accent.l1)
        else:
            front_details(body, st, rnd, x0, x1, wt, g, storeys_here, view=view)
        if st.roofkind not in ("flat", "dome"):
            # an upper roof tier
            top_w = max(12, (x1 - x0) // 2)
            cx = (x0 + x1) // 2
            ridge = body.ridge
            fill_wall(body, st, cx - top_w // 2, ridge - 4, top_w, 7, house_wall_kind(st), rnd)
            roof_gable(body, st, cx - top_w // 2 - 3, cx + top_w // 2 + 2, ridge - 16, ridge - 3, rnd)
    cv.im.alpha_composite(body.im, (3, 0))
    cv.lights += [(x + 3, y, k) for x, y, k in body.lights]
    if view == "s":
        cv.door = W // 2
        for x in (0, W - 3):
            cv.vline(x + 1, ground - plat - 22, ground - plat, st.wood.d1)
            cv.rect(x + (2 if x == 0 else -4), ground - plat - 21, 5, 9, st.accent.base, st.accent.d1)
        lantern_at(cv, st, W // 2 - 12, ground - plat - 12)
        lantern_at(cv, st, W // 2 + 10, ground - plat - 12)


def paint_palace(cv, st, rnd, sdef, fw, fd, view, storeys):
    paint_hall(cv, st, rnd, sdef, fw, fd, view, storeys, grand=True)


def paint_temple(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    rk = st.roofkind
    if rk == "slate":
        # a stone chapel with a spire and a round window
        x0, x1, wt, g = box(cv, st, rnd, fw, fd, 2, view, wallkind="stone", roof_rise=int(fd * T * 0.8) + 10)
        cx = (x0 + x1) // 2
        sp = 12
        cv.rect(cx - 5, wt - 34, 10, 34, st.stone.base)
        fill_wall(cv, st, cx - 5, wt - 34, 10, 34, "stone", rnd, st.stone)
        cv.poly([(cx - 7, wt - 34), (cx, wt - 34 - sp - 14), (cx + 7, wt - 34)], st.roof.d1)
        cv.vline(cx, wt - 34 - sp - 20, wt - 34 - sp - 14, (220, 190, 90))
        if view == "s":
            cv.ellipse(cx - 4, wt + 2, cx + 4, wt + 10, st.accent.base)
            cv.ellipse(cx - 2, wt + 4, cx + 2, wt + 8, (250, 220, 140))
            cv.lights.append((cx, wt + 6, 2))
            door_at(cv, st, cx - 4, g - 13, 8, 12, st.wood.d1)
        return
    if rk == "dome" or st.layout == "ring" and rk in ("thatch",):
        x0, x1, wt, g = box(cv, st, rnd, fw, fd, 2, view, wallkind=house_wall_kind(st), roofkind="dome")
        # a slender tower beside it
        cv.rect(x1 - 6, wt - 26, 6, 26 + (g - wt), st.wall.base)
        cv.vline(x1 - 6, wt - 26, g, st.wall.l1)
        roof_dome(cv, st, x1 - 7, x1 + 1, wt - 26, 4)
        if view == "s":
            door_at(cv, st, (x0 + x1) // 2 - 4, g - 12, 8, 11, st.trim.d1, arch=True)
            for x in range(x0 + 3, x1 - 8, 8):
                window_at(cv, st, x, wt + 4)
        return
    if rk == "flat":
        # a stepped temple tower with a golden finial
        steps = 4
        cx = W // 2
        for i in range(steps):
            hw = (W // 2 - 3) - i * (W // 10)
            y1 = ground - i * 11
            fill_wall(cv, st, cx - hw, y1 - 10, hw * 2, 10, "brick", rnd)
            cv.hline(cx - hw, cx + hw - 1, y1 - 10, st.wall.l1)
            for x in range(cx - hw + 2, cx + hw - 2, 5):
                cv.rect(x, y1 - 7, 2, 4, st.wall.d2)
        top = ground - steps * 11
        cv.poly([(cx - 4, top), (cx, top - 14), (cx + 4, top)], (222, 176, 60))
        cv.lights.append((cx, top - 4, 2))
        if view == "s":
            door_at(cv, st, cx - 4, ground - 10, 8, 9, st.trim.d1)
        return
    # a temple hall with two tiers of roof, red pillars, stairs and an incense burner
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view, base=4)
    for x in range(x0 + 2, x1 - 1, 6):
        cv.rect(x, wt + 1, 2, g - wt - 4, st.trim.base)
    cx = (x0 + x1) // 2
    tw = max(14, (x1 - x0) * 2 // 3)
    ut = cv.ridge - 16
    fill_wall(cv, st, cx - tw // 2, ut + 11, tw, 8, "plaster", rnd)
    for x in range(cx - tw // 2 + 1, cx + tw // 2, 5):
        cv.vline(x, ut + 11, ut + 18, st.trim.base)
    roof_gable(cv, st, cx - tw // 2 - 4, cx + tw // 2 + 3, ut, ut + 12, rnd)
    if view == "s":
        door_at(cv, st, cx - 4, g - 13, 8, 10, st.trim.d1)
        for i in range(4):
            cv.hline(cx - 6 - i, cx + 5 + i, g - 3 + i, st.stone.l1 if i % 2 == 0 else st.stone.base)
        cv.rect(cx - 2, g + 0, 4, 1, st.stone.d1)
        cv.lights.append((cx, g - 8, 2))
        lantern_at(cv, st, x0 + 2, g - 12, st.accent.base)
        lantern_at(cv, st, x1 - 4, g - 12, st.accent.base)


def paint_shrine(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    if st.asian or st.key in ("hanmoe",):
        # a spirit gate in front of a tiny house
        small = Canvas(W - 6, H - 6)
        x0, x1, wt, g = box(small, st, rnd, fw, fd, 1, view, base=1)
        cv.im.alpha_composite(small.im, (3, 0))
        cv.rect(2, ground - 16, 2, 16, st.trim.base)
        cv.rect(W - 4, ground - 16, 2, 16, st.trim.base)
        cv.rect(0, ground - 17, W, 2, st.trim.base)
        cv.rect(1, ground - 13, W - 2, 1, st.trim.d1)
        cv.lights.append((W // 2, ground - 8, 1))
    else:
        cv.rect(W // 2 - 6, ground - 8, 12, 8, st.stone.base)
        cv.hline(W // 2 - 6, W // 2 + 5, ground - 8, st.stone.l1)
        cv.rect(W // 2 - 3, ground - 18, 6, 10, st.stone.l1)
        cv.put(W // 2, ground - 14, st.accent.l2)
        cv.lights.append((W // 2, ground - 12, 2))
    cv.door = W // 2


def paint_school(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view)
    front_details(cv, st, rnd, x0, x1, wt, g, 1, view=view)
    if view == "s":
        cv.rect(x1 - 4, wt + 2, 4, 10, (244, 236, 214), st.wood.d1)
        cv.vline(x1 - 2, wt + 4, wt + 10, (50, 40, 50))
        cv.rect(x0 + 1, g - 4, 5, 3, st.wood.base)


def paint_library(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 2, view)
    front_details(cv, st, rnd, x0, x1, wt, g, 2, view=view)


def paint_workshop(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view)
    rise = wt - cv.ridge
    cv.rect(x1 - 7, wt - rise - 2, 5, rise - 2, st.stone.base, st.ink)
    cv.smoke.append((x1 - 5, wt - rise - 4))
    if view == "s":
        cv.rect(x0 + 2, wt + 3, (x1 - x0) // 2, g - wt - 5, (40, 32, 36))
        forge = sdef["id"].endswith("smithy")
        if forge:
            cv.rect(x0 + 4, g - 8, 7, 5, (240, 120, 40))
            cv.put(x0 + 6, g - 7, (255, 230, 120))
            cv.lights.append((x0 + 7, g - 6, 3))
            cv.rect(x1 - 9, g - 5, 6, 3, (90, 90, 100))
            cv.rect(x1 - 7, g - 2, 2, 2, (90, 90, 100))
        else:
            cv.rect(x0 + 4, g - 6, 6, 3, st.wood.l1)
            cv.lights.append((x0 + 7, g - 8, 1))
            cv.rect(x1 - 8, g - 6, 5, 5, st.wood.base, st.wood.d1)
        cv.door = (x0 + x1) // 2
    else:
        front_details(cv, st, rnd, x0, x1, wt, g, 1, view=view)


def paint_warehouse(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view, wallkind="cabin" if not st.asian else "plaster")
    if view == "s":
        cx = (x0 + x1) // 2
        cv.rect(cx - 6, g - 11, 12, 10, st.wood.d1)
        cv.vline(cx, g - 11, g - 2, st.wood.d2)
        cv.door = cx
        for i in range(3):
            cv.rect(x0 + 1 + i * 5, g - 5, 4, 4, st.wood.l1, st.wood.d1)


def paint_granary(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    # raised store on short legs against damp and rats
    sub = Canvas(W, H - 5)
    x0, x1, wt, g = box(sub, st, rnd, fw, fd, 1, view, base=0)
    cv.im.alpha_composite(sub.im, (0, 0))
    for x in range(x0 + 1, x1, 5):
        cv.vline(x, H - 6, H - 1, st.wood.d1)
    if view == "s":
        for y in range(H - 6, H, 2):
            cv.hline(W // 2 - 2, W // 2 + 2, y, st.wood.l1)
        cv.rect(W // 2 - 3, g - 9, 6, 7, st.wood.d1)
        cv.door = W // 2
        for i in range(2):
            cv.ellipse(x1 - 8 + i * 4, ground - 4, x1 - 5 + i * 4, ground, (214, 190, 120))


def paint_barracks(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view, wallkind="cabin" if st.roofkind == "slate" else None)
    front_details(cv, st, rnd, x0, x1, wt, g, 1, door_w=8, view=view)
    if view == "s":
        # banners and a spear rack
        for x in (x0 + 1, x1 - 4):
            cv.vline(x + 1, wt - 12, g - 1, st.wood.d1)
            cv.rect(x + 2 if x < x1 - 4 else x - 4, wt - 11, 5, 10, st.accent.base, st.accent.d1)
        for i in range(4):
            cv.vline(x0 + 8 + i * 2, g - 12, g - 2, st.wood.l1)
            cv.put(x0 + 8 + i * 2, g - 13, (210, 210, 220))
        cv.hline(x0 + 7, x0 + 15, g - 4, st.wood.d1)


def paint_yard(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    top = H - fd * T
    # packed earth ring with a fence, straw dummies and archery butts
    cv.rect(1, top + 2, W - 2, fd * T - 3, (176, 148, 104))
    for _ in range(W * fd):
        cv.put(rnd.randrange(2, W - 2), rnd.randrange(top + 3, ground - 1), (160, 132, 92))
    for x in range(1, W - 1, 6):
        cv.rect(x, top - 2, 2, 7, st.wood.base, st.wood.d1)
        cv.rect(x, ground - 5, 2, 6, st.wood.base, st.wood.d1)
    cv.hline(1, W - 2, top + 0, st.wood.l1)
    cv.hline(1, W - 2, ground - 3, st.wood.l1)
    if view == "s":
        gx = W // 2
        for x in range(gx - 4, gx + 4):
            cv.put(x, ground - 3, (176, 148, 104))
            cv.put(x, ground - 4, (176, 148, 104))
            cv.put(x, ground - 5, (176, 148, 104))
        cv.door = gx
    for i, x in enumerate(range(8, W - 10, 18)):
        cy = top + 6 + (i % 2) * 8
        cv.rect(x, cy, 4, 10, (206, 176, 96), st.ink)
        cv.ellipse(x, cy - 4, x + 3, cy, (206, 176, 96), st.ink)
        cv.hline(x - 3, x + 6, cy + 3, (140, 100, 60))
    tx = W - 12
    cv.ellipse(tx, top + 4, tx + 8, top + 12, (240, 236, 220), st.ink)
    cv.ellipse(tx + 2, top + 6, tx + 6, top + 10, (200, 60, 50))
    cv.put(tx + 4, top + 8, (240, 236, 220))


def paint_stable(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view, wallkind="cabin" if not st.asian else "plaster")
    if view == "s":
        for x in range(x0 + 2, x1 - 4, 10):
            cv.rect(x, wt + 3, 8, g - wt - 4, (50, 40, 40))
            cv.hline(x, x + 7, g - 6, st.wood.l1)
            # a horse's head over the half door
            cv.rect(x + 2, g - 11, 4, 4, (120, 80, 56))
            cv.put(x + 2, g - 12, (90, 60, 40))
        cv.ellipse(x1 - 6, g - 5, x1 - 1, g, (220, 196, 110))
        cv.door = (x0 + x1) // 2


def paint_tower(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    x0, x1 = 4, W - 5
    top = H - fd * T - 34
    fill_wall(cv, st, x0, top, x1 - x0 + 1, ground - top - 1, "stone" if st.wallkind in ("stone", "rock", "lava", "brick") else house_wall_kind(st), rnd, st.stone if st.wallkind in ("stone", "rock", "lava") else None)
    cv.vline(x0, top, ground, st.wall.l1)
    for y in range(top + 6, ground - 6, 10):
        cv.rect((x0 + x1) // 2 - 1, y, 3, 4, (40, 32, 40))
    light = sdef["id"].endswith("lighthouse")
    if light:
        cv.rect(x0 - 1, top - 6, x1 - x0 + 3, 6, st.wood.d1)
        cv.rect(x0 + 2, top - 5, x1 - x0 - 3, 4, (255, 200, 90))
        cv.lights.append(((x0 + x1) // 2, top - 3, 4))
        roof_gable(cv, st, x0 - 3, x1 + 3, top - 20, top - 6, rnd, hip=True)
    else:
        roof_gable(cv, st, x0 - 4, x1 + 4, top - 16, top, rnd, hip=True)
        cv.lights.append(((x0 + x1) // 2, top + 8, 1))
    if view == "s":
        door_at(cv, st, (x0 + x1) // 2 - 3, ground - 9, 6, 8)


def paint_lookout(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    # a pavilion tower of three tiers, each roof smaller
    levels = 3
    cx = W // 2
    y = ground
    for i in range(levels):
        hw = W // 2 - 3 - i * 5
        wall_h = 10
        fill_wall(cv, st, cx - hw + 2, y - wall_h, hw * 2 - 4, wall_h, house_wall_kind(st), rnd)
        for x in range(cx - hw + 3, cx + hw - 3, 5):
            cv.vline(x, y - wall_h, y - 1, st.trim.base)
        ry = y - wall_h - 12
        roof_gable(cv, st, cx - hw - 1, cx + hw, ry, y - wall_h + 1, rnd, hip=True)
        cv.lights.append((cx, y - 5, 1))
        y = ry + 4
    cv.vline(cx, y - 8, y, (220, 180, 80))
    if view == "s":
        door_at(cv, st, cx - 3, ground - 9, 6, 8, st.trim.d1)


def paint_pavilion(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    cv.rect(2, ground - 4, W - 4, 4, st.stone.base)
    cv.hline(2, W - 3, ground - 4, st.stone.l1)
    for x in (4, W - 6):
        cv.rect(x, ground - 18, 2, 14, st.trim.base)
    roof_gable(cv, st, 0, W - 1, ground - 32, ground - 17, rnd, hip=True)
    cv.rect(W // 2 - 3, ground - 7, 6, 2, st.wood.l1)


def paint_dock(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    # a boathouse at the back, planked quay in front, a crane and a moored boat
    sub = Canvas(W - 18, H - 14)
    x0, x1, wt, g = box(sub, st, rnd, max(1, fw - 1), max(1, fd - 1), 1, view, wallkind="cabin" if not st.asian else None)
    if view == "s":
        sub.rect((x0 + x1) // 2 - 5, g - 10, 10, 9, (44, 36, 40))
    cv.im.alpha_composite(sub.im, (2, 0))
    py = H - 14
    cv.rect(0, py, W, 13, st.wood.base)
    for x in range(0, W, 4):
        cv.vline(x, py, py + 12, st.wood.d1)
    cv.hline(0, W - 1, py, st.wood.l1)
    for x in (2, W - 4):
        cv.rect(x, py + 10, 2, 4, st.wood.d2)
    # crane
    cx = W - 14
    cv.vline(cx, py - 24, py, st.wood.d1)
    cv.hline(cx, cx + 10, py - 24, st.wood.d1)
    cv.vline(cx + 9, py - 23, py - 12, (60, 50, 50))
    cv.rect(cx + 7, py - 12, 5, 4, st.wood.l1, st.wood.d1)
    for i in range(3):
        cv.rect(6 + i * 6, py + 3, 5, 5, st.wood.l1, st.wood.d1)
    lantern_at(cv, st, W - 6, py - 8)
    cv.door = W // 2


def paint_den(cv, st, rnd, sdef, fw, fd, view, storeys):
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 1, view)
    if view == "s":
        cv.rect(x0 + 3, wt + 3, x1 - x0 - 5, g - wt - 4, (36, 28, 36))
        cv.rect((x0 + x1) // 2 - 3, g - 10, 6, 9, (60, 30, 40))
        cv.door = (x0 + x1) // 2
        lantern_at(cv, st, x0 + 3, wt + 2, (230, 170, 60))
        # a dice sign
        cv.rect(x1 - 5, wt + 4, 5, 5, (240, 236, 220), st.ink)
        cv.put(x1 - 3, wt + 6, (200, 40, 40))


def paint_landmark(cv, st, rnd, sdef, fw, fd, view, storeys):
    LANDMARKS.get(st.landmark, lm_pagoda)(cv, st, rnd, fw, fd, view)
    cv.door = cv.w // 2


def lm_pagoda(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    cv.rect(4, ground - 5, W - 8, 5, st.stone.base)
    cv.hline(4, W - 5, ground - 5, st.stone.l1)
    y = ground - 5
    levels = 5
    for i in range(levels):
        hw = W // 2 - 8 - i * 5
        if hw < 6:
            break
        fill_wall(cv, st, cx - hw + 3, y - 8, hw * 2 - 6, 8, "plaster", rnd)
        for x in range(cx - hw + 4, cx + hw - 4, 4):
            cv.vline(x, y - 8, y - 1, st.trim.base)
        ry = y - 8 - 10
        roof_gable(cv, st, cx - hw - 2, cx + hw + 1, ry, y - 7, rnd, hip=True)
        cv.lights.append((cx, y - 4, 1))
        y = ry + 3
    cv.vline(cx, y - 12, y, (220, 180, 80))
    for k in range(3):
        cv.put(cx - 1, y - 4 - k * 3, (220, 180, 80))
        cv.put(cx + 1, y - 4 - k * 3, (220, 180, 80))
    if view == "s":
        door_at(cv, st, cx - 4, ground - 15, 8, 10, st.trim.d1)


def lm_keep(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    # sloped stone base, then white storeys with grey roofs and gable faces
    base_h = 16
    for i in range(base_h):
        inset = 2 + (base_h - i) // 3
        for x in range(inset, W - inset):
            c = st.stone.base if (x + i * 3) % 7 else st.stone.d1
            if (i % 4) == 0:
                c = st.stone.d1
            cv.put(x, ground - i, c)
    y = ground - base_h
    for i in range(4):
        hw = W // 2 - 8 - i * 6
        if hw < 8:
            break
        fill_wall(cv, st, cx - hw, y - 9, hw * 2, 9, "plaster", rnd)
        for x in range(cx - hw + 3, cx + hw - 3, 6):
            window_at(cv, st, x, y - 7, 3, 3)
        roof_gable(cv, st, cx - hw - 3, cx + hw + 2, y - 9 - 11, y - 8, rnd, hip=True)
        # a little gable face on the roof
        cv.poly([(cx - 4, y - 12), (cx, y - 18), (cx + 4, y - 12)], st.wall.l1, st.roof.d2)
        y = y - 9 - 8
    cv.put(cx - 3, y - 2, (230, 190, 80))
    cv.put(cx + 3, y - 2, (230, 190, 80))


def lm_cathedral(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    x0, x1 = 6, W - 7
    wt = ground - 30
    fill_wall(cv, st, x0, wt, x1 - x0, 30, "stone", rnd, st.stone)
    roof_gable(cv, st, x0 - 2, x1 + 1, wt - 22, wt + 1, rnd, hip=False, curl=False)
    for tx in (x0 - 2, x1 - 8):
        fill_wall(cv, st, tx, wt - 30, 10, 60, "stone", rnd, st.stone)
        cv.poly([(tx - 1, wt - 30), (tx + 5, wt - 52), (tx + 10, wt - 30)], st.roof.d1)
        cv.vline(tx + 5, wt - 58, wt - 52, (220, 190, 90))
        cv.rect(tx + 3, wt - 24, 4, 8, (60, 80, 120))
    cv.ellipse(cx - 7, wt + 2, cx + 7, wt + 16, st.accent.base)
    for a in range(8):
        cv.put(cx + int(5 * math.cos(a * 0.785)), wt + 9 + int(5 * math.sin(a * 0.785)), (250, 220, 140))
    cv.lights.append((cx, wt + 9, 3))
    door_at(cv, st, cx - 5, ground - 13, 10, 13, st.wood.d1)


def lm_great_tent(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    half = W // 2 - 4
    wt = ground - 18
    cv.ellipse(4, wt - 4, W - 5, ground + 2, st.wall.base)
    for x in range(6, W - 6, 6):
        cv.vline(x, wt, ground - 2, st.wall.d1)
    cv.hline(4, W - 5, wt + 5, st.trim.base)
    cv.hline(4, W - 5, wt + 6, st.accent.base)
    roof_cone(cv, st, cx, wt - 34, wt, half + 2, kind="felt")
    # banner poles of horsehair round it
    for x in (6, W - 8, cx - 18, cx + 16):
        cv.vline(x, ground - 50, ground - 10, st.wood.d1)
        cv.ellipse(x - 2, ground - 54, x + 2, ground - 48, (240, 236, 220))
        cv.put(x, ground - 46, st.accent.l2)
    cv.rect(cx - 5, ground - 12, 10, 11, st.trim.base)
    cv.rect(cx - 4, ground - 11, 8, 10, st.accent.base)


def lm_fire(cv, st, rnd, fw, fd, view, stones=True):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    cy = ground - fd * 6
    for a in range(16):
        x = cx + int((W // 2 - 6) * math.cos(a * math.pi / 8))
        y = cy + int((fd * 5) * math.sin(a * math.pi / 8))
        cv.rect(x - 2, y - 5, 5, 7, st.stone.base if stones else st.wood.base, st.ink)
    cv.ellipse(cx - 10, cy - 4, cx + 10, cy + 4, (60, 40, 40))
    for i in range(14):
        h = 6 + rnd.randrange(16)
        x = cx - 7 + rnd.randrange(15)
        cv.vline(x, cy - h, cy, (240, 120 + rnd.randrange(80), 40))
    cv.vline(cx, cy - 26, cy - 6, (255, 220, 120))
    cv.lights.append((cx, cy - 8, 5))
    cv.smoke.append((cx, cy - 28))


def lm_statue(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    cv.rect(cx - 12, ground - 10, 24, 10, st.stone.base)
    cv.hline(cx - 12, cx + 11, ground - 10, st.stone.l1)
    brass = Ramp((206, 160, 70))
    cv.rect(cx - 5, ground - 44, 10, 34, brass.base)
    cv.vline(cx - 5, ground - 44, ground - 10, brass.l1)
    cv.ellipse(cx - 6, ground - 56, cx + 6, ground - 44, brass.base)
    for a in range(12):
        x = cx + int(13 * math.cos(a * math.pi / 6))
        y = ground - 50 + int(13 * math.sin(a * math.pi / 6))
        cv.put(x, y, brass.l2)
    cv.lights.append((cx, ground - 50, 4))


def lm_tree(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    bark = Ramp((110, 80, 56))
    cv.rect(cx - 6, ground - 40, 12, 40, bark.base)
    cv.vline(cx - 6, ground - 40, ground, bark.l1)
    for i in range(5):
        cv.vline(cx - 4 + i * 2, ground - 38, ground - 2, bark.d1)
    for (dx, dy, r) in ((0, -62, 26), (-18, -50, 16), (18, -50, 16), (-10, -74, 14), (12, -72, 14)):
        cv.ellipse(cx + dx - r, ground + dy - r // 1.4, cx + dx + r, ground + dy + r // 1.4, (60, 120, 70))
        cv.ellipse(cx + dx - r + 4, ground + dy - r // 1.4 + 2, cx + dx + r - 6, ground + dy + r // 2, (84, 150, 84))
    for _ in range(18):
        cv.put(cx + rnd.randrange(-28, 28), ground - 50 + rnd.randrange(-30, 14), (230, 236, 150))
    cv.lights.append((cx, ground - 30, 2))


def lm_dome(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    x0, x1 = 6, W - 7
    wt = ground - 22
    fill_wall(cv, st, x0, wt, x1 - x0, 22, house_wall_kind(st), rnd)
    for x in range(x0 + 4, x1 - 4, 8):
        window_at(cv, st, x, wt + 5)
    cv.rect(x0 - 1, wt - 6, x1 - x0 + 2, 6, st.wall.l1)
    roof_dome(cv, st, cx - 20, cx + 20, wt - 4, 26, Ramp(hexrgb("#e8e0d0")) if st.key != "karamsar" else st.trim)
    for tx in (x0, x1 - 6):
        cv.rect(tx, wt - 40, 6, 40, st.wall.base)
        roof_dome(cv, st, tx - 1, tx + 6, wt - 40, 5)
    door_at(cv, st, cx - 5, ground - 13, 10, 12, st.trim.d1, arch=True)


def lm_stones(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    glow = st.accent
    for i, x in enumerate(range(6, W - 8, 14)):
        h = 22 + (6 if abs(x - cx) < 10 else 0) + rnd.randrange(6)
        cv.rect(x, ground - h, 8, h, st.stone.base)
        cv.vline(x, ground - h, ground, st.stone.l1)
        for k in range(3):
            cv.put(x + 3, ground - h + 5 + k * 5, glow.l1)
    cv.ellipse(cx - 6, ground - 6, cx + 6, ground, glow.base)
    cv.lights.append((cx, ground - 12, 4))


def lm_beacon(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    x0, x1 = cx - 9, cx + 9
    top = H - 70
    fill_wall(cv, st, x0, top, x1 - x0, ground - top, "stone", rnd, st.stone)
    for y in range(top + 10, ground - 8, 12):
        cv.rect(cx - 1, y, 3, 5, (40, 32, 40))
    cv.rect(x0 - 3, top - 4, x1 - x0 + 6, 4, st.wood.d1)
    cv.ellipse(cx - 7, top - 18, cx + 7, top - 4, st.accent.l1)
    cv.ellipse(cx - 4, top - 15, cx + 4, top - 7, (255, 240, 200))
    cv.lights.append((cx, top - 11, 5))
    for a in range(6):
        cv.put(cx + int(12 * math.cos(a)), top - 11 + int(8 * math.sin(a)), st.accent.l2)
    door_at(cv, st, cx - 4, ground - 11, 8, 10)


def lm_mast(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    # the hull of a wrecked ship turned hall, with its mast and a skull flag
    hull = Ramp((96, 70, 52))
    for y in range(ground - 22, ground):
        t = (y - (ground - 22)) / 22
        inset = int(4 + t * t * 14)
        for x in range(inset, W - inset):
            c = hull.d1 if (y % 4 == 0) else hull.base
            cv.put(x, y, c)
    for x in range(10, W - 10, 10):
        cv.rect(x, ground - 18, 4, 4, (255, 190, 90))
        cv.lights.append((x + 2, ground - 16, 2))
    cv.vline(cx, ground - 80, ground - 22, hull.d1)
    cv.vline(cx + 1, ground - 80, ground - 22, hull.base)
    cv.hline(cx - 18, cx + 18, ground - 66, hull.d1)
    cv.rect(cx - 16, ground - 64, 32, 22, (216, 204, 178))
    cv.rect(cx + 2, ground - 86, 14, 9, (30, 26, 30))
    cv.ellipse(cx + 6, ground - 84, cx + 11, ground - 80, (236, 230, 214))


def lm_rock(cv, st, rnd, fw, fd, view, drum=False):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    rock = Ramp((128, 116, 100))
    for x in range(4, W - 4):
        dx = (x - cx) / (W / 2 - 4)
        h = int(46 * (1 - dx * dx) ** 0.6) + rnd.randrange(3)
        for y in range(ground - h, ground):
            c = rock.l1 if dx < -0.2 else (rock.d1 if dx > 0.4 else rock.base)
            if rnd.random() < 0.06:
                c = rock.d1
            cv.put(x, y, c)
    if drum:
        cv.ellipse(cx - 10, ground - 58, cx + 10, ground - 44, (150, 100, 60))
        cv.ellipse(cx - 8, ground - 58, cx + 8, ground - 50, (230, 210, 170))
    else:
        # a throne carved on top, watched over by the river
        cv.rect(cx - 7, ground - 60, 14, 14, st.trim.base)
        cv.rect(cx - 5, ground - 54, 10, 6, st.accent.base)
        cv.lights.append((cx, ground - 52, 3))


def lm_temple_tower(cv, st, rnd, fw, fd, view):
    paint_temple(cv, st, rnd, None, fw, fd, view, 1) if False else None
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    for i in range(6):
        hw = W // 2 - 4 - i * 7
        if hw < 4:
            break
        y1 = ground - i * 13
        fill_wall(cv, st, cx - hw, y1 - 12, hw * 2, 12, "brick", rnd)
        cv.hline(cx - hw, cx + hw - 1, y1 - 12, st.wall.l1)
        for x in range(cx - hw + 2, cx + hw - 2, 5):
            cv.rect(x, y1 - 9, 2, 5, st.wall.d2)
    top = ground - 6 * 13
    cv.poly([(cx - 5, top + 4), (cx, top - 16), (cx + 5, top + 4)], (226, 180, 60))
    cv.lights.append((cx, top - 2, 3))
    door_at(cv, st, cx - 5, ground - 12, 10, 11, st.trim.d1)


def lm_theatre(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    x0, x1, wt, g = box(cv, st, rnd, fw, fd, 2, view, base=3)
    # a great fox face on the gable and lantern strings
    cv.poly([(cx - 12, wt + 4), (cx - 8, wt - 6), (cx - 4, wt + 2), (cx + 4, wt + 2), (cx + 8, wt - 6), (cx + 12, wt + 4), (cx, wt + 16)], (236, 140, 60), st.ink)
    cv.put(cx - 4, wt + 6, st.ink)
    cv.put(cx + 4, wt + 6, st.ink)
    cv.rect(cx - 7, g - 12, 14, 11, (60, 20, 30))
    for x in range(x0, x1, 5):
        lantern_at(cv, st, x, wt - 2, (230, 80, 60) if x % 10 else st.accent.base)


def lm_star_well(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    cy = ground - fd * 7
    pts = []
    for a in range(16):
        r = (W // 2 - 4) if a % 2 == 0 else (W // 2 - 16)
        pts.append((cx + r * math.cos(a * math.pi / 8), cy + r * 0.55 * math.sin(a * math.pi / 8)))
    cv.poly(pts, st.wall.base, st.ink)
    inner = [(cx + (x - cx) * 0.8, cy + (y - cy) * 0.8) for x, y in pts]
    cv.poly(inner, (60, 130, 170))
    cv.ellipse(cx - 6, cy - 3, cx + 6, cy + 3, st.accent.l1)
    cv.lights.append((cx, cy, 4))
    for x in (6, W - 10):
        cv.rect(x, cy - 30, 5, 30, st.wall.base)
        roof_dome(cv, st, x - 1, x + 5, cy - 30, 4)


def lm_volcano_ring(cv, st, rnd, fw, fd, view):
    lm_fire(cv, st, rnd, fw, fd, view)
    W, H = cv.w, cv.h
    for x in (3, W - 8):
        cv.rect(x, H - 34, 5, 30, (60, 50, 50))
        cv.poly([(x - 2, H - 34), (x + 2, H - 40), (x + 7, H - 34)], (220, 210, 190))


def lm_deep_hall(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    rock = Ramp((110, 104, 96))
    for x in range(W):
        h = 70 - abs(x - cx) // 3 + rnd.randrange(3)
        for y in range(max(0, ground - h), ground):
            cv.put(x, y, rock.base if rnd.random() > 0.08 else rock.d1)
    cv.rect(cx - 14, ground - 38, 28, 38, st.stone.d1)
    cv.poly([(cx - 14, ground - 38), (cx, ground - 50), (cx + 14, ground - 38)], st.stone.d1)
    cv.rect(cx - 10, ground - 34, 20, 34, (60, 44, 36))
    cv.vline(cx, ground - 34, ground, (200, 150, 70))
    for x in (cx - 18, cx + 16):
        cv.rect(x, ground - 30, 3, 30, st.trim.base)
        cv.lights.append((x + 1, ground - 32, 3))
        cv.put(x + 1, ground - 32, (255, 200, 90))
    for _ in range(10):
        cv.put(rnd.randrange(W), ground - rnd.randrange(60), (230, 180, 70))


def lm_spring(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    cy = ground - fd * 6
    cv.ellipse(6, cy - 12, W - 7, cy + 12, st.stone.base)
    cv.ellipse(10, cy - 9, W - 11, cy + 9, (70, 140, 170))
    cv.ellipse(cx - 6, cy - 3, cx + 6, cy + 3, (160, 210, 230))
    # the water wheel by the spring
    wx = W - 16
    cv.ellipse(wx - 10, cy - 28, wx + 10, cy - 8, st.wood.base, st.ink)
    cv.ellipse(wx - 6, cy - 24, wx + 6, cy - 12, (0, 0, 0))
    for a in range(8):
        cv.put(wx + int(9 * math.cos(a * 0.785)), cy - 18 + int(9 * math.sin(a * 0.785)), st.wood.l1)


def lm_tide_palace(cv, st, rnd, fw, fd, view):
    lm_dome(cv, st, rnd, fw, fd, view)
    W, H = cv.w, cv.h
    for x in range(0, W, 3):
        cv.put(x, H - 2, (120, 200, 210))
        cv.put(x + 1, H - 3, (120, 200, 210))


def lm_bone_arch(cv, st, rnd, fw, fd, view):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    bone = Ramp((226, 214, 190))
    for a in range(0, 181, 3):
        t = math.radians(a)
        x = cx + int((W // 2 - 8) * math.cos(t))
        y = ground - int(56 * math.sin(t))
        cv.rect(x - 3, y - 3, 6, 6, bone.base)
        cv.put(x - 2, y - 2, bone.l1)
    for x in range(cx - 20, cx + 21, 8):
        cv.rect(x, ground - 36 + abs(x - cx) // 2, 3, 6, bone.d1)
    cv.ellipse(cx - 8, ground - 8, cx + 8, ground, (40, 100, 150))
    cv.lights.append((cx, ground - 4, 3))


LANDMARKS = {
    "keep": lm_keep, "pagoda": lm_pagoda, "cathedral": lm_cathedral, "great_tent": lm_great_tent, "fire_ring": lm_fire,
    "sun_statue": lm_statue, "great_tree": lm_tree, "dome": lm_dome, "oath_stone": lm_stones, "beacon": lm_beacon,
    "mast": lm_mast, "throne_rock": lm_rock, "temple_tower": lm_temple_tower, "theatre": lm_theatre,
    "star_well": lm_star_well, "drum_rock": lambda *a: lm_rock(*a, drum=True), "volcano_ring": lm_volcano_ring,
    "deep_hall": lm_deep_hall, "spring": lm_spring, "tide_palace": lm_tide_palace, "bone_arch": lm_bone_arch,
}


# ------------------------------------------------------------------------------------------------ small things

TREE_COLORS = {
    "pine": ((46, 96, 70), "cone"), "fir": ((40, 86, 72), "cone"), "cherry": ((236, 168, 190), "round"), "maple": ((206, 84, 52), "round"),
    "willow": ((120, 170, 90), "droop"), "palm": ((90, 150, 70), "palm"), "birch": ((140, 180, 90), "round"), "acacia": ((120, 150, 70), "flat"),
    "baobab": ((110, 140, 70), "flat"), "bamboo": ((120, 180, 90), "bamboo"), "oak": ((70, 130, 70), "round"), "cactus": ((90, 150, 90), "cactus"),
    "mangrove": ((70, 120, 80), "round"), "giant": ((60, 120, 70), "round"), "fern": ((80, 150, 80), "fern"), "coral": ((236, 120, 130), "coral"),
}


def tree(cv, st, rnd, cx, ground, small=False, kind=None):
    kind = kind or rnd.choice(st.trees)
    color, form = TREE_COLORS.get(kind, ((70, 130, 70), "round"))
    leaf = Ramp(color)
    bark = Ramp((110, 80, 56) if kind != "birch" else (220, 220, 210))
    s = 0.6 if small else 1.0
    if form == "cone":
        for i in range(3):
            w = int((7 - i * 2) * s) + 1
            y = ground - int((6 + i * 6) * s)
            cv.poly([(cx - w, y), (cx, y - int(9 * s)), (cx + w, y)], leaf.base if i % 2 == 0 else leaf.l1)
        cv.vline(cx, ground - 5, ground, bark.base)
    elif form == "palm":
        for y in range(ground - int(18 * s), ground + 1):
            cv.put(cx + (ground - y) // 8, y, bark.base)
        top = (cx + int(2 * s), ground - int(18 * s))
        for dx, dy in ((-7, 3), (7, 3), (-5, -2), (5, -2), (0, -4)):
            cv.d.line([top, (top[0] + int(dx * s), top[1] + int(dy * s))], fill=leaf.base + (255,), width=2)
    elif form == "bamboo":
        for i in range(3):
            x = cx - 3 + i * 3
            cv.vline(x, ground - int((16 + i * 3) * s), ground, leaf.base)
            cv.put(x + 1, ground - int((10 + i * 2) * s), leaf.l1)
    elif form == "cactus":
        cv.rect(cx - 1, ground - int(12 * s), 3, int(12 * s), leaf.base)
        cv.rect(cx - 4, ground - int(9 * s), 2, int(4 * s), leaf.base)
        cv.rect(cx + 3, ground - int(10 * s), 2, int(5 * s), leaf.base)
    elif form == "coral":
        for dx in (-3, 0, 3):
            cv.vline(cx + dx, ground - int((6 + abs(dx) * 2) * s), ground, leaf.base)
            cv.put(cx + dx, ground - int((7 + abs(dx) * 2) * s), leaf.l2)
    else:
        cv.rect(cx - 1, ground - int(7 * s), 3, int(7 * s) + 1, bark.base)
        r = int((7 if form != "flat" else 9) * s)
        top = ground - int(14 * s)
        if form == "flat":
            cv.ellipse(cx - r, top - 2, cx + r, top + 4, leaf.base)
            cv.ellipse(cx - r + 2, top - 3, cx + r - 3, top + 1, leaf.l1)
        elif form == "droop":
            cv.ellipse(cx - r, top - r, cx + r, top + r // 2, leaf.base)
            for x in range(cx - r, cx + r, 2):
                cv.vline(x, top, top + r, leaf.d1)
        else:
            cv.ellipse(cx - r, top - r, cx + r, top + r // 2 + 2, leaf.d1)
            cv.ellipse(cx - r + 1, top - r, cx + r - 2, top + r // 2, leaf.base)
            cv.ellipse(cx - r + 2, top - r + 1, cx + 1, top - 1, leaf.l1)


def paint_tree(cv, st, rnd, sdef, fw, fd, view, storeys):
    # a tree is wider than its tile; draw it on a 32-wide canvas centred on the tile
    tree(cv, st, rnd, cv.w // 2, cv.h - 2)


def paint_well(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    cv.ellipse(1, ground - 9, W - 2, ground, st.stone.base)
    cv.ellipse(3, ground - 8, W - 4, ground - 4, (50, 80, 110))
    cv.vline(2, ground - 18, ground - 6, st.wood.base)
    cv.vline(W - 3, ground - 18, ground - 6, st.wood.base)
    cv.rect(0, ground - 20, W, 3, st.roof.base)
    cv.vline(W // 2, ground - 17, ground - 10, (80, 70, 70))
    cv.rect(W // 2 - 1, ground - 11, 3, 3, st.wood.l1)


def paint_statue(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    cx = W // 2
    if st.key == "hanmoe" or st.landmark == "pagoda" and st.key != "cheonwon":
        # a carved guardian post with glowing eyes
        wood = Ramp((140, 104, 70))
        cv.rect(cx - 3, ground - 22, 7, 22, wood.base)
        cv.ellipse(cx - 4, ground - 26, cx + 4, ground - 18, wood.l1)
        cv.put(cx - 2, ground - 21, st.accent.l2)
        cv.put(cx + 2, ground - 21, st.accent.l2)
        cv.hline(cx - 2, cx + 2, ground - 17, wood.d2)
        cv.lights.append((cx, ground - 21, 1))
    else:
        cv.rect(cx - 5, ground - 5, 11, 5, st.stone.base)
        cv.rect(cx - 3, ground - 18, 7, 13, st.stone.l1)
        cv.ellipse(cx - 3, ground - 23, cx + 3, ground - 17, st.stone.l1)
        cv.put(cx, ground - 12, st.accent.base)


def paint_garden(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    top = H - fd * T
    hedge = Ramp((70, 120, 64))
    cv.rect(1, top + 2, W - 2, fd * T - 3, (96, 140, 76))
    cv.rect(1, top + 1, W - 2, 3, hedge.base)
    cv.rect(1, ground - 3, W - 2, 3, hedge.base)
    cv.rect(1, top + 1, 3, fd * T - 2, hedge.base)
    cv.rect(W - 4, top + 1, 3, fd * T - 2, hedge.base)
    for _ in range(W):
        cv.put(rnd.randrange(5, W - 5), rnd.randrange(top + 5, ground - 4), rnd.choice([(240, 220, 110), (236, 160, 190), (240, 240, 230), st.accent.l1]))
    cx = W // 2
    cv.rect(cx - 2, top + 8, 5, 10, st.stone.l1)
    cv.rect(cx - 4, top + 6, 9, 3, st.stone.base)
    cv.put(cx, top + 12, (255, 210, 120))
    cv.lights.append((cx, top + 12, 1))
    tree(cv, st, rnd, 8, top + 14, small=True)


def paint_pond(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    ground = H - 1
    top = H - fd * T
    cv.ellipse(1, top + 2, W - 2, ground - 1, st.stone.base)
    cv.ellipse(3, top + 4, W - 4, ground - 3, (66, 120, 150))
    for _ in range(5):
        x, y = rnd.randrange(6, W - 8), rnd.randrange(top + 7, ground - 6)
        cv.ellipse(x, y, x + 4, y + 2, (90, 150, 90))
        if rnd.random() < 0.5:
            cv.put(x + 2, y, (240, 170, 200))
    cv.hline(8, W - 10, top + 6, (130, 180, 210))


def paint_field(cv, st, rnd, sdef, fw, fd, view, storeys):
    W, H = cv.w, cv.h
    top = H - fd * T
    crops = {"amanagi": "paddy", "cheonwon": "paddy", "hanmoe": "paddy", "garam_thrones": "paddy", "mahadipa": "paddy", "yeoubi_markets": "paddy",
             "jargai": "pasture", "barga_clans": "pasture", "hornwind": "pasture", "moraeiri_pack": "dry", "karamsar": "dry", "dueok_fireisles": "taro"}
    kind = crops.get(st.key, "wheat")
    edge = (128, 104, 70)
    cv.rect(0, top + 1, W, fd * T - 1, edge)
    if kind == "paddy":
        cv.rect(1, top + 2, W - 2, fd * T - 3, (96, 150, 140))
        for y in range(top + 3, H - 2, 3):
            for x in range(2 + (y % 2), W - 2, 3):
                cv.put(x, y, (120, 190, 100))
                cv.put(x, y - 1, (150, 210, 120))
    elif kind == "pasture":
        cv.rect(1, top + 2, W - 2, fd * T - 3, (120, 160, 80))
        for _ in range(W * fd // 2):
            cv.put(rnd.randrange(2, W - 2), rnd.randrange(top + 3, H - 2), (150, 190, 100))
        for x in range(0, W, 6):
            cv.vline(x, top, top + 4, st.wood.base)
        cv.hline(0, W - 1, top + 1, st.wood.l1)
    elif kind == "dry":
        cv.rect(1, top + 2, W - 2, fd * T - 3, (196, 170, 110))
        for y in range(top + 4, H - 2, 4):
            for x in range(3, W - 3, 4):
                cv.put(x, y, (110, 150, 70))
                cv.put(x, y - 1, (140, 180, 80))
    else:
        cv.rect(1, top + 2, W - 2, fd * T - 3, (150, 120, 76))
        gold = (222, 196, 110) if kind == "wheat" else (100, 160, 80)
        for y in range(top + 3, H - 2, 3):
            for x in range(2, W - 2):
                if (x + y) % 2 == 0:
                    cv.put(x, y, gold)
                    cv.put(x, y - 1, tone(gold, 1.2))


PAINTERS = {
    "house": paint_house, "townhouse": paint_townhouse, "mansion": paint_mansion, "shop": paint_shop, "stall": paint_stall,
    "tavern": paint_tavern, "market": paint_market, "hall": paint_hall, "palace": paint_palace, "temple": paint_temple,
    "shrine": paint_shrine, "school": paint_school, "library": paint_library, "workshop": paint_workshop,
    "warehouse": paint_warehouse, "granary": paint_granary, "barracks": paint_barracks, "yard": paint_yard,
    "stable": paint_stable, "tower": paint_tower, "pavilion": paint_pavilion, "landmark": paint_landmark,
    "lookout": paint_lookout, "dock": paint_dock, "den": paint_den, "well": paint_well, "tree": paint_tree,
    "garden": paint_garden, "pond": paint_pond, "statue": paint_statue, "field": paint_field,
}


# ------------------------------------------------------------------------------------------------ wall, ground, props

WALL_H = 14


def paint_wall(st, kind):
    """One 16-px tile of the town wall seen from above and the south: its walkway on top, its face below. A tower
    is a taller, wider block; gate_h is the gatehouse over a two-tile gate in an east-west run."""
    rnd = random.Random(f"{st.key}:{kind}")
    wk = st.wallkind
    mat = {"stone": "stone", "brick": "brick", "plaster": "plaster", "rock": "stone", "lava": "stone", "mud": "mud", "coral": "coral",
           "snow": "snow", "palisade": "wood", "wreck": "wreck", "reed": "reed", "thorn": "thorn", "hedge": "hedge", "wagon": "wood"}[wk]
    ramp = st.stone if mat in ("stone", "brick", "mud", "coral", "snow") else st.wall
    if wk == "plaster":
        ramp = st.wall
    if kind == "wall":
        cv = Canvas(T, T + WALL_H)
        if wk in ("palisade", "wreck", "thorn", "hedge", "reed"):
            # a fence of stakes or growth: no walkway, just the row seen from the side
            fill_wall(cv, st, 0, 6, T, T + WALL_H - 6, mat, rnd)
            for x in range(0, T, 3):
                cv.poly([(x, 7), (x + 1, 2 + rnd.randrange(3)), (x + 2, 7)], cv.get(x, 10)[:3])
        elif wk == "wagon":
            cv.rect(0, 10, T, 10, st.wood.base)
            cv.hline(0, T - 1, 10, st.wood.l1)
            cv.ellipse(2, 16, 12, 26, st.wood.d1)
            cv.ellipse(4, 18, 10, 24, st.wood.l1)
            cv.rect(0, 4, T, 6, (240, 236, 220))
        else:
            cv.rect(0, 0, T, T, tone(ramp.base, 1.08))
            for y in range(2, T, 4):
                cv.hline(0, T - 1, y, ramp.base)
            fill_wall(cv, st, 0, T, T, WALL_H, mat, rnd, ramp)
            if wk == "plaster":
                fill_wall(cv, st, 0, T, T, WALL_H, "plaster", rnd)
                cv.rect(0, T - 2, T, 3, st.roof.base)
                cv.hline(0, T - 1, T + 1, st.roof.d2)
            cv.hline(0, T - 1, T, ramp.d2)
            for x in range(0, T, 4):
                cv.rect(x, T - 4, 3, 4, ramp.l1)
                cv.hline(x, x + 2, T - 4, tone(ramp.l1, 1.1))
        return cv
    if kind == "tower":
        cv = Canvas(T + 6, T + WALL_H + 14)
        top = 10
        if wk in ("palisade", "wreck", "thorn", "hedge", "reed", "wagon"):
            # a timber watch platform on legs
            cv.rect(2, top, T + 2, 6, st.wood.base)
            for x in (3, T + 1):
                cv.vline(x, top, cv.h - 1, st.wood.d1)
            cv.hline(2, T + 3, top, st.wood.l1)
            roof_cone(cv, st, cv.w // 2, 0, top, T // 2 + 2)
        else:
            cv.rect(1, top, T + 4, T, tone(ramp.base, 1.08))
            fill_wall(cv, st, 1, top + T, T + 4, cv.h - top - T, mat, rnd, ramp)
            for x in range(1, T + 5, 4):
                cv.rect(x, top - 3, 3, 4, ramp.l1)
            cv.rect(cv.w // 2 - 1, top + T + 4, 3, 4, (40, 32, 40))
            if st.roofkind in ("curved_tile", "slate", "thatch", "reed"):
                roof_gable(cv, st, 0, cv.w - 1, 0, top + 4, rnd, hip=True)
            elif st.roofkind == "dome":
                roof_dome(cv, st, 3, cv.w - 4, top + 2, 7)
        cv.lights.append((cv.w // 2, top + T + 6, 1))
        return cv
    if kind == "gate_h":
        cv = Canvas(T * 4, T + WALL_H + 22)
        base = cv.h - WALL_H - 6
        fill_wall(cv, st, 0, base - 6, cv.w, cv.h - base + 6, mat if mat not in ("thorn", "hedge", "reed") else "wood", rnd, ramp)
        # the arch
        cx = cv.w // 2
        for y in range(base, cv.h):
            hw = 14 if y > base + 6 else int(14 * math.sqrt(max(0, 1 - ((base + 6 - y) / 7) ** 2)))
            for x in range(cx - hw, cx + hw):
                cv.px[x, y] = (0, 0, 0, 0)
        # gatehouse on top
        hx0, hx1 = 6, cv.w - 7
        fill_wall(cv, st, hx0, base - 16, hx1 - hx0, 10, house_wall_kind(st), rnd)
        for x in range(hx0 + 4, hx1 - 3, 9):
            window_at(cv, st, x, base - 14, 4, 4)
        if st.roofkind in ("felt", "hide", "sail", "palm", "leaf", "turf", "shell"):
            for x in (hx0, hx1 - 2):
                cv.vline(x + 1, base - 30, base - 6, st.wood.d1)
                cv.rect(x + 2, base - 29, 6, 8, st.accent.base)
        elif st.roofkind == "flat":
            for x in range(hx0, hx1, 4):
                cv.rect(x, base - 19, 3, 3, ramp.l1)
        elif st.roofkind == "dome":
            roof_dome(cv, st, cx - 10, cx + 10, base - 16, 10)
        else:
            roof_gable(cv, st, hx0 - 4, hx1 + 3, base - 32, base - 15, rnd, hip=True)
        cv.rect(cx - 5, base - 5, 10, 3, st.wood.d2)
        cv.hline(cx - 3, cx + 2, base - 4, st.accent.l1)
        for x in (cx - 16, cx + 15):
            lantern_at(cv, st, x, base + 2)
        cv.outline(st.ink)
        return cv
    if kind == "gate_v":
        cv = Canvas(T, T * 2 + WALL_H)
        fill_wall(cv, st, 0, 0, 4, cv.h, mat if mat not in ("thorn", "hedge", "reed") else "wood", rnd, ramp)
        fill_wall(cv, st, T - 4, 0, 4, cv.h, mat if mat not in ("thorn", "hedge", "reed") else "wood", rnd, ramp)
        cv.rect(0, 0, T, 4, ramp.l1)
        return cv
    raise ValueError(kind)


def paint_street(st, kind, variant):
    """A 16-px ground tile of the culture's paving: street (two variants), square, and lane."""
    rnd = random.Random(f"{st.key}:{kind}:{variant}")
    cv = Canvas(T, T)
    street = st.street if kind != "plaza" else {"dirt": "flagstone", "sand": "flagstone", "red_earth": "flagstone", "moss": "flagstone", "snow": "snow", "plank": "plank"}.get(st.street, st.street)
    if kind == "lane" and street in ("cobble", "flagstone"):
        street = "dirt_hard"
    if street in ("cobble",):
        cv.rect(0, 0, T, T, (104, 98, 90))
        for row in range(4):
            for col in range(-1, 5):
                ox = col * 4 + (2 if row % 2 else 0) + 1
                oy = row * 4
                c = rnd.choice([(150, 142, 126), (138, 130, 118), (160, 150, 132)])
                for px in range(ox, ox + 3):
                    for py in range(oy + 1, oy + 4):
                        if 0 <= px < T and (px, py) not in ((ox, oy + 1), (ox + 2, oy + 1), (ox, oy + 3), (ox + 2, oy + 3)):
                            cv.put(px, py, tone(c, 1.12) if py == oy + 1 else c)
    elif street in ("flagstone",):
        base = mix(st.stone.base, (176, 170, 156), 0.6)
        cv.rect(0, 0, T, T, tone(base, 0.8))
        slabs = [(0, 0, 8, 6), (8, 0, 8, 6), (0, 6, 5, 5), (5, 6, 11, 5), (0, 11, 9, 5), (9, 11, 7, 5)] if variant == 0 else [(0, 0, 6, 8), (6, 0, 10, 4), (6, 4, 10, 4), (0, 8, 10, 8), (10, 8, 6, 8)]
        for x, y, w, h in slabs:
            c = tone(base, rnd.choice([0.96, 1.0, 1.05]))
            cv.rect(x + 1, y + 1, w - 1, h - 1, c)
            cv.hline(x + 1, x + w - 1, y + 1, tone(c, 1.1))
    elif street in ("plank",):
        wood = st.wood
        cv.rect(0, 0, T, T, wood.base)
        for y in range(0, T, 4):
            cv.hline(0, T - 1, y, wood.d1)
            cv.hline(0, T - 1, y + 1, wood.l1)
            cv.put(rnd.randrange(T), y + 2, wood.d1)
    elif street in ("snow",):
        cv.rect(0, 0, T, T, (226, 234, 240))
        for _ in range(10):
            cv.put(rnd.randrange(T), rnd.randrange(T), (196, 210, 224))
    else:
        base = {"dirt": (176, 146, 100), "sand": (216, 192, 140), "red_earth": (184, 108, 72), "moss": (120, 140, 84), "dirt_hard": (164, 138, 100)}.get(street, (176, 146, 100))
        cv.rect(0, 0, T, T, base)
        for _ in range(26):
            cv.put(rnd.randrange(T), rnd.randrange(T), tone(base, rnd.choice([0.86, 1.1, 1.18])))
        if variant == 1:
            cv.put(rnd.randrange(T), rnd.randrange(T), (130, 120, 110))
            cv.put(rnd.randrange(T), rnd.randrange(T), (130, 120, 110))
    return cv


def paint_bridge(st):
    cv = Canvas(T, T + 4)
    wood = st.wood if st.roofkind != "curved_tile" else Ramp((150, 110, 76))
    cv.rect(0, 2, T, T, wood.base)
    for x in range(0, T, 3):
        cv.vline(x, 2, T + 1, wood.d1)
    cv.hline(0, T - 1, 0, st.trim.base if st.asian else wood.d1)
    cv.hline(0, T - 1, T + 1, st.trim.base if st.asian else wood.d1)
    cv.hline(0, T - 1, T + 2, wood.d2)
    return cv


def paint_props(st):
    props = {}
    rnd = random.Random(st.key + "props")
    cv = Canvas(8, 22)
    cv.vline(3, 6, 21, st.wood.d1)
    cv.hline(1, 6, 6, st.wood.d1)
    lantern_at(cv, st, 2, 5)
    props["lamp"] = cv
    cv = Canvas(8, 9)
    cv.ellipse(0, 0, 7, 8, st.wood.base, st.wood.d1)
    cv.hline(1, 6, 3, st.wood.d1)
    cv.hline(1, 6, 6, st.wood.d1)
    props["barrel"] = cv
    cv = Canvas(9, 8)
    cv.rect(0, 0, 9, 8, st.wood.l1, st.wood.d1)
    cv.d.line([1, 1, 7, 6], fill=st.wood.d1 + (255,))
    props["crate"] = cv
    cv = Canvas(10, 6)
    for i, c in enumerate([(214, 196, 150), (200, 180, 130), (220, 204, 160)]):
        cv.ellipse(i * 3, 1 if i % 2 else 0, i * 3 + 5, 5, c, (120, 100, 70))
    props["sacks"] = cv
    cv = Canvas(20, 12)
    cv.rect(2, 2, 16, 6, st.wood.base, st.wood.d1)
    cv.ellipse(3, 6, 8, 11, st.wood.d1)
    cv.ellipse(12, 6, 17, 11, st.wood.d1)
    cv.hline(0, 3, 4, st.wood.d1)
    goods(cv, st, rnd, 4, 3, 12)
    props["cart"] = cv
    cv = Canvas(8, 8)
    cv.rect(1, 4, 6, 4, (170, 100, 70), (110, 60, 40))
    cv.ellipse(0, 0, 7, 5, (80, 150, 80))
    cv.put(3, 1, st.accent.l1)
    props["pot"] = cv
    cv = Canvas(14, 6)
    cv.rect(0, 1, 14, 2, st.wood.l1, st.wood.d1)
    cv.vline(1, 3, 5, st.wood.d1)
    cv.vline(12, 3, 5, st.wood.d1)
    props["bench"] = cv
    cv = Canvas(8, 26)
    cv.vline(1, 0, 25, st.wood.d1)
    cv.rect(2, 1, 6, 12, st.accent.base, st.accent.d1)
    cv.hline(3, 6, 5, st.trim.l1)
    props["banner"] = cv
    cv = Canvas(12, 8)
    for i in range(5):
        cv.hline(i, 11 - i, 7 - i, (200, 170, 90) if i % 2 else (220, 190, 110))
    props["hay"] = cv
    cv = Canvas(10, 8)
    for i in range(4):
        cv.rect(i * 2, 4 - (i % 2) * 2, 2, 4 + (i % 2) * 2, (120, 84, 56), (80, 56, 40))
    props["logs"] = cv
    for k, c in props.items():
        if k not in ("lamp",):
            c.outline(st.ink)
    return props


# ------------------------------------------------------------------------------------------------ interiors

IN_WALL = 40


def paint_interior(st):
    """The inside of a building in the culture's materials: floor tiles, the back wall (plain, windowed, hung with a
    scroll), side wall posts, and furniture for every venue (counter, tables, shelves, hearth, anvil, altar ...)."""
    pieces = {}
    rnd = random.Random(st.key + "interior")
    floor_kind = {"curved_tile": "boards", "slate": "boards", "dome": "tiles", "flat": "tiles", "felt": "rugs", "hide": "rugs",
                  "thatch": "earth", "reed": "mats", "leaf": "earth", "palm": "mats", "turf": "boards", "sail": "boards", "shell": "tiles"}.get(st.roofkind, "boards")
    if st.key in ("hanmoe", "cheonwon", "amanagi", "yeoubi_markets"):
        floor_kind = "mats" if st.key == "amanagi" else "boards"
    elif st.key == "barga_clans":
        floor_kind = "frost_pine"
    elif st.key in ("dueok_fireisles", "dolme_deephold"):
        floor_kind = "stone_courses"
    elif st.key == "moraeiri_pack":
        floor_kind = "rammed_clay"
    for v in range(2):
        cv = Canvas(T, T)
        r = random.Random(f"{st.key}floor{v}")
        if floor_kind == "boards":
            wood = Ramp(mix(st.wood.base, (170, 120, 80), 0.4))
            cv.rect(0, 0, T, T, wood.base)
            for x in range(0, T, 4):
                cv.vline(x, 0, T - 1, wood.d1)
                cv.put(x + 1 + r.randrange(2), r.randrange(T), wood.l1)
            cv.hline((v * 8) % T, (v * 8) % T + 3, 7 + v * 4, wood.d1)
        elif floor_kind == "frost_pine":
            pine = (145, 123, 101)
            cv.rect(0, 0, T, T, pine)
            for y in (0, 8):
                board = mix(pine, (91, 92, 100), 0.08 + (v + y // 8) % 2 * 0.10)
                cv.rect(0, y, T, 8, board)
                cv.hline(0, T - 1, y, tone(board, 0.79))
                cv.hline(0, T - 1, y + 1, tone(board, 1.045))
                for _ in range(3):
                    grain = r.randrange(2, T - 5)
                    cv.hline(grain, grain + r.randrange(2, 5), y + r.randrange(3, 8), tone(board, 0.92))
                if v == 1:
                    cv.vline(5 + y // 2, y + 1, y + 7, tone(board, 0.82))
        elif floor_kind == "stone_courses":
            if st.key == "dolme_deephold":
                stone = mix((130, 131, 122), (107, 108, 98), v * 0.22)
            else:
                stone = mix((125, 116, 115), (101, 88, 84), v * 0.16)
            cv.rect(0, 0, T, T, stone)
            for y in (0, 8):
                cv.hline(0, T - 1, y, tone(stone, 0.77))
                join = (v * 4 + y // 2 + 1) % 8
                for x in (join, join + 8):
                    cv.vline(x, y + 1, y + 7, tone(stone, 0.81))
                cv.hline(join + 1, join + 4, y + 1, tone(stone, 1.09))
            for _ in range(16):
                cv.put(r.randrange(T), r.randrange(1, T), tone(stone, r.choice((0.90, 1.08))))
        elif floor_kind == "rammed_clay":
            clay = mix((168, 132, 100), (151, 116, 90), 0.08 + v * 0.16)
            cv.rect(0, 0, T, T, clay)
            for _ in range(8):
                y, x = r.randrange(T), r.randrange(T - 4)
                cv.hline(x, x + r.randrange(1, 5), y, tone(clay, r.choice((0.95, 1.043))))
            for _ in range(18):
                cv.put(r.randrange(T), r.randrange(T), tone(clay, r.choice((0.87, 0.93, 1.08))))
        elif floor_kind == "mats":
            mat = Ramp((206, 190, 130))
            cv.rect(0, 0, T, T, mat.base)
            for y in range(0, T, 2):
                cv.hline(0, T - 1, y, mat.l1 if y % 4 else mat.base)
            cv.rect(0, 0, T, 1, (60, 50, 40)) if v == 0 else cv.rect(0, 0, 1, T, (60, 50, 40))
        elif floor_kind == "tiles":
            a, b = st.wall.l1, st.accent.base
            cv.rect(0, 0, T, T, a)
            for y in range(0, T, 8):
                for x in range(0, T, 8):
                    if ((x + y) // 8 + v) % 2 == 0:
                        cv.rect(x + 1, y + 1, 6, 6, mix(a, b, 0.25))
                    cv.put(x + 3, y + 3, b)
            cv.hline(0, T - 1, 0, st.wall.d1)
            cv.vline(0, 0, T - 1, st.wall.d1)
        elif floor_kind == "rugs":
            cv.rect(0, 0, T, T, (150, 110, 80))
            for _ in range(20):
                cv.put(r.randrange(T), r.randrange(T), (130, 96, 70))
            if v == 1:
                cv.rect(1, 1, T - 2, T - 2, st.accent.d1)
                cv.rect(3, 3, T - 6, T - 6, st.accent.base)
                cv.rect(6, 6, 4, 4, st.trim.l1)
        else:
            earth = Ramp((150, 120, 84))
            cv.rect(0, 0, T, T, earth.base)
            for _ in range(24):
                cv.put(r.randrange(T), r.randrange(T), earth.d1 if r.random() < 0.5 else earth.l1)
        pieces[f"in_floor{v}"] = cv
    wk = house_wall_kind(st)
    if st.key == "haein_tidecourt":
        wk = "limewashed_coral"
    for kind in ("wall", "window", "scroll", "post"):
        cv = Canvas(T, IN_WALL)
        r = random.Random(f"{st.key}{kind}")
        fill_wall(cv, st, 0, 0, T, IN_WALL - 8, wk, r)
        cv.rect(0, IN_WALL - 8, T, 8, st.wood.d1)
        cv.hline(0, T - 1, IN_WALL - 8, st.wood.l1)
        cv.hline(0, T - 1, IN_WALL - 1, st.wood.d2)
        cv.rect(0, 0, T, 3, st.wood.d2)
        if kind == "window":
            window_at(cv, st, 4, 12, 8, 9, lit=False)
            cv.rect(5, 13, 6, 7, (170, 200, 230) if not st.asian else (240, 230, 200))
            cv.vline(8, 13, 19, st.wood.d1)
        elif kind == "scroll":
            cv.rect(5, 6, 6, 18, (240, 232, 210), st.wood.d1)
            for y in range(9, 22, 3):
                cv.hline(7, 9, y, (60, 50, 60))
            cv.hline(4, 11, 5, st.wood.d2)
        elif kind == "post":
            cv.rect(0, 0, 4, IN_WALL, st.trim.base if st.asian else st.wood.base)
            cv.vline(0, 0, IN_WALL - 1, st.trim.l1 if st.asian else st.wood.l1)
        pieces[f"in_{kind}"] = cv

    def furniture(name, w, h, fn):
        cv = Canvas(w, h)
        fn(cv, random.Random(f"{st.key}{name}"))
        cv.outline(st.ink)
        pieces[f"f_{name}"] = cv

    wood, dark = st.wood, st.wood.d1

    def counter(cv, r):
        cv.rect(0, 6, cv.w, cv.h - 6, wood.base)
        cv.rect(0, 4, cv.w, 4, wood.l1)
        for x in range(3, cv.w - 3, 8):
            cv.vline(x, 9, cv.h - 2, dark)
        goods(cv, st, r, 2, 5, cv.w - 6)
    furniture("counter", 48, 18, counter)

    def table(cv, r):
        cv.ellipse(1, 2, cv.w - 2, 11, wood.l1)
        cv.ellipse(2, 3, cv.w - 3, 9, wood.base)
        cv.rect(cv.w // 2 - 1, 9, 3, cv.h - 9, dark)
        cv.ellipse(cv.w // 2 - 5, 3, cv.w // 2 - 1, 6, (236, 230, 214))
        cv.ellipse(cv.w // 2 + 2, 3, cv.w // 2 + 5, 6, (200, 120, 70))
    furniture("table", 24, 16, table)

    def stool(cv, r):
        cv.ellipse(0, 0, 7, 3, wood.l1)
        cv.vline(1, 3, 7, dark)
        cv.vline(6, 3, 7, dark)
    furniture("stool", 8, 8, stool)

    def shelf(cv, r):
        cv.rect(0, 0, cv.w, cv.h, wood.d1)
        for y in range(3, cv.h - 2, 8):
            cv.hline(1, cv.w - 2, y + 5, wood.l1)
            for x in range(2, cv.w - 4, 4):
                c = r.choice([(200, 120, 70), (120, 160, 90), (230, 210, 140), (110, 120, 170), st.accent.base])
                cv.rect(x, y, 3, 5, c)
                cv.put(x + 1, y, tone(c, 1.3))
    furniture("shelf", 32, 30, shelf)

    def hearth(cv, r):
        cv.rect(0, 4, cv.w, cv.h - 4, st.stone.base)
        cv.rect(4, 10, cv.w - 8, cv.h - 10, (40, 30, 30))
        for i in range(6):
            cv.vline(7 + i * 2, cv.h - 3 - r.randrange(6), cv.h - 2, (240, 140 + r.randrange(70), 50))
        cv.rect(0, 0, cv.w, 5, st.stone.l1)
        cv.lights.append((cv.w // 2, cv.h - 5, 4))
    furniture("hearth", 28, 26, hearth)

    def anvil(cv, r):
        cv.rect(2, 0, 12, 4, (110, 110, 120))
        cv.rect(0, 1, 3, 2, (110, 110, 120))
        cv.rect(5, 4, 6, 3, (80, 80, 90))
        cv.rect(3, 7, 10, 4, wood.base)
    furniture("anvil", 16, 11, anvil)

    def forge(cv, r):
        cv.rect(0, 6, cv.w, cv.h - 6, st.stone.base)
        cv.rect(3, 9, cv.w - 6, 8, (240, 110, 40))
        cv.rect(6, 11, cv.w - 12, 4, (255, 220, 120))
        cv.rect(cv.w // 2 - 4, 0, 8, 7, st.stone.d1)
        cv.lights.append((cv.w // 2, 13, 5))
    furniture("forge", 28, 22, forge)

    def altar(cv, r):
        cv.rect(0, 8, cv.w, cv.h - 8, st.trim.base)
        cv.rect(0, 6, cv.w, 3, st.trim.l1)
        cv.rect(cv.w // 2 - 3, 0, 6, 7, (220, 180, 80))
        for x in (3, cv.w - 5):
            cv.rect(x, 2, 2, 5, (240, 236, 220))
            cv.put(x, 1, (255, 210, 110))
            cv.lights.append((x, 1, 2))
    furniture("altar", 32, 18, altar)

    def idol(cv, r):
        brass = Ramp((206, 160, 70))
        cv.rect(4, 14, 16, 16, brass.base)
        cv.ellipse(6, 4, 17, 15, brass.l1)
        cv.ellipse(2, 24, 21, 32, brass.d1)
        cv.lights.append((12, 10, 2))
    furniture("idol", 24, 33, idol)

    def desk(cv, r):
        cv.rect(0, 2, cv.w, 6, wood.l1)
        cv.rect(1, 8, 2, cv.h - 8, dark)
        cv.rect(cv.w - 3, 8, 2, cv.h - 8, dark)
        cv.rect(4, 0, 8, 3, (240, 232, 210))
        cv.put(14, 1, (40, 30, 40))
    furniture("desk", 20, 12, desk)

    def scrolls(cv, r):
        cv.rect(0, 0, cv.w, cv.h, wood.d1)
        for y in range(2, cv.h - 3, 6):
            for x in range(2, cv.w - 3, 4):
                cv.ellipse(x, y, x + 3, y + 3, (236, 226, 196))
    furniture("scrolls", 28, 28, scrolls)

    def rack(cv, r):
        cv.rect(0, cv.h - 4, cv.w, 3, wood.base)
        cv.hline(0, cv.w - 1, 6, wood.base)
        for x in range(2, cv.w - 1, 4):
            cv.vline(x, 1, cv.h - 3, wood.l1 if x % 8 else (170, 170, 180))
            cv.put(x, 0, (210, 210, 220))
    furniture("rack", 24, 26, rack)

    def dummy(cv, r):
        cv.vline(5, 4, cv.h - 1, wood.d1)
        cv.rect(2, 8, 7, 10, (206, 176, 96))
        cv.ellipse(2, 1, 8, 8, (206, 176, 96))
        cv.hline(0, 10, 11, wood.base)
    furniture("dummy", 11, 24, dummy)

    def maptable(cv, r):
        cv.rect(0, 2, cv.w, 12, wood.base)
        cv.rect(2, 3, cv.w - 4, 9, (220, 206, 160))
        for _ in range(8):
            cv.put(r.randrange(3, cv.w - 3), r.randrange(4, 11), r.choice([(70, 120, 80), (60, 90, 150), (180, 60, 50)]))
        cv.rect(1, 14, 2, cv.h - 14, dark)
        cv.rect(cv.w - 3, 14, 2, cv.h - 14, dark)
    furniture("maptable", 36, 20, maptable)

    def banner(cv, r):
        cv.hline(0, cv.w - 1, 0, wood.d1)
        cv.rect(1, 1, cv.w - 2, cv.h - 4, st.accent.base)
        cv.poly([(1, cv.h - 4), (cv.w // 2, cv.h - 1), (cv.w - 2, cv.h - 4)], st.accent.base)
        cv.rect(cv.w // 2 - 2, 6, 4, 4, st.trim.l1)
    furniture("banner", 12, 24, banner)

    def bed(cv, r):
        cv.rect(0, 2, cv.w, cv.h - 2, wood.base)
        cv.rect(1, 3, cv.w - 2, cv.h - 5, (236, 230, 214))
        cv.rect(1, 3, 8, cv.h - 5, (250, 246, 236))
        cv.rect(10, 4, cv.w - 11, cv.h - 7, st.accent.base)
    furniture("bed", 30, 14, bed)

    def jars(cv, r):
        for i in range(3):
            c = (150 + i * 20, 100, 60)
            cv.ellipse(i * 6, 3 + (i % 2), i * 6 + 6, cv.h - 1, c)
            cv.put(i * 6 + 2, 4 + (i % 2), tone(c, 1.3))
    furniture("jars", 20, 12, jars)

    def chest(cv, r):
        cv.rect(0, 3, cv.w, cv.h - 3, wood.base)
        cv.rect(0, 0, cv.w, 4, wood.l1)
        cv.rect(cv.w // 2 - 1, 4, 3, 3, (220, 180, 80))
    furniture("chest", 16, 11, chest)

    def dice(cv, r):
        cv.ellipse(0, 0, cv.w - 1, cv.h - 1, (60, 110, 70))
        cv.ellipse(2, 2, cv.w - 3, cv.h - 3, (80, 140, 90))
        cv.rect(cv.w // 2 - 4, cv.h // 2 - 2, 3, 3, (240, 236, 220))
        cv.rect(cv.w // 2 + 2, cv.h // 2 - 1, 3, 3, (240, 236, 220))
        for x in (3, cv.w - 6):
            cv.rect(x, cv.h // 2 - 1, 3, 2, (220, 180, 80))
    furniture("dice", 28, 14, dice)

    def crates(cv, r):
        cv.rect(0, 6, 12, 10, wood.l1, dark)
        cv.rect(10, 9, 12, 7, wood.base, dark)
        cv.rect(3, 0, 10, 7, wood.l1, dark)
    furniture("crates", 22, 16, crates)

    def lantern(cv, r):
        lantern_at(cv, st, 1, 2)
    furniture("lantern", 5, 8, lantern)
    return pieces


# ------------------------------------------------------------------------------------------------ sheet

class Packer:
    def __init__(self, width=1024):
        self.width = width
        self.items = []

    def add(self, name, cv, feet=None, door=None):
        self.items.append((name, cv, feet, door))

    def save(self, png, js):
        # shelf packing, tallest first
        order = sorted(self.items, key=lambda it: (-it[1].h, -it[1].w, it[0]))
        x = y = shelf = 0
        placed = []
        for name, cv, feet, door in order:
            if x + cv.w + 1 > self.width:
                x, y = 0, y + shelf + 1
                shelf = 0
            placed.append((name, cv, x, y, feet, door))
            x += cv.w + 1
            shelf = max(shelf, cv.h)
        height = y + shelf + 1
        sheet = Image.new("RGBA", (self.width, height), (0, 0, 0, 0))
        pieces = {}
        for name, cv, px, py, feet, door in sorted(placed, key=lambda p: p[0]):
            sheet.alpha_composite(cv.im, (px, py))
            entry = {"x": px, "y": py, "w": cv.w, "h": cv.h, "feet": cv.h if feet is None else feet}
            if door is not None:
                entry["door"] = door
            if cv.lights:
                entry["lights"] = [[int(a), int(b), int(k)] for a, b, k in cv.lights]
            if cv.smoke:
                entry["smoke"] = [[int(a), int(b)] for a, b in cv.smoke]
            pieces[name] = entry
        sheet.save(png, optimize=True)
        js.write_text(json.dumps({"version": 2, "pieces": pieces}, indent=None, separators=(",", ":"), ensure_ascii=False) + "\n", encoding="utf-8")
        return len(pieces), sheet.size


def paint_culture(st, structures):
    pk = Packer()
    buildings = st
    if st.key == "haein_tidecourt":
        # Shelters use faded oyster tile, old lime plaster and deep timber like the spatial town.
        buildings = copy.copy(st)
        buildings.wall = Ramp(hexrgb("#a58e79"))
        buildings.stone = Ramp(hexrgb("#838276"))
        buildings.roof = Ramp(hexrgb("#a2aa98"))
        buildings.trim = Ramp(hexrgb("#4f776d"))
        buildings.accent = Ramp(hexrgb("#c8af75"))
    for sdef in structures:
        name = sdef["id"].split("/")[-1]
        views = ("s",) if sdef.get("decor") and sdef["shape"] in ("tree", "well", "statue") else ("s", "n", "e")
        for view in views:
            if sdef["shape"] == "tree":
                cv = Canvas(32, 34)
                tree(cv, st, random.Random(f"{st.key}:tree"), 16, 32)
                cv.outline(st.ink)
                pk.add(f"{name}:{view}", cv)
                # more tree kinds for variety
                for i, kind in enumerate(st.trees):
                    cv = Canvas(32, 34)
                    tree(cv, st, random.Random(i), 16, 32, kind=kind)
                    cv.outline(st.ink)
                    pk.add(f"{name}:{view}{i}", cv)
                continue
            cv = paint_structure(buildings, sdef, view)
            pk.add(f"{name}:{view}", cv, door=cv.door if view == "s" else None)
    perimeter = st
    if st.key == "haein_tidecourt":
        # The harbour houses keep their warm lime plaster. Salt-weathered fortifications
        # use darker cut limestone, with celadon tiles on the tower and gate eaves.
        perimeter = copy.copy(st)
        perimeter.wallkind = "stone"
        perimeter.roofkind = "curved_tile"
        perimeter.wall = Ramp(hexrgb("#9b9984"))
        perimeter.stone = Ramp(hexrgb("#788781"))
        perimeter.roof = Ramp(hexrgb("#577d71"))
    for kind in ("wall", "tower", "gate_h", "gate_v"):
        cv = paint_wall(perimeter, kind)
        if kind not in ("gate_h",):
            cv.outline(st.ink) if kind == "tower" else None
        pk.add(kind, cv)
    for kind in ("street", "plaza", "lane"):
        for v in range(2):
            pk.add(f"{kind}{v}", paint_street(st, kind, v))
    pk.add("bridge", paint_bridge(st))
    for k, cv in paint_props(st).items():
        pk.add("prop_" + k, cv)
    for k, cv in paint_interior(st).items():
        pk.add(k, cv)
    return pk


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    parser.add_argument("--out", default="client/assets/town")
    parser.add_argument("--only", default=None, help="paint one culture (its key)")
    room_overlay = parser.add_mutually_exclusive_group()
    room_overlay.add_argument("--floors-only", action="store_true", help="pack indoor floor overlays without rebuilding town sheets")
    room_overlay.add_argument("--walls-only", action="store_true", help="pack indoor wall overlays without rebuilding town sheets")
    args = parser.parse_args()
    core = pathlib.Path(args.content) / "core"
    structures = [json.loads(p.read_text(encoding="utf-8")) for p in sorted((core / "structures").glob("*.json"))]
    out = pathlib.Path(args.out) / ("interiors" if args.floors_only or args.walls_only else "")
    out.mkdir(parents=True, exist_ok=True)
    for path in sorted((core / "townstyles").glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        key = data["culture"].split("/")[-1]
        if args.only and key != args.only:
            continue
        culture = json.loads((core / "cultures" / f"{key}.json").read_text(encoding="utf-8"))
        st = Style(data, culture)
        stem = key
        if args.floors_only:
            pk = Packer(width=T * 2 + 2)
            for name, floor in paint_interior(st).items():
                if name.startswith("in_floor"):
                    pk.add(name, floor)
        elif args.walls_only:
            stem = f"{key}-room-walls"
            pk = Packer(width=T * 4 + 4)
            room = paint_interior(st)
            for name in ("in_wall", "in_window", "in_scroll", "in_post"):
                pk.add(name, room[name])
        else:
            pk = paint_culture(st, structures)
        n, size = pk.save(out / f"{stem}.png", out / f"{stem}.json")
        keep = out / f"{stem}.png.import"
        if not keep.exists():
            keep.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")
        print(f"{key}: {n} pieces, sheet {size[0]}x{size[1]}")


if __name__ == "__main__":
    main()
