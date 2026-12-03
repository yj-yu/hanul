#!/usr/bin/env python3
"""Each culture's town floor from its painting: street, square, lane and open ground as seamless 128 px textures.

The paintings (tools/townpaint/paving/src/<culture>.webp) are 1024 px Higgsfield generations of four textures in a 2x2
grid with thin dividing lines (prompts in paving/requests.json, job ids in paving/manifest.json). This script cuts the
four quadrants clear of the dividers, box-downscales each to 128 (one painted pixel becomes about two texels), calms it a
little so townsfolk and buildings stay on top, cross-fades the border with a half-offset copy so it wraps without a seam
and snaps it to a small palette. Output: client/assets/town/paving/<culture>.png (512x128: street, square, lane, open)
with a keep-importer .import beside it; TownGround reads it. Tide Court uses an original procedural floor.

Usage:  python3 tools/townpaint/paving.py --out client/assets/town/paving
"""
from __future__ import annotations

import argparse
import pathlib

import numpy as np
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent / "paving" / "src"
SIZE = 128
# Quadrant order in the painting -> position in the strip.
QUADS = ((0, 0), (1, 0), (0, 1), (1, 1))  # street, square, lane, open
INSET = 0.035


def seamless(a: np.ndarray, band: int = 22) -> np.ndarray:
    size = a.shape[0]
    shifted = np.roll(a, (size // 2, size // 2), axis=(0, 1))
    d = np.arange(size, dtype=np.float32)
    w1 = np.clip(np.minimum(d, size - 1 - d) / band, 0, 1)
    w1 = w1 * w1 * (3 - 2 * w1)
    w = np.minimum(w1[:, None], w1[None, :])[..., None]
    return a * w + shifted * (1 - w)


def texture(quad: Image.Image, kind: int) -> Image.Image:
    a = np.asarray(quad.resize((SIZE, SIZE), Image.BOX), dtype=np.float32)
    grey = a @ np.array([0.3, 0.55, 0.15], dtype=np.float32)
    # Open ground and lanes are calmed most (they cover the most of a town); streets and squares keep their colour.
    sat, con = ((0.85, 0.85), (0.85, 0.85), (0.45, 0.8), (0.78, 0.8))[kind]
    a = grey[..., None] + (a - grey[..., None]) * sat
    mean = a.reshape(-1, 3).mean(axis=0)
    a = mean + (a - mean) * con
    a = seamless(a)
    out = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB")
    return out.quantize(20, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")


def strip(path: pathlib.Path) -> Image.Image:
    img = Image.open(path).convert("RGB")
    half = img.width // 2
    pad = round(img.width * INSET)
    out = Image.new("RGB", (SIZE * 4, SIZE))
    for i, (qx, qy) in enumerate(QUADS):
        box = (qx * half + pad, qy * half + pad, (qx + 1) * half - pad, (qy + 1) * half - pad)
        out.paste(texture(img.crop(box), i), (i * SIZE, 0))
    return out


def coastal_paving() -> Image.Image:
    """Weathered slate, sand and salt grass from a repeating, deterministic pixel pattern."""
    coords = np.indices((SIZE, SIZE), dtype=np.int32)
    y, x = coords
    speckle = ((x * 71 + y * 143) ^ (x * y * 29)) % 17 - 8
    streak = (np.sin(x * np.pi / 16 + np.sin(y * np.pi / 32)) * 2).astype(np.int32)
    patches = np.sin(x * np.pi / 32 + y * np.pi / 64) * np.sin(y * np.pi / 16 - x * np.pi / 64)
    rng = np.random.default_rng(5921)

    def flagstones(columns: int, rows: int, slate: tuple[int, int, int]) -> np.ndarray:
        nearest = np.full((SIZE, SIZE), np.inf)
        second = np.full((SIZE, SIZE), np.inf)
        tone = np.zeros((SIZE, SIZE), dtype=np.int32)
        centre_y = np.zeros((SIZE, SIZE))
        width, height = SIZE / columns, SIZE / rows
        for row in range(rows):
            for column in range(columns):
                cx = width * (column + 0.36 * (row % 2) + rng.uniform(-0.18, 0.18))
                cy = height * (row + rng.uniform(-0.19, 0.19))
                dx = (x - cx + SIZE / 2) % SIZE - SIZE / 2
                dy = (y - cy + SIZE / 2) % SIZE - SIZE / 2
                distance = (dx * height / width) ** 2 + dy ** 2
                front = distance < nearest
                tone[front] = rng.integers(-8, 9)
                centre_y[front] = dy[front]
                second = np.where(front, nearest, np.minimum(second, distance))
                nearest = np.minimum(nearest, distance)

        gap = np.sqrt(second) - np.sqrt(nearest)
        joint = gap < 0.78 + (speckle & 3) * 0.15
        rim = (gap < 1.78) & (centre_y < 0) & ~joint
        shade = tone + speckle // 3 + streak + (patches * 5).astype(np.int32)
        shade = np.where(joint, shade - 26, np.where(rim, shade + 8, shade))
        return np.array(slate) + shade[..., None]

    spread = np.sin((3 * x - y) * np.pi / 32) + np.sin((x + 3 * y) * np.pi / 64)
    sand_grit = np.where(speckle > 6, 7, np.where(speckle < -6, -7, speckle // 2))
    sand = np.array((153, 146, 117)) + (sand_grit + (spread * 4).astype(np.int32))[..., None]
    grass_grain = (speckle // 2 + streak + (patches * 7).astype(np.int32))[..., None]
    salt_grass = np.array((114, 127, 94)) + grass_grain
    for _ in range(170):
        px, py = rng.integers(SIZE, size=2)
        if patches[py, px] < -0.41:
            continue
        lean = rng.choice((-1, 1))
        salt_grass[py, px] -= (11, 13, 8)
        salt_grass[(py - 1) % SIZE, px] += (9, 12, 5)
        salt_grass[(py - 2) % SIZE, (px + lean) % SIZE] += (14, 14, 7)
        if rng.integers(4) == 0:
            salt_grass[(py - 4) % SIZE, (px + lean) % SIZE] += (22, 20, 10)
            salt_grass[(py - 3) % SIZE, (px + lean) % SIZE] += (14, 14, 7)

    tiles = (flagstones(8, 8, (132, 140, 132)), flagstones(6, 8, (148, 148, 130)), sand, salt_grass)
    return Image.fromarray(np.clip(np.hstack(tiles), 0, 255).astype(np.uint8))

def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", default="client/assets/town/paving")
    parser.add_argument("--only", help="process only the named culture")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    count = 0
    for src in sorted(HERE.glob("*.webp")):
        if args.only and src.stem != args.only:
            continue
        art = coastal_paving() if src.stem == "haein_tidecourt" else strip(src)
        art.save(out / f"{src.stem}.png", optimize=True)
        (out / f"{src.stem}.png.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")
        count += 1
    print(f"paving: {count} cultures -> {out}")


if __name__ == "__main__":
    main()
