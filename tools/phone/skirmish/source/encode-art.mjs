// Repackage generated copies only. Keep even the RGB values of fully
// transparent pixels, and compare complete decoded textures before shipping.
import {execFileSync} from 'node:child_process';
import {statSync,unlinkSync} from 'node:fs';
import {cultures} from '../dist/cultures.js';
import assert from 'node:assert/strict';
import {fileURLToPath} from 'node:url';

const art=fileURLToPath(new URL('../dist/art/',import.meta.url));
const files=['dawn.png','armies.png'];
for(const c of cultures){
  for(const name of ['general_'+c.id,...Object.keys(c.units)]){
    assert.match(name,/^[a-z0-9_]+$/);
    files.push('army/'+name+'_front.png','army/'+name+'_rear.png');
  }
}
const tool=process.env.IMAGEMAGICK||'convert';
const hash=file=>execFileSync('ffmpeg',['-nostdin','-v','error','-i',file,'-pix_fmt','rgba',
  '-f','hash','-'],{encoding:'utf8'}).trim();
let before=0,after=0;
for(const name of files){
  const original=art+name,output=original.replace(/\.png$/,'.webp');
  execFileSync(tool,[original,'-define','webp:lossless=true','-define','webp:exact=true',
    '-quality','100',output]);
  assert.equal(hash(output),hash(original),'Pixels differ for '+name);
  before+=statSync(original).size;
  after+=statSync(output).size;
}
for(const name of files)unlinkSync(art+name);
console.log('Lossless WebP verified for',files.length,'textures including alpha:',before,'->',after,'bytes');
