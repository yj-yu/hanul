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
  ['#81f5e1','#12404a','#299e92'],
  ['#ffb191','#532634','#c44d43'],
  ['#e2e3d4','#35313b','#8d8991'],
];

export function createAtlas({$,icon,select}){
  const atlas=$('atlas'),canvas=$('terrain'),cities=$('cities'),zoom=$('mapZoom');
  const g=canvas.getContext('2d',{alpha:false});
  const fingers=new Map();
  let art,loading,board,chosen,leader,zoomLevel=1,dx=0,dy=0,W=0,H=0,frame=0;
  let multi=false,ignoreClick=false;
  function preload(){
    if(!loading)loading=Promise.all([
      loadImage('data/border_war.png'),json('data/border_war.json'),
      loadImage('data/manor.png'),json('data/manor.json'),
      loadImage('art/army/general_hanmoe_front.webp'),
      loadImage('art/army/general_cheonwon_front.webp')
    ]).then(([world,scale,houses,info,...generals])=>{
      art={world,scale,houses,pieces:info.pieces,generals};schedule();
    }).catch(err=>{loading=null;throw err});
    return loading;
  }
  function reset(){
    fingers.clear();multi=false;dx=dy=0;zoomLevel=1;
    cities.replaceChildren();
    schedule();
  }
  function update(data,town,army){
    board=data;chosen=town;leader=army;
    if(cities.childElementCount!==board.towns.length){
      cities.replaceChildren();
      for(const t of board.towns){
        const b=document.createElement('button');
        b.dataset.town=t.id;
        b.onclick=e=>{if(!ignoreClick||!e.detail)select(t.id)};
        cities.append(b);
      }
    }
    schedule();
  }
  const schedule=()=>{
    if(!frame)frame=requestAnimationFrame(()=>{frame=0;paint()});
  };
  function paint(){
    if(!board||!art||$('realm').hidden)return;
    const rect=atlas.getBoundingClientRect(),dpr=Math.min(2,window.devicePixelRatio||1);
    if(!rect.width||!rect.height)return;
    W=Math.round(rect.width);H=Math.round(rect.height);
    const pw=Math.round(W*dpr),ph=Math.round(H*dpr);
    if(canvas.width!==pw||canvas.height!==ph){canvas.width=pw;canvas.height=ph}
    g.setTransform(dpr,0,0,dpr,0,0);
    const {side,towns,armies}=board;
    const angle=68*Math.PI/180+side*Math.PI,c=Math.cos(angle),s=Math.sin(angle);
    const ret=(x,y)=>[x*c-y*s,x*s+y*c];
    const pos=towns.map(t=>ret(t.x,t.y)),xs=pos.map(p=>p[0]),ys=pos.map(p=>p[1]);
    const left=Math.min(...xs),right=Math.max(...xs),top=Math.min(...ys),bottom=Math.max(...ys);
    const small=H<385||W<349;
    const size=clamp(Math.min(W/384,H/471),.78,1.23);
    const mx=Math.max(34,43*size),my=small?34:46*size;
    const width=Math.max(W,295),height=Math.max(H,322);
    const sx=(width-2*mx)*zoomLevel/(right-left);
    const sy=(height-my*2+9)*zoomLevel/(bottom-top);
    const bx=(width*zoomLevel-W)/2,by=(height*zoomLevel-H)/2;
    dx=clamp(dx,-bx,bx);dy=clamp(dy,-by,by);
    const tx=W/2+dx-(left+right)*sx/2,ty=H/2+dy+5-(top+bottom)*sy/2;
    const point=(x,y)=>[Math.round(tx+(x*c-y*s)*sx),Math.round(ty+(x*s+y*c)*sy)];
    const spots=towns.map(t=>point(t.x,t.y));
    const {originX,originY,pixelsPerUnit}=art.scale;
    g.fillStyle='#18314f';g.fillRect(0,0,W,H);
    g.save();
    g.translate(tx,ty);g.scale(sx,sy);g.rotate(angle);
    g.imageSmoothingEnabled=true;
    g.drawImage(art.world,originX,originY,art.scale.width/pixelsPerUnit,art.scale.height/pixelsPerUnit);
    g.restore();
    const wash=g.createRadialGradient(W/2,H/2,W*.22,W/2,H/2,Math.hypot(W,H)*.54);
    wash.addColorStop(0,'#eddba808');wash.addColorStop(.65,'#17253521');wash.addColorStop(1,'#0c132870');
    g.fillStyle=wash;g.fillRect(0,0,W,H);
    const active=armies.find(a=>a.id===leader);
    const sideOf=f=>f===side?0:f<0?2:1;

    // All links in the scenario are usable, including unpaved trails.
    g.lineJoin='round';g.lineCap='round';
    const road=(a,b)=>{
      g.beginPath();g.moveTo(...a);g.lineTo(...b);
      g.strokeStyle='#281c24b8';g.lineWidth=3.5;g.stroke();
      g.setLineDash([3,4]);g.lineWidth=1.65;g.strokeStyle='#fae1ae';g.stroke();g.setLineDash([]);
    };
    for(const t of towns)for(const target of t.links){
      if(target>t.id)road(spots[t.id],spots[target]);
    }
    if(active?.state===1){
      const way=[active.edge,...active.path].filter(i=>i>=0);
      g.beginPath();g.moveTo(...point(active.x,active.y));
      for(const index of way)g.lineTo(...spots[index]);
      g.lineWidth=5;g.strokeStyle='#50311e';g.stroke();
      g.setLineDash([6,4]);g.lineWidth=3;g.strokeStyle='#ffdf82';g.stroke();g.setLineDash([]);
    }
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
    g.imageSmoothingEnabled=false;
    for(const t of towns){
      const [x,y]=spots[t.id],mine=t.owner===side,focus=t.id===chosen;
      const [bright,bg,cloth]=palettes[sideOf(t.owner)];
      const r=(t.capital?23:18)*size;
      const fs=clamp(Math.round(14*size),12,17),bw=Math.max(42,t.name.length*fs+15);
      const row=y+Math.round(14*size);
      if(focus){
        ellipse(x,y+1,r+8,'#371d2961','#633e25',5);
        ellipse(x,y+1,r+8,null,'#ffe08b',2.7);
      }
      ellipse(x,y,r+2,'#1d1e2acc',bright,1.3);
      const type=t.capital?'hall':t.walls>=2?'barracks':t.terrain===1?'granary':'tile_house';
      if(!t.capital){
        glyph('house',x-r*.55,y+1,14*size);
        glyph('tile_house',x+r*.55,y+1,14*size);
      }
      glyph(type,x,y+3,t.capital?33*size:23*size);
      const xf=Math.round(x+r*.75),yf=Math.round(y-28*size);
      g.beginPath();g.moveTo(xf,y-2);g.lineTo(xf,yf);g.strokeStyle='#291e25';g.lineWidth=2;g.stroke();
      g.beginPath();g.moveTo(xf,yf);g.lineTo(xf+11,yf+1);g.lineTo(xf+8,yf+5);
      g.lineTo(xf+11,yf+9);g.lineTo(xf,yf+8);g.closePath();
      g.lineWidth=1.3;g.strokeStyle='#1a202b';g.stroke();g.fillStyle=cloth;g.fill();
      g.fillStyle=bright;g.fillRect(xf+2,yf+2,2,4);
      tag(x,row,bw,fs+8,focus?'#ffe19d':bg,focus?'#603b1b':bright,t.name,focus?'#301b16':'#fff8e5',fs);
      const here=armies.filter(a=>a.node===t.id&&a.strength>0);
      const forced=here.some(a=>a.id===leader);
      if(here.length){
        const count=here.reduce((n,a)=>n+a.strength,0);
        const center=forced||t.id===board.encounter?.region;
        const [hue,shade]=palettes[sideOf(here[0].side)];
        const crowded=here.some(a=>a.side!==here[0].side);
        const label=crowded?'교전':String(count);
        const width=label.length*8+10;
        const ay=y-Math.round((t.capital?30:25)*size);
        tag(x-Math.round(14*size),ay,width,18,center?'#ffdf91':shade,center?'#72481d':hue,label,center?'#332019':'#fff5dd',12);
      }
      const btn=cities.children[t.id],touch=Math.max(46,Math.round(62*size));
      btn.style.cssText='left:'+Math.round(x-touch/2)+'px;top:'+Math.round(y-touch/2-2)+'px;width:'+touch+'px;height:'+touch+'px';
      btn.setAttribute('aria-pressed',String(focus));
      btn.setAttribute('aria-label',t.name+(t.capital?' 수도':'')+', '+(mine?'아군':t.owner<0?'중립':'적군')+
        (here.length?', 주둔 '+here.reduce((n,a)=>n+a.strength,0)+'명':''));
      btn.tabIndex=x<0||x>W||y<0||y>H?-1:0;
    }
    const occupied=[];
    for(const army of armies){
      if(army.node>=0)continue;
      const [ax,ay]=point(army.x,army.y);
      // Put the moving banner beside a settlement, never over its name.
      // The small anchor remains at the exact simulation coordinate.
      let x=ax,y=ay;
      const blocked=(a,b)=>a<21||a>W-21||b<26||b>H-18||
        spots.some(([tx,ty])=>Math.abs(a-tx)<47&&b>ty-24&&b<ty+52)||
        occupied.some(([tx,ty])=>Math.abs(a-tx)<37&&Math.abs(b-ty)<47);
      if(blocked(x,y)){
        const sign=x<W/2?1:-1;
        const offsets=[[0,-28],[0,28],[41,0],[-41,0],[52,0],[-52,0],[48,-30],[-48,-30],[48,29],[-48,29]];
        const place=offsets.find(([ox,oy])=>!blocked(ax+ox*sign,ay+oy));
        if(place){
          x+=place[0]*sign;y+=place[1];
          g.beginPath();g.moveTo(ax,ay);g.lineTo(x,y);
          g.lineWidth=2.5;g.strokeStyle='#1a1628';g.stroke();
          g.lineWidth=1;g.strokeStyle='#ffe9b1';g.stroke();
        }
      }
      occupied.push([x,y]);
      const [bright,bg]=palettes[sideOf(army.side)];
      const chosen=army.id===leader;
      ellipse(x,y,14,'#201929b0',chosen?'#ffe09a':bright,2);
      const general=art.generals[army.culture];
      if(general)g.drawImage(general,0,0,40,40,x-19,y-33,38,38);
      tag(x,y+10,36,18,chosen?'#ffe09a':bg,bright,String(army.strength),chosen?'#2a1717':'white',12);
    }
    atlas.classList.toggle('reversed',!!side);
    const wide=zoomLevel>1.01;
    if(zoom.dataset.zoomed!==String(wide)){
      zoom.dataset.zoomed=String(wide);
      zoom.innerHTML=icon(wide?'expand':'plus');
      zoom.setAttribute('aria-label',wide?'지도 전체 보기':'지도 확대');
    }
  }
  // Keep a touched location under the user's fingertips while pinching.
  function magnify(k,x=0,y=0){
    const n=clamp(zoomLevel*k,1,2.6),q=n/zoomLevel;
    dx=x+(dx-x)*q;dy=y+(dy-y)*q;zoomLevel=n;
    schedule();
  }
  zoom.onclick=()=>magnify(zoomLevel>1.01?1/zoomLevel:1.75);
  cities.onpointerdown=e=>{
    fingers.set(e.pointerId,{x:e.clientX,y:e.clientY,u:e.clientX,v:e.clientY});
    multi=fingers.size>1;
    ignoreClick=multi;
  };
  cities.onpointermove=e=>{
    const f=fingers.get(e.pointerId);if(!f)return;
    if(!ignoreClick&&Math.hypot(e.clientX-f.u,e.clientY-f.v)<6)return;
    if(!ignoreClick) cities.setPointerCapture(e.pointerId);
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
  return {preload,reset,update};
}
