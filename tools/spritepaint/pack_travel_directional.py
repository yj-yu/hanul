"""Pack an idle and eight walk poses per direction for campaign travel."""

import argparse
from pathlib import Path

from PIL import Image

from pack_directional_preview import on_floor


def visible_pixels(pose):
    """Ignore RGB values hidden behind fully transparent pixels."""
    alpha = pose.getchannel('A').point(lambda a: 255 if a else 0)
    return Image.composite(pose, Image.new('RGBA', pose.size), alpha).tobytes()


def pack_travel(atlas, output, hero, panel=(0, 0), cell=None):
    left, top = panel
    cell = cell or (40 if atlas.size in ((320, 160), (640, 320)) else 32)
    if min(left, top) < 0 or (left + 8) * cell > atlas.width or (top + 4) * cell > atlas.height:
        raise ValueError(f'Expected eight columns and four rows of {cell}×{cell}px in the selected panel.')

    def frame(col, row):
        x, y = (left + col) * cell, (top + row) * cell
        return atlas.crop((x, y, x + cell, y + cell))

    # Validate both directions before replacing either existing sheet.
    sheets = {}
    for row, direction in enumerate(('front', 'rear')):
        walk = [frame(col, row) for col in range(8)]
        if any(p.getchannel('A').getbbox() is None for p in walk):
            raise ValueError(f'{hero} / {direction}: incomplete walk cycle')
        packed_walk = [on_floor(pose, preserve_anchor=True) for pose in walk]
        if len({visible_pixels(pose) for pose in packed_walk}) < 4:
            raise ValueError(f'{hero} / {direction}: incomplete walk cycle after floor alignment')
        idle = frame(0, row + 2)
        packed_idle = on_floor(idle, preserve_anchor=True) if idle.getchannel('A').getbbox() else packed_walk[0]
        sheet = Image.new('RGBA', (9 * 40, 40))
        for col, pose in enumerate([packed_idle, *packed_walk]):
            sheet.paste(pose, (col * 40, 0))
        sheets[direction] = sheet

    output.mkdir(parents=True, exist_ok=True)
    for direction, sheet in sheets.items():
        path = output / f'story_{hero}_{direction}.png'
        sheet.save(path)
        path.with_suffix('.png.import').write_text('[remap]\n\nimporter="keep"\n', encoding='ascii')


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
    pack_travel(atlas, args.output, args.hero, args.panel, args.cell)


if __name__ == '__main__':
    main()
