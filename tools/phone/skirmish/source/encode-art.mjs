// Repackage generated copies only. Keep even the RGB values of fully
// transparent pixels, and compare complete decoded textures before shipping.
import {execFileSync} from 'node:child_process';
import {statSync,unlinkSync} from 'node:fs';
import {cultures} from '../dist/cultures.js';
import assert from 'node:assert/strict';
import {fileURLToPath} from 'node:url';
import {join} from 'node:path';

const repo=process.env.HANUL_REPO || fileURLToPath(new URL('../../../../',import.meta.url));
const generator=join(repo,'tools/Hanul.SpriteGen');
execFileSync('dotnet',['build',generator,'-c','Release','--nologo','-v:q'],{cwd:repo,stdio:'inherit'});
const rig=join(generator,'bin/Release/net8.0/hanul-spritegen.dll');

const art=fileURLToPath(new URL('../dist/art/',import.meta.url));
const files=['dawn.png','armies.png'];
for(const c of cultures){
  for(const name of new Set(['general_'+c.id,...Object.values(c.sheets),...Object.keys(c.units)])){
    assert.match(name,/^[a-z0-9_]+$/);
    files.push('army/'+name+'_front.png','army/'+name+'_rear.png');
  }
}
const tool=process.env.IMAGEMAGICK||'convert';
const hash=file=>execFileSync('ffmpeg',['-nostdin','-v','error','-i',file,'-pix_fmt','rgba',
  '-f','hash','-'],{encoding:'utf8'}).trim();
// All fitting is done at build time. Match Godot's original RGBA8 inputs, never edit a source file.
let before=0,after=0,fitted=0;
function registerPose(name,original){
  const opts={maxBuffer:8*1024*1024};
  const dimensions=execFileSync(tool,[original,'-format','%w %h','info:'],{encoding:'utf8'}).split(' ');
  const input=execFileSync(tool,[original,'-depth','8','rgba:-'],opts);
  const result=execFileSync('dotnet',[rig,'--directional',name,...dimensions],{...opts,input,cwd:repo});
  assert.equal(result.length,input.length,'Bad directional atlas '+name);
  if(!result.equals(input)){
    execFileSync(tool,['-size',dimensions.join('x'),'-depth','8','rgba:-','PNG32:'+original],{...opts,input:result});
    fitted++;
  }
}
for(const name of files){
  const original=art+name,output=original.replace(/\.png$/,'.webp');
  if(name.startsWith('army/'))registerPose(name,original);
  execFileSync(tool,[original,'-define','webp:lossless=true','-define','webp:exact=true',
    '-quality','100',output]);
  assert.equal(hash(output),hash(original),'Pixels differ for '+name);
  before+=statSync(original).size;
  after+=statSync(output).size;
}
for(const name of files)unlinkSync(art+name);
console.log('Registered',fitted,'directional sheets.');
console.log('Lossless WebP verified for',files.length,'textures including alpha:',before,'->',after,'bytes');
