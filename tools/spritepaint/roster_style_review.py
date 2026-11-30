"""Create a battle-art review and audit coverage of the existing roster.

Run with Pillow from the repository root. Review sheets are deliberately
separate from the production 40 px, 11-frame battle atlases.
"""

import json
from collections import deque

from PIL import Image, ImageDraw, ImageFont

from barga_style import CELL, CORE, FLOOR, OUT, PORTRAITS, ROOT, TOOLS, armed, atlas, fit


def read_json(path):
    return json.loads(path.read_text(encoding='utf-8'))


def remove_white_matte(image):
    """Flood the neutral matte from transparent space while keeping enclosed highlights."""
    pixels = image.load()
    width, height = image.size
    seen = set()
    queue = deque([(0, 0)])
    while queue:
        x, y = queue.popleft()
        if (x, y) in seen or not (0 <= x < width and 0 <= y < height):
            continue
        seen.add((x, y))
        r, g, b, alpha = pixels[x, y]
        if alpha >= 128 and (min(r, g, b) < 222 or max(r, g, b) - min(r, g, b) > 20):
            continue
        pixels[x, y] = (0, 0, 0, 0)
        queue.extend(((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))
    return image


def source_cells(filename, columns, rows, clean_matte=False):
    image = Image.open(OUT / filename).convert('RGBA')
    width, height = image.width // columns, image.height // rows
    for y in range(rows):
        for x in range(columns):
            cell = image.crop((x * width, y * height, (x + 1) * width, (y + 1) * height))
            yield remove_white_matte(cell) if clean_matte else cell


def game_sheets(records):
    sprite_path = ROOT / 'client/assets/sprites'
    index = read_json(sprite_path / 'atlas.json')
    frame = index['frameSize']
    width = frame * len(index['frames'])
    for record in records:
        path = sprite_path / index['sheets'][record['id']]
        with Image.open(path) as sheet:
            if sheet.width != width or sheet.height != frame * 4:
                raise ValueError(f'Invalid combat atlas layout: {path}')


def main():
    records = sorted((read_json(p) for p in (CORE / 'units').glob('*.json')), key=lambda u: u['id'])
    game_sheets(records)
    by_name = {unit['id'].split('/')[-1]: unit for unit in records}
    barga = list(source_cells('barga-portrait-variants.png', 3, 2))
    wolves = list(source_cells('moraeiri-ai-study.png', 2, 1))
    coast = list(source_cells('haein-garam-ai-study.png', 2, 1))
    grid = list(source_cells('four-peoples-grid-ai-study.png', 2, 2, clean_matte=True))
    lineup = [
        ('barga', 'Barga', [barga[0], barga[3]], 0, ((39, 39), (41, 39)), ('barga_giants', 'barga_hurlers')),
        ('moraeiri', 'Moraeiri', wolves, 40, ((33, 41), (35, 40)), ('moraeiri_guides', 'moraeiri_chasers')),
        ('haein', 'Haein', [coast[0]], 39, ((34, 40),), ('haein_harpoon', 'haein_conch')),
        ('garam', 'Garam', [coast[1]], 42, ((33, 39),), ('garam_marshwardens', 'garam_darts')),
        ('dolme', 'Dolme', [grid[0]], 34, ((35, 41),), ('dolme_shieldwall', 'dolme_crossbow')),
        ('dueok', 'Dueok', [grid[1]], 43, ((36, 39),), ('dueok_clubs', 'dueok_slingers')),
        ('solbaram', 'Solbaram', [grid[2]], 41, ((33, 40),), ('solbaram_shadeblade', 'solbaram_longbow')),
        ('yeoubi', 'Yeoubi', [grid[3]], 39, ((32, 38),), ('yeoubi_shadows', 'yeoubi_illusionists')),
    ]

    label = ImageFont.truetype('arial.ttf', 13)
    title = ImageFont.truetype('arial.ttf', 22)
    board = Image.new('RGB', (1112, 710), '#1b222d')
    draw = ImageDraw.Draw(board)
    draw.text((20, 15), 'HEAVENSPIRE  /  PEOPLES & BATTLE ROLES', font=title, fill='#eee0cd')
    draw.text((22, 45), 'Portrait, standing figure and two weapon silhouettes for each people', font=label, fill='#c0c9d3')
    rows = []
    placement = {}
    for i, (species, name, sprites, height, anchors, roles) in enumerate(lineup):
        bodies = [fit(sprite, height) if height else sprite for sprite in sprites]
        row = [bodies[0]]
        for role in roles:
            placement[by_name[role]['id']] = {'row': len(rows), 'column': len(row), 'looks': len(bodies)}
            row += [armed(body, by_name[role], anchor) for body, anchor in zip(bodies, anchors)]
        for sprite in row:
            box = sprite.getchannel('A').getbbox()
            if box is None or box[0] == 0 or box[2] == CELL or box[3] != FLOOR:
                raise ValueError(f'Clipped sprite or displaced feet in {name}: {box}')
        rows.append(row + [Image.new('RGBA', (CELL, CELL))] * (5 - len(row)))
        left, top = 20 + i % 2 * 548, 74 + i // 2 * 156
        draw.rounded_rectangle((left, top, left + 526, top + 144), 9, fill='#273341')
        draw.text((left + 12, top + 8), name, font=label, fill='#e9dcc9')
        with Image.open(PORTRAITS / f'people_{species}_128.png') as portrait:
            board.paste(portrait.convert('RGB').resize((90, 90), Image.Resampling.LANCZOS), (left + 12, top + 31))
        draw.line((left + 119, top + 120, left + 505, top + 120), fill='#47586b')
        for col, sprite in enumerate((row[0], row[1], row[1 + len(bodies)])):
            enlarged = sprite.resize((112, 112), Image.Resampling.NEAREST)
            board.paste(enlarged, (left + 112 + col * 133, top + 14), enlarged)
        captions = ['Base', *(by_name[role]['names']['en'].removeprefix(name + ' ') for role in roles)]
        for col, caption in enumerate(captions):
            draw.text((left + 125 + col * 133, top + 125), caption, font=label, fill='#c0c9d3')

    atlas(rows, 'peoples-battle-idle-pilot.png')
    board.save(OUT / 'peoples-battle-review.png')
    listing = {
        'cellSize': CELL,
        'footRow': FLOOR - 1,
        'units': [{
            'id': unit['id'], 'names': unit['names'], 'role': unit['role'], 'culture': unit['culture'],
            'sprite': unit['sprite'], 'idleStudy': placement.get(unit['id']),
        } for unit in records],
    }
    (OUT / 'battle-roster-review.json').write_text(json.dumps(listing, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f'{len(records)} existing battle atlases checked; {len(placement)} portrait-based idle pilots built.')


if __name__ == '__main__':
    main()
