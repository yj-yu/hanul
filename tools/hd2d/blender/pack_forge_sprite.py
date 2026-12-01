"""Quantize the transparent Blender pass into a pair of 28×22 town atlas cells."""

import argparse
from pathlib import Path

from PIL import Image


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path, help="Folder containing volcanopeak-forge-sprite-render.png")
args = parser.parse_args()
OUTPUT = args.output.resolve()
CELL = (28, 22)
PALETTE = [
    (34, 30, 32), (57, 51, 52), (86, 78, 77),       # basalt
    (50, 49, 49), (92, 88, 81), (142, 132, 113),    # iron
    (48, 35, 28), (83, 56, 39), (122, 83, 50),     # fuel
    (117, 48, 24), (188, 81, 31), (244, 140, 52),  # ember
    (255, 208, 115),                               # small core highlight
]


def nearest(color):
    r, g, b = color
    return min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)


with Image.open(OUTPUT / "volcanopeak-forge-sprite-render.png") as source:
    raw = source.convert("RGBA")
alpha = raw.getchannel("A")
raw = raw.crop(alpha.point(lambda x: 255 if x >= 64 else 0).getbbox())
scale = min(26 / raw.width, CELL[1] / raw.height)
sample = raw.resize((round(raw.width * scale), round(raw.height * scale)), Image.Resampling.BOX)
strong_alpha = sample.getchannel("A").point(lambda x: 255 if x >= 128 else 0)
sample = sample.crop(strong_alpha.getbbox())
packed = Image.new("RGBA", CELL)
offset_x = (CELL[0] - sample.width) // 2
offset_y = CELL[1] - sample.height
for y in range(sample.height):
    for x in range(sample.width):
        r, g, b, alpha = sample.getpixel((x, y))
        if alpha >= 128:
            packed.putpixel((offset_x + x, offset_y + y), (*nearest((r, g, b)), 255))
bounds = packed.getbbox()
assert packed.getchannel("A").getextrema() == (0, 255)
assert all(alpha in (0, 255) for alpha in packed.getchannel("A").getdata())
assert 22 <= bounds[2] - bounds[0] <= 28 and bounds[3] == CELL[1]

# Same silhouette and pivot; only four tonal groups near the ember bed shift slightly.
warm_colors = {
    (117, 48, 24): (126, 51, 25),
    (188, 81, 31): (208, 95, 34),
    (244, 140, 52): (250, 153, 61),
    (255, 208, 115): (255, 216, 126),
}
flicker = packed.copy()
for y in range(CELL[1]):
    for x in range(CELL[0]):
        r, g, b, alpha = packed.getpixel((x, y))
        if alpha and (r, g, b) in warm_colors:
            flicker.putpixel((x, y), (*warm_colors[(r, g, b)], alpha))
assert flicker.getchannel("A").tobytes() == packed.getchannel("A").tobytes()
assert flicker.tobytes() != packed.tobytes()

atlas = Image.new("RGBA", (CELL[0] * 2, CELL[1]))
atlas.paste(packed, (0, 0))
atlas.paste(flicker, (CELL[0], 0))
atlas.save(OUTPUT / "volcanopeak-forge.png")

print(f"{CELL} hard-alpha cell, bounds {bounds}, visible colors {len({p[:3] for p in packed.getdata() if p[3]})}")
