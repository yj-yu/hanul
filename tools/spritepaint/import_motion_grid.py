"""Cut a generated motion grid into native pixel cells and report unsafe crops."""

import argparse
import json
from pathlib import Path
from statistics import median

from PIL import Image


def isolate(tile, key):
    if key in ('magenta', 'cyan'):
        pixels = tile.tobytes()
        rgba = zip(pixels[0::4], pixels[1::4], pixels[2::4], pixels[3::4])
        if key == 'cyan':
            mask = bytes(0 if r < 85 and min(g, b) > 115 and min(g, b) - r > 60 and abs(g - b) < 43 else a
                         for r, g, b, a in rgba)
        else:
            mask = bytes(0 if min(r, b) >= 115 and min(r, b) - g >= 45 else a for r, g, b, a in rgba)
        alpha = Image.frombytes('L', tile.size, mask)
    else:
        alpha = tile.getchannel('A')
    tile.putalpha(alpha.point(lambda a: 255 if a >= 150 else 0))
    return tile


def grid_edges(alpha, count, vertical):
    """Move each divider to the closest clear gutter in its neighborhood."""
    area = alpha.getbbox()
    span = alpha.height if vertical else alpha.width
    if not area:
        return [span * i // count for i in range(count + 1)]
    strips = alpha if vertical else alpha.transpose(Image.Transpose.TRANSPOSE)
    values = strips.tobytes()
    gutters = [values[i:i + strips.width].count(255) for i in range(0, len(values), strips.width)]
    interval = span / count
    radius = max(1, round(interval * .27))
    edges = [0]
    for i in range(1, count):
        nominal = round(i * interval)
        options = range(max(edges[-1] + 1, nominal - radius), min(span, nominal + radius + 1))
        edges.append(min(options, key=lambda edge: (gutters[edge - 1] + gutters[edge], abs(edge - nominal))))
    return [*edges, span]


def normalize_group(frames, start, size, cell_height, output, counts, warnings):
    valid = [(tile, box) for _, _, tile, box, issue in frames if box and not issue]
    if not valid:
        counts['needs_review'] += len(frames)
        return
    walk_heights = [box[3] - box[1] for row, _, _, box, issue in frames if row == start and box and not issue]
    height = median(walk_heights or [box[3] - box[1] for _, box in valid])
    scale = min((cell_height - 5) / height,
                min(min((size - 2) / (box[2] - box[0]), (cell_height - 2) / (box[3] - box[1])) for _, box in valid))
    walking = {}
    for row, col, tile, box, issue in frames:
        if issue:
            counts['needs_review'] += 1
            continue
        cropped = tile.crop(box)
        reduced = cropped.resize(tuple(max(1, round(side * scale)) for side in cropped.size), Image.Resampling.LANCZOS)
        alpha = reduced.getchannel('A').point(lambda a: 255 if a >= 150 else 0)
        rgb = reduced.convert('RGB')
        rgb.paste('#1b1928', mask=alpha.point(lambda a: 255 - a))
        reduced = rgb.quantize(colors=24, dither=Image.Dither.NONE).convert('RGBA')
        reduced.putalpha(alpha)
        reduced = reduced.crop(alpha.getbbox())
        px = round((size - tile.width * scale) / 2 + box[0] * scale)
        px = min(max(px, 1), size - reduced.width - 1)
        cell = Image.new('RGBA', (size, cell_height))
        cell.paste(reduced, (px, cell_height - 2 - reduced.height))
        if row == start:
            # Check silhouettes after scale and anchoring, where pose repeats affect the game.
            silhouette = cell.getchannel('A').tobytes()
            if silhouette in walking:
                warnings.append({'row': row + 1, 'column': col + 1, 'issue': 'repeated_walk_silhouette',
                                 'matches_column': walking[silhouette] + 1})
                counts['needs_review'] += 1
            else:
                counts['ready'] += 1
                walking[silhouette] = col
        else:
            counts['ready'] += 1
        output.paste(cell, (col * size, row * cell_height))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--columns', type=int, required=True)
    parser.add_argument('--rows', type=int, required=True)
    parser.add_argument('--rows-per-unit', type=int, default=3)
    parser.add_argument('--columns-per-unit', type=int,
                        help='Normalize each horizontal unit panel separately. Defaults to the full grid width.')
    parser.add_argument('--cell', type=int, default=40)
    parser.add_argument('--height', type=int, help='Cell height for rectangular sprites; defaults to --cell.')
    parser.add_argument('--key', choices=('alpha', 'magenta', 'cyan'), default='alpha')
    args = parser.parse_args()
    cell_height = args.cell if args.height is None else args.height
    if min(args.columns, args.rows, args.rows_per_unit) < 1 or min(args.cell, cell_height) < 8:
        parser.error('Grid dimensions must be positive, and the cell at least 8px.')
    if args.rows % args.rows_per_unit:
        parser.error('Each character must occupy a complete block of rows.')
    columns_per_unit = args.columns if args.columns_per_unit is None else args.columns_per_unit
    if columns_per_unit < 1 or args.columns % columns_per_unit:
        parser.error('--columns-per-unit must divide the grid width into complete blocks.')

    with Image.open(args.source) as original:
        source = isolate(original.convert('RGBA'), args.key)
    cols, rows, size = args.columns, args.rows, args.cell
    output = Image.new('RGBA', (size * cols, cell_height * rows))
    warnings = []
    counts = {'ready': 0, 'needs_review': 0}
    source_alpha = source.getchannel('A')
    row_edges = grid_edges(source_alpha, rows, vertical=True)
    for start in range(0, rows, args.rows_per_unit):
        groups = [[] for _ in range(cols // columns_per_unit)]
        for row in range(start, start + args.rows_per_unit):
            y0, y1 = row_edges[row:row + 2]
            row_alpha = source_alpha.crop((0, y0, source.width, y1))
            col_edges = grid_edges(row_alpha, cols, vertical=False)
            for col in range(cols):
                x0, x1 = col_edges[col:col + 2]
                tile = source.crop((x0, y0, x1, y1))
                bounds = tile.getchannel('A').getbbox()
                issue = None
                if bounds is None:
                    issue = 'empty'
                elif tile.getchannel('A').histogram()[255] > tile.width * tile.height * .72:
                    issue = 'opaque_background_or_wrong_grid'
                elif bounds[0] <= 0 or bounds[1] <= 0 or bounds[2] >= tile.width or bounds[3] >= tile.height:
                    issue = 'foreground_touches_cell_edge'
                if issue:
                    warnings.append({'row': row + 1, 'column': col + 1, 'issue': issue})
                groups[col // columns_per_unit].append((row, col, tile, bounds, issue))

        for frames in groups:
            normalize_group(frames, start, size, cell_height, output, counts, warnings)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    output.save(args.output)
    args.output.with_suffix('.json').write_text(json.dumps({'cell': size, 'height': cell_height, 'columns': cols, 'rows': rows,
                                                            **counts, 'warnings': warnings}, indent=2) + '\n', encoding='utf-8')
    print(f"{counts['ready']} cells passed automatic checks, {counts['needs_review']} need review.")


if __name__ == '__main__':
    main()
