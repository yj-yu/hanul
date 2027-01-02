import {cultures} from './cultures.js';
import {Q,STRIDE,unitCount,placeBadges,badgeAt} from './tactics.js';
const A='#80f4df', B='#ff967c', GOLD='#ffe2a0', tau=Math.PI*2, mix=(a,b,t)=>a+(b-a)*t;
export const clamp=(v,a,b)=>Math.max(a,Math.min(v,b));
const ground=['plain','forest','hills','road','shallow','water','marsh','battle-slate-v2','road','road','road','battle-slate-v2','battle-slate-v2'];
const bases=['plain','plain','plain','plain','plain','hills','steppe','desert','plain'];
const cache=new Map();
const art=async k=>{
  if(!cache.has(k)){
    const img=new Image();img.src='./art/'+k+(k.startsWith('army/')?'.webp':'.png');
    cache.set(k,img.decode().then(()=>img).catch(e=>{cache.delete(k);throw e}));
  }
  return cache.get(k);
};
const circle=(g,x,y,r)=>{g.beginPath();g.arc(x,y,r,0,tau)};
function seedRand(z){return ()=>{z=(Math.imul(z,1664525)+1013904223)>>>0;return z/4294967296}}
const terrainPixels=14, depth=.73;
const weatherSeed=seedRand(2027);
const weatherParticles=Array.from({length:140},()=>[weatherSeed(),weatherSeed(),weatherSeed(),weatherSeed()]);

// Roll the native field into one reusable, dithered terrain surface.
// The texture changes at the actual boundaries that affect bow fire and speed.
function paintTerrain(map,textures,terrain,seed){
  const c=document.createElement('canvas'),p=terrainPixels,d=200*p,rnd=seedRand(seed);
  c.width=c.height=d;
  const g=c.getContext('2d',{alpha:false});
  g.imageSmoothingEnabled=false;
  const masks=ground.map((v,i)=>g.createPattern(textures[i?v:bases[terrain]],'repeat'));
  g.fillStyle=masks[0];g.fillRect(0,0,d,d);
  const hills=[],trees=[],stones=[],fords=[],banks=[];
  for(let y=0;y<200;y++){
    for(let x=0;x<200;x++){
      const k=map[y*200+x],u=x*p,v=y*p;
      if(k){
        g.fillStyle=masks[k]||masks[0];g.fillRect(u,v,p,p);
        if(k===1&&rnd()<.13)trees.push([u+p*rnd(),v+p*rnd(),.68+.9*rnd()]);
        if(k===4||k===5)fords.push([u,v]);
        if(k===2&&rnd()<.09)hills.push([u,v]);
        if((k===11||k===12||k===2)&&rnd()<.23)stones.push([u,v]);
        if(k===3||k===4||k===5||k===6||k===1){
          for(const [dx,dy] of [[1,0],[-1,0],[0,-1],[0,1]]){
            if(x+dx<0||x+dx>=200||y+dy<0||y+dy>=200) continue;
            const other=map[(y+dy)*200+x+dx];
            if(k!==other&&other!==undefined)banks.push([u,v,dx,dy,k,other]);
          }
        }
      }
    }
  }
  for(const [u,v,dx,dy,k,other] of banks){
    const x=u+(dx===1?p:0),y=v+(dy===1?p:0);
    g.fillStyle=masks[k];g.globalAlpha=.43;
    for(let i=0;i<p;i+=2){
      const l=2+Math.floor(rnd()*5);
      g.fillRect(x+(dx<0?-l:0)+(dx?0:i),y+(dy<0?-l:0)+(dy?0:i),dx?l:2,dy?l:2);
    }
    if(k===5&&other!==4){
      g.fillStyle=dy<0?'#102536':'#b5ecce';
      g.fillRect(x+(dx?-1:0),y+(dy?-1:0),dx?3:p,dy?3:p);
    }
    g.globalAlpha=1;
  }
  for(const [x,y] of fords){
    if(rnd()>.2) continue;
    g.fillStyle=rnd()>.5?'#cfdcca69':'#06485d52';
    g.fillRect(x+(rnd()*p|0),y+(rnd()*p|0),3+(rnd()*9|0),2);
  }
  for(const [x,y] of hills){
    const glow=g.createRadialGradient(x,y,1,x,y,50);
    glow.addColorStop(0,'#ffdd7624');glow.addColorStop(1,'#f9bd5100');
    g.fillStyle=glow;g.fillRect(x-50,y-50,100,100);
  }
  // The small tree, brush and stone sprites are also part of the game's terrain atlas.
  const decor=(id,x,y,r)=>g.drawImage(textures.decor,id*24,0,24,26,Math.floor(x-r*.5),Math.floor(y-r*.8),r,r*1.08);
  for(let i=0;i<4550;i++){
    const x=(rnd()*d)|0,y=(rnd()*d)|0;
    if(map[(y/p|0)*200+(x/p|0)]!==0)continue;
    if(rnd()<.25)decor(terrain===7?3:5+(rnd()*6|0),x,y,Math.round(6+rnd()*10));
    else{g.fillStyle=rnd()>.38?'#ecd27462':'#34432c80';g.fillRect(x,y,3,2);g.fillRect(x+4,y-2,2,2)}
  }
  for(const [x,y] of stones)decor(3+(rnd()*2|0),x,y,Math.round(14+rnd()*16));
  for(const [x,y,r] of trees){
    g.fillStyle='#0f21165e';g.beginPath();g.ellipse(x-5,y,16*r,8*r,0,0,tau);g.fill();
    decor(rnd()<.35?1:0,x,y,Math.round(28*r));
  }
  // A broad gradient across the field adds warm sun and cool valley shade.
  const sun=g.createLinearGradient(0,d,d,0);
  sun.addColorStop(0,'#14244047');sun.addColorStop(.5,'#fb91200a');sun.addColorStop(1,'#ffca6b40');
  g.fillStyle=sun;g.fillRect(0,0,d,d);
  return c;
}

export class Field {
  constructor(canvas,effect) {
    this.canvas=canvas;
    this.g=canvas.getContext('2d',{alpha:false});
    this.effect=effect;
    this.active=false;
    this.reduce=matchMedia('(prefers-reduced-motion: reduce)').matches;
    this.w=360;this.h=480;this.cx=66;this.cy=100;this.scale=12;
    this.zoom=1;this.focus=true;this.wide=false;this.badges=[];this.orders=false;this.mask=63;this.goal=null;
    this.resize();
    this.observer=new ResizeObserver(()=>this.resize());
    this.observer.observe(canvas);
  }
  resize(){
    const r=this.canvas.getBoundingClientRect();
    if(!r.width||!r.height)return;
    this.w=r.width;this.h=r.height;
    const s=Math.min(devicePixelRatio||1,2.4);
    this.canvas.width=Math.round(this.w*s);this.canvas.height=Math.round(this.h*s);
    this.g.setTransform(this.canvas.width/this.w,0,0,this.canvas.height/this.h,0,0);
    this.updateScale();this.vignette=null;
    if(this.active)this.paint(performance.now());
  }
  updateScale(){
    if(this.wide){
      // Top-down tactics. Keep both edges clear of the thumb controls.
      const height=Math.max(this.h*.58,this.h-120);
      this.scale=Math.min((this.w-12)/200,height/(200*depth));
      this.sy=Math.min(this.scale,height/200);
    }else{
      this.scale=(this.w/360)*clamp(this.zoom,.38,1.95)*(this.orders?7.15:14.5);
      this.sy=this.scale*depth;
    }
  }
  async setup(event,opts,progress,current=()=>true) {
    const {ids,frame,map}=event;
    const portraits=opts.border&&opts.commanders||[];
    const roster=[...ids,...[opts.left,opts.right].map((n,i)=>{
      const model=portraits[i];
      return model?cultures[n].sheets[model.female?'f':'m']:'general_'+cultures[n].id;
    })];
    this.uniforms=[0,1].map(i=>(portraits[i]?.dye||0)&3);
    const files=new Set([...ground,'decor',bases[opts.terrain]]);
    for(const id of roster){files.add('army/'+id+'_front');files.add('army/'+id+'_rear')}
    const textures={};let n=0;
    await Promise.all([...files].map(async key=>{textures[key]=await art(key);progress(++n/files.size)}));
    if(!current())return;
    this.sheets=roster.map(id=>[textures['army/'+id+'_front'],textures['army/'+id+'_rear']]);
    this.map=map;
    this.land=paintTerrain(map,textures,opts.terrain,opts.seed);
    this.weather=opts.weather;
    this.now=frame;this.old=frame;this.t=performance.now();this.last=this.t;
    this.allyCount=unitCount(frame);
    this.first=Q+frame[4]*STRIDE;
    this.plan=[];
    this.after=this.first+frame[5]*8;
    this.hurt=new Float64Array(frame[5]+2);
    this.attack=new Float64Array(frame[5]+2);
    this.death=new Float64Array(frame[5]+2);
    this.effects=[];this.labels=[];this.wave=0;this.impact=0;
    this.zoom=1;this.wide=false;this.badges=[];this.orders=false;this.focus=true;this.goal=null;
    this.cx=frame[8]+2;this.cy=frame[9];
    this.active=true;
    this.resize();
  }
  destroy(){
    this.active=false;
    if(this.land){this.land.width=this.land.height=1;this.land=null}
    this.now=this.old=this.sheets=this.map=null;
    this.effects=[];
    // Avoid keeping several complete sets of decoded army sprites on a phone.
    for(const key of cache.keys())if(key.startsWith('army/'))cache.delete(key);
  }
  project(x,y){return [(x-this.cx)*this.scale+this.w/2,(y-this.cy)*this.sy+this.h/2]}
  badge(x,y,able){
    if(!this.wide)return -1;
    const r=this.canvas.getBoundingClientRect();
    return badgeAt(this.badges,x-r.left,y-r.top,able);
  }
  point(x,y){
    const r=this.canvas.getBoundingClientRect();
    const u=(x-r.left-this.w/2)/this.scale+this.cx,v=(y-r.top-this.h/2)/this.sy+this.cy;
    if(this.wide&&(u<0||v<0||u>200||v>200))return null;
    return [clamp(u,1,199),clamp(v,1,199)];
  }
  home(){this.focus=true;this.wide=false;this.zoom=1;this.updateScale()}
  overview(){
    if(this.wide){this.home();return}
    this.focus=false;this.wide=true;this.cx=100;this.cy=100;this.updateScale();
  }
  move(dx,dy){
    if(this.wide)return;
    this.focus=false;
    this.cx=clamp(this.cx-dx/this.scale,0,200);this.cy=clamp(this.cy-dy/this.sy,0,200);
  }
  pinch(factor){
    if(this.wide && factor>1){this.wide=false;this.zoom=.44}
    this.zoom=clamp(this.zoom*factor,.38,1.95);this.updateScale();
  }
  setOrders(on){this.orders=on;this.updateScale()}
  pin(x,y,color=GOLD){this.effects.push({x,y,t:performance.now(),color,lifetime:720,r:3})}
  update(frame,speed){
    if(!this.active)return;
    const t=performance.now(),old=this.now;
    this.old=old;this.now=frame;this.t=t;this.period=50/speed;
    let hits=0;
    for(let i=0,j=this.first;i<frame[5];i++,j+=8) {
      if(frame[j+4]<old[j+4]){this.hurt[i]=t;hits++}
      if(frame[j+5]>old[j+5])this.attack[i]=t;
      if(frame[j+2]===2&&old[j+2]<2)this.death[i]=t;
    }
    for(let k=0;k<2;k++){
      const j=8+k*18,idx=frame[5]+k;
      if(frame[j+3]<old[j+3]){
        this.hurt[idx]=t;
        if(!k){this.impact=t;this.effect('impact')}
        this.labels.push({x:frame[j],y:frame[j+1],n:old[j+3]-frame[j+3],t,color:k?GOLD:'#ffac83'});
      }
      if(frame[j+7]>old[j+7]){this.attack[idx]=t;this.effect(k?'counter':'slice')}
      for(const [s,r,color] of [[10,7,GOLD],[11,9,A],[12,10,'#bdaeff']]){
        if(frame[j+s]>old[j+s]&&frame[j+s]>1) {
          this.effects.push({x:frame[j],y:frame[j+1],t,color,lifetime:850,r});
          if(!k)this.effect('draw');
        }
      }
      if(frame[j+9]>old[j+9]&&!k)this.effect('turn');
    }
    if(hits&&Math.random()<.33)this.effect('impact',.15);
  }
}
Field.prototype.paint=function(t){
  if(!this.active||!this.now||!this.land)return;
  const g=this.g, w=this.w,h=this.h,p=this.now,a=this.old;
  const dt=clamp(t-this.last,0,70);this.last=t;
  const blend=clamp((t-this.t)/(this.period||50),0,1);
  const pos=i=>mix(a[i],p[i],blend);
  const s=this.scale,sy=this.sy,mini=this.wide;
  if (this.focus&&!mini) {
    let x=pos(8),y=pos(9);
    if(!p[24]){
      for(let q=0;q<p[4];q++){
        const j=Q+q*STRIDE;
        if(!p[j+3]&&p[j+4]>0){x=pos(j);y=pos(j+1);break}
      }
    }
    const follow=this.reduce?1:1-Math.exp(-dt/88);
    this.cx=mix(this.cx,x+Math.cos(p[10])*(this.orders?3:1.25),follow);
    this.cy=mix(this.cy,y,follow);
  }
  const clipX=Math.min(100,w/(s*2)),clipY=Math.min(100,h/(sy*2));
  this.cx=clamp(this.cx,clipX,200-clipX);this.cy=clamp(this.cy,clipY,200-clipY);
  const left=w/2-this.cx*s,top=h/2-this.cy*sy;
  const project=(x,y)=>[left+x*s,top+y*sy];
  g.fillStyle='#15192b';g.fillRect(0,0,w,h);g.save();
  if(!this.reduce && this.impact && t-this.impact<132){
    const mag=1-(t-this.impact)/132;
    g.translate(Math.sin(t*.09)*mag*2.5,Math.cos(t*.13)*mag*1.7);
  }
  g.imageSmoothingEnabled=mini||s<5;
  g.drawImage(this.land,left,top,s*200,sy*200);
  if(mini){g.strokeStyle='#d6b976';g.lineWidth=1;g.strokeRect(left,top,s*200,sy*200)}
  if(this.weather===1||this.weather===2){g.fillStyle='#203c5960';g.fillRect(0,0,w,h)}
  if(this.weather===3){g.fillStyle='#cde3ed65';g.fillRect(0,0,w,h)}
  const fighters=[],banners=[];
  const squadColors=[];
  for(let q=0;q<p[4];q++){
    const j=Q+q*STRIDE,side=p[j+3],color=side?B:A;
    squadColors.push(color);
    if(!p[j+4]||p[j+9])continue;
    const [x,y]=project(pos(j),pos(j+1));
    const select=!side&&!!(this.mask&(1<<q));
    const draft=this.plan[q];
    if(!side&&this.orders&&(draft?.order??p[j+8])===1&&p[j+7]<2){
      const [u,v]=draft?.move?project(...draft.move):project(p[j+14],p[j+15]);
      g.strokeStyle=draft?.move||select?'#ffeba8':'#bafdeb';g.lineWidth=draft?.move?2.2:1.6;
      g.beginPath();g.setLineDash([5,5]);g.lineDashOffset=-t/55;
      g.moveTo(x,y);g.lineTo(u,v);g.stroke();g.setLineDash([]);
      circle(g,u,v,6);g.stroke();
      if(draft?.move){
        circle(g,u,v,3);g.fillStyle=GOLD;g.fill();
      }
    }
    if(x<-36||y<-45||x>w+36||y>h+56)continue;
    if(!side&&select&&this.orders){
      g.fillStyle='#73f5de25';g.strokeStyle='#a5fff6ad';g.lineWidth=1.4;
      g.beginPath();g.ellipse(x,y,4*s,3*sy,0,0,tau);g.fill();g.stroke();
    }
    if(p[j+16]||p[j+17]){
      const glow=g.createRadialGradient(x,y,0,x,y,10*sy);
      glow.addColorStop(0,p[j+17]?'#d4c9f580':'#8cd3ff73');glow.addColorStop(1,'#999ef700');
      g.fillStyle=glow;g.fillRect(x-10*sy,y-10*sy,20*sy,20*sy);
    }
    banners.push({x,y,color,side,q,select,hp:p[j+4]/p[j+5],state:p[j+7]});
  }
  const heroPos=project(pos(8),pos(9));
  if(this.orders&&p[24]){
    g.beginPath();g.ellipse(...heroPos,s*8,sy*8,0,0,tau);
    g.fillStyle='#fce9930d';g.fill();g.strokeStyle='#ffe5a499';
    g.setLineDash([3,5]);g.lineWidth=1.3;g.stroke();g.setLineDash([]);
  }
  if(this.goal && p[24]){
    const [x,y]=project(...this.goal);
    g.setLineDash([3,5]);g.strokeStyle='#ffe69fdb';g.lineWidth=1.8;
    g.beginPath();g.moveTo(...heroPos);g.lineTo(x,y);g.stroke();g.setLineDash([]);
    circle(g,x,y,8+Math.sin(t*.01)*1.5);g.stroke();
  }
  const soldierSize=clamp(s*1.5,5,41);
  for(let i=0,j=this.first;i<p[5];i++,j+=8){
    const q=p[j+3],k=Q+q*STRIDE;
    if(p[j+2]===3||p[k+9])continue;
    const dead=p[j+2]===2;
    if(dead&&t-this.death[i]>2500)continue;
    const x=left+pos(j)*s,y=top+pos(j+1)*sy;
    if(x<-soldierSize||x>w+soldierSize||y<-6||y>h+soldierSize)continue;
    const side=p[k+3],moving=Math.abs(p[j]-a[j])+Math.abs(p[j+1]-a[j+1])>.005;
    const facing=moving?Math.atan2(p[j+1]-a[j+1],p[j]-a[j]):p[k+2];
    fighters.push({x,y,q,idx:i,side,color:squadColors[q],size:soldierSize,facing,moving,dead,hero:false,selected:!side&&this.orders&&(this.mask&1<<q)});
  }
  for(let k=0;k<2;k++){
    const j=8+18*k,idx=p[5]+k;
    if(!p[j+16])continue;
    const [x,y]=project(pos(j),pos(j+1));
    const moving=Math.abs(p[j]-a[j])+Math.abs(p[j+1]-a[j+1])>.003;
    fighters.push({x,y,q:p[4]+k,idx,side:k,color:k?B:GOLD,size:clamp(s*2.95,14,62),facing:p[j+2],
      moving,hero:true,hp:p[j+3]/p[j+4],dash:p[j+8]});
  }
  fighters.sort((a,b)=>a.y-b.y || (a.hero?1:0)-(b.hero?1:0));
  g.imageSmoothingEnabled=false;
  if(!mini){
    g.fillStyle='#090f1e63';
    for(const u of fighters){
      if(u.dead)continue;
      g.beginPath();g.ellipse(u.x-u.size*.06,u.y,u.size*.31,u.size*.10,-.1,0,tau);g.fill();
      if(u.hero||u.selected){
        g.strokeStyle=u.hero?u.color:'#84f5ddcf';g.lineWidth=u.hero?2:1;
        g.beginPath();g.ellipse(u.x,u.y,u.size*.44,u.size*.19,0,0,tau);g.stroke();
      }
    }
  }
  for (const u of fighters) {
    const {x,y,idx,side,size:z,hero,dead,facing,color,q,moving}=u;
    if(mini&&!hero){
      if(!dead){g.fillStyle=color;g.fillRect(x-1,y-1,2,2)}
      continue;
    }
    const strike=this.attack[idx]?t-this.attack[idx]:999;
    const hit=this.hurt[idx]?t-this.hurt[idx]:999;
    const rear=Math.sin(facing)<-.36?1:0;
    const sheet=this.sheets[q][rear], row=hero?this.uniforms[side]:idx%4;
    const pose=dead?(t-this.death[idx]<145?18:19):hit<130?16:
      strike<270?10+Math.min(5,Math.floor(strike/45)):
      moving?1+((Math.floor((p[0]-1+blend)*.63)+idx*3)&7):0;
    if(!sheet)continue;
    const flip=Math.cos(facing)<0;
    const recoil=hit<95?1.8*(side?1:-1):0;
    const l=Math.round(x+recoil),r=Math.round(y-.9*z);
    if(dead)g.globalAlpha=clamp((2500-(t-this.death[idx]))/1700,.08,.8);
    if(flip){g.save();g.translate(l,0);g.scale(-1,1)}
    g.drawImage(sheet,pose*40,row*40,40,40,Math.round((flip?0:l)-z*.5),r,Math.round(z),Math.round(z));
    if(flip)g.restore();
    if(dead){g.globalAlpha=1;continue}
    if(hero){
      if(u.dash){
        g.lineWidth=4;g.strokeStyle='#ffe29295';g.beginPath();g.moveTo(x,y-z*.33);
        g.lineTo(x-2*s*Math.cos(facing),y-z*.33-2*sy*Math.sin(facing));g.stroke();
      }
      if(strike<220){
        const angle=facing-.93+1.86*strike/220;
        g.strokeStyle='#ffe6a9';g.lineWidth=3;
        g.beginPath();g.arc(x,y-z*.4,z*.61,angle-.63,angle+.42);g.stroke();
        g.strokeStyle='#fffde6a1';g.lineWidth=1;
        g.beginPath();g.arc(x,y-z*.4,z*.69,angle-.92,angle+.62);g.stroke();
      }
    }
    if(hit<128){
      g.fillStyle='#ffe5a5';g.fillRect(x-1,y-z*.52,3,3);
      const age=hit/128;g.strokeStyle='#ff996d';g.lineWidth=1.5;
      for(let m=0;m<3;m++){
        const k=idx+m*2.1,xx=Math.cos(k)*(z*.48)*age,yy=Math.sin(k)*(z*.48)*age;
        g.beginPath();g.moveTo(x+xx,y-z*.45+yy);g.lineTo(x+xx*1.6,y-z*.45+yy*1.6);g.stroke();
      }
    }
  }
  for(let j=this.after; j<this.after+8*p[6]; j+=8){
    const dx=p[j+2]-p[j],dy=p[j+3]-p[j+1];
    const f=clamp((p[j+4]-p[j+5]+blend)/Math.max(1,p[j+4]),0,1);
    const arc=Math.min(6,Math.hypot(dx,dy)*.16);
    const x=left+(p[j]+dx*f)*s, y=top+(p[j+1]+dy*f-4*f*(1-f)*arc)*sy;
    if(x<-15||x>w+15||y<-20||y>h+15)continue;
    g.strokeStyle=p[j+7]?'#ffb044':'#ffe9b7';g.lineWidth=p[j+7]?2.4:1.2;
    const d=Math.atan2((dy-arc*4*(1-2*f))*sy,dx*s);
    g.beginPath();g.moveTo(x,y);g.lineTo(x-10*Math.cos(d),y-10*Math.sin(d));g.stroke();
    g.fillStyle='#5e3922';g.fillRect(x,y,2,2);
  }
  if(p[7])for(let j=p.length-p[7];j<p.length;j++){
    const [x,y]=project(p[j]%200,p[j]/200|0);
    g.fillStyle='#fe7d31aa';g.fillRect(x,y,s,s);g.fillStyle='#ffd665d9';
    g.fillRect(x+2,y-3+Math.sin(t*.02+j)*2,s*.48,s*.9);
  }
  if(mini){
    this.badges=placeBadges(banners,fighters.filter(u=>u.hero),left,top,s*200,sy*200,this.badges);
    for(const {x,y,mark} of this.badges){
      if(Math.hypot(mark.x-x,mark.y-y)<9)continue;
      g.beginPath();g.moveTo(mark.x,mark.y);g.lineTo(x,y);
      g.strokeStyle='#111727';g.lineWidth=3;g.stroke();
      g.strokeStyle=mark.select&&this.orders?GOLD:A;g.lineWidth=1.5;g.stroke();
      circle(g,mark.x,mark.y,2.4);g.fillStyle=g.strokeStyle;g.fill();
    }
    for(const b of banners)if(b.side){
      circle(g,b.x,b.y,5.5);
      g.strokeStyle='#101629';g.lineWidth=1.3;
      g.fillStyle=b.state===2?'#aea79c':B;g.fill();g.stroke();
    }
    for(const {x,y,mark} of this.badges){
      const selected=mark.select&&this.orders;
      circle(g,x,y,mark.q>=9?10:9.5);
      g.strokeStyle=selected?GOLD:'#101629';g.lineWidth=selected?2:1.4;
      g.fillStyle=mark.state===2?'#aea79c':selected?'#0d3b45':A;
      g.fill();g.stroke();
      g.textAlign='center';g.fillStyle=selected?GOLD:'#091625';g.font='bold 12px system-ui';
      g.fillText(String(mark.q+1),x,y+4);
    }
  }else for(const mark of banners){
    const {x,y,color,side,q,select,hp,state}=mark;
    if(Math.hypot(x-heroPos[0],y-heroPos[1])<36&&!this.orders)continue;
    const size=this.orders?1:.83;
    g.save();g.translate(x,y-soldierSize*.82);g.scale(size,size);
    g.fillStyle='#0c15269a';g.fillRect(-9,-20,2,24);
    g.fillStyle=state===2?'#b3ac9d':side?'#a53430':'#166669';g.strokeStyle=select&&this.orders?GOLD:'#1b1420';g.lineWidth=1;
    g.beginPath();g.moveTo(-8,-21);g.lineTo(12,-21);g.lineTo(9,-15);g.lineTo(12,-8);g.lineTo(-8,-8);g.closePath();g.fill();g.stroke();
    g.fillStyle=select&&this.orders?GOLD:color;g.font='bold 11px sans-serif';g.textAlign='center';g.fillText(''+(side?q-this.allyCount+1:q+1),1,-11);
    g.fillStyle='#0f1924';g.fillRect(-9,-5,20,4);g.fillStyle=color;g.fillRect(-8,-4,18*hp,2);g.restore();
  }
  for(const u of fighters)if(u.hero){
    const {x,y,size:z,side,color}=u;
    if(x<0||x>w||y<0||y>h)continue;
    const sy=y-z-9;
    if(!side){
      const v=sy+(this.reduce?0:2*Math.sin(t*.006));
      g.fillStyle='#ffdf83';g.strokeStyle='#653911';g.lineWidth=1.5;
      g.beginPath();g.moveTo(x,v-9);g.lineTo(x+7,v-3);g.lineTo(x,v+4);g.lineTo(x-7,v-3);g.closePath();g.fill();g.stroke();
    }
    g.fillStyle='#10162a';g.fillRect(x-16,sy+7,32,5);g.fillStyle=color;g.fillRect(x-15,sy+8,u.hp*30,3);
  }
  this.particles(g,t);
  if(!mini)this.light(g,t);
  this.effects=this.effects.filter(e=>t-e.t<e.lifetime);
  for(const e of this.effects){
    const f=clamp((t-e.t)/e.lifetime,0,1),[x,y]=project(e.x,e.y);
    g.lineWidth=3-f*2;g.globalAlpha=1-f;g.strokeStyle=e.color;
    g.beginPath();g.ellipse(x,y,e.r*s*(.12+f),e.r*sy*(.12+f),0,0,tau);g.stroke();
  }
  this.labels=this.labels.filter(e=>t-e.t<690);
  g.font='bold 15px system-ui';g.textAlign='center';
  for(const e of this.labels){
    const f=(t-e.t)/690,[x,y]=project(e.x,e.y);
    g.globalAlpha=clamp(2-f*2,0,1);g.strokeStyle='#1b1429';g.lineWidth=3;
    g.strokeText('−'+e.n,x+22,y-40-18*f);g.fillStyle=e.color;g.fillText('−'+e.n,x+22,y-40-18*f);
  }
  g.globalAlpha=1;
  g.restore();
};
Field.prototype.light=function(g,t){
  const w=this.w,h=this.h;
  if(!this.vignette){
    const shade=g.createRadialGradient(w*.5,h*.48,Math.min(w,h)*.2,w*.5,h*.48,Math.hypot(w,h)*.58);
    shade.addColorStop(0,'#120e2500');shade.addColorStop(.7,'#13132319');shade.addColorStop(1,'#090c225c');
    this.vignette=shade;
    const sun=g.createLinearGradient(w,0,0,h);
    sun.addColorStop(0,'#ffd89148');sun.addColorStop(.43,'#f4b75d03');sun.addColorStop(.77,'#0916450b');sun.addColorStop(1,'#12264b5d');
    this.sun=sun;
  }
  if(!this.weather){g.fillStyle=this.sun;g.fillRect(0,0,w,h)}
  g.fillStyle=this.vignette;g.fillRect(0,0,w,h);
  if(!this.reduce && this.impact && t-this.impact<200){
    const d=1-(t-this.impact)/200;
    g.lineWidth=15;g.strokeStyle='rgba(202,62,37,'+(d*.35)+')';g.strokeRect(0,0,w,h);
  }
};
Field.prototype.particles=function(g,t){
  const w=this.w,h=this.h;
  if(this.weather===2){
    for(let i=0;i<3;i++){
      const f=this.reduce?0:t*.00018;
      const x=w*(.5+Math.sin(i*2.4+f)*.5),y=h*(.16+.36*i);
      const halo=g.createRadialGradient(x,y,0,x,y,w*.76);
      halo.addColorStop(0,'#d6dfdd63');halo.addColorStop(1,'#d6dfdd00');
      g.fillStyle=halo;g.fillRect(0,0,w,h);
    }
    return;
  }
  if(this.reduce||this.wide)return;
  const cold=this.weather===3,rain=this.weather===1;
  g.strokeStyle='#c2dcf881';g.lineWidth=.95;g.beginPath();
  for(let i=0;i<(rain?140:cold?94:24);i++){
    const [px,py,v,a]=weatherParticles[i];
    const h1=h+48,w1=w+54;
    const y=(((py*h1+t*(rain?.59:cold?.044:-.023)*(.6+v))%h1)+h1)%h1-22;
    const x=((px*w1+.018*t+Math.sin(a*4+t*.0015)*14)%w1)-27;
    if(rain){g.moveTo(x,y);g.lineTo(x-4,y+12)}
    else{
      g.fillStyle=cold?'#f2faffca':a>.67?'#ffdec09a':'#fff69165';
      const n=cold?1.45+v*2:.8+1.6*v;
      g.fillRect(x,y,n,n);
    }
  }
  if(rain)g.stroke();
};
