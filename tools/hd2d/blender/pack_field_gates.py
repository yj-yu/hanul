"""Pack the original field gates, keeping the gate opening and lantern pixels in the atlas."""
import argparse
import json
from pathlib import Path

from PIL import Image


WIDTH = 48
HEIGHT = 44
LANTERNS = {
    "hanmoe": ((125, 164), (250, 168)),
    "amanagi": ((126, 156), (250, 164)),
    "eldmark": ((100, 187), (275, 193)),
    "karamsar": ((103, 183), (273, 189)),
}


def pack_gate(source, lamp_points):
    bounds = source.getchannel("A").point(lambda a: 255 if a >= 108 else 0).getbbox()
    assert bounds and 0 < bounds[0] < bounds[2] < source.width
    assert 0 < bounds[1] < bounds[3] < source.height
    source = source.crop(bounds)
    scale = min((WIDTH - 2) / source.width, (HEIGHT - 2) / source.height)
    sprite = source.resize((round(source.width * scale), round(source.height * scale)), Image.Resampling.BOX)
    left = (WIDTH - sprite.width) // 2
    top = HEIGHT - sprite.height
    base = Image.new("RGBA", (WIDTH, HEIGHT))

    opaque = [(x, y, *sprite.getpixel((x, y))[:3]) for y in range(sprite.height)
              for x in range(sprite.width) if sprite.getpixel((x, y))[3] >= 108]
    samples = Image.new("RGB", (len(opaque), 1))
    samples.putdata([(r, g, b) for _, _, r, g, b in opaque])
    indexed = samples.quantize(40, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    for (x, y, *_), color in zip(opaque, indexed.get_flattened_data(), strict=True):
        base.putpixel((left + x, top + y), (*color, 255))

    assert set(base.getchannel("A").tobytes()) == {0, 255}
    assert base.getbbox()[3] == HEIGHT
    # The opening remains clear across the last row, where the hero walks through.
    assert all(base.getpixel((x, HEIGHT - 2))[3] == 0 for x in range(20, 29))
    points = [[left + round((x - bounds[0]) * scale), top + round((y - bounds[1]) * scale), 4]
              for x, y in lamp_points]
    return base, points


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("renders", type=Path)
    parser.add_argument("output", type=Path)
    paths = parser.parse_args()
    paths.output.mkdir(parents=True, exist_ok=True)
    atlas = Image.new("RGBA", (1 + (WIDTH + 2) * len(LANTERNS), HEIGHT + 2))
    manifest = {"version": 2, "pieces": {}}
    for index, (culture, lamps) in enumerate(LANTERNS.items()):
        with Image.open(paths.renders / f"{culture}-gate-master.png") as source:
            sprite, lights = pack_gate(source.convert("RGBA"), lamps)
        x = 1 + index * (WIDTH + 2)
        atlas.alpha_composite(sprite, (x, 1))
        manifest["pieces"][culture] = {
            "x": x, "y": 1, "w": WIDTH, "h": HEIGHT, "feet": HEIGHT, "door": WIDTH // 2, "lights": lights,
        }

    atlas.save(paths.output / "field-gates.png")
    (paths.output / "field-gates.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
