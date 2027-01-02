#!/usr/bin/env bash
# Prepare the .NET game engine and copy the game art and both catalogues.
set -euo pipefail
cd "$(dirname "$0")/.."
export HANUL_REPO="${HANUL_REPO:-$(cd ../../.. && pwd)}"
test -r "$HANUL_REPO/content/core/pack.json" || { echo "Set HANUL_REPO to the Hanul checkout." >&2; exit 2; }
mkdir -p dist/art
python3 source/art.py
node source/encode-art.mjs
python3 source/war-assets.py
node source/council-art.mjs
dotnet publish source/Hanul.Phone.csproj -c Release -o "$PWD/source/bin/site"
python3 - <<'PY'
import json, pathlib, shutil
p=pathlib.Path
assets=json.loads(p('source/obj/project.assets.json').read_text())
lib='microsoft.netcore.app.runtime.mono.browser-wasm'
runtime=next(r for r in assets['project']['frameworks']['net8.0']['downloadDependencies'] if r['name'].lower()==lib)
version=runtime['version'].strip('[]').split(',')[0]
origin=next(p(k)/lib/version for k in assets['packageFolders'] if (p(k)/lib/version).is_dir())
shutil.copyfile(origin/'LICENSE.TXT','dist/art/dotnet-license.txt')
shutil.copyfile(origin/'THIRD-PARTY-NOTICES.TXT','dist/art/dotnet-notices.txt')
built=p('source/bin/site/wwwroot/_framework')
assert (built/'Hanul.Phone.wasm').is_file() and (built/'Hanul.Sim.wasm').is_file()
out=p('dist/_framework')
if out.exists():
    assert not out.is_symlink()
    for entry in out.iterdir():
        if entry.is_file() and not (built/entry.name).exists() and entry.name.startswith('dotnet.'):
            entry.unlink()
shutil.copytree(built,out,dirs_exist_ok=True)
PY
for file in dist/*.js; do node --input-type=module --check < "$file"; done
node source/check-dist.mjs
node source/front-test.mjs
node source/study-test.mjs
node source/tactics-test.mjs
node source/worker-test.mjs
node source/checkpoint-test.mjs
node source/border-test.mjs
node source/court-test.mjs
node source/muster-test.mjs
node source/recruit-test.mjs
node source/atlas-test.mjs
node source/verify.mjs 400
