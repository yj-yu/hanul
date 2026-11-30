"""Pack an 8 by 6 character roster into pixel-aligned front and rear sheets."""

import argparse
from pathlib import Path

from PIL import Image

from import_motion_grid import grid_edges, isolate


COLUMNS, ROWS = 8, 6


def read_figures(path):
    with Image.open(path) as source:
        image = isolate(source.convert('RGBA'), 'magenta')
    alpha = image.getchannel('A')
    ys = grid_edges(alpha, ROWS, vertical=True)
    figures = []
    for row, (top, bottom) in enumerate(zip(ys, ys[1:])):
        xs = grid_edges(alpha.crop((0, top, image.width, bottom)), COLUMNS, vertical=False)
        for col, (left, right) in enumerate(zip(xs, xs[1:])):
            tile = image.crop((left, top, right, bottom))
            mask = tile.getchannel('A')
            bounds = mask.getbbox()
            if bounds is None or mask.histogram()[255] > tile.width * tile.height * .70:
                raise ValueError(f'{path.name}: row {row + 1}, column {col + 1} needs inspection')
            if any(start == end for start, end in zip(bounds, (0, 0, tile.width, tile.height))):
                print(f'{path.name}: inspect cell edge at row {row + 1}, column {col + 1}')
            figures.append(tile.crop(bounds))
    return figures


def pixel_figure(figure, factor):
    size = tuple(max(1, round(side * factor)) for side in figure.size)
    reduced = figure.resize(size, Image.Resampling.LANCZOS)
    alpha = reduced.getchannel('A').point(lambda value: 255 if value >= 150 else 0)
    rgb = reduced.convert('RGB')
    rgb.paste('#1b1928', mask=alpha.point(lambda a: 255 - a))
    sprite = rgb.quantize(colors=24, dither=Image.Dither.NONE).convert('RGBA')
    sprite.putalpha(alpha)
    return sprite.crop(alpha.getbbox())


def render(sheets, cell):
    output = [Image.new('RGBA', (COLUMNS * cell, ROWS * cell)) for _ in sheets]
    for index, views in enumerate(zip(*sheets, strict=True)):
        col, row = index % COLUMNS, index // COLUMNS
        reference_height = 36 if row == 3 and col < 2 else 29 if row == 3 and col < 4 else 32
        height = round(reference_height * cell / 40)
        for i, figure in enumerate(views):
            # Front and rear share the same target body height and ground line.
            factor = min(height / figure.height, (cell - 2) / figure.width)
            sprite = pixel_figure(figure, factor)
            output[i].paste(sprite, (col * cell + (cell - sprite.width) // 2, (row + 1) * cell - sprite.height))
    return output


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('front', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--rear', type=Path)
    parser.add_argument('--cell', type=int, choices=(24, 32, 40), default=40)
    args = parser.parse_args()
    views = [('front', read_figures(args.front))]
    if args.rear:
        views.append(('rear', read_figures(args.rear)))
    args.output.mkdir(parents=True, exist_ok=True)
    for (name, figures), atlas in zip(views, render([figures for _, figures in views], args.cell), strict=True):
        atlas.save(args.output / f'heavenspire-48-{name}-{args.cell}px.png')
        print(f'{name}: {len(figures)} cells at {args.cell}×{args.cell}px')


if __name__ == '__main__':
    main()
