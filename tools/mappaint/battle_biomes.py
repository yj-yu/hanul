"""Export the ImageGen battlefield material sheet as four repeatable pixel-art ground tiles."""

from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
from PIL import Image

from painted import _seamless

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "painted" / "battle-biomes-v2.webp"
TILES = (
    ("battle-slate-v2", 0, 0, 0.78, 0.74, 1.14, 40),
    ("battle-litter-v2", 1, 0, 0.76, 0.72, 1.16, 40),
    ("battle-foreshore-v2", 0, 1, 0.74, 0.72, 0.95, 36),
    ("battle-clearing-v2", 1, 1, 0.69, 0.72, 1.03, 40),
)


def export(source: Path, out: Path) -> None:
    out.mkdir(parents=True, exist_ok=True)
    with Image.open(source) as atlas:
        width, height = atlas.size
        half_x, half_y = width // 2, height // 2
        border = 10
        for name, x, y, saturation, contrast, brightness, colors in TILES:
            tile = atlas.crop((
                x * half_x + border, y * half_y + border,
                (x + 1) * half_x - border, (y + 1) * half_y - border,
            )).convert("RGB").resize((256, 256), Image.Resampling.BOX)
            color = np.asarray(tile, dtype=np.float32)
            luma = color @ np.array([0.30, 0.55, 0.15], dtype=np.float32)
            color = luma[..., None] + (color - luma[..., None]) * saturation
            average = color.mean(axis=(0, 1), keepdims=True)
            color = (average + (color - average) * contrast) * brightness
            color = _seamless(color, band=32)
            painted = Image.fromarray(np.clip(color, 0, 255).astype(np.uint8), "RGB")
            painted.quantize(colors, dither=Image.Dither.NONE).convert("RGB").save(out / f"{name}.png", optimize=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--out", type=Path, required=True)
    options = parser.parse_args()
    export(options.source, options.out)
