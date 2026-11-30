"""Cut the painted heraldic charges (tiger, crane, dragon ... wheat) into pixel masks for banners.

Two Higgsfield sheets of 16 white charges each on a transparent ground (tools/heraldry/src) are split into objects and
each is baked as a hard alpha mask at every size in SIZES (one row per size). The client (Heraldry.cs) dyes a mask in
the charge colour of a blazon and lays it on a cloth woven in code.

    python3 tools/heraldry/charges.py --out client/assets/heraldry
"""

from __future__ import annotations

import argparse
import json
import pathlib
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "townpaint"))
from decor import _label  # noqa: E402

HERE = pathlib.Path(__file__).resolve().parent
SIZES = (7, 10, 16, 32)
NAMES = [
    ["tiger", "crane", "dragon", "phoenix"],
    ["sun", "moon", "mountains", "waves"],
    ["lotus", "wolf", "serpent", "flame"],
    ["fox", "turtle", "pine", "spears"],
    ["horse", "eagle", "bear", "stag"],
    ["boar", "tower", "star", "eye"],
    ["anchor", "scorpion", "elephant", "camel"],
    ["cloud", "anvil", "sword_key", "wheat"],
]


def _cells(img: Image.Image) -> list[list[Image.Image]]:
    """The 16 charges of a sheet: these sheets keep to their 4x4 grid, so every blob joins the cell its centre is in
    (a fox's tails, a crane's legs and a spear's tassels stay with their charge)."""
    a = np.asarray(img)
    small = a[::4, ::4, 3] > 40
    labels = _label(small)
    step = small.shape[0] / 4
    owner = np.zeros(labels.max() + 1, int) - 1
    for lab in range(1, labels.max() + 1):
        ys, xs = np.nonzero(labels == lab)
        if len(ys) < 4:
            continue
        owner[lab] = min(3, int(ys.mean() // step)) * 4 + min(3, int(xs.mean() // step))
    cell_of = np.kron(owner[labels], np.ones((4, 4), dtype=int))[: a.shape[0], : a.shape[1]]
    out = []
    for r in range(4):
        row = []
        for c in range(4):
            own = cell_of == r * 4 + c
            row.append(Image.fromarray(np.where(own[..., None], a, 0).astype(np.uint8), "RGBA"))
        out.append(row)
    return out


def mask(obj: Image.Image, size: int) -> np.ndarray:
    a = np.asarray(obj)[..., 3].astype(np.float32) / 255
    labels = _label(a > 0.2)
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    keep = sizes[labels] >= sizes.max() * 0.03
    a = np.where(keep, a, 0)
    ys, xs = np.nonzero(a > 0.2)
    a = a[ys.min() : ys.max() + 1, xs.min() : xs.max() + 1]
    h, w = a.shape
    scale = size / max(w, h)
    nw, nh = max(1, round(w * scale)), max(1, round(h * scale))
    small = np.asarray(Image.fromarray((a * 255).astype(np.uint8)).resize((nw, nh), Image.BOX)) / 255
    # Small sizes keep more ink so thin limbs survive; large ones keep the cut-out lines.
    cut = 0.38 if size <= 10 else 0.5
    out = np.zeros((size, size), bool)
    x0, y0 = (size - nw) // 2, (size - nh) // 2
    out[y0 : y0 + nh, x0 : x0 + nw] = small > cut
    return out


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default="client/assets/heraldry")
    args = parser.parse_args()
    objects = []
    for sheet in ("a", "b"):
        objects += _cells(Image.open(HERE / "src" / f"charges_{sheet}.webp").convert("RGBA"))
    # Sheet a gives rows 0-3, sheet b rows 4-7.
    names = [n for row in NAMES for n in row]
    atlas = Image.new("RGBA", (max(s * len(names) for s in SIZES), sum(SIZES)))
    y = 0
    rows = {}
    for size in SIZES:
        for i, name in enumerate(names):
            obj = objects[i // 4][i % 4]
            if obj is None:
                raise SystemExit(f"charges: nothing found for {name}")
            m = mask(obj, size)
            px = np.zeros((size, size, 4), np.uint8)
            px[m] = (255, 255, 255, 255)
            atlas.alpha_composite(Image.fromarray(px, "RGBA"), (i * size, y))
        rows[str(size)] = y
        y += size
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    atlas.save(out / "charges.png", optimize=True)
    (out / "charges.json").write_text(json.dumps({"version": 1, "names": names, "sizes": list(SIZES), "rows": rows}, indent=1) + "\n")
    print(f"charges: {len(names)} charges x {len(SIZES)} sizes -> {out / 'charges.png'}")


if __name__ == "__main__":
    main()
