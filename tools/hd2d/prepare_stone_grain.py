#!/usr/bin/env python3
"""Reduce a licensed stone diffuse to a seamless 64px grayscale wear texture."""
from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter, ImageOps

SIDE = 64


def grain(source: Path) -> Image.Image:
    with Image.open(source) as original:
        lum = ImageOps.grayscale(original).resize((SIDE, SIDE), Image.Resampling.BOX)
    # Blur a repeated plate so the source remains seamless at the tile boundary.
    wrap = Image.new("L", (SIDE * 3, SIDE * 3))
    for y in range(3):
        for x in range(3):
            wrap.paste(lum, (x * SIDE, y * SIDE))
    cell = (SIDE, SIDE, SIDE * 2, SIDE * 2)
    surface = np.asarray(wrap.crop(cell), dtype=np.float32)
    near = np.asarray(wrap.filter(ImageFilter.GaussianBlur(1.4)).crop(cell), dtype=np.float32)
    wide = np.asarray(wrap.filter(ImageFilter.GaussianBlur(5.2)).crop(cell), dtype=np.float32)
    detail = np.clip((surface - near) * 2.9 + (near - wide) * 1.4, -80, 80)
    shade = (128 + np.round(detail / 16) * 16).astype(np.uint8)
    return Image.fromarray(shade)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.parent.mkdir(parents=True, exist_ok=True)
    grain(args.source).save(args.out, optimize=True)


if __name__ == "__main__":
    main()
