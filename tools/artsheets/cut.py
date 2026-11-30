#!/usr/bin/env python3
"""Cut the packed 8x8 Higgsfield sheets (64 weapons, 64 monsters, 64 mercenaries) into pixel-art atlases.

Each cell of src/<sheet>.webp is cleaned of its soft halo (only firmly opaque pixels count), cropped to its figure,
shrunk with tools/pixelize (linear-light box average, OKLab k-means palette) to the sheet's size and given a dark
one-pixel outline, then packed into <out>.png with <out>.json naming every piece and the content it stands for
(weapon items, monsters, the peoples' mercenary figures). sheets.json holds the names and the mapping.

  python3 tools/artsheets/cut.py [--root .] [--preview /tmp/artsheets.png]
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "pixelize"))
import pixelize as px  # noqa: E402

GRID = 8
SOLID = 150  # alpha under this is the generator's halo, not the figure
COLUMNS = 8


def components(solid: np.ndarray) -> np.ndarray:
    """Labels of the 8-connected solid blobs (0 = empty), by repeated min-propagation."""
    h, w = solid.shape
    big = h * w + 1
    label = np.where(solid, np.arange(1, h * w + 1).reshape(h, w), big)
    while True:
        p = np.pad(label, 1, constant_values=big)
        low = label.copy()
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                low = np.minimum(low, p[1 + dy:1 + dy + h, 1 + dx:1 + dx + w])
        low = np.where(solid, low, big)
        if np.array_equal(low, label):
            break
        label = low
    return np.where(solid, label, 0)


def figures(src: Image.Image) -> dict[tuple[int, int], Image.Image]:
    """Each cell's figure: the blobs whose centre of mass falls in the cell, even where a tassel or blade
    reaches over the cell's edge, cut free of the neighbours' blobs."""
    a = np.asarray(src).copy()
    a[..., 3] = np.where(a[..., 3] >= SOLID, 255, 0)
    solid = a[..., 3] > 0
    label = components(solid)
    side = src.width // GRID
    ids, inverse, counts = np.unique(label.ravel(), return_inverse=True, return_counts=True)
    ys, xs = np.indices(label.shape)
    cy = np.bincount(inverse, ys.ravel()) / counts
    cx = np.bincount(inverse, xs.ravel()) / counts
    owner: dict[tuple[int, int], list[int]] = {}
    for k, lab in enumerate(ids):
        if lab == 0:
            continue
        cell = (min(GRID - 1, int(cy[k] // side)), min(GRID - 1, int(cx[k] // side)))
        owner.setdefault(cell, []).append(k)
    out = {}
    for cell, ks in owner.items():
        largest = max(counts[k] for k in ks)
        keep = [ids[k] for k in ks if counts[k] >= max(6, largest * 0.01)]
        mask = np.isin(label, keep)
        yy, xx = np.nonzero(mask)
        piece = a.copy()
        piece[~mask] = 0
        out[cell] = Image.fromarray(piece, "RGBA").crop((xx.min(), yy.min(), xx.max() + 1, yy.max() + 1))
    return out


def outline(img: Image.Image) -> Image.Image:
    """A dark rim on every transparent pixel touching the figure (4-neighbours), in a shade of the nearest colour."""
    a = np.asarray(img).copy()
    solid = a[..., 3] > 0
    h, w = solid.shape
    rim = np.zeros_like(solid)
    rim[1:, :] |= solid[:-1, :]
    rim[:-1, :] |= solid[1:, :]
    rim[:, 1:] |= solid[:, :-1]
    rim[:, :-1] |= solid[:, 1:]
    rim &= ~solid
    a[rim] = (24, 18, 22, 255)
    return Image.fromarray(a, "RGBA")


def cut(sheet: str, spec: dict, root: Path) -> tuple[Image.Image, dict]:
    src = Image.open(HERE / "src" / f"{sheet}.webp").convert("RGBA")
    shapes = figures(src)
    size = spec["size"]
    pad = 1
    cell_out = size + 2 * pad
    # A null name marks a cell the generator left empty (it drew seven in a row and spaced them out).
    cells = [((r, c), n) for r, row in enumerate(spec["rows"]) for c, n in enumerate(row) if n]
    names = [n for _, n in cells]
    rows = (len(names) + COLUMNS - 1) // COLUMNS
    atlas = Image.new("RGBA", (COLUMNS * cell_out, rows * cell_out), (0, 0, 0, 0))
    pieces = {}
    for i, ((r, c), name) in enumerate(cells):
        shape = shapes.get((r, c))
        if shape is None:
            continue
        # Leave a pixel for the outline on every side; stand figures on the bottom edge.
        inner = size - 2
        scale = inner / max(shape.width, shape.height)
        w, h = max(1, round(shape.width * scale)), max(1, round(shape.height * scale))
        small, _ = px.pixelize(shape, size=max(w, h), colors=spec["colors"], fit=True)
        canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        canvas.paste(small, ((size - small.width) // 2, size - 1 - small.height + (small.height - h) // 2))
        piece = outline(canvas)
        x, y = (i % COLUMNS) * cell_out + pad, (i // COLUMNS) * cell_out + pad
        atlas.paste(piece, (x, y))
        pieces[name] = {"x": x, "y": y, "w": size, "h": size}
    index = {"version": 1, "source": "tools/artsheets/cut.py", "pieces": pieces}
    for key in ("items", "monsters"):
        if key in spec:
            index[key] = spec[key]
    if "peoples" in spec:
        index["peoples"] = {p: [spec["rows"][v["row"]][c] for c in v["cols"]] for p, v in spec["peoples"].items()}
    return atlas, index


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=str(HERE.parent.parent))
    ap.add_argument("--preview", help="also write an enlarged contact sheet of all three atlases here")
    args = ap.parse_args(argv)
    root = Path(args.root)
    specs = json.loads((HERE / "sheets.json").read_text())
    previews = []
    for sheet, spec in specs.items():
        atlas, index = cut(sheet, spec, root)
        out = root / spec["out"]
        out.parent.mkdir(parents=True, exist_ok=True)
        atlas.save(out.with_suffix(".png"), optimize=True)
        out.with_suffix(".json").write_text(json.dumps(index, ensure_ascii=False, indent=1) + "\n")
        print(f"{sheet}: {len(index['pieces'])} pieces -> {out.with_suffix('.png')}")
        previews.append(atlas)
    if args.preview:
        scale = 3
        width = max(a.width for a in previews) * scale
        height = sum(a.height for a in previews) * scale + 8 * (len(previews) - 1)
        sheet = Image.new("RGBA", (width, height), (34, 30, 40, 255))
        y = 0
        for a in previews:
            big = a.resize((a.width * scale, a.height * scale), Image.NEAREST)
            sheet.alpha_composite(big, (0, y))
            y += big.height + 8
        sheet.save(args.preview)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
