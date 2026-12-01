"""Pack selected cells from the accepted native 144-pose batch for SpriteGen."""

import argparse
import base64
import json
import zlib
from pathlib import Path

from PIL import Image

from barga_style import CORE


# Walk columns, then the ready / windup / strike / follow-through columns on the attack row.
APPROVED = (
    ('hanmoe_infantry', (0, 3, 6, 9), (0, 4, 6, 8)),
    ('hanmoe_archer', (0, 3, 6, 9), (0, 4, 6, 8)),
    ('dolme_shieldwall', (0, 3, 6, 9), (0, 3, 5, 7)),
    ('moraeiri_chasers', (0, 3, 6, 9), (0, 4, 6, 8)),
    ('barga_giants', (0, 3, 6, 9), (0, 3, 6, 8)),
    ('garam_marshwardens', (0, 3, 6, 9), (0, 2, 5, 9)),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('native_grid', type=Path)
    args = parser.parse_args()
    image = Image.open(args.native_grid).convert('RGBA')
    size = 32
    if image.size != (size * 12, size * 12):
        raise ValueError('Expected the native 12×12 battle study with 32px cells.')

    def tile(row, col, extent):
        x, y = col * size, row * size
        frame = image.crop((x, y, x + size, y + size))
        if not frame.getchannel('A').getbbox():
            raise ValueError(f'Missing accepted pose at row {row + 1}, column {col + 1}')
        full = Image.new('RGBA', (40, 40))
        frame = frame.resize((extent, extent), Image.Resampling.NEAREST)
        full.paste(frame, ((40 - extent) // 2, 40 - round(30 * extent / 32)))
        return full.tobytes()

    poses = {}
    for index, (unit, walk, attack) in enumerate(APPROVED):
        extent = 40 if unit == 'barga_giants' else 36
        frames = [tile(index * 2, col, extent) for col in walk]
        action = [tile(index * 2 + 1, col, extent) for col in attack]
        if len(set(frames)) < 3 or len(set(action[1:])) != 3:
            raise ValueError(f'{unit}: repeated action poses')
        ordered = [action[0], *frames, *action[1:]]
        poses[f'core:unit/{unit}'] = base64.b64encode(zlib.compress(b''.join(ordered), level=9)).decode('ascii')

    (CORE / 'sprites' / 'battle_poses.json').write_text(json.dumps(poses, indent=2) + '\n', encoding='utf-8', newline='\n')


if __name__ == '__main__':
    main()
