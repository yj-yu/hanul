"""Pack the transparent altar render and its light coordinates for TownSheets."""

import argparse
import json
from pathlib import Path

from PIL import Image


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path, help="Folder containing the Cloudtower Blender preview renders")
ROOT = parser.parse_args().output.resolve()
CELL = (32, 18)
PALETTE = (
    (32, 29, 29), (51, 47, 45), (74, 68, 62), (104, 94, 82),
    (142, 126, 107), (64, 57, 37), (107, 80, 42), (160, 111, 53),
    (163, 138, 86), (218, 158, 78), (249, 198, 108), (255, 220, 141),
)


with Image.open(ROOT / "cloudtower-altar-flat-render.png") as rendered:
    rgba = rendered.convert("RGBA")
crop = rgba.getchannel("A").point(lambda a: 255 if a >= 72 else 0).getbbox()
prop = rgba.crop(crop)
scale = min(31 / prop.width, 18 / prop.height)
prop = prop.resize((round(prop.width * scale), round(prop.height * scale)), Image.Resampling.BOX)
sprite = Image.new("RGBA", CELL)
left, top = (32 - prop.width) // 2, 18 - prop.height
for y in range(prop.height):
    for x in range(prop.width):
        r, g, b, alpha = prop.getpixel((x, y))
        if alpha < 100:
            continue
        color = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
        sprite.putpixel((x + left, y + top), (*color, 255))

lights = []
for bounds in (range(3, 11), range(21, 29)):
    warm_tips = [(x, y) for y in range(5) for x in bounds
                 if (pixel := sprite.getpixel((x, y)))[3] and pixel[0] >= 218]
    assert warm_tips, "A candle disappeared in the sprite scale down"
    light_x, light_y = min(warm_tips, key=lambda point: point[1])
    lights.append([light_x, light_y, 2])

assert set(sprite.getchannel("A").tobytes()) == {0, 255}
assert sprite.getbbox()[3] == CELL[1]
sprite.save(ROOT / "cloudtower-altar.png")
meta = {
    "version": 2,
    "pieces": {"f_altar": {
        "x": 0, "y": 0, "w": 32, "h": 18, "feet": 18, "lights": lights,
    }},
}
(ROOT / "cloudtower-altar.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="ascii")
for ext in (".glb", ".png"):
    (ROOT / f"cloudtower-altar{ext}.import").write_text('[remap]\n\nimporter="keep"\n', encoding="ascii")

review = Image.new("RGBA", (256, 140), "#413831")
spritescale = sprite.resize((192, 108), Image.Resampling.NEAREST)
review.alpha_composite(spritescale, (32, 14))
with Image.open(ROOT / "cloudtower-altar-preview.png") as perspective:
    render = perspective.resize((256, 192), Image.Resampling.LANCZOS)
    contact = Image.new("RGBA", (512, 192), "#413831")
    contact.alpha_composite(render, (0, 0))
    contact.alpha_composite(review, (256, 24))
    contact.save(ROOT / "cloudtower-altar-contact.png")
print(f"{sprite.size}, alpha bounds {sprite.getbbox()}, paired light tips {lights}")
