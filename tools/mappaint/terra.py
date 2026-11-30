"""The shape of the land: fractal coastlines, climate and river networks for the campaign map painter.

Everything here works in map units, so a place looks the same in every scenario that shows it, whatever the texel
size. The painter (paint.py) asks for three things:

  LandShaper.shape()   the land mask and the owner of every land texel. Each continent grows out of its regions
                       through domain-warped fractal noise, with its own character (fjords in the Frostlands,
                       an archipelago in the Windward Isles, broad gulfs in the Sunlands ...). The regions themselves
                       always stand on land, land links always run over land, sea regions and lanes stay open water,
                       and two continents never touch: a strait runs between them.
  Climate.biomes()     the ground away from the towns: temperature from latitude, rain from the oceans and a
                       continent's lean, giving ice, tundra, taiga, steppe, desert, savanna and jungle.
  rivers()             a drainage network: a priority flood from the sea gives every land cell its way down, rain
                       is gathered along it, and the big flows become rivers that widen towards their mouths.

No scipy: noise is lattice value noise sampled at rotated coordinates, connected parts come from a run-length
union-find, both plain numpy. All randomness comes from the generator the painter passes in.
"""
from __future__ import annotations

import heapq
import math

import numpy as np

# Each continent's character. reach: how far (units) its land spreads from a town; amp: how hard the noise pushes
# the shore in and out; fjord: narrow inlets cut by ridged noise; isles: islands scattered off the coast;
# lakes: inland water; gulf: large bites taken out of the coast; temp/rain: climate lean.
CHARACTER = {
    "hanul":     dict(reach=80, amp=24, fjord=0.15, isles=0.35, lakes=0.45, gulf=0.5, temp=0.00, rain=0.05),
    "seori":     dict(reach=86, amp=28, fjord=1.00, isles=0.80, lakes=0.70, gulf=0.4, temp=-0.30, rain=0.10),
    "byeot":     dict(reach=106, amp=22, fjord=0.00, isles=0.20, lakes=0.35, gulf=0.9, temp=0.30, rain=-0.25),
    "saebyeok":  dict(reach=88, amp=30, fjord=0.35, isles=0.55, lakes=0.80, gulf=0.6, temp=0.05, rain=0.25),
    "baramseom": dict(reach=50, amp=16, fjord=0.00, isles=1.00, lakes=0.00, gulf=0.2, temp=0.25, rain=0.30),
    "kkeut":     dict(reach=94, amp=30, fjord=0.70, isles=0.60, lakes=0.30, gulf=0.5, temp=-0.55, rain=-0.05),
    "jamgin":    dict(reach=58, amp=32, fjord=0.45, isles=1.00, lakes=0.90, gulf=0.7, temp=0.35, rain=0.45),
}
DEFAULT_CHARACTER = CHARACTER["hanul"]
TERRAIN_REACH = {"coast": 0.62, "river": 0.9, "plain": 1.0, "forest": 1.05, "hills": 1.05, "mountain": 1.1,
                 "steppe": 1.1, "desert": 1.1, "jungle": 1.0}
# The widest a region's land may reach, in units: beyond this the distance field is not computed.
WINDOW = 230.0
# How much of the open water beyond 150 units from another continent's shore the land grows into.
GAP_GROWTH = 0.5


class Noise:
    """Lattice value noise sampled anywhere; every octave is rotated and shifted so the grid never shows."""

    def __init__(self, rng: np.random.Generator, size: int = 256):
        self.size = size
        self.lattice = rng.random((size, size)).astype(np.float32)
        self.rng = rng

    def value(self, x: np.ndarray, y: np.ndarray) -> np.ndarray:
        x0 = np.floor(x)
        y0 = np.floor(y)
        tx = (x - x0).astype(np.float32)
        ty = (y - y0).astype(np.float32)
        tx = tx * tx * (3 - 2 * tx)
        ty = ty * ty * (3 - 2 * ty)
        m = self.size - 1
        xi = x0.astype(np.int64) & m
        yi = y0.astype(np.int64) & m
        xj = (xi + 1) & m
        yj = (yi + 1) & m
        g = self.lattice
        top = g[yi, xi] * (1 - tx) + g[yi, xj] * tx
        bottom = g[yj, xi] * (1 - tx) + g[yj, xj] * tx
        return top * (1 - ty) + bottom * ty

    def fbm(self, x: np.ndarray, y: np.ndarray, scale: float, octaves: int, persistence: float = 0.5,
            ridged: bool = False) -> np.ndarray:
        """Fractal noise in -1..1 (ridged: 0..1, sharp crests) with features about `scale` units across."""
        out = np.zeros(x.shape, dtype=np.float32)
        amp, total, freq = 1.0, 0.0, 1.0 / scale
        for _ in range(octaves):
            a = self.rng.uniform(0, math.tau)
            ox, oy = self.rng.uniform(0, 4096, size=2)
            ca, sa = math.cos(a) * freq, math.sin(a) * freq
            u = x * ca - y * sa + ox
            v = x * sa + y * ca + oy
            n = self.value(u, v)
            if ridged:
                n = 1.0 - np.abs(2.0 * n - 1.0)
                n = n * n
            else:
                n = 2.0 * n - 1.0
            out += amp * n
            total += amp
            amp *= persistence
            freq *= 2.03
        return out / total


def label(mask: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Four-connected parts of a mask: (labels, sizes); label 0 is background, sizes[i] counts part i's texels."""
    h, w = mask.shape
    parent: list[int] = [0]

    def find(a: int) -> int:
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    m = mask.astype(np.int8)
    padded = np.zeros((h, w + 2), dtype=np.int8)
    padded[:, 1:-1] = m
    edges = np.diff(padded, axis=1)
    run_rows, run_starts, run_ends = [], [], []
    prev: tuple[np.ndarray, np.ndarray, np.ndarray] | None = None
    for y in range(h):
        starts = np.flatnonzero(edges[y] == 1)
        ends = np.flatnonzero(edges[y] == -1)
        ids = np.arange(len(parent), len(parent) + len(starts))
        parent.extend(ids.tolist())
        if prev is not None and len(starts) and len(prev[0]):
            ps, pe, pid = prev
            # runs overlap when one starts before the other ends
            lo = np.searchsorted(pe, starts, side="right")
            hi = np.searchsorted(ps, ends, side="left")
            for k in range(len(starts)):
                for j in range(lo[k], hi[k]):
                    ra, rb = find(int(ids[k])), find(int(pid[j]))
                    if ra != rb:
                        parent[max(ra, rb)] = min(ra, rb)
        run_rows.append(np.full(len(starts), y))
        run_starts.append(starts)
        run_ends.append(ends)
        prev = (starts, ends, ids)
    roots = np.array([find(i) for i in range(len(parent))], dtype=np.int64)
    uniq, compact = np.unique(roots, return_inverse=True)
    labels = np.zeros((h, w), dtype=np.int32)
    run_id = 1
    for y in range(h):
        for s, e in zip(run_starts[y], run_ends[y]):
            labels[y, s:e] = compact[run_id]
            run_id += 1
    sizes = np.bincount(labels.ravel(), minlength=len(uniq))
    sizes[0] = 0
    return labels, sizes


def edge_parts(labels: np.ndarray) -> np.ndarray:
    """The labels that touch the picture's edge."""
    edge = np.concatenate([labels[0], labels[-1], labels[:, 0], labels[:, -1]])
    return np.unique(edge[edge > 0])


def segment_distance(px, py, a, b):
    ax, ay = a
    bx, by = b
    dx, dy = bx - ax, by - ay
    length2 = dx * dx + dy * dy
    if length2 == 0:
        return np.hypot(px - ax, py - ay)
    t = np.clip(((px - ax) * dx + (py - ay) * dy) / length2, 0, 1)
    return np.hypot(px - (ax + t * dx), py - (ay + t * dy))


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def continent_of(region: dict) -> str:
    return region.get("continent", "core:continent/hanul").split("/")[-1]


class LandShaper:
    """Grows the land of a painter's regions into fractal continents (see the module text)."""

    def __init__(self, painter):
        self.p = painter
        self.noise = Noise(painter.rng)

    def window(self, x: float, y: float, radius: float) -> tuple[slice, slice]:
        p = self.p
        tx, ty = p.texel(x, y)
        r = radius * p.k
        x0, x1 = int(max(0, tx - r)), int(min(p.width, tx + r + 1))
        y0, y1 = int(max(0, ty - r)), int(min(p.height, ty + r + 1))
        return slice(y0, y1), slice(x0, x1)

    def shape(self) -> None:
        p = self.p
        X, Y = p.X.astype(np.float32), p.Y.astype(np.float32)
        shape = X.shape
        n = self.noise
        regions = p.regions
        spread = p.spread()
        land_idx = [i for i, r in enumerate(regions) if r.get("kind") != "sea"]
        everything = list(regions) + list(p.ghosts)
        by_id = {r["id"]: r for r in everything}
        seas = [r for r in everything if r.get("kind") == "sea"]
        ghost_land = [r for r in p.ghosts if r.get("kind") != "sea"]
        conts = sorted({continent_of(r) for r in everything if r.get("kind") != "sea"})
        cont_index = {c: j for j, c in enumerate(conts)}

        # warped coordinates: borders and shores wander instead of following straight Voronoi edges
        wx = n.fbm(X, Y, 70, 3) * 10
        wy = n.fbm(X, Y, 70, 3) * 10
        PX, PY = X + wx, Y + wy

        best = np.full(shape, np.inf, dtype=np.float32)
        ids = np.full(shape, -1, dtype=np.int32)
        # per continent: the nearest of its regions, so straits can be cut where two continents meet
        cont_best = np.full((len(conts),) + shape, np.inf, dtype=np.float32)
        reach_of = np.zeros(len(regions), dtype=np.float32)
        for i in land_idx:
            r = regions[i]
            ch = CHARACTER.get(continent_of(r), DEFAULT_CHARACTER)
            reach_of[i] = ch["reach"] * TERRAIN_REACH.get(r["terrain"], 1.0) * spread[i]
            x, y = r["position"]["x"], r["position"]["y"]
            sy, sx = self.window(x, y, WINDOW * spread[i])
            d = np.hypot(PX[sy, sx] - x, PY[sy, sx] - y)
            sub_best = best[sy, sx]
            closer = d < sub_best
            sub_best[closer] = d[closer]
            ids[sy, sx][closer] = i
            cb = cont_best[cont_index[continent_of(r)], sy, sx]
            np.minimum(cb, d, out=cb)
        for r in ghost_land:
            x, y = r["position"]["x"], r["position"]["y"]
            sy, sx = self.window(x, y, WINDOW)
            if sy.start >= sy.stop or sx.start >= sx.stop:
                continue
            cb = cont_best[cont_index[continent_of(r)], sy, sx]
            np.minimum(cb, np.hypot(PX[sy, sx] - x, PY[sy, sx] - y), out=cb)
        owner = np.maximum(ids, 0)
        has = ids >= 0
        reach = np.where(has, reach_of[owner], 0.0).astype(np.float32)
        # the nearest land of another continent: straits are cut where it is close, and where it is far the land
        # spreads out into the open water, so wide oceans narrow into seas
        mine = np.array([cont_index[continent_of(r)] if r.get("kind") != "sea" else -1 for r in regions])[owner]
        other = np.full(shape, np.inf, dtype=np.float32)
        for j in range(len(conts)):
            other = np.where(mine != j, np.minimum(other, cont_best[j]), other)
        del cont_best
        with np.errstate(invalid="ignore"):
            # only towards another continent: the outer rim of the world stays open ocean
            open_gap = np.where(np.isfinite(other), np.clip(other - best - 150.0, 0.0, 140.0), 0.0)
        reach = reach + np.where(has, GAP_GROWTH * open_gap, 0.0).astype(np.float32)
        char_keys = ("amp", "fjord", "isles", "lakes", "gulf")
        per_region = {k: np.array([CHARACTER.get(continent_of(r), DEFAULT_CHARACTER)[k] if r.get("kind") != "sea" else 0.0
                                   for r in regions], dtype=np.float32) for k in char_keys}
        # the character fields are blurred so two continents' styles do not meet on a hard line
        from relief import box_blur
        blur = max(1, int(25 * p.k))
        ch = {k: np.where(has, box_blur(np.where(has, v[owner], 0.0), blur), 0.0).astype(np.float32) for k, v in per_region.items()}

        # the shore: how far inside the land's reach a texel is, pushed in and out by fractal noise (the noise is
        # about +-0.4 at two sigma, so the factors below are in units per unit of noise)
        inside = reach - best
        big = n.fbm(X, Y, 260, 3)                  # whole capes and gulfs
        mid = n.fbm(X + 31, Y - 17, 70, 7, 0.58)   # headlands, bays, the ragged edge
        field = inside + ch["amp"] * 3.2 * mid + ch["gulf"] * 110 * big
        open_country = field.copy()

        # the sea keeps its own: land gives way about halfway towards a sea region, and a harbour's lane opens into
        # a widening bay so its ships reach the water
        sea_d = np.full(shape, np.inf, dtype=np.float32)
        for r in seas:
            x, y = r["position"]["x"], r["position"]["y"]
            sy, sx = self.window(x, y, 260)
            if sy.start >= sy.stop or sx.start >= sx.stop:
                continue
            np.minimum(sea_d[sy, sx], np.hypot(X[sy, sx] - x, Y[sy, sx] - y), out=sea_d[sy, sx])
        shore_noise = 40 * n.fbm(X - 13, Y + 71, 40, 6, 0.58)
        # around the hard minimum the land swells out, so a link over a narrow neck reads as an isthmus, not a wire
        swell = np.full(shape, -np.inf, dtype=np.float32)
        for a, b, _road, sea_lane in p.links():
            if sea_lane:
                continue
            pa = (a["position"]["x"], a["position"]["y"])
            pb = (b["position"]["x"], b["position"]["y"])
            sy, sx = self.span(pa, pb, 26)
            np.maximum(swell[sy, sx], 16 - segment_distance(X[sy, sx], Y[sy, sx], pa, pb), out=swell[sy, sx])
        field = np.maximum(field, swell * 1.8 + shore_noise)
        with np.errstate(invalid="ignore"):
            field = np.minimum(field, 2.1 * sea_d - best - 48 + shore_noise)
        bay = np.full(shape, np.inf, dtype=np.float32)
        lane_line = np.zeros(shape, dtype=bool)
        harbour_lanes = [(r, by_id[nb["region"]]) for r in regions if r.get("kind") != "sea"
                         for nb in r.get("neighbours", []) if by_id.get(nb["region"], {}).get("kind") == "sea"]
        for port, sea in harbour_lanes:
            pa = (port["position"]["x"], port["position"]["y"])
            pb = (sea["position"]["x"], sea["position"]["y"])
            sy, sx = self.span(pa, pb, 60)
            d = segment_distance(X[sy, sx], Y[sy, sx], pa, pb)
            from_port = np.hypot(X[sy, sx] - pa[0], Y[sy, sx] - pa[1])
            # negative inside the bay: a mouth that widens from the harbour towards the open sea
            width = 6 + 0.5 * np.maximum(0, from_port - 8 * spread[p.index[port["id"]]])
            np.minimum(bay[sy, sx], d - width, out=bay[sy, sx])
            lane_line[sy, sx] |= (d < 3.5) & (from_port > 14 * spread[p.index[port["id"]]])
        field = np.minimum(field, (bay + 14 * mid) * 3.0 + shore_noise * 0.8)
        # the lanes between seas stay open: a strait at least a few units wide wherever a lane runs, so seas the land
        # grew round are still joined to the ocean
        strait = np.full(shape, np.inf, dtype=np.float32)
        land_pts = np.array([(r["position"]["x"], r["position"]["y"]) for r in everything if r.get("kind") != "sea"], dtype=float)
        done = set()
        for a in seas:
            for nb in a.get("neighbours", []):
                b = by_id.get(nb["region"])
                if b is None or b.get("kind") != "sea" or (b["id"], a["id"]) in done:
                    continue
                done.add((a["id"], b["id"]))
                pa = (a["position"]["x"], a["position"]["y"])
                pb = (b["position"]["x"], b["position"]["y"])
                # only a lane through open water: one that passes close by a town crosses land and is left alone
                ts = np.linspace(0, 1, 12)
                lx, ly = pa[0] + (pb[0] - pa[0]) * ts, pa[1] + (pb[1] - pa[1]) * ts
                if np.min(np.hypot(land_pts[:, None, 0] - lx[None], land_pts[:, None, 1] - ly[None])) < 60:
                    continue
                sy, sx = self.span(pa, pb, 30)
                if sy.start >= sy.stop or sx.start >= sx.stop:
                    continue
                np.minimum(strait[sy, sx], segment_distance(X[sy, sx], Y[sy, sx], pa, pb) - 5, out=strait[sy, sx])
        field = np.minimum(field, (strait + 22 * mid + 10 * big) * 2.0 + shore_noise * 0.5)

        # fjords: long narrow channels from ridged noise, only near the shore
        ridges = n.fbm(PX * 1.0, PY * 0.55, 46, 4, 0.5, ridged=True)
        near_shore = smoothstep(-20, 0, field) * (1 - smoothstep(25, 60, field))
        field -= ch["fjord"] * 80 * smoothstep(0.62, 0.84, ridges) * near_shore
        # the picture's frame is always open sea: land fades out before it reaches the edge
        edge = np.minimum(np.minimum(X - p.origin_x, p.origin_x + p.width / p.k - X),
                          np.minimum(Y - p.origin_y, p.origin_y + p.height / p.k - Y))
        field = np.minimum(field, (edge - 30) * 2.0 + shore_noise * 0.5)
        land = field > 0
        # islands: bumps of high noise in the water off the coast
        isle = n.fbm(X - 77, Y + 51, 26, 5, 0.55)
        offshore = has & ~land & (field > -70) & (sea_d > 22) & (bay > 6)
        land |= offshore & (isle > 0.40 - 0.18 * ch["isles"] + 0.004 * np.maximum(0, -field))
        # lakes and inland seas: deep inside, where noise dips
        lake = n.fbm(X + 211, Y + 97, 70, 5, 0.5)
        land &= ~((open_country > 30) & (swell < -4) & (lake < -0.46 + 0.12 * ch["lakes"]) & (ch["lakes"] > 0))

        # what must be land: every town's ground and every land link between them
        core = np.zeros(shape, dtype=bool)
        corridor = np.zeros(shape, dtype=bool)
        for i in land_idx:
            r = regions[i]
            x, y = r["position"]["x"], r["position"]["y"]
            sy, sx = self.window(x, y, 14 * spread[i])
            core[sy, sx] |= np.hypot(X[sy, sx] - x, Y[sy, sx] - y) < (8 if r["terrain"] == "coast" else 11) * spread[i]
        links = list(p.links())
        for a, b, _road, sea_lane in links:
            if sea_lane:
                continue
            pa = (a["position"]["x"], a["position"]["y"])
            pb = (b["position"]["x"], b["position"]["y"])
            s = spread[p.index[a["id"]]]
            sy, sx = self.span(pa, pb, 8 * s)
            corridor[sy, sx] |= segment_distance(X[sy, sx], Y[sy, sx], pa, pb) < 4.5 * s
        must = core | corridor

        # what must be water: the sea regions, the lanes between them, a harbour's way out, and a strait between
        # two continents
        water = np.zeros(shape, dtype=bool)
        for r in seas:
            x, y = r["position"]["x"], r["position"]["y"]
            sy, sx = self.window(x, y, 30)
            if sy.start >= sy.stop or sx.start >= sx.stop:
                continue
            water[sy, sx] |= np.hypot(X[sy, sx] - x, Y[sy, sx] - y) < 26
        if len(conts) > 1:
            own = np.where(has, best, np.inf)
            with np.errstate(invalid="ignore"):
                water |= has & (other - own < 34 + 60 * big + 30 * mid)

        # a harbour's bay may cut a neighbour's link that runs along the shore in front of it: the road crosses the
        # mouth on a causeway or a ferry instead of walling the harbour in
        must &= ~lane_line | core
        land = (land | must) & ~(water & ~must)
        land &= has

        # tidy up: drop specks of land and fill pinholes of water; lakes too small to show become land
        labels, sizes = label(land)
        min_isle = max(6, int((2.4 * p.k) ** 2))
        keep = sizes >= min_isle
        keep[0] = False
        land = keep[labels] | must
        labels, sizes = label(~land)
        ocean_parts = edge_parts(labels)
        is_ocean = np.zeros(len(sizes), dtype=bool)
        is_ocean[ocean_parts] = True
        min_lake = max(12, int((9 * p.k) ** 2))
        small = (sizes < min_lake) & ~is_ocean
        small[0] = False
        land |= small[labels]
        ocean = is_ocean[labels]
        self.land = land
        self.ocean = ocean & ~land
        self.lakes = ~land & ~self.ocean
        self.ids = np.where(land, ids, -1)
        self.best = best
        self.field = field
        self.has = has
        self.reach_of = reach_of

    def span(self, a, b, pad):
        p = self.p
        ax, ay = p.texel(*a)
        bx, by = p.texel(*b)
        r = pad * p.k
        x0, x1 = int(max(0, min(ax, bx) - r)), int(min(p.width, max(ax, bx) + r + 1))
        y0, y1 = int(max(0, min(ay, by) - r)), int(min(p.height, max(ay, by) + r + 1))
        return slice(y0, y1), slice(x0, x1)


# biome: base elevation, vegetation 0..1, ground colour
BIOMES = {
    "ice":      (0.16, 0.00, (226, 232, 238)),
    "tundra":   (0.12, 0.10, (146, 148, 118)),
    "taiga":    (0.17, 0.80, (52, 88, 64)),
    "forest":   (0.16, 0.80, (62, 106, 58)),
    "grass":    (0.10, 0.35, (118, 152, 80)),
    "steppe":   (0.18, 0.12, (168, 162, 100)),
    "desert":   (0.14, 0.00, (218, 192, 136)),
    "savanna":  (0.12, 0.22, (178, 166, 94)),
    "jungle":   (0.12, 1.00, (44, 102, 56)),
}
BIOME_NAMES = list(BIOMES)


class Climate:
    """Biomes for the open country between the towns, from temperature and rain."""

    # the warmest latitude of the world in map units (the Sunlands' jungles), and how far it takes to freeze
    EQUATOR_Y = 960.0
    POLE_SPAN = 860.0

    def __init__(self, painter, shaper: LandShaper):
        self.p = painter
        self.s = shaper

    def fields(self, landfrac: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """Temperature and rain, both about 0..1."""
        p = self.p
        n = self.s.noise
        X, Y = p.X.astype(np.float32), p.Y.astype(np.float32)
        regions = p.regions
        owner = np.maximum(self.s.ids, 0)
        lean_t = np.array([CHARACTER.get(continent_of(r), DEFAULT_CHARACTER)["temp"] for r in regions], dtype=np.float32)
        lean_r = np.array([CHARACTER.get(continent_of(r), DEFAULT_CHARACTER)["rain"] for r in regions], dtype=np.float32)
        from relief import box_blur
        blur = max(1, int(30 * p.k))
        has = self.s.has
        lt = box_blur(np.where(has, lean_t[owner], 0.0), blur)
        lr = box_blur(np.where(has, lean_r[owner], 0.0), blur)
        temp = 1.0 - np.abs(Y - self.EQUATOR_Y) / self.POLE_SPAN + lt + 0.12 * n.fbm(X, Y, 220, 3)
        # rain falls near the sea and on windward (western) shores; deep interiors dry out
        rain = 0.55 + 0.55 * (1.0 - landfrac) + lr + 0.35 * n.fbm(X - 400, Y + 300, 260, 4)
        return np.clip(temp, 0, 1.2), np.clip(rain, 0, 1.4)

    @staticmethod
    def biome(temp: np.ndarray, rain: np.ndarray) -> np.ndarray:
        b = np.full(temp.shape, BIOME_NAMES.index("grass"), dtype=np.int8)

        def put(name, where):
            b[where] = BIOME_NAMES.index(name)

        put("forest", (rain > 0.75))
        put("steppe", (rain < 0.62))
        put("desert", (rain < 0.42) & (temp > 0.45))
        put("savanna", (temp > 0.78) & (rain >= 0.42) & (rain < 0.8))
        put("jungle", (temp > 0.80) & (rain >= 0.8))
        put("taiga", (temp < 0.42) & (rain >= 0.55))
        put("tundra", (temp < 0.30) & (rain < 0.75))
        put("ice", temp < 0.14)
        return b


def rivers(p, elev: np.ndarray, rain: np.ndarray, factor: int) -> list[tuple[list[tuple[float, float]], list[float]]]:
    """A drainage network on a coarse grid: returns polylines in texels with a width (texels) per point.

    A priority flood from all water gives every land cell the neighbour it drains to (no pits, every drop reaches
    the sea or a lake); rain is gathered downstream; cells that gather enough become river. River regions get extra
    rain around their town so their river runs past it.
    """
    h, w = elev.shape
    gh, gw = h // factor, w // factor
    if gh < 3 or gw < 3:
        return []
    e = elev[: gh * factor, : gw * factor].reshape(gh, factor, gw, factor).mean(axis=(1, 3))
    landc = p.land[: gh * factor, : gw * factor].reshape(gh, factor, gw, factor).mean(axis=(1, 3)) > 0.5
    wet = rain[: gh * factor, : gw * factor].reshape(gh, factor, gw, factor).mean(axis=(1, 3))
    wet = np.clip(wet, 0.05, None) ** 2
    for r in p.regions:
        if r.get("kind") == "sea" or r["terrain"] != "river":
            continue
        tx, ty = p.texel(r["position"]["x"], r["position"]["y"])
        cx, cy = tx / factor, ty / factor
        rad = 18 * p.k / factor
        y0, y1 = int(max(0, cy - 2 * rad)), int(min(gh, cy + 2 * rad + 1))
        x0, x1 = int(max(0, cx - 2 * rad)), int(min(gw, cx + 2 * rad + 1))
        yy, xx = np.mgrid[y0:y1, x0:x1]
        wet[y0:y1, x0:x1] += 6.0 * np.exp(-((xx - cx) ** 2 + (yy - cy) ** 2) / (rad * rad))
    # a tiny tilt so flats drain the same way every time
    tie = p.rng.random((gh, gw)) * 1e-4
    height = (e + tie).ravel()
    land_flat = landc.ravel()
    n = gh * gw
    down = np.full(n, -1, dtype=np.int64)
    done = np.zeros(n, dtype=bool)
    heap: list[tuple[float, int]] = []
    order: list[int] = []
    for i in np.flatnonzero(~land_flat):
        done[i] = True
    # seeds: water cells next to land
    water = ~landc
    border = water & (np.pad(landc, 1)[1:-1, 2:] | np.pad(landc, 1)[1:-1, :-2] | np.pad(landc, 1)[2:, 1:-1] | np.pad(landc, 1)[:-2, 1:-1])
    for i in np.flatnonzero(border.ravel()):
        heap.append((0.0, int(i)))
    heapq.heapify(heap)
    level = np.zeros(n)
    steps = ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1))
    while heap:
        lv, i = heapq.heappop(heap)
        y, x = divmod(i, gw)
        for dy, dx in steps:
            yy, xx = y + dy, x + dx
            if 0 <= yy < gh and 0 <= xx < gw:
                j = yy * gw + xx
                if not done[j]:
                    done[j] = True
                    down[j] = i
                    level[j] = max(height[j], lv + 1e-5)
                    order.append(j)
                    heapq.heappush(heap, (level[j], j))
    flow = wet.ravel().astype(float).copy()
    flow[~land_flat] = 0
    for j in reversed(order):
        d = down[j]
        if d >= 0 and land_flat[d]:
            flow[d] += flow[j]
    # river cells: enough water gathered; the threshold scales with the cell area so maps agree
    cell_units = (factor / p.k) ** 2
    threshold = 900.0 / cell_units
    river = (flow > threshold) & land_flat
    # trace from each river head (a river cell no river cell drains into) down to the water
    feeds = np.zeros(n, dtype=np.int32)
    for j in np.flatnonzero(river):
        d = down[j]
        if d >= 0 and river[d]:
            feeds[d] += 1
    heads = [int(j) for j in np.flatnonzero(river & (feeds == 0))]
    heads.sort(key=lambda j: -flow[j])
    drawn = np.zeros(n, dtype=bool)
    out = []
    jitter = p.rng.random((gh, gw, 2)) - 0.5
    for j in heads:
        pts, widths = [], []
        cur = j
        while cur >= 0:
            y, x = divmod(cur, gw)
            jx, jy = jitter[y, x] * 0.8
            pts.append(((x + 0.5 + jx) * factor, (y + 0.5 + jy) * factor))
            widths.append(min(3.2 * p.k, max(0.7, (0.45 + 0.55 * math.log10(max(1.0, flow[cur] / threshold))) * p.k)))
            if not land_flat[cur] or drawn[cur]:
                break
            drawn[cur] = True
            cur = int(down[cur])
        if len(pts) >= 4:
            out.append(smooth(pts, widths))
    return out


def smooth(pts: list[tuple[float, float]], widths: list[float]) -> tuple[list[tuple[float, float]], list[float]]:
    """Two passes of Chaikin corner cutting (points and widths alike), keeping both ends."""
    for _ in range(2):
        if len(pts) < 3:
            break
        np_, nw = [pts[0]], [widths[0]]
        for (a, wa), (b, wb) in zip(zip(pts, widths), zip(pts[1:], widths[1:])):
            np_.append((0.75 * a[0] + 0.25 * b[0], 0.75 * a[1] + 0.25 * b[1]))
            nw.append(0.75 * wa + 0.25 * wb)
            np_.append((0.25 * a[0] + 0.75 * b[0], 0.25 * a[1] + 0.75 * b[1]))
            nw.append(0.25 * wa + 0.75 * wb)
        np_.append(pts[-1])
        nw.append(widths[-1])
        pts, widths = np_, nw
    return pts, widths
