#!/usr/bin/env python3
"""Paints the campaign map of a scenario from the region content, in the pixel-art style of the game.

For each scenario it writes three files into the output folder:
  <name>.png       the picture: sea and shallows, coasts, terrain, rivers, roads, sea lanes, harbours, region borders
                   and walled cities
  <name>_ids.png   one texel per picture texel: 0 where no region is, i + 1 for the i-th region of the sidecar's
                   "regions" list, stored as red = low byte and green = high byte; sea regions own their open water
  <name>_data.png  elevation, water depth and vegetation for the client's terrain shader (see relief.py)
  <name>.json      the sidecar: where the picture lies in map units, its texels per unit, the fitted scale the client
                   must use for region points, and the region order of the id picture

The layout mirrors the client's CampaignScene (MapArea 456x178, frame margin 18): the scenario's regions are fitted
into the map area at zoom 1 and the scale is snapped to a round value so that texels stay crisp at zoom 1, 2 and 4.
Everything is deterministic for a given content and scenario, so the output can be regenerated and compared.

Usage:  python3 tools/mappaint/paint.py --content content --out client/assets/maps [--scenario core:scenario/world_war]
"""
from __future__ import annotations

import argparse
import json
import math
import pathlib
import random
import time
import zlib

import numpy as np
from PIL import Image, ImageDraw

AREA_W, AREA_H, FRAME_MARGIN = 456, 178, 18
SNAP = [4.0, 3.0, 2.0, 1.5, 1.0, 0.75, 2.0 / 3.0, 0.5, 1.0 / 3.0, 0.25, 1.0 / 6.0, 1.0 / 8.0, 1.0 / 12.0, 1.0 / 16.0]
# A big world is fitted small at zoom 1 but painted no coarser than the 60-region continent, so zooming in stays sharp.
MIN_TEXELS_PER_UNIT = 4.0 / 3.0
# Sea a big picture keeps around its outermost regions, in map units; the frame behind it is painted sea too.
MAX_MARGIN = 120.0
MIN_MARGIN = 110.0

# Tide causeways: shallows over the drowned road, and its pale stones.
CAUSEWAY_SHALLOWS = (88, 150, 170)
CAUSEWAY_STONE = (222, 206, 160)
PALETTE = {
    "sea": (43, 79, 127),
    "sea_deep": (36, 66, 108),
    "shallow": (74, 121, 173),
    "shallow2": (92, 141, 190),
    "wave": (120, 164, 208),
    "beach": (217, 197, 138),
    "beach2": (205, 184, 126),
    "plain": [(127, 163, 90), (139, 174, 100)],
    "river": [(127, 163, 90), (139, 174, 100)],
    "coast": [(149, 171, 104), (161, 181, 112)],
    "steppe": [(177, 179, 106), (191, 190, 116)],
    "desert": [(221, 201, 138), (232, 215, 155)],
    "forest": [(94, 138, 70), (106, 152, 80)],
    "jungle": [(63, 122, 68), (74, 138, 76)],
    "hills": [(155, 160, 95), (169, 171, 104)],
    "mountain": [(140, 138, 122), (154, 150, 134)],
    "river_line": (79, 134, 198),
    "river_light": (118, 166, 220),
    "road": (122, 90, 58),
    "road_light": (168, 134, 92),
    "track": (154, 133, 106),
    "border": (58, 47, 36),
    "ink": (43, 33, 23),
    "lane": (150, 190, 226),
    "lane_late": (98, 136, 182),
}

ICON_INK = {
    "l": (163, 155, 138),  # lit rock
    "x": (107, 98, 86),    # shadowed rock
    "w": (239, 236, 228),  # snow
    "g": (110, 162, 78),   # light leaves
    "G": (63, 122, 54),    # dark leaves
    "d": (76, 128, 66),    # pine light
    "D": (44, 90, 44),     # pine dark
    "t": (90, 61, 42),     # trunk
    "h": (176, 178, 110),  # hill light
    "H": (134, 138, 80),   # hill shade
    "u": (196, 172, 112),  # dune shade
    "p": (84, 142, 92),    # palm light
    "P": (46, 100, 58),    # palm dark
    "o": (58, 47, 36),     # outline
    "s": (196, 188, 170),  # stone
    "S": (150, 142, 126),  # stone shade
    "k": (43, 33, 23),     # gate
    "n": (86, 72, 54),     # pole
    "a": (232, 226, 206),  # anchor
}

ANCHOR = """
..a..
.a.a.
..a..
a.a.a
.aaa.
"""

MOUNTAIN_BIG = """
....w....
...www...
...wwx...
..lwwxx..
..llxxx..
.lllxxxx.
lllllxxxx
"""
MOUNTAIN_SMALL = """
...w...
..lwx..
..llxx.
.lllxxx
"""
HILL = """
..hhh..
.hhhHh.
hhhhHHh
"""
TREE = """
.ggg.
gGGgg
gGGGg
.gGg.
..t..
"""
PINE = """
..d..
.ddD.
.dDD.
ddDDD
..t..
"""
PALM = """
p.p.p
.pPp.
P.P.P
..t..
..t..
"""
BUSH = """
.gg.
gGGg
"""
DUNE = """
.uu..
u..uu
"""
TUFT = """
G.G
.G.
"""

CITY = {
    1: """
....r....
...rrr...
..rrrrr..
.o.o.o.o.
.ooooooo.
.ossssso.
.osSkSso.
.ooooooo.
""",
    2: """
.....r.....
....rrr....
.o.rrrrr.o.
.ooooooooo.
.ossssssso.
.oSssssssSo
.osssSkSsso
.ooooooooo.
""",
    3: """
......r......
.....rrr.....
.o..rrrrr..o.
.oo.ooooo.oo.
.osoosssoosO.
.ossssssssso.
.oSsssSkSssSo
.ossssssssso.
.ooooooooooo.
""",
}
CAPITAL = """
.......f.......
.......f.......
.......n.......
......rrr......
.....rrrrr.....
.o..rrrrrrr..o.
.oo..ooooo..oo.
.osoossssssoso.
.ossssssssssso.
.oSssSsssSssSo.
.osssssSkSssso.
.ossssssssssso.
.ooooooooooooo.
"""

TERRAIN_ICONS = {
    # the relief draws ranges, hills and dunes; a few trees keep the forests readable at a glance
    "forest": ([TREE, PINE, PINE], 22, 3),
    "jungle": ([PALM, TREE, PALM], 20, 3),
    "river": ([TREE], 3, 6),
    "coast": ([PINE], 3, 6),
}


def rows_of(pattern: str) -> list[str]:
    rows = [r for r in pattern.strip("\n").split("\n")]
    width = len(rows[0])
    assert all(len(r) == width for r in rows), pattern
    return rows


def snap(raw: float) -> float:
    for s in SNAP:
        if s <= raw + 1e-9:
            return s
    return SNAP[-1]


def hex_rgb(text: str) -> tuple[int, int, int]:
    text = text.lstrip("#")
    return int(text[0:2], 16), int(text[2:4], 16), int(text[4:6], 16)


def darker(c: tuple[int, int, int], f: float) -> tuple[int, int, int]:
    return tuple(max(0, min(255, int(v * f))) for v in c)


def value_noise(shape: tuple[int, int], cell: int, rng: np.random.Generator) -> np.ndarray:
    h, w = shape
    grid = rng.random((h // cell + 2, w // cell + 2))
    ys = np.arange(h) / cell
    xs = np.arange(w) / cell
    y0 = ys.astype(int)
    x0 = xs.astype(int)
    ty = ys - y0
    tx = xs - x0
    ty = ty * ty * (3 - 2 * ty)
    tx = tx * tx * (3 - 2 * tx)
    a = grid[y0][:, x0]
    b = grid[y0][:, x0 + 1]
    c = grid[y0 + 1][:, x0]
    d = grid[y0 + 1][:, x0 + 1]
    top = a * (1 - tx) + b * tx
    bottom = c * (1 - tx) + d * tx
    return top * (1 - ty)[:, None] + bottom * ty[:, None]


def fbm(shape: tuple[int, int], cell: int, rng: np.random.Generator, octaves: int = 3) -> np.ndarray:
    out = np.zeros(shape)
    amp = 1.0
    total = 0.0
    for o in range(octaves):
        out += amp * value_noise(shape, max(2, cell >> o), rng)
        total += amp
        amp *= 0.5
    return out / total


def dilate(mask: np.ndarray, steps: int) -> np.ndarray:
    out = mask.copy()
    for _ in range(steps):
        grown = out.copy()
        grown[1:, :] |= out[:-1, :]
        grown[:-1, :] |= out[1:, :]
        grown[:, 1:] |= out[:, :-1]
        grown[:, :-1] |= out[:, 1:]
        out = grown
    return out


class Painter:
    def __init__(self, content: pathlib.Path, scenario_id: str):
        self.content = content
        self.scenario = self.load_json(content / "core" / "scenarios" / (scenario_id.split("/")[-1] + ".json"))
        assert self.scenario["id"] == scenario_id, scenario_id
        self.name = scenario_id.split("/")[-1]
        regions = {}
        for f in sorted((content / "core" / "regions").glob("*.json")):
            r = self.load_json(f)
            regions[r["id"]] = r
        # the same regions as ContentDatabase.RegionsOf: the listed ones, else the listed continents, else all
        if self.scenario.get("regions"):
            wanted = sorted(self.scenario["regions"])
        elif self.scenario.get("continents"):
            wanted = sorted(i for i, r in regions.items() if r.get("continent") in self.scenario["continents"])
        else:
            wanted = sorted(regions)
        self.regions = [regions[i] for i in wanted]
        self.is_sea = [r.get("kind") == "sea" for r in self.regions]
        self.index = {r["id"]: i for i, r in enumerate(self.regions)}
        # regions outside the scenario that still shape its shores: every sea (a harbour's bay opens towards its
        # sea even where the sea is not played) and the land of other continents (straits stay open), so a coast
        # looks the same in every scenario that shows it
        mine = {r.get("continent") for r in self.regions if r.get("kind") != "sea"}
        self.ghosts = [regions[i] for i in sorted(regions) if i not in self.index
                       and (regions[i].get("kind") == "sea" or regions[i].get("continent") not in mine)]
        self.cultures = {}
        for f in sorted((content / "core" / "cultures").glob("*.json")):
            c = self.load_json(f)
            self.cultures[c["id"]] = c
        seed = zlib.crc32(scenario_id.encode()) & 0xFFFFFFFF
        self.rng = np.random.default_rng(seed)
        self.rand = random.Random(seed)

    @staticmethod
    def load_json(path: pathlib.Path) -> dict:
        return json.loads(path.read_text(encoding="utf-8"))

    # ----- layout -------------------------------------------------------------------------------------------------

    def layout(self) -> None:
        xs = [r["position"]["x"] for r in self.regions]
        ys = [r["position"]["y"] for r in self.regions]
        self.min_x, self.max_x = min(xs), max(xs)
        self.min_y, self.max_y = min(ys), max(ys)
        span_x = max(1, self.max_x - self.min_x)
        span_y = max(1, self.max_y - self.min_y)
        self.scale = snap(min(AREA_W / span_x, AREA_H / span_y))
        # texels per map unit: full detail at zoom 2, crisp halves at zoom 1, doubles at zoom 4
        self.k = max(2 * self.scale, MIN_TEXELS_PER_UNIT)
        slack_x = (AREA_W - span_x * self.scale) / 2 + FRAME_MARGIN
        slack_y = (AREA_H - span_y * self.scale) / 2 + FRAME_MARGIN
        self.margin_x = slack_x / self.scale + 8
        self.margin_y = slack_y / self.scale + 8
        if self.k > 2 * self.scale:
            self.margin_x = min(self.margin_x, MAX_MARGIN)
            self.margin_y = min(self.margin_y, MAX_MARGIN)
        # the land spreads well beyond its outermost towns; keep it all on the picture with open sea round it
        self.margin_x = max(self.margin_x, MIN_MARGIN)
        self.margin_y = max(self.margin_y, MIN_MARGIN)
        self.origin_x = self.min_x - self.margin_x
        self.origin_y = self.min_y - self.margin_y
        self.width = int(math.ceil((span_x + 2 * self.margin_x) * self.k))
        self.height = int(math.ceil((span_y + 2 * self.margin_y) * self.k))

    def texel(self, x: float, y: float) -> tuple[float, float]:
        return (x - self.origin_x) * self.k, (y - self.origin_y) * self.k

    # ----- fields -------------------------------------------------------------------------------------------------

    def fields(self) -> None:
        from terra import LandShaper
        h, w = self.height, self.width
        shape = (h, w)
        tx = (np.arange(w) + 0.5) / self.k + self.origin_x
        ty = (np.arange(h) + 0.5) / self.k + self.origin_y
        self.X, self.Y = np.meshgrid(tx, ty)
        shaper = LandShaper(self)
        shaper.shape()
        self.shaper = shaper
        self.land = shaper.land
        self.sea = ~self.land
        self.ids = shaper.ids
        self.best = shaper.best
        self.ocean = shaper.ocean
        self.lakes = shaper.lakes
        # each open-water texel belongs to its nearest sea region, out to where the lanes give way to open ocean
        self.sea_ids = None
        if any(self.is_sea):
            sea_best = np.full(shape, np.inf, dtype=np.float32)
            sea_ids = np.full(shape, -1, dtype=np.int32)
            for i, r in enumerate(self.regions):
                if not self.is_sea[i]:
                    continue
                sy, sx = shaper.window(r["position"]["x"], r["position"]["y"], 150)
                d = np.hypot(self.X[sy, sx] - r["position"]["x"], self.Y[sy, sx] - r["position"]["y"])
                sub = sea_best[sy, sx]
                closer = d < sub
                sub[closer] = d[closer]
                sea_ids[sy, sx][closer] = i
            self.sea_ids = np.where(self.ocean & (sea_best < 150), sea_ids, -1)
        self.inner = self.land & ~dilate(self.sea, max(3, int(3 * self.k)))

    def spread(self) -> list[float]:
        """How much wider than the Hanul continent's (median link 45 units) each region's landmass is laid out."""
        by_continent: dict[str, list[float]] = {}
        for r in self.regions:
            if r.get("kind") == "sea":
                continue
            ds = [math.dist((r["position"]["x"], r["position"]["y"]), (o["position"]["x"], o["position"]["y"]))
                  for o in (self.regions[self.index[n["region"]]] for n in r.get("neighbours", []) if n["region"] in self.index)
                  if o.get("kind") != "sea"]
            if ds:
                by_continent.setdefault(r.get("continent", ""), []).append(sum(ds) / len(ds))
        factor = {c: (m / 45.0 if m > 50.0 else 1.0) for c, m in ((c, sorted(v)[len(v) // 2]) for c, v in by_continent.items())}
        return [factor.get(r.get("continent", ""), 1.0) for r in self.regions]

    def links(self):
        seen = set()
        for r in self.regions:
            for n in r.get("neighbours", []):
                other = n["region"]
                if other not in self.index:
                    continue
                key = tuple(sorted((r["id"], other)))
                if key in seen or n.get("tide"):
                    # a tide causeway is under the sea most of the year: it shapes no land (see paint_causeways)
                    continue
                seen.add(key)
                b = self.regions[self.index[other]]
                yield r, b, bool(n.get("road")), r.get("kind") == "sea" or b.get("kind") == "sea"

    def causeways(self):
        seen = set()
        for r in self.regions:
            for n in r.get("neighbours", []):
                other = n["region"]
                key = tuple(sorted((r["id"], other)))
                if not n.get("tide") or other not in self.index or key in seen:
                    continue
                seen.add(key)
                yield r, self.regions[self.index[other]]

    # ----- painting -----------------------------------------------------------------------------------------------

    def paint(self) -> None:
        from relief import Relief
        relief = Relief(self)
        self.img, self.data = relief.run()
        self.relief = relief
        self.paint_borders()
        self.paint_roads()
        self.paint_lanes()
        self.paint_causeways()
        self.paint_icons()
        self.paint_cities()

    def paint_borders(self) -> None:
        ids = self.ids
        diff = np.zeros_like(self.land)
        diff[:, 1:] |= (ids[:, 1:] != ids[:, :-1]) & (ids[:, 1:] >= 0) & (ids[:, :-1] >= 0)
        diff[1:, :] |= (ids[1:, :] != ids[:-1, :]) & (ids[1:, :] >= 0) & (ids[:-1, :] >= 0)
        checker = ((np.indices(ids.shape).sum(axis=0)) % 2).astype(bool)
        where = diff & checker & self.land
        blended = (self.img[where].astype(np.int32) * 7 + np.array(PALETTE["border"]) * 3) // 10
        self.img[where] = blended.astype(np.uint8)

    def coastline_points(self) -> np.ndarray:
        edge = self.land & dilate(self.sea, 1)
        ys, xs = np.nonzero(edge)
        if len(xs) == 0:
            return np.zeros((0, 2))
        step = max(1, len(xs) // 600)
        return np.stack([xs[::step], ys[::step]], axis=1).astype(float)

    def paint_roads(self) -> None:
        self.road_curves = []
        draw_img = Image.fromarray(self.img)
        draw = ImageDraw.Draw(draw_img)
        for a, b, road, sea_lane in self.links():
            if sea_lane:
                continue
            ax, ay = self.texel(a["position"]["x"], a["position"]["y"])
            bx, by = self.texel(b["position"]["x"], b["position"]["y"])
            length = math.hypot(bx - ax, by - ay)
            if length < 1:
                continue
            nx, ny = -(by - ay) / length, (bx - ax) / length
            bend = self.rand.uniform(-0.1, 0.1) * length
            mx, my = (ax + bx) / 2 + nx * bend, (ay + by) / 2 + ny * bend
            if road:
                self.road_curves.append({"a": a["id"], "b": b["id"], "bend": [round(mx / self.k + self.origin_x, 3), round(my / self.k + self.origin_y, 3)]})
            points = []
            steps = max(8, int(length / 2))
            for i in range(steps + 1):
                t = i / steps
                x = (1 - t) ** 2 * ax + 2 * (1 - t) * t * mx + t * t * bx
                y = (1 - t) ** 2 * ay + 2 * (1 - t) * t * my + t * t * by
                points.append((x, y))
            if road:
                # a worn earth road with a pale crown, unbroken like a real highway seen from above
                width = max(2, int(round(1.0 * self.k)))
                draw.line(points, fill=PALETTE["road"], width=width, joint="curve")
                self.dashed(draw, [(x, y - 0.5) for x, y in points], PALETTE["road_light"], 1, int(3 * self.k), int(1 * self.k))
            else:
                self.dashed(draw, points, PALETTE["track"], 1, max(1, int(1 * self.k)), int(3 * self.k))
        self.img = np.array(draw_img)

    def paint_lanes(self) -> None:
        """Sea lanes as dotted wakes from harbour to open water; lanes shut until a later age are darker."""
        draw_img = Image.fromarray(self.img)
        draw = ImageDraw.Draw(draw_img)
        dash, gap = max(1, int(1.5 * self.k)), max(2, int(3 * self.k))
        for a, b, _road, sea_lane in self.links():
            if not sea_lane:
                continue
            late = max(int(a.get("opensDay", 0)), int(b.get("opensDay", 0))) > 0
            points = [self.texel(a["position"]["x"], a["position"]["y"]), self.texel(b["position"]["x"], b["position"]["y"])]
            # start a harbour's lane at its shore so the wake does not cross the town
            for end, region in ((0, a), (1, b)):
                if region.get("kind") != "sea":
                    other = points[1 - end]
                    x, y = points[end]
                    d = math.hypot(other[0] - x, other[1] - y) or 1.0
                    pull = min(0.45, 10 * self.k / d)
                    points[end] = (x + (other[0] - x) * pull, y + (other[1] - y) * pull)
            steps = max(2, int(math.hypot(points[1][0] - points[0][0], points[1][1] - points[0][1]) // 2))
            line = [(points[0][0] + (points[1][0] - points[0][0]) * t / steps, points[0][1] + (points[1][1] - points[0][1]) * t / steps) for t in range(steps + 1)]
            self.dashed(draw, line, PALETTE["lane_late" if late else "lane"], max(1, int(self.k)), dash, gap)
        self.img = np.array(draw_img)

    def paint_causeways(self) -> None:  # noqa: C901
        """Tide causeways as a broken line of pale stepping stones over the shallows, between their two shores."""
        draw_img = Image.fromarray(self.img)
        draw = ImageDraw.Draw(draw_img)
        for a, b in self.causeways():
            pa, pb = self.texel(a["position"]["x"], a["position"]["y"]), self.texel(b["position"]["x"], b["position"]["y"])
            length = math.hypot(pb[0] - pa[0], pb[1] - pa[1])
            steps = max(2, int(length // 2))
            nx, ny = -(pb[1] - pa[1]) / length, (pb[0] - pa[0]) / length
            line = []
            for t in range(steps + 1):
                f = t / steps
                wob = math.sin(f * math.pi * 3.0) * 2.5 * self.k
                line.append((pa[0] + (pb[0] - pa[0]) * f + nx * wob, pa[1] + (pb[1] - pa[1]) * f + ny * wob))
            stone = max(1, int(round(1.2 * self.k)))
            # a halo of shallow water, then the wet sand stones
            draw.line(line, fill=CAUSEWAY_SHALLOWS, width=stone + 4 * max(1, int(self.k)), joint="curve")
            self.dashed(draw, line, CAUSEWAY_STONE, stone + 1, int(2 * self.k), int(1.5 * self.k))
        self.img = np.array(draw_img)

    @staticmethod
    def dashed(draw: ImageDraw.ImageDraw, points: list[tuple[float, float]], colour, width: int, dash: int, gap: int) -> None:
        run = 0.0
        on = True
        segment: list[tuple[float, float]] = [points[0]]
        for (x0, y0), (x1, y1) in zip(points, points[1:]):
            run += math.hypot(x1 - x0, y1 - y0)
            segment.append((x1, y1))
            limit = dash if on else gap
            if run >= limit:
                if on and len(segment) > 1:
                    draw.line(segment, fill=colour, width=width)
                run = 0.0
                on = not on
                segment = [(x1, y1)]
        if on and len(segment) > 1:
            draw.line(segment, fill=colour, width=width)

    @property
    def icon_scale(self) -> int:
        """Icons are drawn for 4/3 texels per unit and blown up whole for denser pictures."""
        return max(1, int(round(self.k / (4.0 / 3.0))))

    def stamp(self, x: int, y: int, pattern: str, extra: dict | None = None, scale: int | None = None) -> None:
        rows = rows_of(pattern)
        f = scale or self.icon_scale
        hgt = len(rows) * f
        wid = len(rows[0]) * f
        left = x - wid // 2
        top = y - hgt + 1
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch == ".":
                    continue
                colour = (extra or {}).get(ch) or ICON_INK.get(ch)
                if colour is None:
                    continue
                px, py = left + i * f, top + j * f
                x0, x1 = max(0, px), min(self.width, px + f)
                y0, y1 = max(0, py), min(self.height, py + f)
                if x0 < x1 and y0 < y1:
                    self.img[y0:y1, x0:x1] = colour

    def paint_icons(self) -> None:
        f = self.icon_scale
        area_scale = (self.k / (4.0 / 3.0)) ** 2 / (f * f)
        stamps: list[tuple[int, int, str]] = []
        grid: dict[tuple[int, int], list[tuple[float, float]]] = {}
        cell = 8 * f

        def free(x: float, y: float, spacing: float) -> bool:
            gx, gy = int(x // cell), int(y // cell)
            for ox in (-1, 0, 1):
                for oy in (-1, 0, 1):
                    for tx, ty in grid.get((gx + ox, gy + oy), ()):
                        if math.hypot(x - tx, y - ty) < spacing:
                            return False
            return True

        for i, r in enumerate(self.regions):
            if r["terrain"] not in TERRAIN_ICONS:
                continue
            icons, count, spacing = TERRAIN_ICONS[r["terrain"]]
            count = max(1, int(round(count * area_scale)))
            spacing = spacing * f
            cx, cy = self.texel(r["position"]["x"], r["position"]["y"])
            ys, xs = np.nonzero((self.ids == i) & self.inner)
            if len(xs) == 0:
                continue
            if r["terrain"] == "mountain":
                candidates = self.ridge(cx, cy, xs, ys, count)
            else:
                order = self.rng.permutation(len(xs))
                candidates = [(float(xs[j]), float(ys[j])) for j in order[: count * 12]]
            placed = 0
            for x, y in candidates:
                if placed >= count:
                    break
                if math.hypot(x - cx, y - cy) < 12 * f:
                    continue
                if not free(x, y, spacing):
                    continue
                pattern = icons[self.rand.randrange(len(icons))]
                stamps.append((int(x), int(y), pattern))
                grid.setdefault((int(x // cell), int(y // cell)), []).append((x, y))
                placed += 1
        stamps.sort(key=lambda s: s[1])
        for x, y, pattern in stamps:
            self.stamp(x, y, pattern)

    def ridge(self, cx: float, cy: float, xs: np.ndarray, ys: np.ndarray, count: int) -> list[tuple[float, float]]:
        angle = self.rand.uniform(0, math.pi)
        dx, dy = math.cos(angle), math.sin(angle)
        half = 0.42 * math.sqrt(len(xs))
        out = []
        inside = set(zip(xs.tolist(), ys.tolist()))
        for n in range(count * 4):
            t = self.rand.uniform(-half, half)
            side = self.rand.uniform(-6 * self.icon_scale, 6 * self.icon_scale)
            x = cx + dx * t - dy * side
            y = cy + dy * t + dx * side
            if (int(x), int(y)) in inside:
                out.append((x, y))
        return out

    def paint_cities(self) -> None:
        for r in self.regions:
            if r.get("kind") == "sea":
                continue
            if r.get("port"):
                self.paint_anchor(r)
            culture = self.cultures.get(r["culture"], {})
            palette = culture.get("palette", {})
            roof = hex_rgb(palette.get("accent1", "#8b4a2a"))
            flag = hex_rgb(palette.get("base", "#c8402a"))
            x, y = self.texel(r["position"]["x"], r["position"]["y"])
            walls = int(r.get("city", {}).get("walls", 1))
            pattern = CAPITAL if r.get("capital") else CITY.get(max(1, min(3, walls)), CITY[1])
            rows = rows_of(pattern)
            self.stamp(int(x), int(y) + len(rows) * self.icon_scale // 2, pattern, {"r": roof, "f": flag, "O": ICON_INK["o"]})

    def paint_anchor(self, r: dict) -> None:
        """An anchor on the water beside a harbour, towards its first sea lane."""
        seas = [self.regions[self.index[n["region"]]] for n in r.get("neighbours", []) if n["region"] in self.index and self.regions[self.index[n["region"]]].get("kind") == "sea"]
        if not seas:
            return
        x, y = r["position"]["x"], r["position"]["y"]
        sx, sy = seas[0]["position"]["x"], seas[0]["position"]["y"]
        d = math.hypot(sx - x, sy - y) or 1.0
        ax, ay = self.texel(x + (sx - x) / d * 13, y + (sy - y) / d * 13)
        self.stamp(int(ax), int(ay) + 3 * self.icon_scale, ANCHOR)

    # ----- checks -------------------------------------------------------------------------------------------------

    def verify(self) -> list[str]:
        """What the picture must keep true of the content: towns on land, seas on open water, land links over land,
        harbours on a shore the ocean reaches."""
        problems = []

        def at(x, y):
            tx, ty = self.texel(x, y)
            return int(min(self.height - 1, max(0, ty))), int(min(self.width - 1, max(0, tx)))

        shore_y, shore_x = np.nonzero(self.ocean & dilate(self.land, 1))
        for r in self.regions:
            y, x = at(r["position"]["x"], r["position"]["y"])
            if r.get("kind") == "sea":
                if not self.ocean[y, x]:
                    problems.append(f"sea region {r['id']} is not on open water")
            else:
                if not self.land[y, x] or self.ids[y, x] != self.index[r["id"]]:
                    problems.append(f"region {r['id']} does not stand on its own land")
                if r.get("port"):
                    d = np.hypot(shore_x - x, shore_y - y).min() / self.k if len(shore_x) else math.inf
                    if d > 26:
                        problems.append(f"harbour {r['id']} lies {d:.0f} units from the open sea")
        for a, b, _road, sea_lane in self.links():
            if sea_lane:
                continue
            ax, ay, bx, by = a["position"]["x"], a["position"]["y"], b["position"]["x"], b["position"]["y"]
            steps = max(2, int(math.hypot(bx - ax, by - ay)))
            run = longest = 0
            for i in range(steps + 1):
                y, x = at(ax + (bx - ax) * i / steps, ay + (by - ay) * i / steps)
                run = 0 if self.land[y, x] else run + 1
                longest = max(longest, run)
            # a short causeway or ferry over a harbour's mouth is allowed, a sea between is not
            if longest > 16:
                problems.append(f"land link {a['id']} - {b['id']} crosses {longest} units of water")
        return problems

    # ----- output -------------------------------------------------------------------------------------------------

    def write(self, out: pathlib.Path) -> None:
        out.mkdir(parents=True, exist_ok=True)
        Image.fromarray(self.img, "RGB").save(out / f"{self.name}.png", optimize=True)
        # region id + 1 split over red (low byte) and green (high byte), 0 where no region is
        ids = np.where(self.ids < 0, 0, self.ids + 1)
        if self.sea_ids is not None:
            ids = np.where(self.sea_ids >= 0, self.sea_ids + 1, ids)
        rgb = np.zeros((self.height, self.width, 3), dtype=np.uint8)
        rgb[..., 0] = ids & 0xFF
        rgb[..., 1] = ids >> 8
        Image.fromarray(rgb, "RGB").save(out / f"{self.name}_ids.png", optimize=True)
        # elevation, water and vegetation for the client's terrain shader (see relief.py)
        Image.fromarray(self.data, "RGB").save(out / f"{self.name}_data.png", optimize=True)
        keep = out / f"{self.name}_data.png.import"
        if not keep.exists():
            # the client reads the picture with FileAccess, so Godot must ship it raw
            keep.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")
        sidecar = {
            "version": 3,
            "scenario": self.scenario["id"],
            "originX": self.origin_x,
            "originY": self.origin_y,
            "pixelsPerUnit": self.k,
            "scale": self.scale,
            "width": self.width,
            "height": self.height,
            "regions": [r["id"] for r in self.regions],
            # each road's quadratic control point in map units, so the client's caravans follow the painted road
            "roads": self.road_curves,
        }
        (out / f"{self.name}.json").write_text(json.dumps(sidecar, indent=2) + "\n", encoding="utf-8")
        print(f"{self.name}: {self.width}x{self.height} texels, {self.k:.3f}/unit, scale {self.scale:.3f}, {len(self.regions)} regions")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--content", default="content")
    parser.add_argument("--out", default="client/assets/maps")
    parser.add_argument("--scenario", action="append", help="scenario id; default: every scenario in the content")
    args = parser.parse_args()
    content = pathlib.Path(args.content)
    scenarios = args.scenario or [
        json.loads(f.read_text(encoding="utf-8"))["id"] for f in sorted((content / "core" / "scenarios").glob("*.json"))
    ]
    for scenario in scenarios:
        started = time.perf_counter()
        painter = Painter(content, scenario)
        painter.layout()
        painter.fields()
        problems = painter.verify()
        for problem in problems:
            print("  problem:", problem)
        if problems:
            raise SystemExit(f"{painter.name}: {len(problems)} problems")
        painter.paint()
        painter.write(pathlib.Path(args.out))
        print(f"  {time.perf_counter() - started:.1f}s")


if __name__ == "__main__":
    main()
