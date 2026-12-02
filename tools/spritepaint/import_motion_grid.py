"""Cut a generated motion grid into native pixel cells and report unsafe crops."""

import argparse
from collections import deque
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


def component_frames(source, y0, y1, cols, cell_size):
    """Require one intact, independently connected foreground actor per slot."""
    band = source.crop((0, y0, source.width, y1))
    width, height = band.size
    pending = bytearray(band.getchannel('A').tobytes())
    parts = {}
    specks = 0
    for index, active in enumerate(pending):
        if not active:
            continue
        queue = deque([index])
        pending[index] = 0
        pixels = []
        while queue:
            y, x = divmod(queue.popleft(), width)
            pixels.append((x, y))
            for yy in range(max(0, y - 1), min(height, y + 2)):
                for xx in range(max(0, x - 1), min(width, x + 2)):
                    neighbor = yy * width + xx
                    if pending[neighbor]:
                        pending[neighbor] = 0
                        queue.append(neighbor)
        x0, x1 = min(x for x, _ in pixels), max(x for x, _ in pixels) + 1
        top, bottom = min(y for _, y in pixels), max(y for _, y in pixels) + 1
        if x0 == 0 or x1 == width or top == 0 or bottom == height:
            return None, 'component_touches_source_or_row_edge', specks
        # Drop only isolated one- or two-pixel keying specks on oversampled
        # sheets. Any larger fragment may be equipment and is ambiguous.
        if len(pixels) <= 2 and width / cols >= 2 * cell_size:
            specks += 1
            continue
        floor = (top + bottom) // 2
        center = median(x for x, y in pixels if y >= floor)
        col = int(center * cols / width)
        if col in parts:
            return None, 'multiple_components_in_slot', specks
        if x1 - x0 > 2 * width / cols or (bottom - top) < height / 4:
            return None, 'component_size_ambiguous', specks
        tile = band.crop((x0, top, x1, bottom))
        alpha = Image.new('L', tile.size)
        for x, y in pixels:
            alpha.putpixel((x - x0, y - top), 255)
        tile.putalpha(alpha)
        parts[col] = (tile, (col + .5) * width / cols - x0, x0, x1)
    if len(parts) != cols:
        return None, 'component_count_mismatch', specks
    return [parts[col] for col in range(cols)], None, specks


def normalize_group(frames, start, size, cell_height, output, counts, warnings, anchors=None, *, rear_walk=False):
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
        if anchors is None:
            px = round((size - tile.width * scale) / 2 + box[0] * scale)
        else:
            px = round(size / 2 + (box[0] - anchors[(row, col)]) * scale)
        px = min(max(px, 1), size - reduced.width - 1)
        cell = Image.new('RGBA', (size, cell_height))
        cell.paste(reduced, (px, cell_height - 2 - reduced.height))
        if row == start or (rear_walk and row == start + 1):
            # Compare poses within each direction, not between front and rear walks.
            seen = walking.setdefault(row, {})
            silhouette = cell.getchannel('A').tobytes()
            if silhouette in seen:
                warnings.append({'row': row + 1, 'column': col + 1, 'issue': 'repeated_walk_silhouette',
                                 'matches_column': seen[silhouette] + 1})
                counts['needs_review'] += 1
            else:
                counts['ready'] += 1
                seen[silhouette] = col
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
    parser.add_argument('--recover-components', action='store_true',
                        help='Recover independently connected actors crossing rectangular cell dividers.')
    parser.add_argument('--source-order', choices=('walks-first', 'interleaved'), default='walks-first',
                        help='Use interleaved for front walk, front action, rear walk, rear action input rows.')
    args = parser.parse_args()
    cell_height = args.cell if args.height is None else args.height
    if min(args.columns, args.rows, args.rows_per_unit) < 1 or min(args.cell, cell_height) < 8:
        parser.error('Grid dimensions must be positive, and the cell at least 8px.')
    if args.rows % args.rows_per_unit:
        parser.error('Each character must occupy a complete block of rows.')
    if args.source_order == 'interleaved' and args.rows_per_unit != 4:
        parser.error('--source-order interleaved requires four rows per unit.')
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
    component_report = {'crossing_cells': [], 'rejected_rows': [], 'subpixel_specks': 0}
    anchors = {} if args.recover_components else None
    row_order = (0, 2, 1, 3) if args.source_order == 'interleaved' else range(args.rows_per_unit)
    for start in range(0, rows, args.rows_per_unit):
        groups = [[] for _ in range(cols // columns_per_unit)]
        for offset, source_offset in enumerate(row_order):
            row, source_row = start + offset, start + source_offset
            y0, y1 = row_edges[source_row:source_row + 2]
            if args.recover_components:
                parts, issue, specks = component_frames(source, y0, y1, cols, size)
                component_report['subpixel_specks'] += specks
                if issue:
                    counts['needs_review'] += cols
                    component_report['rejected_rows'].append({'row': row + 1, 'source_row': source_row + 1, 'issue': issue})
                    continue
                for col, (tile, anchor, left, right) in enumerate(parts):
                    if left < col * source.width / cols or right > (col + 1) * source.width / cols:
                        component_report['crossing_cells'].append({'row': row + 1, 'source_row': source_row + 1, 'column': col + 1})
                    anchors[(row, col)] = anchor
                    groups[col // columns_per_unit].append((row, col, tile, tile.getbbox(), None))
                continue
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
            normalize_group(frames, start, size, cell_height, output, counts, warnings, anchors,
                            rear_walk=args.rows_per_unit == 4)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    rejected = bool(component_report['rejected_rows'])
    if not rejected:
        output.save(args.output)
    report = {'cell': size, 'height': cell_height, 'columns': cols, 'rows': rows, **counts, 'warnings': warnings}
    if args.recover_components:
        report['component_recovery'] = component_report
    args.output.with_suffix('.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(f"{counts['ready']} cells passed automatic checks, {counts['needs_review']} need review.")
    if rejected:
        parser.exit(2, 'Component recovery rejected: see JSON report. No PNG was written.\n')


if __name__ == '__main__':
    main()
