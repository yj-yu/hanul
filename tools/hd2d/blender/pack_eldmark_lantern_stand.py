"""Pack the original lantern's flat render into a grounded 12x28 town cell."""

import argparse
import json
from pathlib import Path

from PIL import Image


STEM = "eldmark-lantern-stand"
PALETTE = (
    (30, 25, 24), (48, 37, 32), (69, 53, 44), (91, 66, 49),
    (126, 88, 59), (153, 112, 77), (164, 83, 31), (202, 118, 45),
    (232, 154, 59), (247, 184, 79), (250, 207, 114),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    out = parser.parse_args().out.resolve()
    with Image.open(out / f"{STEM}-flat-render.png") as source:
        rgba = source.convert("RGBA")
    bounds = rgba.getchannel("A").point(lambda a: 255 if a >= 72 else 0).getbbox()
    art = rgba.crop(bounds)
    scale = min(11 / art.width, 27 / art.height)
    art = art.resize((round(art.width * scale), round(art.height * scale)), Image.Resampling.BOX)
    cell = Image.new("RGBA", (12, 28))
    start_x, start_y = (12 - art.width) // 2, 28 - art.height
    for y in range(art.height):
        for x in range(art.width):
            r, g, b, alpha = art.getpixel((x, y))
            if alpha < 94:
                continue
            shade = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
            cell.putpixel((start_x + x, start_y + y), (*shade, 255))
    assert set(cell.getchannel("A").tobytes()) == {0, 255}
    bounds = cell.getbbox()
    assert bounds[3] == 28 and (bounds[2] - bounds[0]) in range(7, 12)
    cell.save(out / f"{STEM}.png")
    atlas = {"version": 2, "pieces": {"ir_lantern_stand": {"x": 0, "y": 0, "w": 12, "h": 28, "feet": 28, "lights": [[5, 8, 2]]}}}
    (out / f"{STEM}.json").write_text(json.dumps(atlas, indent=2) + "\n", encoding="ascii")
    for ext in ("glb", "png"):
        (out / f"{STEM}.{ext}.import").write_text('[remap]\n\nimporter="keep"\n', encoding="ascii")
    contact = Image.new("RGBA", (600, 360), "#444039")
    with Image.open(out / f"{STEM}-preview.png") as preview:
        contact.alpha_composite(preview.convert("RGBA"))
    contact.alpha_composite(cell.resize((120, 280), Image.Resampling.NEAREST), (420, 38))
    contact.save(out / f"{STEM}-contact.png")
    print(f"12x28 feet=28; opaque bounds {bounds}; {len(cell.getcolors()) - 1} colors")


if __name__ == "__main__":
    main()
