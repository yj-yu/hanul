import {cultures} from './cultures.js';
// Rotate the original terrain so that the player's capital is near the
// bottom of a portrait screen. Keep flags, buildings and type upright.
const tau=2*Math.PI;
const clamp=(n,min,max)=>Math.max(min,Math.min(n,max));
const loadImage=async name=>{
  const image=new Image();
  image.src=name;
  await image.decode();
  return image;
};
const json=async path=>{
  const response=await fetch(path);
  if(!response.ok)throw Error('Map metadata '+response.status);
  return response.json();
};

const palettes=[
  ['#81f5df','#0a3d43','#32ae97'], // own
  ['#ffac89','#4b1e2a','#ec5848'], // hostile
  ['#efe2c7','#363240','#c4b597'], // neutral
  ['#acbbfa','#232e61','#8091da'], // peace
  ['#bedaff','#193d60','#589fe3']  // ally
];
const layers=['군사 · 주둔 병력','세력 · 영토 구분','내정 · 하루 수입','민심 · 치안'];
const modes=['flag','crown','coins','people'];
const charts=['border_war','world_war'];
const palette=['#5bdac4','#ff977a','#d2a2ff','#9dd5ff','#d1cbc3','#7f9efa','#85b8ff','#fae38b','#f693bf','#b4e385'];
const boot=new Map();
function sprite(src){
  if(!boot.has(src))boot.set(src,loadImage(src).catch(error=>{boot.delete(src);throw error}));
  return boot.get(src);
}
const line=(ctx,x1,y1,x2,y2,color,width)=>{
  ctx.beginPath();ctx.moveTo(x1,y1);ctx.lineTo(x2,y2);ctx.lineWidth=width;ctx.strokeStyle=color;ctx.stroke();
};

export function createAtlas({$,icon,select,toast=()=>{}}){
  const atlas=$('atlas'),canvas=$('terrain'),cities=$('cities'),zoom=$('mapZoom');
  const home=$('mapHome'),layer=$('mapLayer'),g=canvas.getContext('2d',{alpha:false});
  const fingers=new Map(),heroes=new Map();
  let art,wide=false,board,chosen,leader,zoomLevel=1,dx=0,dy=0,W=0,H=0,frame=0;
  let multi=false,ignoreClick=false,mode=0,focusNext=null,loadId=0,scale=1,dots=[],captions=[],overview=false;
  async function preload(continent=false){
    const stamp=++loadId,name=charts[+continent];
    const [world,meta,houses,info]=await Promise.all([
      sprite('data/'+name+'.png'),json('data/'+name+'.json'),sprite('data/manor.png'),json('data/manor.json')
    ]);
    if(stamp!==loadId)return;
    art={world,scale:meta,houses,pieces:info.pieces};
    wide=!!continent;
  }
  function reset(){
    fingers.clear();multi=ignoreClick=false;dx=dy=0;zoomLevel=1;mode=0;layer.innerHTML=icon('layers');
    layer.setAttribute('aria-label',layers[0]+' · 지도 정보 전환');
    cities.replaceChildren();captions=[];dots=[];focusNext='initial';board=null;
  }
  function update(data,town,army){
    board=data;chosen=town;leader=army;
    if(cities.childElementCount!==board.towns.length){
      cities.replaceChildren();
      for(const t of board.towns){
        const b=document.createElement('button');
        b.dataset.town=String(t.id);
        b.onclick=e=>{
          if(ignoreClick&&e.detail)return;
          if(overview)focus(t.id);
          select(t.id);
        };
        cities.append(b);
      }
    }
    // Decode just the costume sheets for officers currently on the road.
    for(const a of data.armies){
      if(a.node>=0)continue;
      const sheet=costume(a);
      if(!sheet||heroes.has(sheet))continue;
      heroes.set(sheet,null);
      sprite('art/army/'+sheet+'_front.webp').then(h=>{heroes.set(sheet,h);schedule()}).catch(()=>heroes.delete(sheet));
    }
    schedule();
  }
  const costume=a=>cultures[a.culture]?.sheets?.[a.portrait?.female?'f':'m'];
  function schedule(){
    if(!frame)frame=requestAnimationFrame(()=>{frame=0;paint()});
  }
  function focus(id){focusNext=id;schedule()}
  function center(){focus('army')}
  home.onclick=center;
  layer.onclick=()=>{
    mode=(mode+1)%layers.length;
    layer.innerHTML=icon(mode?modes[mode]:'layers');
    layer.setAttribute('aria-label',layers[mode]+' · 지도 정보 전환');
    layer.setAttribute('data-active',String(mode!==0));
    toast(layers[mode]);schedule();
  };
  function paint(){
    if(!board||!art||$('realm').hidden)return;
    const rect=atlas.getBoundingClientRect(),dpr=Math.min(2.25,window.devicePixelRatio||1);
    if(!rect.width||!rect.height)return;
    W=Math.round(rect.width);H=Math.round(rect.height);
    const pw=Math.round(W*dpr),ph=Math.round(H*dpr);
    if(canvas.width!==pw||canvas.height!==ph){canvas.width=pw;canvas.height=ph}
    g.setTransform(dpr,0,0,dpr,0,0);
    const {side,towns,armies}=board,active=armies.find(a=>a.id===leader);
    const seat=towns[board.seat]||towns[chosen];
    // Keep the world orientation stable after losing a capital.
    const angle=wide?Math.PI/2:(68*Math.PI/180+side*Math.PI);
    const c=Math.cos(angle),s=Math.sin(angle),rot=(x,y)=>[x*c-y*s,x*s+y*c];
    const coords=towns.map(t=>rot(t.x,t.y)),xs=coords.map(p=>p[0]),ys=coords.map(p=>p[1]);
    const left=Math.min(...xs),right=Math.max(...xs),top=Math.min(...ys),bottom=Math.max(...ys);
    const cx=(left+right)/2,cy=(top+bottom)/2;
    const cell=clamp(Math.min(W/390,H/480),.82,1.15),baseMargin=wide?28:43*cell;
    let sx=(Math.max(W,292)-2*baseMargin)/(right-left);
    let sy=(Math.max(H,305)-2*baseMargin)/(bottom-top);
    if(wide)sx=sy=Math.min(sx,sy);
    else {sx=Math.min(sx,sy*1.48);sy=Math.min(sy,sx*1.48)}
    scale=Math.min(sx,sy);
    if(focusNext!==null){
      const aim=focusNext;
      focusNext=null;
      if(aim==='initial'&&!wide){dx=dy=0;zoomLevel=1}
      else{
        if(aim==='initial'||wide&&zoomLevel*scale<1.9)zoomLevel=wide?clamp(2.7*cell/scale,1,5.5):1;
        const at=(aim==='initial'||aim==='army')?active||seat:towns[aim]||seat;
        const [x,y]=rot(at.x,at.y);
        dx=(cx-x)*sx*zoomLevel;dy=(cy-y)*sy*zoomLevel;
      }
    }
    sx*=zoomLevel;sy*=zoomLevel;
    const bx=Math.max(0,(right-left)*sx/2-W/2+Math.min(W/3,baseMargin+Math.max(0,zoomLevel-1)*80));
    const by=Math.max(0,(bottom-top)*sy/2-H/2+Math.min(H/3,baseMargin+Math.max(0,zoomLevel-1)*80));
    dx=clamp(dx,-bx,bx);dy=clamp(dy,-by,by);
    const tx=W/2+dx-cx*sx,ty=H/2+dy+(wide?0:5)-cy*sy;
    const point=(x,y)=>[Math.round(tx+(x*c-y*s)*sx),Math.round(ty+(x*s+y*c)*sy)];
    const spots=towns.map(t=>point(t.x,t.y));
    dots=spots;overview=wide&&scale*zoomLevel<1.84;
    const size=clamp(scale*zoomLevel/2.55,.74,cell*1.08);
    const {originX,originY,pixelsPerUnit}=art.scale;
    g.fillStyle='#183451';g.fillRect(0,0,W,H);
    g.save();g.translate(tx,ty);g.scale(sx,sy);g.rotate(angle);
    g.imageSmoothingEnabled=true;
    g.drawImage(art.world,originX,originY,art.scale.width/pixelsPerUnit,art.scale.height/pixelsPerUnit);
    g.restore();
    const wash=g.createRadialGradient(W/2,H/2,W*.22,W/2,H/2,Math.hypot(W,H)*.54);
    wash.addColorStop(0,'#fff1c407');wash.addColorStop(.65,'#1725351c');wash.addColorStop(1,'#0c132885');
    g.fillStyle=wash;g.fillRect(0,0,W,H);
    const nation=id=>board.nations[id];
    const sideOf=f=>f===side?0:f<0?2:[1,3,4][nation(f)?.relation]??2;
    const distance=(a,b)=>Math.hypot(a[0]-b[0],a[1]-b[1]);
    const allegiance=id=>['아군','적군','중립','평화','동맹'][sideOf(id)];
    const color=id=>(overview||mode===1)&&nation(id)?palette[nation(id).culture]:palettes[sideOf(id)][0];
    const badges=id=>(overview||mode===1)&&nation(id)?[color(id),'#151823',color(id)]:palettes[sideOf(id)];
    const visible=([x,y])=>x>-52&&y>-45&&x<W+52&&y<H+54;
    const here=towns.map(()=>[]);
    for(const a of armies)if(here[a.node])here[a.node].push(a);
    const route=board.routes?.[leader]?.find(r=>r.region===chosen);
    const plan=active?.state===1?active.path.at(-1)??active.edge:-1;
    const preview=plan!==chosen&&route?route.path:null;
    const roadWidth=overview?1:1.5;
    g.lineJoin='round';g.lineCap='round';
    // A translucent field at settlement gates is deliberately softer than a drawn border.
    if(mode===1||overview)for(const t of towns){
      const [x,y]=spots[t.id],r=25*scale*zoomLevel;
      if(x+r<0||x-r>W||y+r<0||y-r>H)continue;
      const fill=g.createRadialGradient(x,y,r*.1,x,y,r),hue=color(t.owner);
      fill.addColorStop(0,hue+'a3');fill.addColorStop(.72,hue+'5a');fill.addColorStop(1,hue+'00');
      g.fillStyle=fill;g.fillRect(x-r,y-r,2*r,2*r);
    }
    for(const t of towns)for(const target of t.links){
      if(target<=t.id)continue;
      const [x,y]=spots[t.id],[u,v]=spots[target];
      if(Math.max(x,u)<0||Math.max(y,v)<0||Math.min(x,u)>W||Math.min(y,v)>H)continue;
      line(g,x,y,u,v,'#241624ba',roadWidth+2);
      g.setLineDash(overview?[2,4]:[3,4]);
      line(g,x,y,u,v,(mode===1&&towns[target].owner===t.owner)?color(t.owner):'#fbe4b3',roadWidth);
      g.setLineDash([]);
    }
    function trace(path,tint){
      const p=[point(active.x,active.y),...path.filter(i=>i>=0).map(i=>spots[i])];
      g.beginPath();for(const [x,y] of p)g.lineTo(x,y);
      g.lineWidth=overview?4:7;g.strokeStyle='#393042';g.stroke();
      g.lineWidth=overview?2:3.7;g.strokeStyle=tint;g.stroke();
      for(let i=1;i<p.length;i++){
        const a=p[i-1],b=p[i];if(distance(a,b)<43)continue;
        g.save();g.translate((a[0]+b[0])/2,(a[1]+b[1])/2);g.rotate(Math.atan2(b[1]-a[1],b[0]-a[0]));
        g.beginPath();g.moveTo(8,0);g.lineTo(-5,-7);g.lineTo(-2,0);g.lineTo(-5,7);g.closePath();
        g.lineWidth=2;g.strokeStyle='#36202c';g.stroke();g.fillStyle=tint;g.fill();g.restore();
      }
    }
    if(plan>=0)trace([active.edge,...active.path],preview?'#a5def4':'#ffe489');
    if(preview)trace(preview,route.hostile?'#ffae66':'#ffeb9d');
function ellipse(x,y,r,bg,outline,lineWidth=1){
      g.beginPath();g.ellipse(x,y,r,r*.53,0,0,tau);
      if(bg){g.fillStyle=bg;g.fill()}
      if(outline){g.strokeStyle=outline;g.lineWidth=lineWidth;g.stroke()}
    }
    function glyph(name,x,y,w){
      const p=art.pieces[name];
      const h=Math.round(w*p.h/p.w);
      g.drawImage(art.houses,p.x,p.y,p.w,p.h,Math.round(x-w/2),y-h,Math.round(w),h);
    }
    function tag(x,y,w,h,fill,line,text,color,font){
      g.beginPath();
      if(g.roundRect)g.roundRect(x-w/2,y-h/2,w,h,5);
      else g.rect(x-w/2,y-h/2,w,h);
      g.fillStyle=fill;g.fill();
      g.lineWidth=1.25;g.strokeStyle=line;g.stroke();
      g.font='600 '+font+'px Han, sans-serif';g.textAlign='center';g.textBaseline='middle';
      g.fillStyle=color;g.fillText(text,x,y+.8);
    }

    // Place the three controls on the less crowded edge of the map.
    const positions=[[W-30,30],[W-30,H-132],[30,30],[30,H-132]];
    const penalty=([u,v])=>spots.reduce((sum,[x,y],i)=>sum+(Math.abs(x-u)<52&&y>v-51&&y<v+156?
      2+(chosen===i||active?.node===i?4:0):0),0);
    if(atlas.dataset.size!==[wide,overview,side,W,H].join('-')){
      atlas.dataset.size=[wide,overview,side,W,H].join('-');
      const [x,y]=positions.sort((a,b)=>penalty(a)-penalty(b))[0];
      [home,layer,zoom].forEach((button,i)=>{
        button.style.cssText='left:'+(x-22)+'px;top:'+(y-22+i*51)+'px;right:auto;bottom:auto';
      });
    }
    const names=[],markers=[],leaders=[];
    const controls=[home,layer,zoom].map(b=>({x:parseFloat(b.style.left)+22,y:parseFloat(b.style.top)+22,w:44,h:44}));
    captions=[];
    const obs=spots.map(([x,y],i)=>({x,y,i,w:overview?(towns[i].capital?22:10):30*size,h:overview?(towns[i].capital?21:10):33*size}));
    const overlap=(a,b)=>Math.abs(a.x-b.x)<(a.w+b.w)/2+2&&Math.abs(a.y-b.y)<(a.h+b.h)/2+2;
    const labelBoxes=[];
    // In the continent view the marker spacing can be smaller than a single nation name.
    // Find clear water or land near each capital and connect displaced labels to their seats.
    function placeName(box,x,y,id){
      let cost=Infinity,best;
      const candidates=[[0,20],[0,-21],[box.w/2+14,0],[-box.w/2-14,0]];
      for(let r=24;r<=144;r+=12)for(let k=0;k<12;k++){
        const a=k*Math.PI/6;
        candidates.push([Math.round(r*Math.cos(a)),Math.round(r*Math.sin(a))]);
      }
      for(const [u,v] of candidates){
        const b={...box,x:clamp(x+u,box.w/2+4,W-box.w/2-4),y:clamp(y+v,box.h/2+4,H-box.h/2-4)};
        const d=Math.hypot(b.x-x,b.y-y);
        if(d>=cost||controls.some(o=>overlap(o,b))||labelBoxes.some(o=>overlap(o,b)))continue;
        let score=d;
        if(d>37)for(const o of obs){
          if(o.i===id)continue;
          const ratio=((o.x-x)*(b.x-x)+(o.y-y)*(b.y-y))/(d*d);
          if(ratio>0&&ratio<1&&Math.hypot(o.x-x-(b.x-x)*ratio,o.y-y-(b.y-y)*ratio)<o.w/2+3)
            score+=towns[o.i].capital?250:60;
        }
        for(const o of obs){
          if(!overlap(b,o))continue;
          score+=o.i===id||towns[o.i].capital?600:88;
          if(score>=cost)break;
        }
        if(score<cost){cost=score;best=b}
        if(cost<=21)break;
      }
      return best||box;
    }
    const strong=(t)=>chosen===t.id?8:t.id===active?.node?7:board.encounter?.region===t.id?6:
      t.capital?5:t.owner===side?4:here[t.id].length?3:0;
    const stack=towns.filter(t=>visible(spots[t.id])).sort((a,b)=>strong(b)-strong(a));
    for(const t of towns){
      const [x,y]=spots[t.id],focus=t.id===chosen,btn=cities.children[t.id],group=here[t.id];
      const hit=overview?44:clamp(Math.floor(30*scale*zoomLevel),44,Math.round(64*cell));
      const box='left:'+Math.round(x-hit/2)+'px;top:'+Math.round(y-hit/2-2)+'px;width:'+hit+'px;height:'+hit+'px';
      const count=group.reduce((sum,a)=>sum+a.strength,0);
      const label=t.name+(t.capital?' 수도':'')+', '+allegiance(t.owner)+(group.length?', 주둔 '+count+'명':'');
      const inView=x>=0&&x<=W&&y>=0&&y<=H;
      btn.hidden=!inView;
      if(btn.dataset.box!==box){btn.style.cssText=box;btn.dataset.box=box}
      if(btn.getAttribute('aria-pressed')!==String(focus))btn.setAttribute('aria-pressed',String(focus));
      if(btn.getAttribute('aria-label')!==label)btn.setAttribute('aria-label',label);
    }
    g.imageSmoothingEnabled=false;
    for(const t of stack){
      const id=t.id,[x,y]=spots[id],focus=id===chosen,group=here[id],forced=group.some(a=>a.id===leader);
      const [bright,bg,cloth]=badges(t.owner);
      const r=overview?(t.capital?12:8):(t.capital?23:18)*size;
      if(overview&&!t.capital&&!focus&&!forced){
        g.beginPath();g.arc(x,y,group.length?6:4.6,0,tau);g.fillStyle=bright;g.fill();
        g.lineWidth=1.8;g.strokeStyle='#241929';g.stroke();
        if(group.length){g.beginPath();g.arc(x,y,2.3,0,tau);g.fillStyle=bg;g.fill()}
        continue;
      }
      if(focus||forced){
        ellipse(x,y+1,r+7,'#371d296a','#492f30',5);
        ellipse(x,y+1,r+7,null,focus?'#ffe38b':'#9fffe5',2.8);
      }
      ellipse(x,y,r+2,'#101222db',bright,1.5);
      const type=t.capital?'hall':t.walls>=2?'barracks':t.terrain===1?'granary':
        t.terrain===6?'pasture':t.terrain===2?'fishery':'tile_house';
      if(!overview){
        glyph(t.capital?'stone_tower':'house',x-r*.56,y+1,(t.capital?18:15)*size);
        glyph(t.walls>=2?'stone_tower':'tile_house',x+r*.56,y+1,15*size);
      }
      glyph(type,x,y+3,overview?22:(t.capital?34:24)*size);
      if(!overview){
        const xf=Math.round(x+r*.75),yf=Math.round(y-30*size);
        line(g,xf,y-2,xf,yf,'#291e25',2);
        g.beginPath();g.moveTo(xf,yf);g.lineTo(xf+13,yf+1);g.lineTo(xf+10,yf+6);
        g.lineTo(xf+13,yf+10);g.lineTo(xf,yf+9);g.closePath();
        g.lineWidth=1.6;g.strokeStyle='#1a202b';g.stroke();g.fillStyle=cloth;g.fill();
        g.fillStyle=bright;g.fillRect(xf+3,yf+2,2,5);
        if(t.capital){g.fillStyle='#ffdd85';g.fillRect(xf-1.8,yf-3,3.5,3.5)}
      }
      const caption=overview&&t.capital?cultures[nation(t.owner)?.culture]?.short||t.name:t.name;
      const fs=overview?12:clamp(Math.round(14*size),12,17),w=Math.max(38,caption.length*fs+(overview?9:15));
      const h=fs+(overview?5:8),row=overview?14:Math.round(14*size);
      let box={x:clamp(x,w/2+3,W-w/2-3),y:y+row,w,h};
      if(visible([x,y])&&x>=3&&x<W-3&&y>-4&&y<=H){
        const busy=b=>labelBoxes.some(x=>overlap(x,b))||obs.some(o=>o.i!==id&&overlap(o,b));
        if(overview){
          box=placeName(box,x,y,id);
          const len=Math.hypot(box.x-x,box.y-y);
          if(len>22)leaders.push(()=>{
            const a=x+(box.x-x)*11/len,b=y+(box.y-y)*11/len;
            line(g,a,b,box.x,box.y,'#1c1421',3.6);
            line(g,a,b,box.x,box.y,focus?'#ffe096':bright,1.8);
          });
        }else if(busy(box)||box.y+h/2>=H){
          const alt={...box,y:y-38*size};
          if(!group.length&&alt.y>h/2&&!busy(alt))box.y=alt.y;
        }
        captions.push({...box,id});
        labelBoxes.push(box);
        names.push(()=>tag(box.x,box.y,w,h,focus?'#ffe096':bg,focus?'#5a3624':bright,caption,focus?'#321816':'#fff6df',fs));
      }
      if(overview)continue;
      let note='',nHue=bright,nBg=bg;
      if(t.capturing>=0){note='점령';nHue='#ffe9c8';nBg='#b0322a'}
      else if(mode===1)note=cultures[nation(t.owner)?.culture]?.short||'중립';
      else if(mode===2)note='+'+t.income;
      else if(mode===3){note=String(t.order);if(t.order<45){nBg='#7a2934';nHue='#ffb599'}}
      else if(group.length){
        [nHue,nBg]=badges(group[0].side);
        note=group.some(a=>sideOf(a.side)===1)&&group.some(a=>a.side===side)?'교전':String(group.reduce((n,a)=>n+a.strength,0));
      }
      if(note){
        const w=note.replace(/[^0-9+]/g,'aa').length*7+13;
        const ax=clamp(x-Math.round(12*size),w/2+3,W-w/2-3),ay=Math.max(10,y-Math.round((t.capital?32:26)*size));
        const main=forced&&mode===0;
        markers.push({x:ax,y:ay,w,h:18,main,draw:()=>tag(ax,ay,w,18,main?'#ffdf91':nBg,main?'#72481d':nHue,note,main?'#332019':'#fff5dd',12)});
      }
    }
    for(const draw of leaders)draw();
    for(const draw of names.reverse())draw();
    for(const dot of markers)if(dot.main||!labelBoxes.some(b=>overlap(dot,b)))dot.draw();
    const occupied=[];
    for(const army of armies){
      if(army.node>=0)continue;
      const [ax,ay]=point(army.x,army.y);
      if(!visible([ax,ay]))continue;
      let x=ax,y=ay;
      const [bright,bg]=badges(army.side);
      const main=army.id===leader;
      if(overview){
        ellipse(x,y,main?6:4,main?'#ffdf91':bright,'#1e1924',1.6);continue;
      }
      const blocked=(a,b)=>a<19||a>W-19||b<26||b>H-18||
        spots.some(([tx,ty])=>Math.abs(a-tx)<47&&b>ty-42&&b<ty+52)||
        occupied.some(([tx,ty])=>Math.abs(a-tx)<38&&Math.abs(b-ty)<48);
      if(blocked(x,y)){
        const sign=x<W/2?1:-1;
        const offsets=[[0,-45],[0,54],[47,0],[-47,0],[52,0],[-52,0],[48,-30],[-48,-30],[48,29],[-48,29]];
        const place=offsets.find(([ox,oy])=>!blocked(ax+ox*sign,ay+oy));
        if(place){
          x+=place[0]*sign;y+=place[1];
          line(g,ax,ay,x,y,'#1a1628',2.5);line(g,ax,ay,x,y,'#ffe9b1',1.2);
        }else if(!main){ellipse(ax,ay,6,bright,bg,2);continue}
      }
      occupied.push([x,y]);
      ellipse(x,y,14,'#201929b0',main?'#ffe09a':bright,2);
      const general=heroes.get(costume(army));
      if(general)g.drawImage(general,0,40*(army.portrait?.dye||0),40,40,x-20,y-35,40,40);
      tag(x,y+10,36,18,main?'#ffe09a':bg,bright,String(army.strength),main?'#2a1717':'white',12);
    }
    const zoomed=zoomLevel>1.01;
    if(zoom.dataset.zoomed!==String(zoomed)){
      zoom.dataset.zoomed=String(zoomed);zoom.innerHTML=icon(zoomed?'expand':'plus');
      zoom.setAttribute('aria-label',zoomed?'지도 전체 보기':'지도 확대');
    }
  }
// Keep a touched location under the user's fingertips while pinching.
  function magnify(k,x=0,y=0){
    const n=clamp(zoomLevel*k,1,wide?5.5:2.8),q=n/zoomLevel;
    dx=x+(dx-x)*q;dy=y+(dy-y)*q;zoomLevel=n;
    schedule();
  }
  zoom.onclick=()=>{
    if(zoomLevel>1.01){zoomLevel=1;dx=dy=0;schedule()}
    else if(wide)focus(chosen);
    else magnify(1.7);
  };
  // At continent scale the 44px hit boxes may overlap. Select the nearest actual settlement.
  cities.addEventListener('click',e=>{
    if(!e.detail||ignoreClick)return;
    const rect=cities.getBoundingClientRect();
    const x=e.clientX-rect.left,y=e.clientY-rect.top;
    const label=captions.find(b=>Math.abs(b.x-x)<=b.w/2+2&&Math.abs(b.y-y)<=b.h/2+2);
    if(label){
      e.stopPropagation();if(overview)focus(label.id);select(label.id);return;
    }
    if(!overview)return;
    let hit=-1,dist=25;
    dots.forEach(([u,v],i)=>{const d=Math.hypot(u-x,v-y);if(d<dist){dist=d;hit=i}});
    if(hit<0)return;
    e.stopPropagation();focus(hit);select(hit);
  },true);
  cities.onpointerdown=e=>{
    fingers.set(e.pointerId,{x:e.clientX,y:e.clientY,u:e.clientX,v:e.clientY});
    multi=fingers.size>1;
    ignoreClick=multi;
  };
  cities.onpointermove=e=>{
    const f=fingers.get(e.pointerId);if(!f)return;
    if(!ignoreClick&&Math.hypot(e.clientX-f.u,e.clientY-f.v)<6)return;
    if(!ignoreClick&&cities.setPointerCapture) cities.setPointerCapture(e.pointerId);
    ignoreClick=true;
    if(fingers.size===2){
      const other=[...fingers.values()].find(t=>t!==f);
      const a=Math.hypot(f.x-other.x,f.y-other.y),b=Math.hypot(e.clientX-other.x,e.clientY-other.y);
      const rect=cities.getBoundingClientRect();
      if(a>12&&b>12)magnify(b/a,(f.x+other.x-W)/2-rect.left,(f.y+other.y-H)/2-rect.top);
    }else if(!multi){dx+=e.clientX-f.x;dy+=e.clientY-f.y;schedule()}
    f.x=e.clientX;f.y=e.clientY;
  };
  const up=e=>{fingers.delete(e.pointerId);if(!fingers.size)multi=false};
  for(const name of ['pointercancel','pointerup','lostpointercapture'])cities.addEventListener(name,up);
  cities.onwheel=e=>{e.preventDefault();magnify(Math.exp(-e.deltaY*.001))};
  if('ResizeObserver'in window)new ResizeObserver(schedule).observe(atlas);
  window.addEventListener('resize',schedule);
  document.fonts?.ready.then(schedule);

  return {preload,reset,update,focus,center};
}
