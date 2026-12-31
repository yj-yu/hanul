"""Copy the game's existing, directional PixelCore art and the original battle material."""
from prepare import repo, site, factions
import shutil,json,subprocess
from fontTools.ttLib import TTFont

client=repo/'client/assets'
out=site/'art'
def asset(path,dest):
    p=out/dest
    p.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(client/path,p)
def font(path,dest):
    f=TTFont(client/path)
    f.flavor='woff2'
    f.save(out/dest)

asset("keyart/phone_dawn.png","dawn.png")
asset("keyart/title_keyart_1280.png","armies.png")
asset("fonts/OFL-SongMyung.txt","OFL-SongMyung.txt")
asset("fonts/OFL-Pretendard.txt","OFL-Pretendard.txt")
font('fonts/SongMyung-Regular.ttf','title.woff2')
font('fonts/Pretendard-SemiBold.otf','ui.woff2')
for key in ['plain','steppe','desert','forest','hills','water','road','marsh','shallow','decor','battle-slate-v2']:
    asset(f'ground/{key}.png',f'{key}.png')
for size in (180,192,512):
    shutil.copyfile(repo/f'tools/phone/icon-{size}.png',out/f'icon-{size}.png')
asset('audio/kenney/LICENSE-CC0.txt','sound-license.txt')
for original,name in [('metalClick','click'),('cloth1','turn'),('drawKnife1','draw'),('knifeSlice1','slice'),('knifeSlice2','counter'),('chop','impact'),('bookOpen','book')]:
    subprocess.run(['ffmpeg','-v','error','-y','-i',str(client/f'audio/kenney/{original}.ogg'),'-c:a','libmp3lame','-q:a','3',str(out/f'{name}.mp3')],check=True)
catalogue=[]
for key in factions:
    path = f'core/cultures/{key}.json'
    data = json.loads((repo/'content'/path).read_text())
    asset(f'portraits/{key}_general_128.png',f'{key}.png')
    units={}
    for ref in data['units']:
        unit=ref.split('/')[-1]
        record=json.loads((repo/f'content/core/units/{unit}.json').read_text())
        units[unit]=[record['names']['ko'],record['role'],record['description']['ko']]
    default='general_'+key
    sheets={}
    for sex in ('m','f'):
        personal=default+'_'+sex
        folder=client/'sprites/directional40'
        same=all((folder/f'{default}_{v}.png').read_bytes()==(folder/f'{personal}_{v}.png').read_bytes()
                 for v in ('front','rear'))
        sheets[sex]=default if same else personal
    for name in dict.fromkeys([*units, default, *sheets.values()]):
        for side in ('front','rear'):
            asset(f'sprites/directional40/{name}_{side}.png',f'army/{name}_{side}.png')
    catalogue.append(dict(id=key,name=data['names']['ko'],short=data['adjective']['ko'],
        description=data['tagline']['ko'],color=data['palette']['base'],units=units,sheets=sheets,
        familyFirst=data['nameRules'].get('familyFirst',False),separator=data['nameRules'].get('separator',' '),
        skills=[dict(name=skill['names']['ko'],description=skill['description']['ko'],cost=skill['stamina'],
        cooldown=skill['cooldown'],kind=skill['kind']) for skill in data['general']['skills']]))
(site/'cultures.js').write_text('export const cultures = '+json.dumps(catalogue,ensure_ascii=False,separators=(',',':'))+';\n')
print(len(catalogue),'factions,',sum(len(c['units']) for c in catalogue),'units. Source images copied at original resolution.')
