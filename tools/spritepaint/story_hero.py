"""Build a portrait-derived travel sprite (idle + four steps) from an art recipe."""

import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[2]
FRAME = 40


def upper_body(portrait_path: Path, recipe: dict) -> Image.Image:
    portrait = Image.open(portrait_path).convert("RGBA")
    mask = Image.new("L", portrait.size)
    ImageDraw.Draw(mask).polygon([tuple(point) for point in recipe["silhouette"]], fill=255)
    portrait.putalpha(mask)
    small = portrait.crop(mask.getbbox()).resize(tuple(recipe["size"]), Image.Resampling.LANCZOS)
    # A curated ramp groups the portrait's fine texture into deliberate color clusters.
    palette = Image.new("P", (1, 1))
    colors = [bytes.fromhex(color.lstrip("#")) for color in recipe["palette"]]
    palette.putpalette(b"".join(colors + [colors[-1]] * (256 - len(colors))))
    pixel_art = small.convert("RGB").quantize(palette=palette, dither=Image.Dither.NONE).convert("RGBA")
    pixel_art.putalpha(small.getchannel("A").point(lambda value: 255 if value >= 145 else 0))
    for x, y, color in recipe.get("retouch", []):
        pixel_art.putpixel((x, y), tuple(bytes.fromhex(color.lstrip("#"))) + (255,))
    return pixel_art


def frame(upper: Image.Image, recipe: dict, stride: int, planted: bool) -> Image.Image:
    sprite = Image.new("RGBA", (FRAME, FRAME))
    draw = ImageDraw.Draw(sprite)
    outline, rear, trousers, boot, cuff, sash, hem = recipe["tailoring"]
    for x, step, shade in [(16, -stride, rear), (22, stride, trousers)]:
        knee = x + step // 2
        foot = x + step
        draw.line([(x, 27), (knee, 33), (foot, 38)], fill=outline, width=5)
        draw.line([(x, 27), (knee, 32), (foot, 35)], fill=shade, width=3)
        draw.line([(knee, 34), (foot, 37)], fill=boot, width=3)
        draw.line([(foot, 38), (foot + 2, 38)], fill=boot, width=2)
        draw.point((foot + 1, 37), fill=cuff)
    draw.polygon([(12, 25), (26, 25), (26, 31), (22, 32), (18, 30), (14, 33), (12, 31)],
                 fill=outline)
    draw.line([(14, 30), (17, 29), (19, 28)], fill=sash, width=2)
    draw.line([(21, 29), (24, 30)], fill=hem, width=2)
    x, y = recipe["anchor"]
    sprite.alpha_composite(upper, (x, y if planted else y - 1))
    return sprite


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("recipe", type=Path)
    args = parser.parse_args()
    recipe = json.loads(args.recipe.read_text(encoding="utf-8"))
    key = recipe["portrait"]
    upper = upper_body(ROOT / f"client/assets/portraits/hero_{key}_128.png", recipe)
    sheet = Image.new("RGBA", (FRAME * 5, FRAME))
    stride = recipe["stride"]
    for index, (step, planted) in enumerate([(0, True), (-stride, False), (0, True), (stride, False), (0, True)]):
        sheet.alpha_composite(frame(upper, recipe, step, planted), (index * FRAME, 0))
    sheet.save(ROOT / f"client/assets/sprites/units/story_{key}.png")


if __name__ == "__main__":
    main()
