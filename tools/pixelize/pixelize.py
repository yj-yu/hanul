#!/usr/bin/env python3
"""Shrink an image to a small pixel-art sprite with a limited palette.

Steps (the web tool at the Claude artifact "Pixel Shrinker" does the same):
  1. crop to a square around the centre (--fit pads instead),
  2. average every source pixel into its target cell in linear light, alpha-weighted,
  3. cells under half coverage become transparent, the rest opaque,
  4. k-means in OKLab picks the palette (farthest-point start, so small accents survive),
     or --palette maps onto fixed colours (a .hex/.txt list or a PNG whose pixels are the palette),
  5. write the PNG (and --scale N writes an enlarged nearest-neighbour copy next to it).

  python3 tools/pixelize/pixelize.py in.png out.png [--size 32] [--colors 16] [--fit] [--scale 8]
  python3 tools/pixelize/pixelize.py in_dir/ out_dir/   # every image in a folder
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"}


def srgb_to_linear(c: np.ndarray) -> np.ndarray:
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(c: np.ndarray) -> np.ndarray:
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def linear_to_oklab(rgb: np.ndarray) -> np.ndarray:
    m1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929],
                   [0.2119034982, 0.6806995451, 0.1073969566],
                   [0.0883024619, 0.2817188376, 0.6299787005]])
    m2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468],
                   [1.9779984951, -2.4285922050, 0.4505937099],
                   [0.0259040371, 0.7827717662, -0.8086757660]])
    return np.cbrt(rgb @ m1.T) @ m2.T


def oklab_to_linear(lab: np.ndarray) -> np.ndarray:
    m2i = np.array([[1.0, 0.3963377774, 0.2158037573],
                    [1.0, -0.1055613458, -0.0638541728],
                    [1.0, -0.0894841775, -1.2914855480]])
    m1i = np.array([[4.0767416621, -3.3077115913, 0.2309699292],
                    [-1.2684380046, 2.6097574011, -0.3413193965],
                    [-0.0041960863, -0.7034186147, 1.7076147010]])
    return ((lab @ m2i.T) ** 3) @ m1i.T


def square(img: Image.Image, fit: bool) -> Image.Image:
    w, h = img.size
    if w == h:
        return img
    if fit:
        side = max(w, h)
        out = Image.new("RGBA", (side, side), (0, 0, 0, 0))
        out.paste(img, ((side - w) // 2, (side - h) // 2))
        return out
    side = min(w, h)
    left, top = (w - side) // 2, (h - side) // 2
    return img.crop((left, top, left + side, top + side))


def shrink(img: Image.Image, size: int) -> tuple[np.ndarray, np.ndarray]:
    """Box-average into size x size cells. Returns (linear rgb HxWx3, coverage HxW)."""
    src = np.asarray(img.convert("RGBA"), dtype=np.float64) / 255.0
    sh, sw = src.shape[:2]
    a = src[..., 3]
    lin = srgb_to_linear(src[..., :3]) * a[..., None]
    oy = (np.arange(sh) * size // sh)[:, None].repeat(sw, 1)
    ox = (np.arange(sw) * size // sw)[None, :].repeat(sh, 0)
    cell = (oy * size + ox).ravel()
    count = np.bincount(cell, minlength=size * size)
    asum = np.bincount(cell, a.ravel(), minlength=size * size)
    rgb = np.stack([np.bincount(cell, lin[..., k].ravel(), minlength=size * size) for k in range(3)], 1)
    colour = rgb / np.maximum(asum, 1e-9)[:, None]
    cover = asum / np.maximum(count, 1)
    return colour.reshape(size, size, 3), cover.reshape(size, size)


def kmeans(points: np.ndarray, k: int, iters: int = 24) -> np.ndarray:
    uniq = np.unique(np.round(points, 5), axis=0)
    if len(uniq) <= k:
        return uniq
    # Farthest-point start from the point nearest the mean: keeps small bright accents.
    first = np.argmin(((points - points.mean(0)) ** 2).sum(1))
    centres = [points[first]]
    dist = ((points - centres[0]) ** 2).sum(1)
    for _ in range(1, k):
        i = int(np.argmax(dist))
        centres.append(points[i])
        dist = np.minimum(dist, ((points - points[i]) ** 2).sum(1))
    c = np.array(centres)
    for _ in range(iters):
        label = np.argmin(((points[:, None, :] - c[None]) ** 2).sum(2), 1)
        moved = c.copy()
        for j in range(k):
            sel = points[label == j]
            if len(sel):
                moved[j] = sel.mean(0)
        if np.allclose(moved, c, atol=1e-6):
            break
        c = moved
    return c


def read_palette(path: Path) -> np.ndarray:
    """A fixed palette as sRGB 0..1 rows: a PNG (its distinct opaque pixels) or a text list of hex colours."""
    if path.suffix.lower() in EXTS:
        px = np.asarray(Image.open(path).convert("RGBA")).reshape(-1, 4)
        px = px[px[:, 3] >= 128, :3]
        _, idx = np.unique(px, axis=0, return_index=True)
        return px[np.sort(idx)] / 255.0
    rows = []
    for tok in path.read_text().replace(",", " ").split():
        tok = tok.strip().lstrip("#")
        if len(tok) == 6:
            rows.append([int(tok[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])
    if not rows:
        raise SystemExit(f"no colours in {path}")
    return np.array(rows)


def pixelize(img: Image.Image, size: int = 32, colors: int = 16, fit: bool = False,
             palette: np.ndarray | None = None) -> tuple[Image.Image, list[str]]:
    rgb, cover = shrink(square(img.convert("RGBA"), fit), size)
    opaque = cover >= 0.5
    lab = linear_to_oklab(rgb)
    pts = lab[opaque]
    if palette is not None:
        centres = linear_to_oklab(srgb_to_linear(palette))
    elif len(pts):
        centres = kmeans(pts, colors)
    else:
        centres = np.zeros((1, 3))
    srgb = np.round(linear_to_srgb(oklab_to_linear(centres)) * 255).astype(np.uint8)
    label = np.argmin(((lab.reshape(-1, 1, 3) - centres[None]) ** 2).sum(2), 1).reshape(size, size)
    out = np.zeros((size, size, 4), np.uint8)
    out[..., :3] = srgb[label]
    out[..., 3] = np.where(opaque, 255, 0)
    used = sorted(set(label[opaque].ravel().tolist()), key=lambda j: tuple(centres[j]))
    return Image.fromarray(out, "RGBA"), ["#%02x%02x%02x" % tuple(srgb[j]) for j in used]


def run(src: Path, dst: Path, args: argparse.Namespace, palette: np.ndarray | None) -> None:
    out, used = pixelize(Image.open(src), args.size, args.colors, args.fit, palette)
    dst.parent.mkdir(parents=True, exist_ok=True)
    out.save(dst, optimize=True)
    note = ""
    if args.scale > 1:
        big = dst.with_name(f"{dst.stem}_x{args.scale}{dst.suffix}")
        out.resize((args.size * args.scale,) * 2, Image.NEAREST).save(big, optimize=True)
        note = f" (+ {big.name})"
    print(f"{src.name} -> {dst}{note}: {len(used)} colours {' '.join(used)}")


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("input", type=Path, help="image file or folder")
    p.add_argument("output", type=Path, help="PNG file, or folder when input is a folder")
    p.add_argument("--size", type=int, default=32, help="output width and height in pixels (default 32)")
    p.add_argument("--colors", type=int, default=16, help="palette size for k-means (default 16)")
    p.add_argument("--fit", action="store_true", help="pad to a square instead of cropping the centre")
    p.add_argument("--palette", type=Path, help="map onto a fixed palette (PNG or hex list) instead of k-means")
    p.add_argument("--scale", type=int, default=1, help="also write an enlarged nearest-neighbour copy")
    args = p.parse_args(argv)
    palette = read_palette(args.palette) if args.palette else None
    if args.input.is_dir():
        files = sorted(f for f in args.input.iterdir() if f.suffix.lower() in EXTS)
        if not files:
            print(f"no images in {args.input}", file=sys.stderr)
            return 1
        for f in files:
            run(f, args.output / f"{f.stem}.png", args, palette)
    else:
        out = args.output if args.output.suffix else args.output / f"{args.input.stem}.png"
        run(args.input, out, args, palette)
    return 0


if __name__ == "__main__":
    sys.exit(main())
