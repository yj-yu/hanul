"""The relief stage of the campaign map painter: a heightfield, light from the north-west, blended biomes,
a sea shaded by depth, rivers carved into their valleys, farmland around the towns and ordered dithering so the
result stays pixel art.

It also fills the data picture the client's terrain shader animates (water, seasons, snow, clouds):
  red    elevation of land, 0..255 (0 on water)
  green  water: 0 on land, 4 on rivers, 8 on lakes, 16..255 sea depth (16 at the shore)
  blue   vegetation: 0..199 forest and grass density, 200..255 farmland (the value picks the crop)
"""
from __future__ import annotations

import math

import numpy as np
from PIL import Image, ImageDraw

# per terrain: base elevation, vegetation density (0..1), colour of the ground at low elevation
TERRAIN = {
    "coast": (0.05, 0.30, (122, 150, 84)),
    "river": (0.07, 0.45, (104, 146, 74)),
    "plain": (0.11, 0.35, (116, 150, 78)),
    "jungle": (0.13, 1.00, (46, 104, 58)),
    "forest": (0.19, 0.85, (60, 104, 56)),
    "steppe": (0.20, 0.12, (166, 160, 98)),
    "desert": (0.15, 0.00, (216, 190, 134)),
    "hills": (0.40, 0.30, (132, 140, 84)),
    "mountain": (0.74, 0.10, (126, 120, 104)),
}

ROCK = np.array((124, 114, 100), dtype=float)
ROCK_DARK = np.array((94, 86, 80), dtype=float)
SNOW = np.array((236, 238, 244), dtype=float)
BEACH = np.array((220, 202, 146), dtype=float)
CLIFF = np.array((106, 96, 86), dtype=float)
SEA_RAMP = [  # depth 0 (shore) .. 1 (open ocean)
    (0.00, (86, 150, 160)),
    (0.10, (66, 128, 156)),
    (0.30, (52, 112, 152)),
    (0.60, (36, 80, 126)),
    (1.00, (26, 56, 98)),
]
LAKE = np.array((62, 122, 150), dtype=float)
RIVER = (66, 124, 166)
RIVER_LIGHT = (104, 160, 196)
RIVER_BANK = (78, 104, 70)
FIELDS = [(150, 164, 86), (176, 170, 96), (128, 150, 74), (190, 176, 112), (112, 140, 70), (160, 140, 92)]
HEDGE = (74, 96, 58)

BAYER4 = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]], dtype=float) / 16.0 - 0.5


def box_blur(a: np.ndarray, r: int) -> np.ndarray:
    """Three box passes (close to a gaussian) of radius r texels, edges clamped."""
    r = int(r)
    if r < 1:
        return a.astype(float)
    out = a.astype(float)
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0), (0, 0)]
            pad[axis] = (r + 1, r)
            p = np.pad(out, pad, mode="edge")
            c = np.cumsum(p, axis=axis)
            if axis == 0:
                out = (c[2 * r + 1:, :] - c[:-2 * r - 1, :]) / (2 * r + 1)
            else:
                out = (c[:, 2 * r + 1:] - c[:, :-2 * r - 1]) / (2 * r + 1)
    return out


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def ramp(stops, t: np.ndarray) -> np.ndarray:
    out = np.zeros(t.shape + (3,))
    for (t0, c0), (t1, c1) in zip(stops, stops[1:]):
        m = (t >= t0) & (t <= t1)
        f = ((t[m] - t0) / (t1 - t0))[:, None]
        out[m] = np.array(c0) * (1 - f) + np.array(c1) * f
    return out


class Relief:
    """Paints the terrain of a Painter (paint.py) that has run layout() and fields()."""

    def __init__(self, p):
        self.p = p
        self.k = p.k
        self.shape = (p.height, p.width)

    def u(self, units: float) -> int:
        """Map units to texels, at least one."""
        return max(1, int(round(units * self.k)))

    def noise(self, units: float, octaves: int = 3) -> np.ndarray:
        from paint import fbm  # the painter's own noise, so one seed drives everything
        return fbm(self.shape, max(2, int(units * self.k)), self.p.rng, octaves=octaves)

    def run(self) -> tuple[np.ndarray, np.ndarray]:
        p = self.p
        h, w = self.shape
        land = p.land
        names = [r["terrain"] for r in p.regions]
        idx = np.where(p.ids < 0, len(names), p.ids)

        def table(i: int) -> np.ndarray:
            values = np.array([TERRAIN.get(n, TERRAIN["plain"])[i] for n in names] + [0.0])
            return values[idx]

        def weight(name: str, units: float) -> np.ndarray:
            mask = np.array([n == name for n in names] + [False])[idx] & land
            return box_blur(mask.astype(float), self.u(units))

        base = np.where(land, table(0), 0.0)
        base = box_blur(base, self.u(7))
        mountain = weight("mountain", 6)
        hills = weight("hills", 5)
        desert = weight("desert", 5)
        landfrac = box_blur(land.astype(float), self.u(7))
        inland = smoothstep(0.5, 0.92, landfrac)

        # ridged, domain-warped noise for ranges; softer rolls for hills; a little everywhere
        warp = (self.noise(18, 2) - 0.5) * 2.0
        ridged = 1.0 - np.abs(2.0 * self.noise(9, 4) - 1.0)
        ridged = np.roll(ridged, int(6 * self.k), axis=1) * 0.5 + ridged * 0.5
        ridged = ridged ** 2.2
        roll = self.noise(5, 3)
        detail = self.noise(3, 3) - 0.5
        elev = base * (0.30 + 0.70 * inland)
        elev += mountain * (0.45 * ridged + 0.08 * warp) * inland
        elev += hills * 0.18 * (roll - 0.4)
        elev += 0.012 * detail + 0.02 * (roll - 0.5)
        # dunes: long ripples across the deserts
        yy, xx = np.indices(self.shape)
        dunes = np.sin((xx * 0.8 + yy * 0.45) / (1.6 * self.k) + warp * 4.0)
        elev += desert * 0.012 * dunes
        elev = np.where(land, np.clip(elev, 0.01, 1.2), 0.0)
        self.elev = elev

        rivers = self.trace_rivers(elev)
        river_mask = np.array(rivers) > 0
        carve = box_blur(river_mask.astype(float), self.u(2.5))
        elev = np.where(land, np.maximum(0.01, elev - 0.12 * carve * (0.4 + elev)), 0.0)

        # vegetation and tree crowns: crowns are bumps the light picks out
        veg = box_blur(np.where(land, table(1), 0.0), self.u(4))
        veg = np.clip(veg + (self.noise(4, 3) - 0.5) * 0.5, 0, 1) * (1.0 - smoothstep(0.55, 0.85, elev))
        crowns = self.p.rng.random(self.shape)
        crowns = box_blur(crowns, 1)
        canopy = smoothstep(0.45, 0.75, veg)
        elev_lit = elev + canopy * 0.010 * (crowns - 0.5) * 8

        # light from the north-west: z in texels so a full mountain stands about 40 units tall
        z = elev_lit * 28.0 * self.k
        gy, gx = np.gradient(z)
        n = np.stack([-gx, -gy, np.ones_like(z)], axis=-1)
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        light = np.array([-0.55, -0.65, 0.75])
        light /= np.linalg.norm(light)
        lit = np.clip(n @ light, 0.0, 1.0)
        rel = lit - light[2]
        cavity = elev - box_blur(elev, self.u(2))

        # ground colour: blended terrain colours, then rock and snow with height, a little noise
        colour = np.zeros(self.shape + (3,))
        terrain_rgb = np.array([TERRAIN.get(n, TERRAIN["plain"])[2] for n in names] + [(0, 0, 0)], dtype=float)
        for c in range(3):
            colour[..., c] = box_blur(np.where(land, terrain_rgb[idx, c], 0.0), self.u(4))
        # keep the coast from going dark where the blur reached the water
        norm = box_blur(land.astype(float), self.u(4))
        colour = colour / np.maximum(norm, 0.05)[..., None]
        green = np.array((62, 106, 56), dtype=float)
        colour = colour * (1 - 0.35 * canopy[..., None]) + green * 0.35 * canopy[..., None]
        rock = smoothstep(0.38, 0.70, elev)[..., None]
        colour = colour * (1 - rock) + (ROCK * (1 - 0.4 * rock) + ROCK_DARK * 0.4 * rock) * rock
        lat = (yy / max(1, h - 1))
        snow = smoothstep(1.02, 1.12, elev + 0.08 * (1 - lat))[..., None]
        colour = colour * (1 - snow) + SNOW * snow
        colour *= (1.0 + (self.noise(2, 2) - 0.5) * 0.12)[..., None]

        # shading: warm light, cool shadow, darker hollows
        shade = np.clip(1.0 + 1.1 * rel + 0.8 * cavity, 0.58, 1.5)
        colour = colour * shade[..., None]
        colour += np.where(rel > 0, rel * 30, 0)[..., None] * np.array([1.0, 0.85, 0.5])
        colour += np.where(rel < 0, -rel * 40, 0)[..., None] * np.array([-0.4, -0.1, 0.5])

        # beaches on low shores, cliffs where the land is high
        shore = land & self.near(p.sea, self.u(1.2))
        sandy = shore & (elev < 0.22) & (self.noise(6, 2) > 0.38)
        colour[sandy] = BEACH * (0.92 + 0.16 * lit[sandy, None])
        cliff = shore & (elev >= 0.34)
        colour[cliff] = CLIFF * (0.75 + 0.5 * lit[cliff, None])

        # the sea: depth from the distance to land, underwater relief, lakes greener and flat
        far = box_blur(land.astype(float), self.u(22))
        near = box_blur(land.astype(float), self.u(5))
        depth = np.clip(1.0 - (0.65 * far * 3.0 + 0.35 * near * 2.0), 0, 1)
        depth = np.clip(depth + (self.noise(14, 3) - 0.5) * 0.25, 0, 1)
        depth = np.where(p.sea, depth, 0.0)
        shoreline = p.sea & self.near(land, 1)
        depth[shoreline] = 0.0
        sea_rgb = ramp(SEA_RAMP, depth)
        ocean = p.sea & self.ocean_mask()
        lakes = p.sea & ~ocean
        colour[p.sea] = sea_rgb[p.sea]
        colour[lakes] = LAKE * (0.9 + 0.2 * self.noise(6, 2)[lakes, None])
        # pale water over the shallow shelf, a foam line at the shore
        colour[shoreline] = colour[shoreline] * 0.5 + np.array((200, 226, 226)) * 0.5

        self.colour = colour
        self.farmland = self.paint_farmland(elev, veg, colour)
        img = self.dither(colour)

        # rivers on top, widening as they run
        img = self.draw_rivers(img, rivers)

        data = np.zeros(self.shape + (3,), dtype=np.uint8)
        data[..., 0] = np.where(land, np.clip(elev / 1.0 * 255, 1, 255), 0).astype(np.uint8)
        sea_depth = (16 + depth * 239).astype(np.uint8)
        data[..., 1] = np.where(ocean, sea_depth, np.where(lakes, 8, 0)).astype(np.uint8)
        data[..., 1][self.river_pixels & land] = 4
        veg_b = (np.clip(veg, 0, 1) * 199).astype(np.uint8)
        data[..., 2] = np.where(land, veg_b, 0)
        data[..., 2][self.farmland >= 0] = (200 + self.farmland[self.farmland >= 0] * 9).astype(np.uint8)
        return img, data

    # ----- helpers --------------------------------------------------------------------------------------------------

    @staticmethod
    def near(mask: np.ndarray, steps: int) -> np.ndarray:
        from paint import dilate
        return dilate(mask, steps)

    def ocean_mask(self) -> np.ndarray:
        from paint import geodesic_dilate
        sea = self.p.sea
        seed = np.zeros_like(sea)
        seed[0, :] = seed[-1, :] = seed[:, 0] = seed[:, -1] = True
        return geodesic_dilate(seed & sea, sea)

    def dither(self, colour: np.ndarray) -> np.ndarray:
        """Posterises to steps of 10 per channel with a 4x4 ordered dither: smooth light, crisp texels."""
        h, w = self.shape
        bayer = np.tile(BAYER4, (h // 4 + 1, w // 4 + 1))[:h, :w][..., None]
        step = 10.0
        q = np.floor(colour / step + 0.5 + bayer) * step
        return np.clip(q, 0, 255).astype(np.uint8)

    def trace_rivers(self, elev: np.ndarray) -> list:
        """Each river region sends a river downhill to the sea; the walk follows the valley floor towards the shore."""
        p = self.p
        coast = p.coastline_points()
        self.river_paths = []
        mask = Image.new("L", (p.width, p.height), 0)
        if len(coast) == 0:
            self.river_pixels = np.zeros(self.shape, dtype=bool)
            return np.array(mask)
        smooth = box_blur(elev, self.u(4))
        gy, gx = np.gradient(smooth)
        for r in p.regions:
            if r["terrain"] != "river":
                continue
            cx, cy = p.texel(r["position"]["x"], r["position"]["y"])
            # rise in the hills behind the town and pass beside it
            start_angle = p.rand.uniform(0, math.tau)
            x = cx + math.cos(start_angle) * 16 * self.k
            y = cy + math.sin(start_angle) * 16 * self.k
            points = [(x, y)]
            heading = None
            for _ in range(900):
                d = np.hypot(coast[:, 0] - x, coast[:, 1] - y)
                j = int(np.argmin(d))
                if d[j] < 2:
                    points.append((float(coast[j, 0]), float(coast[j, 1])))
                    break
                goal = math.atan2(coast[j, 1] - y, coast[j, 0] - x)
                ix, iy = int(min(p.width - 1, max(0, x))), int(min(p.height - 1, max(0, y)))
                dx, dy = -gx[iy, ix], -gy[iy, ix]
                if math.hypot(dx, dy) > 1e-6:
                    down = math.atan2(dy, dx)
                    goal = math.atan2(math.sin(goal) * 0.65 + math.sin(down) * 0.35, math.cos(goal) * 0.65 + math.cos(down) * 0.35)
                if heading is None:
                    heading = goal
                turn = (goal - heading + math.pi) % math.tau - math.pi
                heading += max(-0.3, min(0.3, turn)) + p.rand.uniform(-0.35, 0.35)
                x += math.cos(heading) * 2.5
                y += math.sin(heading) * 2.5
                if not (0 <= x < p.width and 0 <= y < p.height):
                    break
                points.append((x, y))
                if p.sea[int(y), int(x)]:
                    break
            if len(points) > 3:
                self.river_paths.append(points)
        draw = ImageDraw.Draw(mask)
        for points in self.river_paths:
            for i, (a, b) in enumerate(zip(points, points[1:])):
                width = self.river_width(i, len(points))
                draw.line([a, b], fill=255, width=width)
        arr = np.array(mask)
        self.river_pixels = arr > 0
        return arr

    def river_width(self, i: int, n: int) -> int:
        t = i / max(1, n - 1)
        return max(1, int(round((0.6 + 1.2 * t) * self.k)))

    def draw_rivers(self, img: np.ndarray, _mask) -> np.ndarray:
        canvas = Image.fromarray(img)
        draw = ImageDraw.Draw(canvas)
        for points in self.river_paths:
            for i, (a, b) in enumerate(zip(points, points[1:])):
                width = self.river_width(i, len(points))
                draw.line([a, b], fill=RIVER_BANK, width=width + 2)
        for points in self.river_paths:
            for i, (a, b) in enumerate(zip(points, points[1:])):
                width = self.river_width(i, len(points))
                draw.line([a, b], fill=RIVER, width=width)
                if width >= 3 and i % 3 == 0:
                    draw.line([(a[0] - 0.5, a[1] - 0.5), (b[0] - 0.5, b[1] - 0.5)], fill=RIVER_LIGHT, width=1)
        out = np.array(canvas)
        # keep the bank mark only on land
        return np.where(self.p.sea[..., None], img, out)

    def paint_farmland(self, elev: np.ndarray, veg: np.ndarray, colour: np.ndarray) -> np.ndarray:
        """A patchwork of fields round every lowland town; returns the crop index per texel (-1 where none)."""
        p = self.p
        h, w = self.shape
        crop = np.full(self.shape, -1, dtype=np.int16)
        for r in p.regions:
            if r.get("kind") == "sea" or r["terrain"] in ("mountain", "desert", "jungle"):
                continue
            cx, cy = p.texel(r["position"]["x"], r["position"]["y"])
            radius = (7 + 2 * int(r.get("city", {}).get("walls", 1)) + (5 if r.get("capital") else 0)) * self.k
            x0, x1 = int(max(0, cx - radius)), int(min(w, cx + radius + 1))
            y0, y1 = int(max(0, cy - radius)), int(min(h, cy + radius + 1))
            if x0 >= x1 or y0 >= y1:
                continue
            yy, xx = np.mgrid[y0:y1, x0:x1]
            angle = p.rand.uniform(0, math.pi)
            ca, sa = math.cos(angle), math.sin(angle)
            u = ((xx - cx) * ca + (yy - cy) * sa)
            v = (-(xx - cx) * sa + (yy - cy) * ca)
            cell_u = max(3.0, 3.2 * self.k)
            cell_v = max(2.0, 2.2 * self.k)
            iu = np.floor(u / cell_u).astype(int)
            iv = np.floor(v / cell_v).astype(int)
            fu = u / cell_u - iu
            fv = v / cell_v - iv
            hedge = (fu < 1.0 / cell_u) | (fv < 1.0 / cell_v)
            dist = np.hypot(xx - cx, yy - cy) / radius
            jitter = ((iu * 73856093) ^ (iv * 19349663) ^ (len(r["id"]) * 83492791)) & 0xFFFF
            keep = (dist + (jitter % 97) / 97.0 * 0.35 < 1.0) & p.land[y0:y1, x0:x1] & (elev[y0:y1, x0:x1] < 0.36)
            keep &= dist > 0.12  # the town itself
            kind = jitter % len(FIELDS)
            sub = colour[y0:y1, x0:x1]
            for k, field in enumerate(FIELDS):
                m = keep & (kind == k) & ~hedge
                sub[m] = sub[m] * 0.35 + np.array(field) * 0.65
            sub[keep & hedge] = sub[keep & hedge] * 0.5 + np.array(HEDGE) * 0.5
            area = crop[y0:y1, x0:x1]
            area[keep & ~hedge] = kind[keep & ~hedge]
        return crop
