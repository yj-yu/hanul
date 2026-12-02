"""Turn the Hanmoe rack render into a feet-aligned pixel sprite."""

import argparse
from pathlib import Path

from PIL import Image


CELL = (30, 26)
PALETTE = (
    (44, 32, 29), (60, 45, 37), (78, 57, 45), (102, 71, 53), (131, 90, 66),
    (159, 113, 76), (184, 134, 88), (207, 157, 100), (229, 192, 125),
    (54, 70, 71), (73, 95, 94), (120, 149, 144), (140, 80, 58),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    out = parser.parse_args().output
    with Image.open(out / "hanmoe-training-rack-render.png") as source:
        drawing = source.convert("RGBA")
    foreground = drawing.getchannel("A").point(lambda alpha: 255 if alpha >= 110 else 0)
    drawing = drawing.crop(foreground.getbbox())
    scale = min(28 / drawing.width, CELL[1] / drawing.height)
    drawing = drawing.resize((round(drawing.width * scale), round(drawing.height * scale)), Image.Resampling.BOX)
    sprite = Image.new("RGBA", CELL)
    left, top = (CELL[0] - drawing.width) // 2, CELL[1] - drawing.height
    for y in range(drawing.height):
        for x in range(drawing.width):
            r, g, b, alpha = drawing.getpixel((x, y))
            if alpha >= 118:
                color = min(PALETTE, key=lambda c: (r - c[0]) ** 2 * 2 + (g - c[1]) ** 2 * 3 + (b - c[2]) ** 2)
                sprite.putpixel((left + x, top + y), (*color, 255))
    assert sprite.getbbox()[3] == CELL[1]
    assert set(sprite.getchannel("A").tobytes()) == {0, 255}
    sprite.save(out / "hanmoe-training-rack.png")


if __name__ == "__main__":
    main()
