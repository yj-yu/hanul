"""Draw original region-specific 1× room textiles, using the culture JSON palettes."""

import argparse
from collections import Counter
from hashlib import blake2s
import json
from math import cos, sin, tau
from pathlib import Path

from PIL import Image, ImageColor, ImageDraw, ImageFilter


ART = {
    # Long motif, round motif, 1 px border stitch
    "amanagi": ("fan", "tide", "skip"),
    "barga_clans": ("track", "flame", "cross"),
    "black_sails": ("tide", "hook", "saw"),
    "byeotnuri": ("sun", "reed", "dot"),
    "cheonwon": ("lattice", "knot", "key"),
    "dolme_deephold": ("ridge", "steps", "saw"),
    "dueok_fireisles": ("flame", "ridge", "key"),
    "eldmark": ("knot", "quilt", "cross"),
    "garam_thrones": ("reed", "lily", "dot"),
    "haein_tidecourt": ("fin", "tide", "key"),
    "hanmoe": ("pine", "ridge", "skip"),
    "hornwind": ("steps", "track", "saw"),
    "jargai": ("crosswind", "sun", "cross"),
    "karamsar": ("lattice", "sun", "key"),
    "mahadipa": ("lily", "fan", "dot"),
    "misttower": ("ridge", "fan", "skip"),
    "moraeiri_pack": ("quilt", "hook", "cross"),
    "seorihol": ("tide", "fin", "saw"),
    "solbaram_greatwood": ("pine", "fern", "skip"),
    "untamed": ("track", "fern", "saw"),
    "yeoubi_markets": ("hook", "quilt", "dot"),
}


def mix(a, b, amount):
    return tuple(round(x + (y - x) * amount) for x, y in zip(a, b, strict=True))


def dyes(palette):
    swatch = {key: ImageColor.getrgb(color) for key, color in palette.items()}
    neutral = (90, 79, 69)
    # Deep dyes with a charcoal weft. Trim never uses the bright banner colors.
    main = mix(mix(swatch["base"], swatch["dark"], .32), neutral, .34)
    outline = mix(main, swatch["dark"], .54)
    field_light = mix(main, mix(swatch["accent2"], neutral, .65), .25)
    secondary = mix(mix(swatch["accent2"], main, .63), (96, 82, 68), .17)
    piping = mix(mix(swatch["accent1"], main, .61), (132, 105, 78), .28)
    glint = mix(piping, (157, 135, 109), .27)
    return main, outline, field_light, secondary, piping, glint


def diamond(x, y, dx, dy):
    return [(x, y - dy), (x + dx, y), (x, y + dy), (x - dx, y)]


def motif(draw, name, x, y, a, b, rx=9, ry=6):
    def line(coords, color=a):
        draw.line([(round(x + tx * rx / 9), round(y + ty * ry / 6)) for tx, ty in coords], fill=color)

    def points(coords, color=b):
        draw.point([(round(x + tx * rx / 9), round(y + ty * ry / 6)) for tx, ty in coords], fill=color)

    if name == "ridge":
        line([(-9, 3), (-6, 0), (-3, 1), (0, -5), (4, 0), (6, -1), (9, 3)])
        line([(-7, 4), (-4, 2), (-1, 3), (2, -1), (7, 3)], b)
        points([(-5, -3), (4, -4), (7, -3)])
    elif name == "fan":
        draw.arc((x - rx, y - ry, x + rx, y + ry), 196, 344, fill=a)
        for tip in ((-7, -2), (-4, -5), (0, -6), (4, -5), (7, -2)):
            line([(0, 4), tip], b)
        points([(0, 5), (-2, 4), (2, 4)])
    elif name == "tide":
        for shift in (-2, 3):
            line([(-9, shift), (-6, shift), (-3, shift-2), (0, shift-2),
                  (3, shift+1), (6, shift+1), (9, shift-1)], a if shift < 0 else b)
        points([(-8, -5), (2, -5), (7, -4)])
    elif name == "track":
        line([(-9, -2), (-7, 0), (-9, 2)], b)
        line([(9, -2), (7, 0), (9, 2)], b)
        for step in (-4, 4):
            draw.polygon(diamond(x + round(step * rx / 9), y, 2, 2), outline=a)
        points([(0, -3), (0, 3), (-4, -4), (4, 4)])
    elif name == "flame":
        line([(-7, 5), (-8, 1), (-6, -2), (-4, 1), (-3, -3), (0, -6), (2, -2), (2, 0),
              (5, -2), (8, 2), (7, 5)])
        line([(-4, 4), (0, -1), (3, 4)], b)
        points([(-7, 5), (-4, 5), (0, 5), (4, 5), (7, 5)])
    elif name == "hook":
        line([(-9, -3), (-4, -3), (-2, -1), (-2, 2), (-5, 2), (-5, 0), (-4, 0)])
        line([(9, 3), (4, 3), (2, 1), (2, -2), (5, -2), (5, 0), (4, 0)], b)
        points([(0, -5), (0, 5)])
    elif name == "sun":
        draw.ellipse((x-rx//2, y-ry//2, x+rx//2, y+ry//2), outline=a)
        for angle in range(8):
            cos_a, sin_a = cos(angle*tau/8), sin(angle*tau/8)
            line([(cos_a*6, sin_a*4), (cos_a*9, sin_a*6)], b)
        points([(0, 0)])
    elif name == "reed":
        for stalk in (-5, 0, 5):
            line([(stalk, 5), (stalk+1, -4), (stalk+2, -5)], a)
            line([(stalk+1, 1), (stalk-2, -1)], b)
            line([(stalk+1, -2), (stalk+4, -3)], b)
    elif name == "lattice":
        for center in (-5, 5):
            line([(center-4, 0), (center, -5), (center+4, 0), (center, 5), (center-4, 0)])
            points([(center, 0), (center, -2), (center, 2)])
        line([(-2, 3), (0, 6), (2, 3)], b)
    elif name == "knot":
        line([(-7, 3), (-9, 0), (-5, -4), (-2, -4), (3, 3), (7, 3), (9, 0), (5, -4), (2, -4),
              (-3, 3), (-7, 3)])
        line([(-4, 1), (-6, -1), (-4, -2), (-2, 0), (1, 4), (4, 5), (7, 2)], b)
    elif name == "steps":
        line([(-9, 3), (-6, 3), (-6, 0), (-3, 0), (-3, -3), (3, -3), (3, 0), (6, 0), (6, 3), (9, 3)])
        line([(-7, 5), (-4, 5), (-4, 2), (0, 2), (0, -1)], b)
        line([(7, 5), (4, 5), (4, 2), (0, 2)], b)
    elif name == "quilt":
        draw.polygon(diamond(x, y, rx - 1, ry), outline=a)
        draw.polygon(diamond(x, y, max(rx // 3, 1), max(ry // 2, 1)), outline=b)
        points([(0, 0), (-8, -4), (8, -4), (-8, 4), (8, 4)])
    elif name == "lily":
        line([(-9, 1), (-6, 4), (-2, 4), (0, 6), (2, 4), (6, 4), (9, 1)])
        line([(-7, 1), (-5, -3), (-2, 0), (0, -5), (2, 0), (5, -3), (7, 1)], b)
        points([(0, 2), (-3, 1), (3, 1)])
    elif name == "fin":
        line([(-9, 3), (-5, 1), (-2, -4), (3, -1), (6, 2), (9, 3)])
        line([(-8, 4), (-2, 2), (3, 3), (7, 3)], b)
        points([(-8, -1), (-6, -3), (6, -4)])
    elif name == "pine":
        for offset, rise in ((-5, 0), (0, 2), (5, 0)):
            line([(offset-3, 2-rise), (offset, -3-rise), (offset+3, 2-rise)], a)
            line([(offset, 0-rise), (offset, 5-rise)], b)
    elif name == "crosswind":
        line([(-9, 2), (-6, 2), (-2, -3), (4, -3), (7, 1), (9, 1)])
        line([(-9, -1), (-6, -1), (-2, 4), (4, 4), (7, 0), (9, 0)], b)
    elif name == "fern":
        line([(-7, 4), (0, 0), (7, -4)])
        for dx, dy in ((-5, 3), (-2, 1), (1, -1), (4, -3)):
            line([(dx-1, dy-3), (dx, dy), (dx+3, dy+2)], b)
    else:
        raise ValueError(name)


def rug_outline(w, h, rounded):
    alpha = Image.new("L", (w, h))
    brush = ImageDraw.Draw(alpha)
    if rounded:
        brush.ellipse((0, 1, w-1, h-2), fill=255)
    else:
        brush.polygon([(4, 1), (w-5, 1), (w-3, 3), (w-3, h-4),
                       (w-5, h-2), (4, h-2), (2, h-4), (2, 3)], fill=255)
        for y in range(5, h-4, 2):
            brush.line(((0 if y % 4 == 1 else 1, y), (2, y)), fill=255)
            brush.line(((w-3, y), (w-1 if y % 4 == 1 else w-2, y)), fill=255)
    return alpha


def weave(name, shape, palette, kind, border, index):
    rounded = shape == "round"
    w, h = (56, 32) if rounded else (72, 40)
    background, outline, thread, secondary, piping, glint = dyes(palette)
    alpha = rug_outline(w, h, rounded)
    inner = alpha.filter(ImageFilter.MinFilter(3))
    core = alpha.filter(ImageFilter.MinFilter(5))
    art = Image.new("RGB", (w, h), background)
    colors = (mix(background, outline, .17), background, background, mix(background, thread, .25))
    seed = int.from_bytes(blake2s(f"{name}/{shape}".encode(), digest_size=4).digest(), "little")
    for y in range(h):
        for x in range(w):
            # Paired warp/weft dithering gives two subtle shades rather than white flecks.
            weave_index = ((x * 53) ^ (y * 197) ^ (x * y * 7) ^ seed) % 19
            dye = colors[0 if weave_index < 3 else 3 if weave_index > 15 else 1]
            if not inner.getpixel((x, y)):
                dye = outline
            elif not core.getpixel((x, y)):
                a = ((x if y < 4 or y > h-5 else y) + index) % 6
                stitched = {"skip": a < 3, "dot": a == 0, "cross": a in (1, 3),
                            "key": a in (0, 1, 2, 4), "saw": (a+y) % 3 != 1}[border]
                dye = piping if stitched else mix(background, outline, .27)
            art.putpixel((x, y), dye)
    draw = ImageDraw.Draw(art)
    tone = mix(piping, background, .24)
    bright = mix(glint, background, .39)
    subdued = mix(secondary, tone, .30)
    if rounded:
        draw.ellipse((5, 4, w-6, h-5), outline=mix(thread, tone, .57))
        draw.ellipse((8, 6, w-9, h-7), outline=mix(background, secondary, .75))
        motif(draw, kind, w//2, h//2, bright, tone, 13, 8)
        for x, y in ((10, h//2), (w-11, h//2), (w//2, 6), (w//2, h-7)):
            draw.polygon(diamond(x, y, 2, 1), fill=subdued)
    else:
        long_trim = mix(thread, tone, .56)
        draw.line((7, 5, w-8, 5), fill=long_trim)
        draw.line((7, h-6, w-8, h-6), fill=long_trim)
        if index % 3 == 0:
            for x in (11, 21, 31, 41, 51, 61):
                draw.point((x, 6), fill=subdued)
                draw.point((x, h-7), fill=subdued)
            motif(draw, kind, w//2, h//2, bright, tone, 14, 8)
            for x in (14, w-15):
                motif(draw, border_inset(border), x, h//2, tone, subdued, 6, 5)
        elif index % 3 == 1:
            for x in (14, 36, 58):
                motif(draw, kind, x, h//2, tone, bright if x == 36 else subdued)
            for x in (24, 48):
                draw.line((x, 10, x, h-11), fill=mix(background, secondary, .70))
        else:
            for dy in (-6, 6):
                motif(draw, kind, w//2, h//2+dy, tone, bright if dy < 0 else subdued, 18, 4)
            for x in (11, w-12):
                draw.polygon(diamond(x, h//2, 2, 4), outline=subdued)
    art.putalpha(alpha)
    clean = Image.new("RGBA", art.size)
    clean.alpha_composite(art)
    return clean


def border_inset(border):
    return {"skip": "track", "dot": "sun", "cross": "quilt", "key": "steps", "saw": "ridge"}[border]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cultures", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    cultures = {p.stem: json.loads(p.read_text(encoding="utf-8"))["palette"]
                for p in sorted(args.cultures.glob("*.json"))}
    assert set(ART) == set(cultures), (set(ART) - set(cultures), set(cultures) - set(ART))
    args.out.mkdir(parents=True, exist_ok=True)
    atlas = Image.new("RGBA", (408, 308))
    pieces, diagnostic = {}, {}
    for index, (name, palette) in enumerate(cultures.items()):
        origin_x, origin_y = (index % 3) * 136, (index // 3) * 44
        for shape, motif_name, dx in (("long", ART[name][0], 1), ("round", ART[name][1], 76)):
            textile = weave(name, shape, palette, motif_name, ART[name][2], index)
            assert textile.size == ((72, 40) if shape == "long" else (56, 32))
            assert set(textile.getchannel("A").tobytes()) == {0, 255}
            color_counts = Counter(pixel[:3] for pixel in textile.get_flattened_data() if pixel[3])
            assert len(color_counts) >= 6 and len([count for count in color_counts.values() if count >= 8]) >= 4
            assert all(max(rgb) < 180 for rgb in color_counts)
            y = origin_y + (40 - textile.height)//2 + 2
            x = origin_x + dx
            atlas.paste(textile, (x, y))
            key = f"{name}_ir_rug_{shape}"
            pieces[key] = {"x": x, "y": y, "w": textile.width, "h": textile.height, "feet": textile.height}
            diagnostic[key] = {"motif": motif_name, "colors": len(color_counts), "opaque_pixels": sum(color_counts.values())}
    assert len(pieces) == 42
    rects = list(pieces.values())
    for index, a in enumerate(rects):
        assert a["x"]+a["w"] <= atlas.width and a["y"]+a["h"] <= atlas.height
        for b in rects[index+1:]:
            assert a["x"]+a["w"] <= b["x"] or b["x"]+b["w"] <= a["x"] or a["y"]+a["h"] <= b["y"] or b["y"]+b["h"] <= a["y"]
    atlas.save(args.out / "regional-room-textiles.png")
    (args.out / "regional-room-textiles.json").write_text(json.dumps({"version": 2, "pieces": pieces}, indent=2) + "\n", encoding="utf-8")
    (args.out / "regional-room-textiles.png.import").write_text('[remap]\n\nimporter="keep"\n', encoding="ascii")
    (args.out / "textile-qa.json").write_text(json.dumps(diagnostic, indent=2) + "\n", encoding="utf-8")
    contact = Image.new("RGBA", atlas.size, "#4e4940")
    contact.alpha_composite(atlas)
    contact.save(args.out / "textile-contact-native.png")
    contact.resize((atlas.width*3, atlas.height*3), Image.Resampling.NEAREST).save(args.out / "textile-contact-3x.png")


if __name__ == "__main__":
    main()
