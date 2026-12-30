"""Build the embedded edition of exactly the JSON tree read by ContentDatabase.LoadDirectory."""
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

REPO = Path(__file__).resolve().parents[2]
CONTENT = REPO / 'content'
OUT = REPO / 'client' / '.godot' / 'mobile-content.zip'


def main():
    paths = sorted(p for manifest in CONTENT.glob('*/pack.json') for p in manifest.parent.rglob('*.json'))
    assert CONTENT / 'core' / 'pack.json' in paths
    OUT.parent.mkdir(parents=True, exist_ok=True)
    tmp = OUT.with_suffix('.tmp')
    with ZipFile(tmp, 'w') as archive:
        for path in paths:
            entry = ZipInfo(path.relative_to(CONTENT).as_posix())
            archive.writestr(entry, path.read_bytes(), compress_type=ZIP_DEFLATED, compresslevel=6)
    tmp.replace(OUT)
    print(f'Bundled {len(paths)} content files ({OUT.stat().st_size:,} bytes)')


if __name__ == '__main__':
    main()
