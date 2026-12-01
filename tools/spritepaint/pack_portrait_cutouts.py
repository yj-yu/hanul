#!/usr/bin/env python3
"""Pack original RGB and artist-reviewed alpha plates into coherent story portrait sizes."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re

from PIL import Image

HERE = Path(__file__).resolve().parent
DEFAULT_SOURCE = HERE / "references" / "portrait-masters"
WIDTH, HEIGHT = 64, 80


def pack(source: Path, out: Path) -> int:
    manifest = json.loads((source / "portrait-grid.json").read_text(encoding="utf-8"))
    columns, rows = manifest["columns"], manifest["rows"]
    names = manifest["portraits"]
    if columns <= 0 or rows <= 0 or len(names) > columns * rows or len(set(names)) != len(names):
        raise ValueError("Invalid portrait grid")
    if any(not re.fullmatch(r"hero_[a-z][a-z0-9_]*_[fm]", name) for name in names):
        raise ValueError("Invalid established portrait key")

    with Image.open(source / "portrait-originals.webp") as image:
        rgb = image.convert("RGB")
    with Image.open(source / "portrait-alpha.png") as image:
        alpha = image.convert("L")
    expected = (columns * WIDTH, rows * HEIGHT)
    if rgb.size != expected or alpha.size != expected or not set(alpha.tobytes()) <= {0, 255}:
        raise ValueError("The original and binary matte must match the 64×80 grid")

    out.mkdir(parents=True, exist_ok=True)
    for index, name in enumerate(names):
        x = index % columns * WIDTH
        y = index // columns * HEIGHT
        cell = (x, y, x + WIDTH, y + HEIGHT)
        mask = alpha.crop(cell)
        if mask.getextrema() != (0, 255):
            raise ValueError(f"{name}: expected both visible art and transparent background")
        master = rgb.crop(cell).convert("RGBA")
        master.putalpha(mask)
        square = master.crop((0, 0, WIDTH, WIDTH))
        for suffix, piece in (("64x80", master), ("64", square), ("128", square.resize((128, 128), Image.Resampling.NEAREST))):
            png = out / f"{name}_{suffix}.png"
            piece.save(png, optimize=True)
            sidecar = png.with_suffix(".png.import")
            if not sidecar.exists():
                sidecar.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")

    return len(names)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=DEFAULT_SOURCE)
    parser.add_argument("--out", type=Path, default=HERE.parents[1] / "client" / "assets" / "portraits")
    args = parser.parse_args()
    print(f"Packed {pack(args.source, args.out)} established portraits")


if __name__ == "__main__":
    main()
