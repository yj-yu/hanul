"""Siege engines for the battle effects painter: the covered ram (three beam swings), the siege tower (bridge up,
bridge down), the scaling ladder and the charred wreck of a burnt engine. Each piece stands on its bottom-centre
point; the client draws them where the sim puts its engines. Pixel art in the game's key: dark outline, two or three
tones per surface, plank grain, iron bands with rivets, hide panels with stitching.
"""
from __future__ import annotations

import random

from PIL import Image

OUT = (34, 24, 20)
OAK = (122, 82, 48)
OAK_DARK = (85, 56, 32)
OAK_LIGHT = (160, 116, 72)
PLANK = (160, 116, 72)
PLANK_DARK = (110, 76, 44)
HIDE = (138, 106, 72)
HIDE_DARK = (94, 70, 48)
HIDE_LIGHT = (170, 136, 98)
IRON = (59, 58, 63)
IRON_LIGHT = (120, 122, 130)
ROPE = (196, 170, 112)
CHAR = (44, 38, 34)
CHAR_LIGHT = (72, 62, 54)
EMBER = (232, 116, 44)
EMBER_HOT = (255, 200, 110)


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def px(img: Image.Image, x: int, y: int, c) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, 255))


def box(img: Image.Image, x: int, y: int, w: int, h: int, c) -> None:
    for yy in range(y, y + h):
        for xx in range(x, x + w):
            px(img, xx, yy, c)


def outline(img: Image.Image) -> Image.Image:
    out = img.copy()
    p = img.load()
    for y in range(img.height):
        for x in range(img.width):
            if p[x, y][3]:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                X, Y = x + dx, y + dy
                if 0 <= X < img.width and 0 <= Y < img.height and p[X, Y][3]:
                    out.putpixel((x, y), (*OUT, 255))
                    break
    return out


def wheel(img: Image.Image, cx: int, cy: int, r: int) -> None:
    for y in range(cy - r, cy + r + 1):
        for x in range(cx - r, cx + r + 1):
            d = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5
            if d <= r + 0.3:
                px(img, x, y, IRON if d > r - 1.2 else OAK_DARK)
    px(img, cx, cy, IRON_LIGHT)
    for dx, dy in ((0, -1), (0, 1), (-1, 0), (1, 0)):
        for k in range(1, r - 1):
            px(img, cx + dx * k, cy + dy * k, OAK)


def planks(img: Image.Image, x: int, y: int, w: int, h: int, rng: random.Random, vertical: bool = False) -> None:
    """Boards with a lit edge, a shaded seam and a few knots of grain."""
    step = 4
    for i in range(0, (w if vertical else h), step):
        for j in range(w if not vertical else h):
            for k in range(step):
                xx, yy = (x + i + k, y + j) if vertical else (x + j, y + i + k)
                if not (x <= xx < x + w and y <= yy < y + h):
                    continue
                c = PLANK_DARK if k == step - 1 else (OAK_LIGHT if k == 0 else PLANK)
                if k not in (0, step - 1) and rng.random() < 0.06:
                    c = OAK
                px(img, xx, yy, c)


def hide_panel(img: Image.Image, x: int, y: int, w: int, h: int) -> None:
    box(img, x, y, w, h, HIDE)
    box(img, x, y, w, 1, HIDE_LIGHT)
    box(img, x, y + h - 1, w, 1, HIDE_DARK)
    for xx in range(x + 2, x + w - 1, 3):
        px(img, xx, y + 2, HIDE_DARK)
        px(img, xx, y + h - 3, HIDE_DARK)


def iron_band(img: Image.Image, x: int, y: int, w: int) -> None:
    box(img, x, y, w, 2, IRON)
    for xx in range(x + 1, x + w, 4):
        px(img, xx, y, IRON_LIGHT)


def ram(swing: int) -> Image.Image:
    """A hide-roofed shed on four wheels, 56x34, the iron-capped beam slung under the roof."""
    rng = random.Random(3)
    img = new(64, 34)
    # open frame: corner posts under the roof, the dark space between them
    box(img, 8, 12, 42, 12, (52, 40, 30))
    box(img, 6, 11, 3, 15, OAK_DARK)
    box(img, 49, 11, 3, 15, OAK_DARK)
    box(img, 7, 11, 1, 15, OAK)
    # ropes from the ridge to the beam, leaning with the swing
    for rx in (20, 36):
        for ry in range(11, 17):
            px(img, rx + (swing * (ry - 11)) // 10, ry, ROPE)
    # the beam: a whole trunk with lit top, shaded belly and bark knots, hung clear below the eaves
    beam_x = 4 + swing
    box(img, beam_x, 16, 48, 5, OAK)
    box(img, beam_x, 16, 48, 1, OAK_LIGHT)
    box(img, beam_x, 20, 48, 1, OAK_DARK)
    for kx in range(beam_x + 5, beam_x + 46, 9):
        px(img, kx, 18, OAK_DARK)
    # the ram's head: an iron cap with a brow and a lit edge
    box(img, beam_x + 48, 14, 6, 9, IRON)
    box(img, beam_x + 48, 14, 6, 1, IRON_LIGHT)
    box(img, beam_x + 53, 15, 1, 7, IRON_LIGHT)
    px(img, beam_x + 50, 16, IRON_LIGHT)
    iron_band(img, beam_x + 44, 16, 3)
    # roof: a ridged hide gable, lit on the near slope and shaded under the eaves
    for row in range(9):
        inset = max(0, 7 - row)
        for xx in range(3 + inset, 55 - inset):
            px(img, xx, 2 + row, HIDE_LIGHT if row < 3 else HIDE)
    box(img, 3, 10, 52, 1, HIDE_DARK)
    for sx in range(9, 52, 7):
        for yy in range(4, 10):
            px(img, sx, yy, HIDE_DARK)
    box(img, 10, 2, 38, 1, OAK_DARK)
    # chassis and the wheels
    box(img, 4, 25, 50, 2, OAK_DARK)
    iron_band(img, 4, 24, 50)
    for wx in (12, 44):
        wheel(img, wx, 28, 4)
    return outline(img)


def tower(docked: bool) -> Image.Image:
    """A plank tower three tiles across with hide-hung storeys, crenels, wheels, and its bridge up or let down."""
    rng = random.Random(5)
    img = new(112, 100)
    cx = 52
    left, right = cx - 22, cx + 22
    top = 8
    planks(img, left, top, 44, 82, rng)
    for y in (top + 20, top + 48, top + 76):
        iron_band(img, left, y, 44)
    hide_panel(img, left + 4, top + 26, 36, 18)
    hide_panel(img, left + 4, top + 54, 36, 18)
    # arrow slits and the crenellated top
    for sx in (left + 10, left + 30):
        box(img, sx, top + 8, 3, 7, OUT)
    for k in range(4):
        box(img, left + 1 + k * 12, top - 6, 7, 6, PLANK_DARK)
        box(img, left + 1 + k * 12, top - 6, 7, 1, OAK_LIGHT)
    # side posts
    box(img, left - 2, top - 2, 3, 86, OAK_DARK)
    box(img, right - 1, top - 2, 3, 86, OAK_DARK)
    # bridge
    if docked:
        box(img, right + 2, top + 6, 30, 5, OAK)
        box(img, right + 2, top + 6, 30, 1, OAK_LIGHT)
        box(img, right + 2, top + 10, 30, 1, OAK_DARK)
        for bx in range(right + 5, right + 32, 5):
            px(img, bx, top + 8, OAK_DARK)
        for k in range(6):
            px(img, right + 2 + k * 4, top + 5 - k // 2, ROPE)
    else:
        box(img, right + 1, top, 6, 34, OAK)
        box(img, right + 1, top, 1, 34, OAK_LIGHT)
        for by in range(top + 4, top + 34, 6):
            box(img, right + 2, by, 4, 1, OAK_DARK)
    for wx in (left + 6, right - 6):
        wheel(img, wx, top + 86, 5)
    return outline(img)


def ladder() -> Image.Image:
    """Two rails leaning up to the parapet with rungs between, 28x36, feet on the bottom-centre."""
    img = new(28, 36)
    for rail in (0, 8):
        for i in range(34):
            t = i / 33
            x = round(2 + rail + t * 16)
            y = round(34 - t * 32)
            px(img, x, y, OAK if rail == 0 else OAK_DARK)
            px(img, x + 1, y, OAK_LIGHT if rail == 0 else OAK)
    for r in range(1, 7):
        t = r / 7
        x0 = round(3 + t * 16)
        y0 = round(34 - t * 32)
        for k in range(8):
            px(img, x0 + k, y0, PLANK)
    return outline(img)


def wreck(frame: int) -> Image.Image:
    """The charred heap of a burnt engine with embers that glow on their own beat."""
    rng = random.Random(9)
    img = new(44, 16)
    for y in range(16):
        for x in range(44):
            dx = (x - 22) / 21
            dy = (y - 10) / 6
            if dx * dx + dy * dy <= 1 + rng.uniform(-0.15, 0.1):
                px(img, x, y, CHAR if (x + y) % 3 else CHAR_LIGHT)
    for k in range(7):
        x = 6 + k * 5
        y = 6 + (k * 7) % 5
        box(img, x, y - 4, 1, 5, OAK_DARK)
        if (k + frame) % 2 == 0:
            px(img, x + 1, y, EMBER)
    for k in range(5):
        x = 8 + k * 7 + frame
        y = 9 + (k * 3 + frame) % 4
        px(img, x, y, EMBER_HOT if (k + frame) % 3 == 0 else EMBER)
    return outline(img)


def build() -> dict[str, tuple[list[Image.Image], int]]:
    return {
        "ram": ([ram(-3), ram(0), ram(4)], 6),
        "tower": ([tower(False), tower(True)], 1),
        "ladder": ([ladder()], 1),
        "wreck": ([wreck(i) for i in range(3)], 4),
    }
