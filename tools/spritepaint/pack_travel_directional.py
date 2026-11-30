"""Pack an idle and eight walk poses per direction for campaign travel."""

import argparse
from pathlib import Path

from PIL import Image

from pack_directional_preview import on_floor


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('atlas', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('hero', help='Culture and sex, e.g. haein_tidecourt_f')
    parser.add_argument('--panel', type=int, nargs=2, default=(0, 0))
    parser.add_argument('--cell', type=int, choices=(32, 40), help='Source cell size when the layout is custom.')
    args = parser.parse_args()
    with Image.open(args.atlas) as source:
        atlas = source.convert('RGBA')
    left, top = args.panel
    cell = args.cell or (40 if atlas.size in ((320, 160), (640, 320)) else 32)
    if min(left, top) < 0 or (left + 8) * cell > atlas.width or (top + 4) * cell > atlas.height:
        raise ValueError(f'Expected eight columns and four rows of {cell}×{cell}px in the selected panel.')

    def frame(col, row):
        x, y = (left + col) * cell, (top + row) * cell
        return atlas.crop((x, y, x + cell, y + cell))

    args.output.mkdir(parents=True, exist_ok=True)
    for row, direction in enumerate(('front', 'rear')):
        walk = [frame(col, row) for col in range(8)]
        if any(p.getbbox() is None for p in walk) or len({p.tobytes() for p in walk}) < 4:
            raise ValueError(f'{args.hero} / {direction}: incomplete walk cycle')
        idle = frame(0, row + 2)
        sheet = Image.new('RGBA', (9 * 40, 40))
        for col, pose in enumerate([idle if idle.getbbox() else walk[0], *walk]):
            sheet.paste(on_floor(pose, preserve_anchor=True), (col * 40, 0))
        path = args.output / f'story_{args.hero}_{direction}.png'
        sheet.save(path)
        path.with_suffix('.png.import').write_text('[remap]\n\nimporter="keep"\n', encoding='ascii')


if __name__ == '__main__':
    main()
