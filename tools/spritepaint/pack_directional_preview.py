"""Pack directional battle art into the renderer's 40 px cells."""

import argparse
from pathlib import Path
from statistics import median

from PIL import Image


VARIANTS = ((0, 0, 0), (8, 3, -6), (-6, 1, 10), (2, -6, 5))
UNITS = (
    ('hanmoe_infantry', 0, 0), ('hanmoe_archer', 8, 0),
    ('dolme_deephold_infantry', 0, 4), ('garam_thrones_spear', 8, 4),
)
COMMANDERS = (
    ('general_hanmoe', 0, 0), ('general_barga_clans', 8, 0),
    ('general_haein_tidecourt', 0, 4), ('general_moraeiri_pack', 8, 4),
)


def on_floor(image, offset=0, preserve_anchor=False):
    box = image.getchannel('A').getbbox()
    output = Image.new('RGBA', (40, 40))
    if preserve_anchor:
        output.paste(image, ((40 - image.width) // 2 + offset, 40 - box[3]))
    else:
        sprite = image.crop(box)
        output.paste(sprite, ((40 - sprite.width) // 2 + offset, 40 - sprite.height))
    return output


def alternate(image, shift):
    if not any(shift):
        return image
    modified = image.copy()
    px = modified.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = px[x, y]
            if a and max(r, g, b) - min(r, g, b) > 25 and max(r, g, b) < 206:
                values = tuple(max(0, min(255, value + delta)) for value, delta in zip((r, g, b), shift))
                px[x, y] = (*values, a)
    return modified


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('atlas', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--commanders', action='store_true')
    parser.add_argument('--work', action='store_true', help='Pack civilian work frames without hit and fall.')
    parser.add_argument('--units', nargs=4, metavar='UNIT', help='Four unit file stems in panel reading order.')
    parser.add_argument('--pair', nargs=2, metavar='UNIT', help='Two 8×4 panels in left-to-right order.')
    parser.add_argument('--single', metavar='UNIT', help='File stem of one isolated 8×4 panel.')
    args = parser.parse_args()
    if sum(bool(option) for option in (args.commanders, args.units, args.pair, args.single)) > 1:
        parser.error('Select at most one explicit layout.')
    with Image.open(args.atlas) as source:
        atlas = source.convert('RGBA')
    cols = 8 if args.single else 16
    rows = 4 if args.single or args.pair else 8
    width, height = atlas.width // cols, atlas.height // rows
    if atlas.size != (cols * width, rows * height) or (width, height) not in ((40, 40), (32, 40), (32, 32)):
        raise ValueError(f'Expected a {cols}×{rows} grid with 40×40, 32×40, or 32×32 px cells.')

    def tile(x, y):
        return atlas.crop((x * width, y * height, (x + 1) * width, (y + 1) * height))

    args.output.mkdir(parents=True, exist_ok=True)
    panels = COMMANDERS if args.commanders else UNITS
    if args.units:
        panels = [(unit, left, top) for unit, (_, left, top) in zip(args.units, UNITS, strict=True)]
    if args.pair:
        panels = [(unit, side * 8, 0) for side, unit in enumerate(args.pair)]
    if args.single:
        panels = [(args.single, 0, 0)]
    for unit, left, top in panels:
        for delta, facing in enumerate(('front', 'rear')):
            walk = [tile(left + i, top + delta) for i in range(8)]
            action = [tile(left + i, top + delta + 2) for i in range(8)]
            def fill_gap(row, min_height=1):
                intact = [i for i, image in enumerate(row)
                          if (box := image.getbbox()) is not None and box[3] - box[1] >= min_height]
                if not intact:
                    raise ValueError(f'{unit} / {facing}: missing motion')
                if len(intact) != len(row):
                    print(f'{unit} / {facing}: reused neighbors for {len(row) - len(intact)} incomplete poses')
                return [row[min(intact, key=lambda i: abs(i - k))] for k in range(len(row))]

            walk = fill_gap(walk)
            min_height = round(median(image.getbbox()[3] - image.getbbox()[1] for image in walk) * .55)
            action = fill_gap(action, min_height)
            rest = action[0]
            frames = [on_floor(frame, preserve_anchor=True) for frame in [rest, *walk, *action]]
            if not args.work:
                frames.extend((on_floor(rest, -1, True), on_floor(rest.rotate(-43, expand=True)),
                               on_floor(rest.transpose(Image.Transpose.ROTATE_270))))
            grid = Image.new('RGBA', (40 * len(frames), 40 * len(VARIANTS)))
            for look, shift in enumerate(VARIANTS):
                for i, frame in enumerate(frames):
                    grid.paste(alternate(frame, shift), (i * 40, look * 40))
            path = args.output / f'{unit}_{facing}.png'
            grid.save(path)
            path.with_suffix('.png.import').write_text('[remap]\n\nimporter="keep"\n', encoding='ascii')


if __name__ == '__main__':
    main()
