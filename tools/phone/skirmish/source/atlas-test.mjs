// Exercise the production layout and pointer handlers with real campaign data.
// The canvas recorder measures label rectangles in CSS pixels, independent of pixel ratio.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {dotnet} from '../dist/_framework/dotnet.js';
import {createAtlas} from '../dist/atlas.js';

const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
const data=file=>readFileSync(new URL('../dist/'+file,import.meta.url));
core.LoadBorderAssets(new Uint8Array(data('data/border.zip')));

const noop=()=>{};
let mutations=0;
let selected=-1,size,rect,frame;
const recorded=[];
const events={};
const style=()=>({
  set cssText(text){
    mutations++;
    for(const part of text.split(';')){
      const [name,value]=part.split(':');this[name]=value;
    }
  }
});
const element=()=>({
  style:style(),dataset:{},children:[],attributes:{},
  set hidden(value){mutations++;this.isHidden=value},
  get hidden(){return this.isHidden},
  setAttribute(key,value){mutations++;this.attributes[key]=value},
  getAttribute(key){return this.attributes[key]},
  addEventListener(name,fn){events[name]=fn},
  getBoundingClientRect(){return {...size,left:7,top:11}},
  get childElementCount(){return this.children.length},
  replaceChildren(){this.children.length=0},
  append(e){this.children.push(e)}
});
let terrainDraws=0,bitmapDraws=0;
const ctx=new Proxy({
  drawImage(image){
    if(image.cached)bitmapDraws++;
    else if(image.src?.endsWith('_war.png'))terrainDraws++;
  },
  createRadialGradient:()=>({addColorStop:noop}),
  roundRect(x,y,w,h){rect={x:x+w/2,y:y+h/2,w,h}},
  fillText(text){recorded.push({...rect,text,fill:this.fillStyle})}
},{get:(t,k)=>t[k]??noop});
const nodes={};
const $=id=>nodes[id]??=element();
$('terrain').getContext=()=>ctx;
globalThis.window={devicePixelRatio:2,addEventListener:noop};
globalThis.document={createElement:tag=>tag==='canvas'?{cached:true,getContext:()=>ctx}:element()};
globalThis.Image=class {async decode(){}};
globalThis.fetch=async file=>({ok:true,json:async()=>JSON.parse(data(file))});
globalThis.requestAnimationFrame=fn=>{frame=fn;return 1};
const atlas=createAtlas({$,icon:()=>'',select:id=>{selected=id}});
let rows=0,taps=0,draws=0,armyLabels=0;
const controls=()=>['mapHome','mapLayer','mapZoom'].map(k=>({
  x:parseFloat($(k).style.left)+22,y:parseFloat($(k).style.top)+22,w:44,h:44,text:k
}));
function draw(board,context,overview=false){
  const {width,height}=size;
  recorded.length=0;frame();
  const occupied=controls();
  const trace=context+' '+width+'x'+height;
  const buttons=$('cities').children;
  assert.equal(buttons.length,board.towns.length);
  assert.equal(buttons.filter(b=>b.getAttribute('aria-pressed')==='true').length,1);
  for(const t of board.towns){
    const button=buttons[t.id];
    assert.ok(button.getAttribute('aria-label').startsWith(t.name),trace);
    if(button.hidden)continue;
    const v=button.style;
    assert.ok(parseFloat(v.width)>=44&&parseFloat(v.height)>=44,trace+' small hit area');
    assert.ok(Number.isFinite(parseFloat(v.left))&&Number.isFinite(parseFloat(v.top)),trace+' missing hit target');
  }
  assert.ok(recorded.length>0,trace+' missing all labels');
  for(const a of recorded){
    assert.ok(a.x-a.w/2>=0&&a.y-a.h/2>=0&&a.x+a.w/2<=width&&a.y+a.h/2<=height,
      trace+' partial label '+a.text);
    for(const b of occupied){
      assert.ok(Math.abs(a.x-b.x)>=(a.w+b.w)/2||Math.abs(a.y-b.y)>=(a.h+b.h)/2,
        trace+' overlapping '+a.text+' / '+b.text);
    }
    occupied.push(a);rows++;
    if(overview)continue;
    const town=board.towns.find(t=>t.name===a.text);
    if(!town)continue;
    selected=-1;
    events.click({detail:1,clientX:a.x+7,clientY:a.y+11,stopPropagation:noop});
    assert.equal(selected,town.id,trace+' wrong tap for '+a.text);
    taps++;
  }
  draws++;
}

for(const [side,wide] of [[0,false],[1,false],[1,true],[0,true],[6,true]]){
  core.OpenRealm(side,5,'',false,wide,'');
  const m=JSON.parse(core.ReadBorder());
  const army=m.armies.find(a=>a.side===m.side&&a.node===m.seat);
  const road=JSON.parse(core.Routes(army.id)).sort((a,b)=>a.arrival-b.arrival)[0];
  assert.ok(core.OrderBorder('go',army.id,road.region));
  core.AdvanceBorder(150);
  const moving=JSON.parse(core.ReadBorder());
  assert.equal(moving.armies.find(a=>a.id===army.id).state,1);
  await atlas.preload(wide);
  for(const [width,height] of [[358,410],[320,305],[375,386],[390,480],[430,565],[320,246]]){
    size={width,height};
    atlas.reset();
    atlas.update(m,m.seat,army.id);
    const key=(wide?'continent':'border')+' '+side;
    draw(m,key);
    assert.ok(recorded.some(a=>a.text===m.towns[m.seat].name),key+' hidden capital');
    if(wide){
      $('mapZoom').onclick();draw(m,key+' overview',true);
      $('mapZoom').onclick();draw(m,key+' zoom');
    }
    for(const t of m.towns.filter((_,i)=>!wide||i%5===2)){
      atlas.update(m,t.id,army.id);
      atlas.focus(t.id);
      draw(m,key+' focus '+t.name);
      assert.ok(recorded.some(a=>a.text===t.name),key+' hidden selection '+t.name);
    }
    atlas.update(moving,road.region,army.id);
    atlas.center();
    draw(moving,key+' march');
    const movingForce=moving.armies.find(a=>a.id===army.id);
    assert.ok(recorded.some(a=>a.fill==='#2a1717'&&a.text===String(movingForce.strength)),
      key+' '+width+'x'+height+' missing selected army on the march');
    armyLabels++;
    for(let k=0;k<4;k++){
      $('mapLayer').onclick();draw(moving,key+' layer '+k);
    }
  }
  // A stable camera paints the terrain just once into its backing canvas.
  // New ownership in the political view and a released surface must invalidate it.
  atlas.reset();atlas.update(m,m.seat,army.id);$('mapLayer').onclick();frame();
  atlas.update(m,m.seat,army.id);frame();
  const paints=terrainDraws,hits=bitmapDraws;
  const earlier=mutations;
  atlas.update(m,m.seat,army.id);frame();
  assert.equal(terrainDraws,paints);
  assert.equal(bitmapDraws,hits+1);
  assert.equal(mutations,earlier,'stable controls should not change the DOM');
  atlas.update(m,road.region,army.id);frame();
  assert.equal(mutations-earlier,2,'only the two selected states change');
  assert.equal($('cities').children[m.seat].getAttribute('aria-pressed'),'false');
  assert.equal($('cities').children[road.region].getAttribute('aria-pressed'),'true');
  const changed=structuredClone(m);
  changed.towns[m.seat].owner=-1;
  atlas.update(changed,m.seat,army.id);frame();
  assert.equal(terrainDraws,paints+1);
  assert.ok($('cities').children[m.seat].getAttribute('aria-label').includes('중립'));
  atlas.release();
  atlas.update(changed,m.seat,army.id);frame();
  assert.equal(terrainDraws,paints+2);
}
console.log('Map layout OK',draws,'draws',rows,'labels',taps,'town-name taps',armyLabels,'march counts');
