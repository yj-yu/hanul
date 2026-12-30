"""Check the raw PixelCore/Blender assets used in exported games. Requires Pillow."""

import argparse
from hashlib import sha256
import json
from math import isfinite
from pathlib import Path
from struct import iter_unpack, unpack_from

from PIL import Image


DEFAULT = Path(__file__).resolve().parents[3] / 'client/assets/hd2d/journey'
TILES = {'meadow': (256, 256), 'reed_rows': (192, 96)}
# UV.x separates the pigments of one surface. Crossing bands within a triangle
# would slide the winter branch mask across the flowers as the camera turns.
BANDS = {
    'river-plum': {1, 10, 40, 55},
    'bank-plum': {10, 40, 55},
    'road-plum': {10, 40, 55},
    'pass-pine': {1, 10, 32},
    'sword-grass': {32, 70},
    'bramble': {32, 70},
    'way-lantern': {10, 72, 87},
}


def check_file(path):
    data = path.read_bytes()
    print(sha256(data).hexdigest(), path.name)
    assert path.with_name(path.name + '.import').read_text().strip() == '[remap]\n\nimporter="keep"', path
    return data


def check_tiles(folder):
    path = folder / 'dawn_pass.png'
    check_file(path)
    with Image.open(path) as image:
        assert image.mode == 'RGBA' and image.size == (896, 896), path
        previous = 1
        for y in range(0, image.height, 224):
            alpha = image.crop((0, y, 896, y + 224)).getchannel('A')
            bins = alpha.histogram()
            assert not sum(bins[1:255]), 'The sky must have a hard cutout'
            coverage = bins[255] / (896 * 224)
            assert .25 < coverage < previous, f'Check ridge order at {y}'
            assert alpha.getbbox()[::2] == (0, 896), f'Short ridge at {y}'
            previous = coverage
    path = folder / 'waybook.png'
    check_file(path)
    with Image.open(path) as page:
        assert page.mode == 'RGBA' and page.size == (192, 96)
        for y in (1, 25, 49):
            band = page.crop((1, y, 151, y + 22))
            assert band.getbbox() == (0, 0, 150, 22)
            assert band.getpixel((70, 11))[3] == 255 and not band.getpixel((0, 0))[3]
        emblems = set()
        for x in range(1, 177, 16):
            mark = page.crop((x, 74, x + 14, 88))
            assert mark.getchannel('A').histogram()[255] > 30
            emblems.add(mark.tobytes())
        assert len(emblems) == 11, 'Every menu entry needs its own mark'
    for name, size in TILES.items():
        path = folder / f'{name}.png'
        check_file(path)
        with Image.open(path) as tile:
            assert tile.size == size and len(tile.getcolors(65536)) > 4, path
            assert tile.mode == 'RGB' or tile.getchannel('A').getextrema() == (255, 255), path
            # A wrap may cross a straw tie. It must be no harsher than a tie inside the tile.
            for across, (width, height) in enumerate([size, size[::-1]]):
                def px(u, v):
                    return tile.getpixel((v, u) if across else (u, v))
                differences = [sum(abs(a - b) for v in range(height)
                                   for a, b in zip(px(x, v), px((x + 1) % width, v))) for x in range(width)]
                assert differences[-1] <= max(differences[:-1]) * 1.1, f'Visible seam in {name}'


def check_mesh(path, expected):
    data = check_file(path)
    magic, version, length, size, kind = unpack_from('<4sIII4s', data)
    assert (magic, version, length, kind) == (b'glTF', 2, len(data), b'JSON'), path
    doc = json.loads(data[20:20+size])
    length, kind = unpack_from('<I4s', data, 20 + size)
    assert kind == b'BIN\0' and 28 + size + length == len(data)
    assert len(doc['buffers']) == 1 and 'uri' not in doc['buffers'][0] and not doc.get('images')
    mesh, = doc['meshes']
    prim, = mesh['primitives']
    assert prim.get('mode', 4) == 4

    def read(index, components):
        acc = doc['accessors'][index]
        view = doc['bufferViews'][acc['bufferView']]
        fmt = {5121: 'B', 5123: 'H', 5125: 'I', 5126: 'f'}[acc['componentType']]
        assert acc['type'] == ('SCALAR' if components == 1 else f'VEC{components}')
        start = 28 + size + view.get('byteOffset', 0)
        assert acc.get('byteOffset', 0) == 0 and view['buffer'] == 0
        values = list(iter_unpack(f'<{components}{fmt}', data[start:start+view['byteLength']]))
        assert len(values) == acc['count'] and all(isfinite(x) for value in values for x in value)
        if components > 1:
            assert view['byteStride'] * len(values) == view['byteLength']
        return values

    attrs = prim['attributes']
    vertices = read(attrs['POSITION'], 3)
    colours = read(attrs['COLOR_0'], 3)
    uv = read(attrs['TEXCOORD_0'], 2)
    assert len(vertices) == len(uv) == len(colours) == len(read(attrs['NORMAL'], 3))
    assert all(0 <= c <= 1 for rgb in colours for c in rgb)
    bands = [round(x * 100) for x, _ in uv]
    assert set(bands) == expected, path
    indices = [i for (i,) in read(prim['indices'], 1)]
    assert len(indices) > 0 and len(indices) % 3 == 0
    for i in range(0, len(indices), 3):
        a, b, c = indices[i:i+3]
        assert bands[a] == bands[b] == bands[c], (path, i)
    if path.stem == 'way-lantern':
        # TownSpatialView.GateLights places the glow and the pointer in this local frame.
        silk = [y for (_, y, _), band in zip(vertices, bands) if band == 87]
        assert min(silk) < 16 < max(silk)
        assert max(x for (x, _, _), band in zip(vertices, bands) if band == 72) > 10


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', nargs='?', type=Path, default=DEFAULT)
    folder = parser.parse_args().folder
    if not __debug__:
        raise RuntimeError('Run without -O to enable assertions')
    check_tiles(folder)
    for name, bands in BANDS.items():
        check_mesh(folder / f'{name}.glb', bands)
    print('Journey assets passed')
