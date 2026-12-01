"""Pack Karamsar's Blender counter render into a feet-aligned 48×20 town sprite."""

import argparse
import json
from pathlib import Path

from PIL import Image


WIDTH, HEIGHT = 48, 20
PALETTE = (
    (41, 28, 21), (64, 45, 32), (94, 64, 44), (126, 91, 62), (151, 111, 79),
    (27, 49, 75), (36, 70, 100), (51, 94, 123), (69, 121, 149),
    (112, 73, 37), (159, 110, 48), (191, 147, 69), (223, 184, 93),
    (107, 41, 32), (163, 68, 49), (201, 93, 58), (230, 150, 66),
    (67, 88, 45), (98, 119, 60), (136, 153, 80),
    (159, 130, 91), (204, 177, 130), (230, 208, 163),
)


def pack(output):
    stem = output / "karamsar-spice-counter"
    with Image.open(output / "karamsar-spice-counter-render.png") as source:
        rgba = source.convert("RGBA")
    raw = rgba.crop(rgba.getchannel("A").point(lambda alpha: 255 if alpha >= 64 else 0).getbbox())
    scale = min(43 / raw.width, HEIGHT / raw.height)
    sample = raw.resize((round(raw.width * scale), round(raw.height * scale)), Image.Resampling.BOX)
    sample = sample.crop(sample.getchannel("A").point(lambda alpha: 255 if alpha >= 111 else 0).getbbox())
    origin_x, origin_y = (WIDTH - sample.width) // 2, HEIGHT - sample.height
    result = Image.new("RGBA", (WIDTH, HEIGHT))
    for y in range(sample.height):
        for x in range(sample.width):
            r, g, b, alpha = sample.getpixel((x, y))
            if alpha >= 111:
                rgb = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
                result.putpixel((origin_x + x, origin_y + y), (*rgb, 255))
    assert result.getbbox()[3] == HEIGHT and set(result.getchannel("A").tobytes()) == {0, 255}
    result.save(stem.with_suffix(".png"))
    manifest = {"version": 2, "pieces": {"f_spice_counter": {"x": 0, "y": 0, "w": WIDTH, "h": HEIGHT, "feet": HEIGHT}}}
    stem.with_suffix(".json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"{WIDTH}×{HEIGHT} sprite, opaque bounds {result.getbbox()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    pack(parser.parse_args().output)
