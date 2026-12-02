"""Reduce the original Cloudtower lamp render to a feet-aligned pixel sprite."""

import argparse
from pathlib import Path

from PIL import Image


CELL = (15, 24)
PALETTE = (
    (39, 31, 36), (63, 47, 45), (85, 58, 51), (116, 77, 56), (153, 89, 52),
    (76, 94, 90), (125, 119, 90), (139, 65, 54), (174, 86, 51),
    (203, 117, 57), (227, 149, 74), (244, 178, 95), (252, 204, 126), (255, 226, 160),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    out = parser.parse_args().output
    with Image.open(out / "cloudtower-market-lamp-render.png") as source:
        pixels = source.convert("RGBA")
    mask = pixels.getchannel("A").point(lambda alpha: 0 if alpha < 113 else 255)
    pixels = pixels.crop(mask.getbbox())
    scale = min(13 / pixels.width, 23 / pixels.height)
    pixels = pixels.resize((round(pixels.width * scale), round(pixels.height * scale)), Image.Resampling.BOX)
    sprite = Image.new("RGBA", CELL)
    pad_x = (CELL[0] - pixels.width) // 2
    pad_y = CELL[1] - pixels.height
    for y in range(pixels.height):
        for x in range(pixels.width):
            r, g, b, alpha = pixels.getpixel((x, y))
            if alpha >= 119:
                color = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
                sprite.putpixel((pad_x + x, pad_y + y), (*color, 255))
    assert sprite.getbbox()[3] == CELL[1]
    assert set(sprite.getchannel("A").tobytes()) == {0, 255}
    sprite.save(out / "cloudtower-market-lamp.png")


if __name__ == "__main__":
    main()
