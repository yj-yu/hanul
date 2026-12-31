// Validate release files, including every WebAssembly boot resource.
import {readFileSync,existsSync} from 'node:fs';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';
import {cultures} from '../dist/cultures.js';
const root=new URL('../dist/',import.meta.url);
const read=name=>readFileSync(new URL(name,root),'utf8');
const required=new Set(['_framework/dotnet.js','data/border.zip','data/border_war.png','data/border_war.json',
  'data/manor.json','data/manor.png','art/dotnet-license.txt','art/dotnet-notices.txt']);
const html=read('index.html');
const ids=Array.from(html.matchAll(/\sid="([^"]+)"/g),m=>m[1]);
assert.equal(new Set(ids).size,ids.length,'Duplicate HTML IDs');
const code=['app.js','icons.js','engine.js','field.js','realm.js','atlas.js'].map(read).join('\n');
for(const ref of code.matchAll(/(?:\$|\bon|\bshow)\('([a-zA-Z0-9]+)'\s*[,)]/g)){
  assert(ids.includes(ref[1]),'Missing element '+ref[1]);
}
for(const m of html.matchAll(/(?:href|src)="([^"]+)"/g))required.add(m[1]);
for(const m of (read('style.css')+read('realm.css')).matchAll(/url\(['"]?([^'")]+)['"]?\)/g))required.add(m[1]);
for(const m of code.matchAll(/from ['"](\.\/[^'"]+)['"]/g))required.add(m[1]);
for(const c of cultures){
  required.add('art/'+c.id+'.png');
  for(const kind of ['general_'+c.id,...Object.keys(c.units)]){
    for(const dir of ['front','rear'])required.add('art/army/'+kind+'_'+dir+'.webp');
  }
}
for(const icon of JSON.parse(read('app.webmanifest')).icons)required.add(icon.src);
for(const file of required)assert(existsSync(new URL(file,root)),'Missing '+file);
const boot=JSON.parse(read('_framework/blazor.boot.json'));
let count=0;
for(const group of ['jsModuleNative','jsModuleRuntime','wasmNative','assembly']){
  for(const [file,digest] of Object.entries(boot.resources[group])){
    const bytes=readFileSync(new URL('_framework/'+file,root));
    assert.equal('sha256-'+createHash('sha256').update(bytes).digest('base64'),digest,file);
    count++;
  }
}
assert.equal(boot.mainAssemblyName,'Hanul.Phone');
console.log('Static release:',ids.length,'controls and containers,',required.size,'asset references,',count,'runtime hashes OK');
