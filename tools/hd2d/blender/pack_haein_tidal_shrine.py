"""Pack the original Tide Court altar render into an authored flat-view sprite."""

import argparse
import json
from pathlib import Path

from PIL import Image


STEM = "haein-tidal-shrine"
STELE = "haein-tidal-stele"
ALTAR_CELL = (34, 22)
STELE_CELL = (17, 25)
PALETTE = (
    (36, 48, 49), (53, 66, 66), (76, 89, 87), (103, 123, 117), (135, 150, 137),
    (34, 66, 59), (48, 89, 77), (64, 107, 95), (85, 126, 116), (102, 139, 146),
    (82, 69, 45), (130, 104, 63), (170, 142, 87), (211, 172, 113), (234, 195, 125),
    (155, 163, 144), (194, 199, 176), (219, 224, 200),
)


def sprite_from(path, size):
    with Image.open(path) as source:
        image = source.convert("RGBA")
    bbox = image.getchannel("A").point(lambda value: 255 if value >= 120 else 0).getbbox()
    cropped = image.crop(bbox)
    scale = min((size[0] - 1) / cropped.width, size[1] / cropped.height)
    resized = cropped.resize((round(cropped.width * scale), round(cropped.height * scale)), Image.Resampling.BOX)
    sprite = Image.new("RGBA", size)
    left, top = (size[0] - resized.width) // 2, size[1] - resized.height
    for y in range(resized.height):
        for x in range(resized.width):
            r, g, b, alpha = resized.getpixel((x, y))
            if alpha >= 115:
                tone = min(PALETTE, key=lambda c: 2 * (r - c[0]) ** 2 + 3 * (g - c[1]) ** 2 + (b - c[2]) ** 2)
                sprite.putpixel((x + left, top + y), (*tone, 255))
    assert sprite.getbbox()[3] == size[1]
    assert set(sprite.getchannel("A").tobytes()) == {0, 255}

    return sprite


def pack(output):
    altar = sprite_from(output / f"{STEM}-flat-render.png", ALTAR_CELL)
    stele = sprite_from(output / f"{STELE}-flat-render.png", STELE_CELL)
    offset = ALTAR_CELL[0] + 1
    atlas = Image.new("RGBA", (offset + STELE_CELL[0], max(ALTAR_CELL[1], STELE_CELL[1])))
    atlas.alpha_composite(altar)
    atlas.alpha_composite(stele, (offset, 0))

    # Mark the center of each warm paper pane for the standard flat-view light renderer.
    lights = []
    for left, right in ((2, 12), (22, 32)):
        panes = [(x, y) for y in range(4, 16) for x in range(left, right)
                 if (tone := altar.getpixel((x, y)))[3] and tone[0] >= 170 and tone[0] - tone[2] >= 70]
        assert panes, f"Lantern in columns {left}–{right} lost its paper pane"
        lights.append([round(sum(x for x, _ in panes) / len(panes)),
                       round(sum(y for _, y in panes) / len(panes)), 2])

    atlas.save(output / f"{STEM}.png")
    meta = {"version": 2, "pieces": {
        "f_altar": {"x": 0, "y": 0, "w": ALTAR_CELL[0], "h": ALTAR_CELL[1], "feet": ALTAR_CELL[1], "lights": lights},
        "f_idol": {"x": offset, "y": 0, "w": STELE_CELL[0], "h": STELE_CELL[1], "feet": STELE_CELL[1]},
    }}
    (output / f"{STEM}.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="ascii")
    for filename in (f"{STEM}.png", f"{STEM}.glb", f"{STELE}.glb"):
        (output / f"{filename}.import").write_text('[remap]\n\nimporter="keep"\n', encoding="ascii")
    preview = Image.new("RGBA", (344, 172), "#334143")
    preview.alpha_composite(atlas.resize((atlas.width * 6, atlas.height * 6), Image.Resampling.NEAREST), (16, 11))
    preview.save(output / f"{STEM}-pixel-preview.png")
    print(f"Atlas {atlas.size}; altar {altar.getbbox()}, lights {lights}; stele {stele.getbbox()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    pack(parser.parse_args().output.resolve())
