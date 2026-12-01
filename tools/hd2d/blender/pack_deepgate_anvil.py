"""Pack Blender's transparent render into the existing 16×11 f_anvil cell."""

import argparse
import json
from pathlib import Path

from PIL import Image


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument("--out", type=Path, required=True)
    out = parser.parse_args().out.resolve()
    palette = (
        (27, 32, 36), (43, 49, 57), (62, 71, 78),
        (79, 94, 106), (110, 129, 138), (158, 173, 174),
        (45, 34, 26), (78, 54, 37), (116, 83, 53),
        (167, 111, 57), (210, 152, 83),
    )
    with Image.open(out / "deepgate-anvil-flat-render.png") as image:
        rgba = image.convert("RGBA")
    box = rgba.getchannel("A").point(lambda a: 255 if a >= 73 else 0).getbbox()
    prop = rgba.crop(box)
    scale = min(16 / prop.width, 11 / prop.height)
    prop = prop.resize((round(prop.width * scale), round(prop.height * scale)), Image.Resampling.BOX)
    sprite = Image.new("RGBA", (16, 11))
    left, top = (16 - prop.width) // 2, 11 - prop.height
    for y in range(prop.height):
        for x in range(prop.width):
            r, g, b, alpha = prop.getpixel((x, y))
            if alpha < 96:
                continue
            pigment = min(palette, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
            sprite.putpixel((x + left, y + top), (*pigment, 255))
    assert set(sprite.getchannel("A").tobytes()) == {0, 255}
    bounds = sprite.getbbox()
    assert bounds[3] == 11 and bounds[2] - bounds[0] >= 13
    sprite.save(out / "deepgate-anvil.png")
    meta = {"version": 2, "pieces": {"f_anvil": {"x": 0, "y": 0, "w": 16, "h": 11, "feet": 11}}}
    (out / "deepgate-anvil.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="ascii")
    for ext in ("glb", "png"):
        (out / f"deepgate-anvil.{ext}.import").write_text('[remap]\n\nimporter="keep"\n', encoding="ascii")
    contact = Image.new("RGBA", (480, 180), "#454547")
    with Image.open(out / "deepgate-anvil-preview.png") as preview:
        contact.alpha_composite(preview.resize((240, 180), Image.Resampling.LANCZOS))
    contact.alpha_composite(sprite.resize((192, 132), Image.Resampling.NEAREST), (264, 24))
    contact.save(out / "deepgate-anvil-contact.png")
    print(f"16x11 feet=11 binary alpha; opaque bounds {bounds}")


if __name__ == "__main__":
    main()
