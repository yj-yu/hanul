"""Build the portrait-matched Barga idle art pilot with Pillow.

Run from the repository root with `python tools/spritepaint/barga_style.py`.
The review atlases use 56x56 cells, a centered body, and foot row 52.
"""

import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / 'hanul-tools'
OUT = TOOLS / 'hanmoe-style-motion'
PORTRAITS = ROOT / 'client/assets/portraits'
CORE = ROOT / 'content/core'
CELL = 56
FLOOR = 53  # Exclusive bottom edge.
PALETTE = json.loads((CORE / 'cultures/barga_clans.json').read_text(encoding='utf-8'))['palette']


def fit(frame, height):
    alpha = frame.getchannel('A').point(lambda value: 255 if value >= 128 else 0)
    frame.putalpha(alpha)
    frame = frame.crop(alpha.getbbox())
    size = (round(frame.width * height / frame.height), height)
    reduced = frame.resize(size, Image.Resampling.LANCZOS)
    alpha = reduced.getchannel('A').point(lambda value: 255 if value >= 128 else 0)
    rgb = reduced.convert('RGB').quantize(colors=32, dither=Image.Dither.NONE).convert('RGBA')
    rgb.putalpha(alpha)
    cropped = rgb.crop(alpha.getbbox())
    result = Image.new('RGBA', (CELL, CELL))
    result.alpha_composite(cropped, ((CELL - cropped.width) // 2, FLOOR - cropped.height))
    return result


def outfit(body, material):
    # The coat is separated by position and hue. Hair, fur highlights, skin and boots keep their pixels.
    dyed = body.copy()
    for y in range(20, 43):
        for x in range(14, 42):
            r, g, b, a = body.getpixel((x, y))
            if not a or min(r, g, b) < 44 or max(r, g, b) > 165:
                continue
            blue_cloth = b > r + 9 and b >= g
            brown_hide = r > g + 9 and g > b + 5 and 17 <= x <= 38 and y <= 34
            if blue_cloth or brown_hide:
                shade = min(3, max(0, (round(.25 * r + .55 * g + .2 * b) - 48) // 24))
                dyed.putpixel((x, y), (*material[shade], 255))
    return dyed


def read_part(name):
    lines = (CORE / 'sprites/parts' / f'{name}.txt').read_text(encoding='utf-8').splitlines()
    colors = {'k': '#1b1923', 'W': '#594333', 'w': '#9c7752', 'M': '#5c6674', 'm': '#9ba8ae',
              'l': '#ded9bf', 'c': '#b99763', 'C': '#705369', 'h': '#aca39b', 'H': '#6e666e'}
    rows = [line for line in lines if line and line[0] not in '#@']
    part = Image.new('RGBA', (max(map(len, rows)), len(rows)))
    draw = ImageDraw.Draw(part)
    for y, row in enumerate(rows):
        for x, pixel in enumerate(row):
            if pixel != '.':
                draw.point((x, y), fill=colors[pixel])
    offset = next(line for line in lines if line.startswith('@offset '))
    return part, tuple(map(int, offset.split()[1].split(',')))


def armed(body, unit, anchor):
    kit = unit['sprite']
    weapon = kit['weapon']
    part, (offset_x, offset_y) = read_part(weapon)
    # Rest poses for the visual comparison. The game uses separate animation anchors.
    if weapon == 'great_club' and 'giant' in unit.get('tags', []):
        part = part.crop(part.getbbox()).resize((15, 24), Image.Resampling.NEAREST)
        origin = (anchor[0] - 4, anchor[1] - 21)
    elif weapon == 'boulder':
        part = part.crop(part.getbbox()).resize((15, 12), Image.Resampling.NEAREST)
        origin = (anchor[0] - 3, anchor[1] - 8)
    else:
        origin = (anchor[0] + offset_x - 23, anchor[1] + offset_y - 25)
    result = body.copy()
    result.alpha_composite(part, origin)
    # Restore the fingers on the inside of the grip.
    grip = (anchor[0] - 1, anchor[1] - 1, anchor[0] + 3, anchor[1] + 2)
    result.alpha_composite(body.crop(grip), grip[:2])
    if 'shield' in kit:
        shield, _ = read_part(kit['shield'])
        shield = shield.crop(shield.getbbox())
        result.alpha_composite(shield, (CELL - anchor[0] - shield.width // 2, anchor[1] - shield.height // 2))
    return result


def atlas(rows, name):
    result = Image.new('RGBA', (CELL * len(rows[0]), CELL * len(rows)))
    for y, row in enumerate(rows):
        for x, sprite in enumerate(row):
            result.alpha_composite(sprite, (CELL * x, CELL * y))
    result.save(OUT / name)


def review(rows, humans, name, titles):
    panel = 178
    size = panel * 4 + 42
    board = Image.new('RGB', (size, 484), '#1b222d')
    draw = ImageDraw.Draw(board)
    title = ImageFont.truetype('arial.ttf', 21)
    label = ImageFont.truetype('arial.ttf', 12)
    draw.text((20, 13), 'HEAVENSPIRE  /  ' + name, font=title, fill='#f0e3cd')
    for col, caption in enumerate(titles):
        draw.text((20 + panel * col, 51), caption, font=label, fill='#cbd6df')
    for y, row in enumerate(rows):
        top = 68 + y * 157
        # Every sprite, including the Hanmoe yardstick, is drawn at the same zoom and floor.
        for x, sprite in enumerate([humans[y], *row]):
            left = 20 + panel * x
            draw.rounded_rectangle((left, top, left + 161, top + 139), 8, fill='#273341')
            draw.line((left + 6, top + 125, left + 155, top + 125), fill='#465665')
            enlarged = sprite.resize((112, 112), Image.Resampling.NEAREST)
            board.paste(enlarged, (left + 24, top + 19), enlarged)
    for index, filename in enumerate(('people_barga_128.png', 'barga_clans_general_128.png')):
        portrait = Image.open(PORTRAITS / filename).convert('RGB').resize((68, 68), Image.Resampling.LANCZOS)
        board.paste(portrait, (20 + index * 265, 392))
        captions = ('Portrait / Barga people', 'Portrait / Snow Clan general')
        draw.text((98 + index * 265, 415), captions[index], font=label, fill='#cbd6df')
    return board


def main():
    source = Image.open(OUT / 'barga-giant-ai-study.png').convert('RGBA')
    heroes = Image.open(TOOLS / 'retrodiffusion-hanul-40px-variants.png').convert('RGBA')
    bodies = [fit(source.crop((i * 64, 0, (i + 1) * 64, 72)), height) for i, height in enumerate((46, 48))]
    humans = [fit(heroes.crop((0, i * 40, 40, (i + 1) * 40)), 38) for i in range(2)]
    hide = ((62, 47, 48), (87, 62, 52), (120, 86, 61), (155, 116, 79))
    officer = ((49, 42, 65), (76, 60, 88), (111, 83, 111), (150, 109, 118))
    dressed = [[body, outfit(body, hide), outfit(body, officer)] for body in bodies]
    for row in dressed:
        body = row[2]
        gold = PALETTE['accent2']
        draw = ImageDraw.Draw(body)
        draw.line((27, 30, 29, 30), fill='#8b6246')
        draw.point((28, 30), fill=gold)
    atlas(dressed, 'barga-portrait-variants.png')
    review(dressed, humans, 'Barga portrait variants', ('Hanmoe / scale', 'Glacier fur', 'Tundra hide', 'Clan chief')).save(OUT / 'barga-portrait-variants-review.png')

    unit_records = [json.loads((CORE / 'units' / f'{name}.json').read_text(encoding='utf-8'))
                    for name in ('barga_giants', 'barga_hurlers')]
    units = [
        [body, *(armed(body, unit, anchor) for unit in unit_records)]
        for body, anchor in zip(bodies, ((39, 39), (41, 39)))
    ]
    atlas(units, 'barga-unit-idles.png')
    review(units, humans, 'Barga combat silhouettes', ('Hanmoe / scale', 'Unarmed', 'Log club infantry', 'Rock-hurlers')).save(OUT / 'barga-unit-idles-review.png')


if __name__ == '__main__':
    main()
