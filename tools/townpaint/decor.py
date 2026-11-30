#!/usr/bin/env python3
"""Each culture's town trees and props from its painting, packed into a small atlas the town view prefers by name.

The paintings (tools/townpaint/decor/src/<culture>.webp) are 1024 px Higgsfield generations on a transparent background:
a 4x4 grid of objects (prompts in decor/requests.json, job ids in decor/manifest.json). The model keeps only roughly to the grid, so objects are found as blobs and read
in rows. Row 1 holds four trees, row 2 a
lamp, a banner, a bench and a cart, row 3 a barrel, a crate, sacks and a pot, row 4 hay, logs, a bush and a flower bed.
Each cell is cropped to its object, shrunk to the height the town's 16 px tiles want (trees ~40 px, a lamp 22, a barrel
10), snapped to a small palette with hard alpha, and packed into client/assets/town/decor/<culture>.png + .json with the
same piece names the painted sheet uses (tree:s0.., prop_lamp, prop_barrel ...), so TownSheets lets them win.

Usage:  python3 tools/townpaint/decor.py --out client/assets/town/decor
"""
from __future__ import annotations

import argparse
import json
import pathlib

import numpy as np
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent / "decor" / "src"

# (piece name, target height in px); None skips the cell.
CELLS = [
    [("tree:s0", 42), ("tree:s1", 44), ("tree:s2", 40), ("tree:s3", 36)],
    [("prop_lamp", 22), ("prop_banner", 24), ("prop_bench", 10), ("prop_cart", 15)],
    [("prop_barrel", 11), ("prop_crate", 10), ("prop_sacks", 10), ("prop_pot", 11)],
    [("prop_hay", 10), ("prop_logs", 10), ("tree:s4", 14), ("prop_flowers", 9)],
]
# Pieces that carry a light: (x fraction, y fraction from the top, radius).
LIGHTS = {"prop_lamp": (0.5, 0.25, 2)}


def _label(mask: np.ndarray) -> np.ndarray:
    """4-connected components of a boolean mask, numbered from 1 (0 is background)."""
    h, w = mask.shape
    labels = np.zeros((h, w), dtype=np.int32)
    current = 0
    for y0, x0 in zip(*np.nonzero(mask)):
        if labels[y0, x0]:
            continue
        current += 1
        stack = [(y0, x0)]
        labels[y0, x0] = current
        while stack:
            y, x = stack.pop()
            for ny, nx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not labels[ny, nx]:
                    labels[ny, nx] = current
                    stack.append((ny, nx))
    return labels


def cut(cell: Image.Image, height: int) -> Image.Image | None:
    a = np.asarray(cell)
    mask = a[..., 3] > 40
    if mask.sum() < 50:
        return None
    # Keep the big blobs only: specks that strayed in from the next cell would widen the crop.
    labels = _label(mask)
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    keep = sizes[labels] >= sizes.max() * 0.08
    ys, xs = np.nonzero(keep)
    cell = Image.fromarray(np.where(keep[..., None], a, 0).astype(np.uint8), "RGBA")
    obj = cell.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))
    scale = height / obj.height
    w = max(3, round(obj.width * scale))
    small = obj.resize((w, height), Image.BOX)
    arr = np.asarray(small).copy()
    alpha = arr[..., 3] > 110
    rgb = Image.fromarray(arr[..., :3]).quantize(18, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    out = np.zeros_like(arr)
    out[..., :3] = np.asarray(rgb)
    out[..., 3] = np.where(alpha, 255, 0)
    return Image.fromarray(out, "RGBA")


def _objects(img: Image.Image) -> list[list[Image.Image | None]]:
    """The 16 objects of a painting in reading order: blobs found on the whole picture (the model does not keep to an
    exact grid), grown a little so an object's loose parts join, then the 16 biggest put in the grid cell their box is
    centred in (a clash sends the smaller one to the nearest free cell)."""
    a = np.asarray(img)
    small = a[::4, ::4, 3] > 40
    labels = _label(small)
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    order = np.argsort(sizes)[::-1]
    top = sizes[order[:16]]
    if len(top) < 16 or top[-1] < 0.2 * np.median(top):
        # Too few clean blobs: some objects come in loose parts, so join near parts first.
        grown = small.copy()
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                grown |= np.roll(np.roll(small, dy, 0), dx, 1)
        labels = _label(grown) * small
        sizes = np.bincount(labels.ravel())
        sizes[0] = 0
        order = np.argsort(sizes)[::-1]
    biggest = order[:16]
    # Loose crumbs (a lantern's tassel, a falling petal) join the nearest kept object.
    centres = {}
    for lab in biggest:
        ys, xs = np.nonzero(labels == lab)
        centres[lab] = (ys.mean(), xs.mean())
    reach = small.shape[1] / 8
    for lab in order[16:]:
        if sizes[lab] == 0:
            break
        ys, xs = np.nonzero(labels == lab)
        cy, cx = ys.mean(), xs.mean()
        near = min(biggest, key=lambda b: (centres[b][0] - cy) ** 2 + (centres[b][1] - cx) ** 2)
        if (centres[near][0] - cy) ** 2 + (centres[near][1] - cx) ** 2 < (reach * 1.5) ** 2:
            labels[labels == lab] = near
    step = a.shape[1] / 4
    grid: dict[tuple[int, int], tuple] = {}
    loose = []
    for lab in biggest:
        ys, xs = np.nonzero(labels == lab)
        box = (xs.min() * 4, ys.min() * 4, (xs.max() + 1) * 4, (ys.max() + 1) * 4)
        cy = (box[1] + box[3]) / 2
        cx = (box[0] + box[2]) / 2
        cell = (min(3, int(cy // step)), min(3, int(cx // step)))
        item = (cy, cx, lab, box)
        if cell in grid:
            loose.append(item)
        else:
            grid[cell] = item
    for item in loose:
        # Two blobs claimed one cell: the later (smaller) one takes the nearest free cell.
        free = [(r, c) for r in range(4) for c in range(4) if (r, c) not in grid]
        if free:
            best = min(free, key=lambda rc: ((rc[0] + 0.5) * step - item[0]) ** 2 + ((rc[1] + 0.5) * step - item[1]) ** 2)
            grid[best] = item
    rows = [[grid.get((r, c)) for c in range(4)] for r in range(4)]
    out = []
    for row in rows:
        cells = []
        for item in row:
            if item is None:
                cells.append(None)
                continue
            _, _, lab, (x0, y0, x1, y1) = item
            own = np.kron(labels == lab, np.ones((4, 4), dtype=bool))[: a.shape[0], : a.shape[1]]
            cut_a = np.where(own[..., None], a, 0).astype(np.uint8)
            cells.append(Image.fromarray(cut_a, "RGBA").crop((x0, y0, x1, y1)))
        out.append(cells)
    return out


def atlas(src: pathlib.Path) -> tuple[Image.Image, dict]:
    img = Image.open(src).convert("RGBA")
    objects = _objects(img)
    pieces: list[tuple[str, Image.Image]] = []
    for r, row in enumerate(CELLS):
        for c, (name, height) in enumerate(row):
            piece = cut(objects[r][c], height) if objects[r][c] is not None else None
            if piece is not None:
                pieces.append((name, piece))
    width = sum(p.width + 1 for _, p in pieces) + 1
    height = max(p.height for _, p in pieces) + 2
    sheet = Image.new("RGBA", (width, height))
    info = {}
    x = 1
    for name, p in pieces:
        sheet.alpha_composite(p, (x, 1))
        entry = {"x": x, "y": 1, "w": p.width, "h": p.height, "feet": p.height}
        if name in LIGHTS:
            fx, fy, rad = LIGHTS[name]
            entry["lights"] = [[round(p.width * fx), round(p.height * fy), rad]]
        info[name] = entry
        x += p.width + 1
    return sheet, {"version": 1, "source": f"tools/townpaint/decor/src/{src.name}", "pieces": info}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", default="client/assets/town/decor")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    count = 0
    for src in sorted(HERE.glob("*.webp")):
        sheet, manifest = atlas(src)
        sheet.save(out / f"{src.stem}.png", optimize=True)
        (out / f"{src.stem}.png.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")
        (out / f"{src.stem}.json").write_text(json.dumps(manifest, indent=1) + "\n", encoding="utf-8")
        count += 1
    print(f"decor: {count} cultures -> {out}")


if __name__ == "__main__":
    main()
