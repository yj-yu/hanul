#!/usr/bin/env python3
"""Paints the battlefield ground in the game's pixel style: one seamless 256x256 texture per terrain, the feature tiles
the field shader lays over it (water, shallows, road, marsh), and a sheet of ground decorations (trees, rocks, bushes,
reeds, lilies, cacti) with a JSON atlas that also says what grows on woods, marsh, shores and hills. All deterministic.

Terrains with a painting under tools/mappaint/painted/ (see painted.py) are made from it instead of procedurally.

Usage:  python3 tools/mappaint/ground.py --out client/assets/ground
"""
from __future__ import annotations

import argparse
import json
import pathlib

import numpy as np
from PIL import Image

import painted

SIZE = 128
# The size every ground tile is saved at: the painted textures need the room (one painted pixel is two texels).
TILE = 256

# base shades (dark, light), speck colour, tuft colour, extra marks
TERRAINS = {
    "plain": {"base": [(92, 118, 60), (104, 130, 68)], "speck": (80, 104, 52), "tuft": (124, 154, 84), "flower": (232, 220, 120)},
    "river": {"base": [(84, 118, 62), (96, 130, 70)], "speck": (72, 104, 54), "tuft": (118, 156, 88), "flower": (214, 226, 150)},
    "coast": {"base": [(126, 140, 86), (142, 152, 96)], "speck": (110, 124, 76), "tuft": (158, 168, 108), "flower": (226, 214, 160)},
    "steppe": {"base": [(146, 146, 84), (160, 158, 94)], "speck": (126, 126, 70), "tuft": (178, 176, 110), "flower": (230, 210, 130)},
    "desert": {"base": [(206, 184, 126), (218, 198, 140)], "speck": (188, 166, 110), "tuft": (170, 150, 96), "flower": None},
    "forest": {"base": [(66, 98, 50), (76, 110, 58)], "speck": (56, 84, 42), "tuft": (96, 132, 70), "flower": (182, 150, 90)},
    "jungle": {"base": [(50, 94, 54), (60, 106, 62)], "speck": (40, 78, 44), "tuft": (84, 136, 80), "flower": (226, 120, 110)},
    "hills": {"base": [(118, 126, 74), (132, 138, 84)], "speck": (100, 108, 62), "tuft": (150, 156, 100), "flower": (220, 214, 150)},
    "mountain": {"base": [(126, 122, 108), (140, 136, 122)], "speck": (104, 100, 88), "tuft": (150, 146, 128), "flower": None},
    # battlefield features drawn over the terrain by the field shader
    "water": {"kind": "water", "base": [(44, 92, 140), (52, 104, 156)], "speck": (36, 80, 124), "tuft": (124, 174, 206), "flower": None},
    "shallow": {"kind": "shallow", "base": [(96, 150, 168), (108, 162, 180)], "speck": (82, 134, 152), "tuft": (160, 204, 214), "flower": (214, 200, 150)},
    "road": {"kind": "road", "base": [(152, 128, 90), (166, 142, 102)], "speck": (128, 106, 74), "tuft": (184, 164, 124), "flower": None},
    "marsh": {"kind": "marsh", "base": [(72, 98, 70), (82, 110, 78)], "speck": (58, 94, 112), "tuft": (108, 140, 92), "flower": (150, 160, 96)},
}

# features of the battlefield grid: which pieces grow on them, per hundred cells; "woods" picks the list by region terrain
FEATURE_DECOR = {
    "woods": {
        "perHundred": 34,
        "pieces": {
            "default": ["oak", "pine", "oak", "birch", "oak", "stump", "maple", "cherry", "thicket"],
            "jungle": ["palm", "thicket", "palm", "giant_fern", "bamboo", "mangrove", "palm"],
            "mountain": ["pine", "fir_snow", "pine", "birch", "rock", "dead_tree"],
            "hills": ["pine", "oak", "birch", "pine", "bush", "maple"],
            "desert": ["palm", "palm", "acacia", "baobab", "dead_tree"],
            "coast": ["pine", "oak", "bush", "pine", "willow"],
            "steppe": ["acacia", "bush", "birch", "stump", "dead_tree"],
        },
    },
    "marsh": {"perHundred": 16, "pieces": {"default": ["reeds", "lily", "reeds", "reeds", "lily", "willow", "mangrove"]}},
    "shore": {"perHundred": 22, "pieces": {"default": ["reeds", "rock", "reeds", "reeds", "willow"], "desert": ["palm", "rock", "reeds"]}},
    "hill": {"perHundred": 3, "pieces": {"default": ["rock", "bush", "rock", "scree"]}},
}

INK = {
    "o": (43, 33, 23),
    "t": (90, 61, 42),
    "T": (62, 42, 30),
    "g": (110, 162, 78),
    "G": (63, 122, 54),
    "h": (138, 186, 96),
    "d": (76, 128, 66),
    "D": (44, 90, 44),
    "r": (150, 144, 128),
    "R": (104, 98, 86),
    "w": (226, 222, 212),
    "p": (84, 142, 92),
    "P": (46, 100, 58),
    "c": (104, 150, 84),
    "C": (70, 112, 60),
    "y": (232, 220, 120),
    "s": (186, 166, 110),
    "e": (160, 170, 110),
}

DECOR = {
    "oak": """
....oooo....
..oogghgoo..
.oggghhggGo.
ogghhhhgggGo
oGgghhgggGGo
oGGgggggGGGo
.oGGggGGGGo.
..oGGGGGGo..
...ooTtoo...
.....Tt.....
.....Tt.....
....oTtoo...
""",
    "pine": """
....o....
...odo...
...odDo..
..oddDo..
..odDDDo.
.oddDDDo.
.odDDDDDo
oddDDDDDo
...oTto..
...oTto..
....Tt...
""",
    "bush": """
..ooo...
.ogghgo.
ogGgghgo
oGGgggGo
.oGGGGo.
..oooo..
""",
    "rock": """
...oooo..
..orrwro.
.orrrrRro
orrRRRRRo
oRRRRRRRo
.ooooooo.
""",
    "boulder": """
.....ooooo.....
...oorrwwrro...
..orrrrwwrrro..
.orrrrrrrrRRRo.
orrrrrRRRRRRRRo
oRRRRRRRRRRRRRo
.oooooooooooo..
""",
    "flowers": """
.y...y..
yGy.yGy.
.G.y.G.y
..GGGGG.
""",
    "stump": """
..oooo..
.otTtTo.
ottTTtto
oTTtTTTo
.oTTTTo.
..oooo..
""",
    "palm": """
..p...p..
.pPp.pPp.
P.pP.Pp.P
.P.PpP.P.
....Tt...
....Tt...
....Tt...
...oTto..
""",
    "cactus": """
..oco..
.ocCco.
oco.oco
oco.oco
.ocCco.
..oco..
..oco..
..oCo..
""",
    "reeds": """
.e.e.e.
e.e.e.e
.e.e.e.
eee.eee
.eeeee.
""",
    "scree": """
.oo..oo.
orro.oro
.oo.orro
oo..o.oo
orr.oooo
.oo.orro
""",
    "lily": """
.ppp..pp.
pPpp.pPpp
.ppp..pp.
""",
    "thicket": """
...oooo...
..oDDdDoo.
.oDdDDDdDo
oDDDdDDDDo
oDdDDDDdDo
.oDDDdDDo.
..oooooo..
""",
}

TERRAIN_DECOR = {
    # Pieces named here but missing from the painted sheet come from the Higgsfield terrain sheets
    # (client/assets/ground/hf/decor.png, tools/higgsfield/sheet.py --atlas terrain), which also win by name.
    "plain": (["bush", "flowers", "oak", "rock", "flowers", "bush", "berry_bush", "tall_grass", "maple", "standing_stones"], 14),
    "river": (["reeds", "reeds", "willow", "bush", "flowers", "rock", "oak", "mossy_log"], 16),
    "coast": (["rock", "reeds", "bush", "pine", "rock", "dry_bush", "boulder"], 12),
    "steppe": (["bush", "rock", "flowers", "tall_grass", "tall_grass", "cairn", "skull", "dry_bush"], 10),
    "desert": (["cactus", "rock", "boulder", "cactus", "scree", "cactus_flower", "dry_bush", "skull", "ruined_pillar"], 9),
    "forest": (["oak", "pine", "oak", "birch", "stump", "pine", "maple", "mushrooms", "mossy_log", "berry_bush"], 26),
    "jungle": (["palm", "palm", "giant_fern", "bamboo", "flowers", "mangrove", "termite_mound", "thicket"], 24),
    "hills": (["rock", "bush", "boulder", "pine", "scree", "birch", "standing_stones", "statue_head"], 14),
    "mountain": (["boulder", "scree", "rock", "pine", "fir_snow", "ice_rock", "crystal", "cairn"], 16),
}

SCALE = 2


def rows_of(pattern: str) -> list[str]:
    rows = pattern.strip("\n").split("\n")
    width = len(rows[0])
    assert all(len(r) == width for r in rows), pattern
    return rows


def wrapped_noise(size: int, cell: int, rng: np.random.Generator) -> np.ndarray:
    n = size // cell
    grid = rng.random((n, n))
    out = np.zeros((size, size))
    ys = np.arange(size) / cell
    xs = np.arange(size) / cell
    y0 = ys.astype(int)
    x0 = xs.astype(int)
    ty = ys - y0
    tx = xs - x0
    ty = ty * ty * (3 - 2 * ty)
    tx = tx * tx * (3 - 2 * tx)
    a = grid[y0 % n][:, x0 % n]
    b = grid[y0 % n][:, (x0 + 1) % n]
    c = grid[(y0 + 1) % n][:, x0 % n]
    d = grid[(y0 + 1) % n][:, (x0 + 1) % n]
    out = (a * (1 - tx) + b * tx) * (1 - ty)[:, None] + (c * (1 - tx) + d * tx) * ty[:, None]
    return out


def fbm(size: int, cell: int, rng: np.random.Generator, octaves: int = 3) -> np.ndarray:
    out = np.zeros((size, size))
    amp = 1.0
    total = 0.0
    for o in range(octaves):
        out += amp * wrapped_noise(size, max(4, cell >> o), rng)
        total += amp
        amp *= 0.5
    return out / total


def paint_feature(name: str, spec: dict, rng: np.random.Generator) -> Image.Image:
    """Water, shallows, road and marsh: the tiles the field shader lays over the terrain."""
    img = np.zeros((SIZE, SIZE, 3), dtype=np.uint8)
    n = fbm(SIZE, 32, rng)
    checker = ((np.indices((SIZE, SIZE)).sum(axis=0)) % 2).astype(bool)
    shade = (n + np.where(checker, 0.05, -0.05)) > 0.5
    img[~shade] = spec["base"][0]
    img[shade] = spec["base"][1]
    kind = spec["kind"]
    ys = np.arange(SIZE)[:, None]
    xs = np.arange(SIZE)[None, :]
    if kind in ("water", "shallow"):
        # wave crests: short light dashes on wandering rows, darker troughs beneath them
        ripple = fbm(SIZE, 16, rng, octaves=2)
        rows = (np.abs(((ys + ripple * 12) % 13) - 6.5) < 0.6)
        dash = ((xs + (ys // 13) * 5) % 11) < (5 if kind == "water" else 3)
        img[rows & dash] = spec["tuft"]
        trough = (np.abs(((ys + 2 + ripple * 12) % 13) - 6.5) < 0.6) & dash
        img[trough] = spec["speck"]
        if kind == "shallow":
            sand = rng.random((SIZE, SIZE)) < 0.03
            img[sand] = spec["flower"]
    elif kind == "road":
        pebbles = rng.random((SIZE, SIZE)) < 0.04
        img[pebbles] = spec["tuft"]
        dark = rng.random((SIZE, SIZE)) < 0.03
        img[dark] = spec["speck"]
        for _ in range(14):
            x, y = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
            for dx in range(3):
                img[y % SIZE, (x + dx) % SIZE] = spec["speck"]
    elif kind == "marsh":
        puddle = fbm(SIZE, 24, rng, octaves=2) + np.where(checker, 0.04, -0.04)
        img[puddle > 0.62] = spec["speck"]
        rim = (puddle > 0.56) & (puddle <= 0.62)
        img[rim] = (96, 128, 128)
        for _ in range(70):
            x, y = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
            for dx, dy in ((0, 0), (-1, -1), (1, -1), (0, -1)):
                img[(y + dy) % SIZE, (x + dx) % SIZE] = spec["tuft"]
        flowers = rng.random((SIZE, SIZE)) < 0.004
        img[flowers] = spec["flower"]
    return Image.fromarray(img, "RGB")


def paint_terrain(name: str, spec: dict, rng: np.random.Generator) -> Image.Image:
    if "kind" in spec:
        return paint_feature(name, spec, rng)
    img = np.zeros((SIZE, SIZE, 3), dtype=np.uint8)
    n = fbm(SIZE, 32, rng)
    checker = ((np.indices((SIZE, SIZE)).sum(axis=0)) % 2).astype(bool)
    shade = (n + np.where(checker, 0.05, -0.05)) > 0.5
    img[~shade] = spec["base"][0]
    img[shade] = spec["base"][1]
    specks = rng.random((SIZE, SIZE)) < 0.035
    img[specks] = spec["speck"]
    count = 110 if name in ("plain", "river", "steppe", "coast") else 60 if name in ("hills", "forest", "jungle") else 30
    for _ in range(count):
        x, y = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
        tuft = spec["tuft"]
        for dx, dy in ((0, 0), (-1, -1), (1, -1), (0, -1)) if name != "desert" else ((0, 0), (1, 0), (2, 0)):
            img[(y + dy) % SIZE, (x + dx) % SIZE] = tuft
    if spec.get("flower") and name not in ("forest", "jungle"):
        for _ in range(10):
            x, y = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
            img[y % SIZE, x % SIZE] = spec["flower"]
    if name == "desert":
        ripple = fbm(SIZE, 16, rng, octaves=2)
        lines = (np.abs(((np.arange(SIZE)[:, None] + ripple * 10) % 9) - 4.5) < 0.6)
        img[lines] = spec["speck"]
    if name == "hills":
        band = fbm(SIZE, 64, rng, octaves=1)
        diag = ((np.arange(SIZE)[:, None] + np.arange(SIZE)[None, :] + band * 20) % 14) < 1.2
        img[diag] = spec["tuft"]
    if name == "mountain":
        pebbles = rng.random((SIZE, SIZE)) < 0.02
        img[pebbles] = (160, 156, 140)
    return Image.fromarray(img, "RGB")


def paint_decor(rng: np.random.Generator) -> tuple[Image.Image, dict]:
    cells = []
    for name, pattern in DECOR.items():
        rows = rows_of(pattern)
        cells.append((name, rows, len(rows[0]) * SCALE, len(rows) * SCALE))
    width = sum(c[2] for c in cells) + 2 * len(cells)
    height = max(c[3] for c in cells) + 2
    sheet = np.zeros((height, width, 4), dtype=np.uint8)
    atlas = {}
    x = 1
    for name, rows, w, h in cells:
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch == ".":
                    continue
                colour = INK[ch]
                px, py = x + i * SCALE, 1 + j * SCALE
                sheet[py:py + SCALE, px:px + SCALE] = (*colour, 255)
        atlas[name] = {"x": x, "y": 1, "w": w, "h": h, "feet": h - 2}
        x += w + 2
    return Image.fromarray(sheet, "RGBA"), atlas


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", default="client/assets/ground")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    for name, spec in TERRAINS.items():
        rng = np.random.default_rng(sum(map(ord, name)))
        if painted.has_painting(name):
            # A painted texture (tools/mappaint/painted/) wins over the procedural one.
            painted.tile(name, TILE).save(out / f"{name}.png", optimize=True)
            continue
        small = paint_terrain(name, spec, rng)
        # Procedural tiles are painted at 128 and repeated to the shared tile size.
        big = Image.new("RGB", (TILE, TILE))
        for oy in range(0, TILE, SIZE):
            for ox in range(0, TILE, SIZE):
                big.paste(small, (ox, oy))
        big.save(out / f"{name}.png", optimize=True)
    sheet, atlas = paint_decor(np.random.default_rng(7))
    sheet.save(out / "decor.png", optimize=True)
    manifest = {
        "version": 2,
        "tile": TILE,
        "terrains": sorted(TERRAINS),
        "decor": atlas,
        "scatter": {name: {"pieces": pieces, "perThousandTiles": count} for name, (pieces, count) in TERRAIN_DECOR.items()},
        "features": FEATURE_DECOR,
    }
    (out / "ground.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"ground: {len(TERRAINS)} terrains, {len(atlas)} decorations -> {out}")


if __name__ == "__main__":
    main()
