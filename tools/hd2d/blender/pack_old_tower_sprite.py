"""Downsample a transparent Old Tower render to a 40 × 44 game sprite."""
import argparse
from pathlib import Path

from PIL import Image


PALETTE = (
    (29, 36, 41), (42, 46, 48), (52, 57, 55), (65, 69, 64),
    (79, 85, 78), (92, 99, 91), (109, 114, 103), (124, 130, 118),
    (142, 143, 126), (157, 151, 126), (181, 168, 136), (198, 185, 154),
    (45, 58, 49), (64, 77, 59), (83, 95, 67), (105, 115, 75),
    (47, 63, 68), (69, 89, 84), (92, 117, 106), (126, 155, 139),
)


def bake(source):
    alpha = source.getchannel("A")
    bounds = alpha.point(lambda a: 255 if a >= 108 else 0).getbbox()
    assert bounds and 0 < bounds[0] < bounds[2] < source.width
    assert 0 < bounds[1] < bounds[3] < source.height
    source = source.crop(bounds)
    scale = min(38 / source.width, 42 / source.height)
    sprite = source.resize((round(source.width * scale), round(source.height * scale)), Image.Resampling.BOX)

    canvas = Image.new("RGBA", (40, 44))
    left = (40 - sprite.width) // 2
    top = 44 - sprite.height
    for y in range(sprite.height):
        for x in range(sprite.width):
            r, g, b, a = sprite.getpixel((x, y))
            if a >= 108:
                pigment = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
                canvas.putpixel((left + x, top + y), (*pigment, 255))

    assert canvas.getbbox()[3] == 44
    assert set(canvas.getchannel("A").tobytes()) == {0, 255}
    return canvas


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("output", type=Path)
    paths = parser.parse_args()
    with Image.open(paths.input) as master:
        sprite = bake(master.convert("RGBA"))
    sprite.save(paths.output)


if __name__ == "__main__":
    main()
