"""Cut the painted resource icons (silver, renown, prestige, piety, food ...) into a small pixel atlas for the UI.

The sources are two Higgsfield sheets of 16 icons each on a transparent ground (tools/uipaint/resources/src). Each icon
is found as a blob, fitted into a SIZE x SIZE box, snapped to a small palette with hard alpha, and given a dark rim so it
reads on the glass panels. PICKS says which sheet and cell every icon comes from.

    python3 tools/uipaint/resources.py --out client/assets/ui/hanul
"""

from __future__ import annotations

import argparse
import json
import pathlib
import sys

import numpy as np
from PIL import Image, ImageEnhance, ImageFilter

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "townpaint"))
from decor import _label, _objects  # noqa: E402

HERE = pathlib.Path(__file__).resolve().parent
SIZE = 24
RIM = (28, 20, 26)

# name -> (sheet, row, column)
PICKS: dict[str, tuple[str, int, int]] = {
    "silver": ("a", 0, 0),
    "gold": ("a", 0, 1),
    "renown": ("a", 0, 2),
    "prestige": ("a", 0, 3),
    "piety": ("b", 1, 0),
    "food": ("a", 1, 1),
    "rest": ("a", 1, 2),
    "rations": ("a", 1, 3),
    "order": ("a", 2, 0),
    "authority": ("a", 2, 1),
    "troops": ("a", 2, 2),
    "growth": ("a", 2, 3),
    "stress": ("a", 3, 0),
    "morale": ("b", 3, 1),
    "tax": ("a", 3, 2),
    "land": ("a", 3, 3),
}


def fit(obj: Image.Image) -> Image.Image:
    a = np.asarray(obj)
    mask = a[..., 3] > 40
    labels = _label(mask)
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    keep = sizes[labels] >= sizes.max() * 0.04
    ys, xs = np.nonzero(keep)
    obj = Image.fromarray(np.where(keep[..., None], a, 0).astype(np.uint8), "RGBA").crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))
    inner = SIZE - 2
    scale = inner / max(obj.width, obj.height)
    w, h = max(1, round(obj.width * scale)), max(1, round(obj.height * scale))
    small = np.asarray(obj.resize((w, h), Image.BOX)).copy()
    alpha = small[..., 3] > 100
    rgb = Image.fromarray(small[..., :3]).filter(ImageFilter.UnsharpMask(radius=1, percent=60, threshold=2))
    rgb = ImageEnhance.Color(ImageEnhance.Contrast(rgb).enhance(1.12)).enhance(1.15)
    rgb = rgb.quantize(14, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    body = np.zeros((h, w, 4), np.uint8)
    body[..., :3] = np.asarray(rgb)
    body[..., 3] = np.where(alpha, 255, 0)
    out = np.zeros((SIZE, SIZE, 4), np.uint8)
    x0, y0 = (SIZE - w) // 2, (SIZE - h) // 2
    out[y0 : y0 + h, x0 : x0 + w] = body
    solid = out[..., 3] > 0
    near = np.zeros_like(solid)
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        near |= np.roll(np.roll(solid, dy, 0), dx, 1)
    rim = near & ~solid
    out[rim] = (*RIM, 255)
    return Image.fromarray(out, "RGBA")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default="client/assets/ui/hanul")
    args = parser.parse_args()
    sheets = {k: _objects(Image.open(HERE / "resources" / "src" / f"sheet_{k}.webp").convert("RGBA")) for k in ("a", "b")}
    atlas = Image.new("RGBA", (SIZE * len(PICKS), SIZE))
    cells = {}
    for i, (name, (sheet, r, c)) in enumerate(PICKS.items()):
        obj = sheets[sheet][r][c]
        if obj is None:
            raise SystemExit(f"resources: no object at {sheet} {r},{c} for {name}")
        atlas.alpha_composite(fit(obj), (i * SIZE, 0))
        cells[name] = [i * SIZE, 0, SIZE, SIZE]
    out = pathlib.Path(args.out)
    atlas.save(out / "resources.png", optimize=True)
    (out / "resources.json").write_text(json.dumps({"version": 1, "size": SIZE, "icons": cells}, indent=1) + "\n")
    print(f"resources: {len(cells)} icons -> {out / 'resources.png'}")


if __name__ == "__main__":
    main()
