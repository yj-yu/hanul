#!/usr/bin/env python3
"""Turns an AI-generated pixel-art picture into game portraits.

The generated picture is a big image in which each intended pixel is a block of several screen pixels. The script
finds the block size, samples the middle of every block to recover the native picture, quantises it to a small
palette so it reads as pixel art, and writes the native source plus the sizes the client draws.

Usage:  python3 tools/portraits/process.py --in picture.png --name hanmoe_general \
            --source content/core/art/portraits --out client/assets/portraits [--native 128] [--colours 32]
"""
from __future__ import annotations

import argparse
import pathlib

import numpy as np
from PIL import Image


def detect_native(image: Image.Image, candidates=(64, 96, 128, 160, 192, 256)) -> int:
    """Picks the native resolution whose block grid best matches where the colours change."""
    a = np.asarray(image.convert("RGB")).astype(int)
    h, w = a.shape[:2]
    changes_x = (np.abs(a[:, 1:] - a[:, :-1]).sum(axis=2) > 48).sum(axis=0)
    changes_y = (np.abs(a[1:, :] - a[:-1, :]).sum(axis=2) > 48).sum(axis=1)
    best = None
    for native in candidates:
        if w % native or h % native:
            continue
        block = w // native
        if block < 2:
            continue
        on_grid_x = np.mean([changes_x[i - 1] for i in range(block, w, block)])
        off_grid_x = np.mean([changes_x[i] for i in range(w - 1) if (i + 1) % block])
        on_grid_y = np.mean([changes_y[i - 1] for i in range(block, h, block)])
        off_grid_y = np.mean([changes_y[i] for i in range(h - 1) if (i + 1) % block])
        score = (on_grid_x + on_grid_y) / (off_grid_x + off_grid_y + 1e-6)
        if best is None or score > best[0]:
            best = (score, native)
    return best[1] if best else 128


def to_native(image: Image.Image, native: int) -> Image.Image:
    a = np.asarray(image.convert("RGB")).astype(float)
    h, w = a.shape[:2]
    bw, bh = w / native, h / native
    out = np.zeros((native, native, 3))
    for y in range(native):
        y0, y1 = int(y * bh + bh * 0.25), max(int(y * bh + bh * 0.25) + 1, int(y * bh + bh * 0.75))
        for x in range(native):
            x0, x1 = int(x * bw + bw * 0.25), max(int(x * bw + bw * 0.25) + 1, int(x * bw + bw * 0.75))
            out[y, x] = a[y0:y1, x0:x1].reshape(-1, 3).mean(axis=0)
    return Image.fromarray(out.round().astype(np.uint8), "RGB")


def quantise(image: Image.Image, colours: int) -> Image.Image:
    return image.quantize(colors=colours, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--in", dest="source", required=True)
    parser.add_argument("--name", required=True, help="file stem, e.g. hanmoe_general")
    parser.add_argument("--source", dest="source_dir", default="content/core/art/portraits")
    parser.add_argument("--out", default="client/assets/portraits")
    parser.add_argument("--native", type=int, default=0, help="native pixel size; 0 detects it")
    parser.add_argument("--colours", type=int, default=32)
    parser.add_argument("--sizes", default="128,64")
    args = parser.parse_args()

    picture = Image.open(args.source)
    native = args.native or detect_native(picture)
    base = quantise(to_native(picture, native), args.colours)
    source_dir = pathlib.Path(args.source_dir)
    source_dir.mkdir(parents=True, exist_ok=True)
    base.save(source_dir / f"{args.name}.png", optimize=True)
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    for size in (int(s) for s in args.sizes.split(",")):
        if size == native:
            scaled = base
        elif size < native and native % size == 0:
            scaled = quantise(base.resize((size, size), Image.Resampling.BOX), args.colours)
        else:
            scaled = base.resize((size, size), Image.Resampling.NEAREST)
        scaled.save(out / f"{args.name}_{size}.png", optimize=True)
    print(f"{args.name}: native {native}, {args.colours} colours -> {source_dir}/{args.name}.png, sizes {args.sizes} -> {out}")


if __name__ == "__main__":
    main()
