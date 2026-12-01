"""Pack the approved character sprites into SpriteGen's lossless RGBA source format."""

import base64
import json

from PIL import Image

from barga_style import CORE
from roster_style_review import source_cells


def pack(sprite, height, hand):
    sprite = sprite.convert('RGBA')
    sprite.putalpha(sprite.getchannel('A').point(lambda a: 255 if a >= 128 else 0))
    bounds = sprite.getbbox()
    if bounds is None:
        raise ValueError('Empty battle base')
    sprite = sprite.crop(bounds)
    width = round(sprite.width * height / sprite.height)
    sprite = sprite.resize((width, height), Image.Resampling.LANCZOS)
    alpha = sprite.getchannel('A').point(lambda a: 255 if a >= 128 else 0)
    # Shared selective ink and small, hard colour clusters at the target resolution.
    rgb = sprite.convert('RGB')
    rgb.paste('#191827', mask=alpha.point(lambda a: 255 - a))
    sprite = rgb.quantize(colors=28, dither=Image.Dither.NONE).convert('RGBA')
    sprite.putalpha(alpha)
    for y in range(height):
        for x in range(width):
            r, g, b, a = sprite.getpixel((x, y))
            if a and max(r, g, b) < 48 and (x == 0 or y == 0 or x == width - 1 or y == height - 1 or
                                            not all(alpha.getpixel(p) for p in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))):
                sprite.putpixel((x, y), ((2 * r + 23) // 3, (2 * g + 22) // 3, (2 * b + 44) // 3, a))
    return {
        'width': width, 'height': height,
        'handX': round((width - 1) * hand[0]), 'handY': round((height - 1) * hand[1]),
        'pixels': base64.b64encode(sprite.tobytes()).decode('ascii'),
    }


def main():
    uniforms = list(source_cells('hanmoe-battle-uniforms-original.png', 2, 2))
    giant = list(source_cells('barga-giant-ai-study.png', 2, 1))
    wolf = list(source_cells('moraeiri-ai-study.png', 2, 1))
    coast = list(source_cells('haein-garam-ai-study.png', 2, 1))
    grid = list(source_cells('four-peoples-grid-ai-study.png', 2, 2, clean_matte=True))
    bases = {
        'human_heavy': [(figure, 33, (.89, .66)) for figure in uniforms[:2]],
        'human_light': [(figure, 32, (.89, .66)) for figure in uniforms[2:]],
        'giant_hide': [(figure, 36, (.87, .66)) for figure in giant],
        'sand_wrap': [(wolf[0], 32, (.84, .65)), (mirror(wolf[1]), 32, (.78, .65))],
        'scale_skin': [(coast[0], 32, (.83, .64))],
        'reed_wrap': [(mirror(coast[1]), 33, (.58, .66))],
        'stone_mail': [(mirror(grid[0]), 27, (.84, .66))],
        'dueok': [(mirror(grid[1]), 34, (.83, .64))],
        'bark_cloak': [(grid[2], 34, (.81, .65))],
        'fox_robe': [(grid[3], 31, (.69, .65))],
    }
    destination = CORE / 'sprites' / 'battle_bases.json'
    destination.write_text(json.dumps({k: [pack(*figure) for figure in figures] for k, figures in bases.items()},
                                      indent=2) + '\n', encoding='utf-8', newline='\n')


def mirror(sprite):
    return sprite.transpose(Image.Transpose.FLIP_LEFT_RIGHT)


if __name__ == '__main__':
    main()
