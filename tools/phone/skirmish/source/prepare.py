"""Build a standalone copy of the skirmish catalogue from a Hanul checkout."""
import pathlib as pl, os, json, zipfile
source = pl.Path(__file__).resolve().parent
repo = pl.Path(os.environ.get('HANUL_REPO',source.parents[3])).resolve()
assert (repo/'content/core/pack.json').is_file(), 'Set HANUL_REPO to your local Hanul checkout.'
site = source.parent / 'dist'
source.joinpath('obj').mkdir(exist_ok=True)
factions = ["hanmoe","cheonwon","amanagi","barga_clans","garam_thrones","byeotnuri","eldmark","jargai","karamsar","mahadipa"]
def catalogue(name, group):
    files = ['core/pack.json']
    for key in group:
        path = f"core/cultures/{key}.json"
        files.append(path)
        culture = json.loads((repo/'content'/path).read_text())
        files += [f"core/units/{u.split('/')[-1]}.json" for u in culture['units']]
    with zipfile.ZipFile(source/'obj'/name,'w') as z:
        for path in sorted(set(files)):
            item = zipfile.ZipInfo(path)
            item.compress_type = zipfile.ZIP_DEFLATED
            z.writestr(item,(repo/'content'/path).read_bytes())
    print(name, len(files), 'battle files')

# The snapshot stores the catalogue fingerprint, including units not on the field.
catalogue('classic.zip',factions[:6])
catalogue('skirmish.zip',factions)
