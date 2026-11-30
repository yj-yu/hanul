#!/usr/bin/env python3
"""Each culture's town floor from its painting: street, square, lane and open ground as seamless 128 px textures.

The paintings (tools/townpaint/paving/src/<culture>.webp) are 1024 px Higgsfield generations of four textures in a 2x2
grid with thin dividing lines (prompts in paving/requests.json, job ids in paving/manifest.json). This script cuts the
four quadrants clear of the dividers, box-downscales each to 128 (one painted pixel becomes about two texels), calms it a
little so townsfolk and buildings stay on top, cross-fades the border with a half-offset copy so it wraps without a seam
and snaps it to a small palette. Output: client/assets/town/paving/<culture>.png (512x128: street, square, lane, open)
with a keep-importer .import beside it; TownGround reads it.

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


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", default="client/assets/town/paving")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    count = 0
    for src in sorted(HERE.glob("*.webp")):
        strip(src).save(out / f"{src.stem}.png", optimize=True)
        (out / f"{src.stem}.png.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")
        count += 1
    print(f"paving: {count} cultures -> {out}")


if __name__ == "__main__":
    main()
