"""Squad banners for the battlefield: a tall war flag hanging from a crossbar on a pole, flapping in four frames.

Three layers share one frame so the client can colour them apart:

- `banner_pole` is the wooden pole, its gilt finial and the crossbar (drawn as painted);
- `banner_cloth` is the flag itself painted pale with folds on a hue-shifted ramp, tinted by the client with the side's
  colour;
- `banner_trim` is the flame-toothed border along the fly and the foot of the flag, tinted with a second colour.

The pole stands on the frame's bottom centre, so FxArt.DrawStanding puts it on the squad's anchor. The lower part of the
cloth swings further than the top, the way a hanging flag moves.
"""
from __future__ import annotations

import math

from PIL import Image

from pixel import INK, ramp, selout

W, H = 25, 32
POLE_X = 12
TOP = 5
CLOTH_W = 8
CLOTH_H = 14
FRAMES = 4

PALE = (240, 238, 230)
WOOD = (122, 80, 48)
GOLD = (232, 186, 70)


def _sway(row: int, frame: int) -> int:
    """How far a row of the cloth is blown sideways in a frame: nothing at the crossbar, most at the foot."""
    reach = row / (CLOTH_H - 1)
    return round(1.6 * reach * math.sin(frame * math.pi / 2 + reach * 1.8))


def _pole() -> Image.Image:
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    for y in range(3, H):
        img.putpixel((POLE_X, y), (*WOOD, 255))
        img.putpixel((POLE_X - 1, y), (*ramp(WOOD, 0.25), 255))
    for x in range(POLE_X - 1, POLE_X + CLOTH_W + 2):
        img.putpixel((x, TOP - 1), (*ramp(WOOD, -0.2), 255))
    # A gilt spear-head finial with a tassel knot under it.
    for y, xs in ((0, (POLE_X,)), (1, (POLE_X - 1, POLE_X)), (2, (POLE_X - 1, POLE_X))):
        for x in xs:
            img.putpixel((x, y), (*(ramp(GOLD, 0.35) if x < POLE_X else GOLD), 255))
    img.putpixel((POLE_X + CLOTH_W + 1, TOP), (*GOLD, 255))
    return selout(img)


def _cloth(frame: int) -> tuple[Image.Image, Image.Image]:
    cloth = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    trim = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    for row in range(CLOTH_H):
        y = TOP + row
        dx = _sway(row, frame)
        for col in range(CLOTH_W):
            x = POLE_X + 1 + col + dx
            # Folds run down the cloth and shift with the wind: lit ridge, mid, shaded trough.
            fold = math.sin(col * 1.3 + frame * 1.2 + row * 0.15)
            shade = 0.0 if fold > 0.35 else (-0.12 if fold > -0.35 else -0.26)
            if col == 0:
                shade = -0.3
            colour = ramp(PALE, shade) if shade < 0 else PALE
            cloth.putpixel((x, y), (*colour, 255))
        # The fly edge carries flame teeth, every other row a pixel further out.
        tooth = POLE_X + 1 + CLOTH_W + dx
        trim.putpixel((tooth, y), (*PALE, 255))
        if row % 2 == 0:
            trim.putpixel((tooth + 1, y), (*ramp(PALE, -0.15), 255))
    # The foot of the flag: a row of trim with three tongues hanging below it.
    foot = TOP + CLOTH_H
    dx = _sway(CLOTH_H - 1, frame)
    for col in range(CLOTH_W + 1):
        trim.putpixel((POLE_X + 1 + col + dx, foot), (*PALE, 255))
    for col in (1, 4, 7):
        trim.putpixel((POLE_X + 1 + col + dx, foot + 1), (*ramp(PALE, -0.15), 255))

    # One outline round the cloth and trim together, so the two tints read as one flag.
    both = Image.alpha_composite(cloth, trim)
    outline = selout(both)
    ink = outline.load()
    c = cloth.load()
    t = trim.load()
    for y in range(H):
        for x in range(W):
            if both.getpixel((x, y))[3] == 0 and ink[x, y][3]:
                # Outline pixels go on the trim layer as ink: tinting does not lighten near-black much.
                t[x, y] = (*INK, 255)
    del c
    return cloth, trim


def build() -> dict[str, tuple[list[Image.Image], int]]:
    pole = _pole()
    cloths, trims = zip(*(_cloth(f) for f in range(FRAMES)))
    return {
        "banner_pole": ([pole], 1),
        "banner_cloth": (list(cloths), 6),
        "banner_trim": (list(trims), 6),
    }


if __name__ == "__main__":
    anims = build()
    sheet = Image.new("RGBA", (W * FRAMES, H * 3), (60, 90, 60, 255))
    for row, name in enumerate(("banner_pole", "banner_cloth", "banner_trim")):
        for k, frame in enumerate(anims[name][0]):
            sheet.alpha_composite(frame, (k * W, row * H))
    sheet.resize((sheet.width * 6, sheet.height * 6), Image.NEAREST).save("/tmp/banners_preview.png")
