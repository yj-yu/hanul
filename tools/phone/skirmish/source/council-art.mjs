// Pack exactly authored tiles from the game's portrait banks, without colour changes.
// The compact sheet shares a stable three-age, two-sex layout across courts.
import {execFileSync} from 'node:child_process';
import {readFileSync,mkdirSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {join} from 'node:path';
import assert from 'node:assert/strict';
import {cultures} from '../dist/cultures.js';

const repo=process.env.HANUL_REPO || fileURLToPath(new URL('../../../../',import.meta.url));
const atlas=join(repo,'client/assets/portraits/hf');
const out=fileURLToPath(new URL('../dist/data/',import.meta.url));
mkdirSync(out,{recursive:true});
const tool=process.env.IMAGEMAGICK||'convert';
const run=(args,input)=>execFileSync(tool,args,{input,maxBuffer:50*1024*1024});
const W=64,H=80,cols=8;
const align=name=>({
  width:Number(run([name,'-format','%w','info:']).toString()),
  rgba:run([name,'-depth','8','rgba:-']),
  cells:JSON.parse(readFileSync(name.replace(/\.(png|webp)$/,'.json'))).pieces
});
for(const {id} of cultures){
  const image=align(join(atlas,'bank_'+id+'.webp'));
  const busts=align(join(atlas,'busts_'+id+'.png'));
  const target=Buffer.alloc(W*cols*H*6*4);
  for(const [si,sex] of ['m','f'].entries()){
    for(const [age,tag] of ['young','mature','elder'].entries()){
      const cells=Object.entries(image.cells).filter(([code,c])=>
        /^[fm]\d+$/.test(code)&&c.tags?.sex===sex&&c.tags.age===tag)
        .sort(([a],[b])=>Number(a.slice(1))-Number(b.slice(1)));
      assert.ok(cells.length>=cols,'Missing age group for '+id+sex+tag);
      for(let j=0;j<cols;j++){
        // Preserve the four founder paintings in the first row of each sex, then spread
        // samples across the bank so the choices aren't merely hair-colour variants.
        const founder=age===0&&j<4&&busts.cells[sex+j];
        const src=founder?busts:image;
        const box=founder||cells[Math.floor(j*cells.length/cols)][1];
        assert.ok(box.w===W&&box.h===H);
        for(let y=0;y<H;y++){
          const i=4*((y+box.y)*src.width+box.x);
          const t=4*(((si*3+age)*H+y)*W*cols+j*W);
          assert.equal(src.rgba.copy(target,t,i,i+W*4),W*4);
        }
      }
    }
  }
  const file=join(out,'court-'+id+'.webp');
  run(['-size',W*cols+'x'+H*6,'-depth','8','rgba:-','-define','webp:lossless=true',
    '-define','webp:exact=true',file],target);
  assert.ok(run([file,'-depth','8','rgba:-']).equals(target),'Portrait atlas changed '+id);
}
console.log(cultures.length*cols*6,'portrait tiles checked.');
