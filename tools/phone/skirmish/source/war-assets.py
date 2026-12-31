"""Create the browser's optional strategy pack from the game sources."""
from prepare import repo,site
from pathlib import Path
import shutil,struct
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

content=repo/'content'
data=site/'data'
data.mkdir(exist_ok=True)
# One deflate stream shares a compression dictionary across thousands of
# tiny records. Preserve the exact path, bytes and ordering of every file.
paths=sorted(p for m in content.glob('*/pack.json') for p in m.parent.rglob('*.json'))
records=bytearray(struct.pack('<I',len(paths)))
for path in paths:
    name=path.relative_to(content).as_posix().encode('utf-8')
    contents=path.read_bytes()
    records.extend(struct.pack('<HI',len(name),len(contents)))
    records.extend(name)
    records.extend(contents)
with ZipFile(data/'border.zip','w') as z:
    z.writestr(ZipInfo('catalogue-v1.bin'),records,compress_type=ZIP_DEFLATED,compresslevel=9)
print('Campaign JSON:',len(paths),'files,',(data/'border.zip').stat().st_size,'bytes')
assets=repo/'client/assets'
for file in ['keyart/hero-creation-observatory.webp','keyart/opening-road.webp','keyart/world-claimants.webp',
             'keyart/world-strife.webp','keyart/world-heavenspire-raised.webp','keyart/world-silent-towers.webp','maps/world_war.png','maps/world_war.json','maps/border_war.png','maps/border_war.json','manor/manor.json','manor/manor.png','hd2d/journey/dawn_pass.png']:
    shutil.copyfile(assets/file,data/Path(file).name)
