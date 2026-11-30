#!/usr/bin/env python3
"""Cut the painted event banners (two Higgsfield sheets of six, 2 columns x 3 rows, black gutters) into
client/assets/events/<art>.png, the pictures the event window shows for each `art` key.

    python3 tools/relics/eventart.py --out client/assets/events

The sources live in tools/relics/art/events_<a|b>.webp; each cut panel is trimmed of its gutter, scaled to 920 px wide and snapped to 96 colours.
"""

import argparse
import os

from PIL import Image

SHEETS = {
    "events_a.webp": ["hall", "forge", "night", "shrine", "road", "feast"],
    "events_b.webp": ["duel", "garden", "battle", "study", "market", "court"],
}
WIDTH = 920


def dark_runs(values, limit):
    """Indices whose mean brightness is under the limit, grouped into runs: the gutters."""
    runs, start = [], None
    for i, v in enumerate(values):
        if v < limit and start is None:
            start = i
        elif v >= limit and start is not None:
            runs.append((start, i))
            start = None
    if start is not None:
        runs.append((start, len(values)))
    return runs


def splits(image, axis, parts):
    """Where the gutters fall along one axis: parts - 1 cuts near the even divisions."""
    gray = image.convert("L")
    w, h = gray.size
    px = gray.load()
    length = w if axis == 0 else h
    other = h if axis == 0 else w
    means = []
    for i in range(length):
        total = 0
        for j in range(0, other, 4):
            total += px[i, j] if axis == 0 else px[j, i]
        means.append(total / len(range(0, other, 4)))
    runs = dark_runs(means, 40)
    edges = [0]
    for k in range(1, parts):
        target = length * k / parts
        near = [r for r in runs if abs((r[0] + r[1]) / 2 - target) < length * 0.06]
        if near:
            r = min(near, key=lambda r: abs((r[0] + r[1]) / 2 - target))
            edges.append((r[0], r[1]))
        else:
            edges.append((int(target) - 2, int(target) + 2))
    edges.append(length)
    bounds = []
    for k in range(parts):
        lo = edges[k] if k == 0 else edges[k][1]
        hi = edges[k + 1] if k + 1 == parts else edges[k + 1][0]
        bounds.append((lo + 3, hi - 3))
    return bounds


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="client/assets/events")
    args = parser.parse_args()
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), "art")
    os.makedirs(args.out, exist_ok=True)
    for sheet, keys in SHEETS.items():
        image = Image.open(os.path.join(here, sheet)).convert("RGB")
        cols = splits(image, 0, 2)
        rows = splits(image, 1, 3)
        for n, key in enumerate(keys):
            x0, x1 = cols[n % 2]
            y0, y1 = rows[n // 2]
            panel = image.crop((x0, y0, x1, y1))
            height = round(panel.height * WIDTH / panel.width)
            panel = panel.resize((WIDTH, height), Image.LANCZOS)
            path = os.path.join(args.out, f"{key}.png")
            panel = panel.quantize(colors=96, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
            panel.save(path, optimize=True)
            with open(path + ".import", "w", encoding="utf-8") as f:
                f.write('[remap]\n\nimporter="keep"\n')
    print(f"event art: {sum(len(k) for k in SHEETS.values())} banners")


if __name__ == "__main__":
    main()
