#!/usr/bin/env python3
"""Composes the Steam store images from the two generated key-art pictures and the game's logo type.

Sources (kept in library/store/src): capsule_wide.webp (16:9, logo room upper left) and capsule_tall.webp (2:3, logo
room at the top). The logo is set from the bundled fonts (Song Myung for 천추, the same face for HEAVENSPIRE) in gold
with a dark outline and a soft shadow, like the title screen. Outputs go to marketing/steam/ at the sizes Steamworks
asks for; library_hero has no logo and library_logo is the logo alone on transparency.

Usage:  python3 tools/higgsfield/capsules.py
"""
from __future__ import annotations

import pathlib

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent.parent
SRC = HERE / "library" / "store" / "src"
OUT = ROOT / "marketing" / "steam"
FONT = ROOT / "client" / "assets" / "fonts" / "SongMyung-Regular.ttf"
GOLD_TOP, GOLD_BOTTOM, INK = (255, 236, 170), (214, 152, 52), (34, 20, 18)


def cover(picture: Image.Image, w: int, h: int, focus=(0.5, 0.5)) -> Image.Image:
    """Scales to cover w x h and crops around the focus point (fractions of the picture)."""
    scale = max(w / picture.width, h / picture.height)
    big = picture.resize((round(picture.width * scale), round(picture.height * scale)), Image.Resampling.LANCZOS)
    x = min(max(0, round(big.width * focus[0] - w / 2)), big.width - w)
    y = min(max(0, round(big.height * focus[1] - h / 2)), big.height - h)
    return big.crop((x, y, x + w, y + h))


def logo(width: int) -> Image.Image:
    """천추 over HEAVENSPIRE, gold gradient with an ink outline and shadow, on transparency, width pixels wide."""
    big = ImageFont.truetype(str(FONT), 400)
    small = ImageFont.truetype(str(FONT), 120)
    lines = [("천추", big), ("HEAVENSPIRE", small)]
    boxes = [ImageDraw.Draw(Image.new("L", (1, 1))).textbbox((0, 0), t, font=f) for t, f in lines]
    w = max(b[2] - b[0] for b in boxes) + 80
    h = sum(b[3] - b[1] for b in boxes) + 140
    mask = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(mask)
    y = 40
    for (text, font), box in zip(lines, boxes):
        d.text(((w - (box[2] - box[0])) / 2 - box[0], y - box[1]), text, font=font, fill=255)
        y += box[3] - box[1] + 60
    gradient = Image.new("RGB", (1, h))
    for yy in range(h):
        t = yy / max(1, h - 1)
        gradient.putpixel((0, yy), tuple(round(a + (b - a) * t) for a, b in zip(GOLD_TOP, GOLD_BOTTOM)))
    gold = gradient.resize((w, h))
    edge = mask.filter(ImageFilter.MaxFilter(17))
    shadow = edge.filter(ImageFilter.GaussianBlur(18))
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out.paste(Image.new("RGBA", (w, h), (0, 0, 0, 150)), (10, 14), shadow)
    out.paste(Image.new("RGBA", (w, h), (*INK, 255)), (0, 0), edge)
    out.paste(gold, (0, 0), mask)
    out = out.crop(out.getbbox())
    return out.resize((width, round(out.height * width / out.width)), Image.Resampling.LANCZOS)


def place(base: Image.Image, mark: Image.Image, x: float, y: float) -> Image.Image:
    base = base.convert("RGBA")
    base.alpha_composite(mark, (round(x), round(y)))
    return base.convert("RGB")


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    wide = Image.open(SRC / "capsule_wide.webp").convert("RGB")
    tall = Image.open(SRC / "capsule_tall.webp").convert("RGB")
    jobs = {
        # name: (source, w, h, focus, logo width fraction, logo x, logo y as fractions)
        "header_capsule": (wide, 920, 430, (0.45, 0.45), 0.34, 0.05, 0.08),
        "small_capsule": (wide, 462, 174, (0.45, 0.45), 0.36, 0.04, 0.06),
        "main_capsule": (wide, 1232, 706, (0.5, 0.5), 0.30, 0.05, 0.07),
        "page_background": (wide, 1438, 810, (0.5, 0.5), 0.0, 0, 0),
        "library_hero": (wide, 3840, 1240, (0.5, 0.45), 0.0, 0, 0),
        "vertical_capsule": (tall, 748, 896, (0.5, 0.42), 0.62, 0.19, 0.04),
        "library_capsule": (tall, 600, 900, (0.5, 0.5), 0.70, 0.15, 0.04),
    }
    for name, (src, w, h, focus, lw, lx, ly) in jobs.items():
        picture = cover(src, w, h, focus)
        if lw:
            picture = place(picture, logo(round(w * lw)), w * lx, h * ly)
        picture.save(OUT / f"{name}.jpg", quality=92)
    logo(1280 - 160).save(OUT / "library_logo.png")
    print(f"wrote {len(jobs) + 1} images to {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
