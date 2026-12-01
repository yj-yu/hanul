"""Pack the Greatwood herbalist stand into its native 48×29 pixel cell."""

import argparse
import json
from pathlib import Path

from PIL import Image


WIDTH, HEIGHT = 48, 29
STEM = "greatwood-herb-counter"


def pack(output):
    with Image.open(output / f"{STEM}-render.png") as source:
        rgba = source.convert("RGBA")
    bounds = rgba.getchannel("A").point(lambda alpha: 255 if alpha >= 96 else 0).getbbox()
    assert bounds and 0 < bounds[0] < bounds[2] < rgba.width and 0 < bounds[1] < bounds[3] < rgba.height
    raw = rgba.crop(bounds)
    scale = min((WIDTH - 4) / raw.width, HEIGHT / raw.height)
    reduced = raw.resize((round(raw.width * scale), round(raw.height * scale)), Image.Resampling.BOX)
    selected = [(x, y, rgba[:3]) for y in range(reduced.height) for x in range(reduced.width)
                if (rgba := reduced.getpixel((x, y)))[3] >= 106]
    palette = Image.new("RGB", (len(selected), 1))
    palette.putdata([color for _, _, color in selected])
    palette = palette.quantize(34, Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    sprite = Image.new("RGBA", (WIDTH, HEIGHT))
    offset_x = (WIDTH - reduced.width) // 2
    offset_y = HEIGHT - 1 - max(y for _, y, _ in selected)
    for index, (x, y, _) in enumerate(selected):
        sprite.putpixel((offset_x + x, offset_y + y), (*palette.getpixel((index, 0)), 255))
    assert sprite.getbbox()[3] == HEIGHT and set(sprite.getchannel("A").tobytes()) == {0, 255}
    sprite.save(output / f"{STEM}.png")
    manifest = {"version": 2, "pieces": {"f_herb_counter": {"x": 0, "y": 0, "w": WIDTH, "h": HEIGHT, "feet": HEIGHT}}}
    (output / f"{STEM}.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"{WIDTH}×{HEIGHT} sprite, opaque bounds {sprite.getbbox()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    pack(parser.parse_args().output)
