#!/usr/bin/env python3
"""Paints the campaign map of a scenario from the region content, in the pixel-art style of the game.

For each scenario it writes three files into the output folder:
  <name>.png       the picture: sea and shallows, coasts, terrain, rivers, roads, sea lanes, harbours, region borders
                   and walled cities
  <name>_ids.png   one texel per picture texel: 0 where no region is, i + 1 for the i-th region of the sidecar's
                   "regions" list, stored as red = low byte and green = high byte; sea regions own their open water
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
    "mountain": ([MOUNTAIN_BIG, MOUNTAIN_BIG, MOUNTAIN_SMALL], 16, 3),
    "hills": ([HILL, HILL, HILL, MOUNTAIN_SMALL], 14, 3),
    "forest": ([TREE, TREE, PINE, BUSH], 34, 2),
    "jungle": ([PALM, PALM, TREE, BUSH], 30, 2),
    "desert": ([DUNE, DUNE, DUNE], 14, 4),
    "steppe": ([TUFT, TUFT, BUSH], 10, 4),
    "plain": ([TUFT, BUSH], 6, 5),
    "river": ([TUFT, TREE], 6, 5),
    "coast": ([TUFT, PINE], 6, 5),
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


def geodesic_dilate(seed: np.ndarray, within: np.ndarray) -> np.ndarray:
    """Grows the seed inside the mask until nothing more can be reached (a flood fill)."""
    out = seed & within
    while True:
        grown = dilate(out, 1) & within
        if np.array_equal(grown, out):
            return out
        out = grown


def segment_distance(px: np.ndarray, py: np.ndarray, a: tuple[float, float], b: tuple[float, float]) -> np.ndarray:
    ax, ay = a
    bx, by = b
    dx, dy = bx - ax, by - ay
    length2 = dx * dx + dy * dy
    if length2 == 0:
        return np.hypot(px - ax, py - ay)
    t = np.clip(((px - ax) * dx + (py - ay) * dy) / length2, 0, 1)
    return np.hypot(px - (ax + t * dx), py - (ay + t * dy))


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
        self.origin_x = self.min_x - self.margin_x
        self.origin_y = self.min_y - self.margin_y
        self.width = int(math.ceil((span_x + 2 * self.margin_x) * self.k))
        self.height = int(math.ceil((span_y + 2 * self.margin_y) * self.k))

    def texel(self, x: float, y: float) -> tuple[float, float]:
        return (x - self.origin_x) * self.k, (y - self.origin_y) * self.k

    # ----- fields -------------------------------------------------------------------------------------------------

    def fields(self) -> None:
        h, w = self.height, self.width
        shape = (h, w)
        tx = (np.arange(w) + 0.5) / self.k + self.origin_x
        ty = (np.arange(h) + 0.5) / self.k + self.origin_y
        self.X, self.Y = np.meshgrid(tx, ty)
        warp = 9.0
        cell = max(8, int(28 * self.k))
        wx = (fbm(shape, cell, self.rng) - 0.5) * 2 * warp
        wy = (fbm(shape, cell, self.rng) - 0.5) * 2 * warp
        px, py = self.X + wx, self.Y + wy
        best = np.full(shape, np.inf)
        ids = np.full(shape, -1, dtype=np.int32)
        sea_best = np.full(shape, np.inf)
        sea_ids = np.full(shape, -1, dtype=np.int32)
        for i, r in enumerate(self.regions):
            d = np.hypot(px - r["position"]["x"], py - r["position"]["y"])
            into, into_ids = (sea_best, sea_ids) if self.is_sea[i] else (best, ids)
            closer = d < into
            into[closer] = d[closer]
            into_ids[closer] = i
        self.ids = ids
        self.best = best
        spread = self.spread()
        reach = np.array([(22.0 if r["terrain"] == "coast" else 36.0) * spread[i] for i, r in enumerate(self.regions)])
        coast_noise = (fbm(shape, max(6, int(14 * self.k)), self.rng, octaves=4) - 0.5) * 30
        land = (ids >= 0) & (best < reach[np.maximum(ids, 0)] + coast_noise)
        for a, b, _road, sea_lane in self.links():
            if sea_lane:
                continue
            pa = (a["position"]["x"], a["position"]["y"])
            pb = (b["position"]["x"], b["position"]["y"])
            land |= segment_distance(self.X, self.Y, pa, pb) < 11 * spread[self.index[a["id"]]]
        # the water a fleet sails stays water, however close the shores
        land &= ~(sea_best < 12)
        # ocean = the sea connected to the picture's edge; ponds become land, lakes wide enough to hold a boat stay
        sea = ~land
        seed = np.zeros_like(sea)
        seed[0, :] = seed[-1, :] = seed[:, 0] = seed[:, -1] = True
        ocean = geodesic_dilate(seed & sea, sea)
        lakes = sea & ~ocean
        if lakes.any():
            core = ~dilate(~lakes, max(3, int(4 * self.k)))
            big = geodesic_dilate(core & lakes, lakes)
            land |= lakes & ~big
        self.land = land
        self.sea = ~land
        self.ids[self.sea] = -1
        # each open-water texel belongs to its nearest sea region, out to where the lanes give way to open ocean
        self.sea_ids = np.where(self.sea & ocean & ~lakes & (sea_best < 150), sea_ids, -1) if any(self.is_sea) else None
        self.shallow1 = self.sea & dilate(land, max(2, int(2 * self.k)))
        self.shallow2 = self.sea & dilate(land, max(4, int(5 * self.k)))
        self.beach = land & dilate(self.sea, max(1, int(1.0 * self.k))) & (self.wave_noise_for_beach() > 0.42)
        self.inner = land & ~dilate(self.sea, max(3, int(3 * self.k)))
        self.terrain_noise = fbm(shape, max(4, int(6 * self.k)), self.rng, octaves=2)
        self.wave_noise = fbm(shape, max(6, int(10 * self.k)), self.rng, octaves=2)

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

    def wave_noise_for_beach(self) -> np.ndarray:
        return fbm((self.height, self.width), max(6, int(12 * self.k)), self.rng, octaves=2)

    def links(self):
        seen = set()
        for r in self.regions:
            for n in r.get("neighbours", []):
                other = n["region"]
                if other not in self.index:
                    continue
                key = tuple(sorted((r["id"], other)))
                if key in seen:
                    continue
                seen.add(key)
                b = self.regions[self.index[other]]
                yield r, b, bool(n.get("road")), r.get("kind") == "sea" or b.get("kind") == "sea"

    # ----- painting -----------------------------------------------------------------------------------------------

    def paint(self) -> None:
        h, w = self.height, self.width
        img = np.zeros((h, w, 3), dtype=np.uint8)
        checker = ((np.indices((h, w)).sum(axis=0)) % 2).astype(bool)
        shade = (self.terrain_noise + np.where(checker, 0.06, -0.06)) > 0.5
        terrain = np.array([r["terrain"] for r in self.regions] + ["plain"])
        terrain_of = terrain[np.where(self.ids < 0, len(self.regions), self.ids)]
        for name, shades in PALETTE.items():
            if not isinstance(shades, list):
                continue
            here = (terrain_of == name) & self.land
            img[here & ~shade] = shades[0]
            img[here & shade] = shades[1]
        deep = self.wave_noise > 0.58
        img[self.sea] = PALETTE["sea"]
        img[self.sea & deep] = PALETTE["sea_deep"]
        img[self.shallow2] = PALETTE["shallow"]
        img[self.shallow1] = PALETTE["shallow2"]
        waves = self.sea & ~self.shallow2 & (self.wave_noise > 0.5) & (self.wave_noise < 0.515) & checker
        img[waves] = PALETTE["wave"]
        img[self.beach & ~shade] = PALETTE["beach"]
        img[self.beach & shade] = PALETTE["beach2"]
        self.img = img
        self.paint_borders()
        self.paint_rivers()
        self.paint_roads()
        self.paint_lanes()
        self.paint_icons()
        self.paint_cities()

    def paint_borders(self) -> None:
        ids = self.ids
        diff = np.zeros_like(self.land)
        diff[:, 1:] |= (ids[:, 1:] != ids[:, :-1]) & (ids[:, 1:] >= 0) & (ids[:, :-1] >= 0)
        diff[1:, :] |= (ids[1:, :] != ids[:-1, :]) & (ids[1:, :] >= 0) & (ids[:-1, :] >= 0)
        checker = ((np.indices(ids.shape).sum(axis=0)) % 2).astype(bool)
        where = diff & checker & self.land
        blended = (self.img[where].astype(np.int32) * 6 + np.array(PALETTE["border"]) * 4) // 10
        self.img[where] = blended.astype(np.uint8)

    def coastline_points(self) -> np.ndarray:
        edge = self.land & dilate(self.sea, 1)
        ys, xs = np.nonzero(edge)
        if len(xs) == 0:
            return np.zeros((0, 2))
        step = max(1, len(xs) // 600)
        return np.stack([xs[::step], ys[::step]], axis=1).astype(float)

    def paint_rivers(self) -> None:
        coast = self.coastline_points()
        if len(coast) == 0:
            return
        draw_img = Image.fromarray(self.img)
        draw = ImageDraw.Draw(draw_img)
        width = max(2, int(round(1.5 * self.k)))
        for r in self.regions:
            if r["terrain"] != "river":
                continue
            cx, cy = self.texel(r["position"]["x"], r["position"]["y"])
            # start a little off the city so the river runs beside it, not through it
            start_angle = self.rand.uniform(0, math.tau)
            x = cx + math.cos(start_angle) * 9 * self.k
            y = cy + math.sin(start_angle) * 9 * self.k
            points = [(x, y)]
            heading = None
            for _ in range(600):
                d = np.hypot(coast[:, 0] - x, coast[:, 1] - y)
                j = int(np.argmin(d))
                if d[j] < 2:
                    points.append((float(coast[j, 0]), float(coast[j, 1])))
                    break
                goal = math.atan2(coast[j, 1] - y, coast[j, 0] - x)
                if heading is None:
                    heading = goal
                turn = (goal - heading + math.pi) % math.tau - math.pi
                heading += max(-0.35, min(0.35, turn)) + self.rand.uniform(-0.45, 0.45)
                step = 3.0
                x += math.cos(heading) * step
                y += math.sin(heading) * step
                if not (0 <= x < self.width and 0 <= y < self.height):
                    break
                points.append((x, y))
                if self.sea[int(y), int(x)]:
                    break
            if len(points) > 3:
                draw.line(points, fill=PALETTE["river_line"], width=width, joint="curve")
                lit = [(px - 1, py - 1) for px, py in points]
                draw.line(lit, fill=PALETTE["river_light"], width=1)
                for px, py in points[-3:]:
                    draw.ellipse((px - width, py - width, px + width, py + width), fill=PALETTE["river_line"])
        self.img = np.array(draw_img)

    def paint_roads(self) -> None:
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
            points = []
            steps = max(8, int(length / 2))
            for i in range(steps + 1):
                t = i / steps
                x = (1 - t) ** 2 * ax + 2 * (1 - t) * t * mx + t * t * bx
                y = (1 - t) ** 2 * ay + 2 * (1 - t) * t * my + t * t * by
                points.append((x, y))
            if road:
                width = max(2, int(round(1.2 * self.k)))
                dash, gap = int(4 * self.k), int(2 * self.k)
                self.dashed(draw, points, PALETTE["road"], width, dash, gap)
                self.dashed(draw, [(x, y - 1) for x, y in points], PALETTE["road_light"], 1, dash, gap)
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
            icons, count, spacing = TERRAIN_ICONS.get(r["terrain"], ([TUFT], 1, 5))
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
        sidecar = {
            "version": 2,
            "scenario": self.scenario["id"],
            "originX": self.origin_x,
            "originY": self.origin_y,
            "pixelsPerUnit": self.k,
            "scale": self.scale,
            "width": self.width,
            "height": self.height,
            "regions": [r["id"] for r in self.regions],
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
        painter.paint()
        painter.write(pathlib.Path(args.out))
        print(f"  {time.perf_counter() - started:.1f}s")


if __name__ == "__main__":
    main()
