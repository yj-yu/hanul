"""Validate the battle frames and put the whole roster into a single pixel grid."""

import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('atlas', type=Path, help='SpriteGen output directory')
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    index = json.loads((args.atlas / 'atlas.json').read_text(encoding='utf-8'))
    units = [(key, file) for key, file in index['sheets'].items() if key.startswith('core:unit/')]
    size, frames, looks = index['frameSize'], index['frames'], 4
    order = ('idle', 'walk0', 'walk1', 'walk2', 'walk3', 'attack0', 'attack1', 'attack2', 'hit', 'fall', 'dead')
    columns = [frames.index(frame) for frame in order]
    grid = Image.new('RGBA', (size * len(frames) * looks, size * len(units)))
    args.output.mkdir(parents=True, exist_ok=True)
    rows = {}

    for row, (unit, filename) in enumerate(units):
        with Image.open(args.atlas / filename) as sprite:
            if sprite.size != (size * len(frames), size * looks):
                raise ValueError(f'{unit}: unexpected dimensions {sprite.size}')
            for look in range(looks):
                cells = [sprite.crop((f * size, look * size, (f + 1) * size, (look + 1) * size)) for f in columns]
                if any(not cell.getchannel('A').getbbox() for cell in cells):
                    raise ValueError(f'{unit}, look {look}: empty frame')
                if len({cell.tobytes() for cell in cells[1:5]}) < 3 or len({cell.tobytes() for cell in cells[5:8]}) != 3:
                    raise ValueError(f'{unit}, look {look}: repeated walk or attack pose')
                for column, cell in enumerate(cells):
                    grid.paste(cell, ((look * len(frames) + column) * size, row * size))
        rows[unit] = row

    grid.save(args.output / 'heavenspire-battle-grid.png')
    (args.output / 'heavenspire-battle-grid.json').write_text(json.dumps({
        'cellSize': size, 'looks': looks, 'framesPerLook': order, 'rows': rows,
    }, indent=2) + '\n', encoding='utf-8')
    save_roster_preview(grid, rows, size, args.output)
    print(f'{len(rows)} units, {len(rows) * looks * len(order)} validated frames.')


def save_roster_preview(grid, rows, size, output):
    columns, panel_width, panel_height = 12, 126, 90
    board = Image.new('RGB', (columns * panel_width + 24, 54 + ((len(rows) + columns - 1) // columns) * panel_height), '#1b222d')
    draw = ImageDraw.Draw(board)
    label = ImageFont.truetype('arial.ttf', 10)
    title = ImageFont.truetype('arial.ttf', 20)
    draw.text((14, 14), f'HEAVENSPIRE  /  {len(rows)} BATTLE UNITS', font=title, fill='#efe2cc')
    for unit, row in rows.items():
        left, top = 12 + row % columns * panel_width, 47 + row // columns * panel_height
        draw.rounded_rectangle((left, top, left + panel_width - 5, top + panel_height - 5), 5, fill='#293645')
        for look, x in enumerate((12, 64)):
            column = look * 11 * size
            cell = grid.crop((column, row * size, column + size, (row + 1) * size))
            board.paste(cell, (left + x, top + 19), cell)
        name = unit.split('/', 1)[1].split('_')
        line = ' '.join(name[:-1])
        draw.text((left + 7, top + 61), line, font=label, fill='#d2ddec')
        draw.text((left + 7, top + 72), name[-1], font=label, fill='#d2ddec')
    board.save(output / 'heavenspire-battle-roster.png')


if __name__ == '__main__':
    main()
