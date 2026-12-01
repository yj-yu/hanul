"""Pack the Blender preview into the 48×18 feet-aligned Haein counter cell."""

import argparse
from pathlib import Path

from PIL import Image


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path, help="Folder containing haein-fish-counter-2d-render.png")
args = parser.parse_args()
OUTPUT = args.output.resolve()
CELL = (48, 18)
RAMP = (
    (39, 27, 20), (65, 43, 29), (99, 68, 41), (137, 97, 61),  # wood
    (31, 62, 62), (47, 97, 88), (70, 133, 114), (103, 166, 143),  # glaze
    (77, 103, 103), (127, 147, 146), (188, 199, 189),  # fish
    (189, 155, 103), (214, 186, 138),  # wrapping
)


with Image.open(OUTPUT / "haein-fish-counter-2d-render.png") as source:
    raw = source.convert("RGBA")
raw = raw.crop(raw.getchannel("A").point(lambda a: 255 if a >= 64 else 0).getbbox())
scale = min(42 / raw.width, CELL[1] / raw.height)
sample = raw.resize((round(raw.width * scale), round(raw.height * scale)), Image.Resampling.BOX)
sample = sample.crop(sample.getchannel("A").point(lambda a: 255 if a >= 104 else 0).getbbox())
sprite = Image.new("RGBA", CELL)
origin = ((CELL[0] - sample.width) // 2, CELL[1] - sample.height)
for y in range(sample.height):
    for x in range(sample.width):
        r, g, b, alpha = sample.getpixel((x, y))
        if alpha >= 104:
            palette_color = min(RAMP, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
            sprite.putpixel((origin[0] + x, origin[1] + y), (*palette_color, 255))
assert set(sprite.getchannel("A").tobytes()) == {0, 255}
assert sprite.getbbox()[3] == CELL[1]
sprite.save(OUTPUT / "haein-fish-counter.png")
print(f"{CELL} cell, feet={CELL[1]}, opaque bounds {sprite.getbbox()}")
