// Optional map benchmark for a built skirmish/dist. See docs/mobile.md.
// No simulated waits. Each sample includes the atlas UI, painting and a pixel readback.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createRequire} from 'node:module';
import {fileURLToPath} from 'node:url';
import {dotnet} from './skirmish/dist/_framework/dotnet.js';
import {createAtlas} from './skirmish/dist/atlas.js';
import {icon} from './skirmish/dist/icons.js';

const require=createRequire(import.meta.url);
const {createCanvas,Image,GlobalFonts}=require('@napi-rs/canvas');
const {JSDOM}=require('jsdom');
const root=new URL('./skirmish/dist/',import.meta.url);
const font=new URL('../../client/assets/fonts/Pretendard-SemiBold.otf',import.meta.url);
const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
core.LoadBorderAssets(new Uint8Array(readFileSync(new URL('data/border.zip',root))));
core.OpenRealm(1,5,'',false,true,'');
const board=JSON.parse(core.ReadBorder());
const army=board.armies.find(a=>a.side===board.side&&a.node===board.seat);
board.routes={[army.id]:JSON.parse(core.Routes(army.id))};

process.chdir(fileURLToPath(root));
assert.ok(GlobalFonts.registerFromPath(fileURLToPath(font),'Han'));
const dom=new JSDOM(readFileSync('index.html','utf8'),{pretendToBeVisual:true});
globalThis.window=dom.window;
globalThis.document=window.document;
let render;
globalThis.requestAnimationFrame=fn=>{render=fn;return 1};
globalThis.fetch=async path=>({ok:true,json:async()=>JSON.parse(readFileSync(path))});
globalThis.Image=class{
  constructor(){
    const image=new Image();
    image.decode=()=>new Promise((resolve,reject)=>{
      if(image.complete&&image.naturalWidth>0)resolve();
      else{image.onload=resolve;image.onerror=reject}
    });
    return image;
  }
};
const element=document.createElement.bind(document);
document.createElement=(kind,...args)=>kind==='canvas'?createCanvas(1,1):element(kind,...args);
const $=id=>document.getElementById(id);
$('realm').hidden=false;
const canvas=createCanvas(740,876);
Object.defineProperty(window,'devicePixelRatio',{value:2});
const ctx=canvas.getContext('2d');
$('terrain').getContext=()=>ctx;
$('atlas').getBoundingClientRect=()=>({width:370,height:438});
const atlas=createAtlas({$,icon,select:()=>{}});
await atlas.preload(true);
const paint=(m,selected)=>{atlas.update(m,selected,army.id);render()};
const reset=()=>{atlas.reset();paint(board,board.seat)};

// Compare pixels, including a change of owner on the political layer.
// Releasing the backing surface forces a complete redraw at the same resolution.
const pixels=()=>ctx.getImageData(0,0,canvas.width,canvas.height).data;
const alternate=structuredClone(board);
alternate.towns[20].owner=(alternate.towns[20].owner+1)%7;
reset();
for(const switchView of [null,'mapZoom','mapLayer','mapZoom']){
  if(switchView){$(switchView).click();render()}
  for(const m of [board,alternate]){
    paint(m,2);paint(m,5);paint(m,2);
    const current=pixels();
    atlas.release();paint(m,2);
    assert.ok(Buffer.from(current).equals(Buffer.from(pixels())),'Reused terrain changed a frame');
  }
}
console.log('pair,view,terrain,samples,median_cpu_us,p90_cpu_us');
for(const [idx,reuse] of [false,true,true,false,false,true].entries()){
  reset();
  for(const view of ['local','continent']){
    if(view==='continent'){$('mapZoom').click();render()}
    const ticks=[];
    for(let i=0;i<36;i++){
      if(!reuse)atlas.release();
      const start=process.cpuUsage();
      paint(board,(i*7)%board.towns.length);
      ctx.getImageData(160,160,1,1);
      const time=process.cpuUsage(start);
      if(i>=6)ticks.push(time.user+time.system);
    }
    ticks.sort((a,b)=>a-b);
    console.log([1+Math.floor(idx/2),view,reuse?'reuse':'redraw',ticks.length,(ticks[14]+ticks[15])/2,ticks[26]].join(','));
  }
}
dom.window.close();
