// Keep the simulation's Frame layout in one place. The second general ends at
// index 43. Each squad ends with the actual ranged and rally eligibility bits.
export const Q=44, STRIDE=19;
export const formations=['횡대','종대','산개','방원진','학익진','어린진'];
export const orders=['대기','이동','공격','후퇴','따르기'];
export const count=bits=>{let n=0;for(;bits;bits&=bits-1)n++;return n};

export function readiness(frame){
  let able=0,ranged=0,flaming=0,shaken=0,recover=0,help=0;
  for(let q=0;q<Math.min(frame[4],24);q++){
    const j=Q+STRIDE*q,bit=1<<q;
    if(frame[j+3])break;
    if(!frame[j+4])continue;
    const state=frame[j+7],flags=frame[j+18];
    if(state<2){
      able|=bit;
      if(state===1)shaken|=bit;
      if(flags&1)ranged|=bit;
      if(frame[j+12])flaming|=bit;
    }
    if(flags&2)recover|=bit;
    if(flags&4)help|=bit;
  }
  return {able,ranged,flaming,shaken,recover,help};
}

// A squad can have one march, one formation and one fire toggle in the same
// tick. A replacement for part of a group preserves everyone else's orders.
const channel=action=>action<5?0:action===5?1:2;
export function stage(plan,mask,action,x=0,y=0,flaming=0){
  const next=[];
  let toggles=0;
  for(const row of plan){
    if(channel(row[1])!==channel(action)){next.push(row);continue}
    if(action===5){toggles|=row[0];continue}
    const keep=row[0]&~mask;
    if(keep)next.push([keep,row[1],row[2],row[3]]);
  }
  if(action!==5){
    if(mask)next.push([mask,action,x,y]);
  }else{
    // Order(5) enables every archer if any were off. Split into groups
    // relative to the live frame so mixed selections can also be undone.
    const on=!!(mask&~(flaming^toggles));
    const desired=((flaming^toggles)&~mask)|(on?mask:0);
    if(desired&~flaming)next.push([desired&~flaming,5,0,0]);
    if(flaming&~desired)next.push([flaming&~desired,5,0,0]);
  }
  return next;
}
export function unitCount(frame){
  let q=0;
  while(q<frame[4]&&!frame[Q+q*STRIDE+3])q++;
  return q;
}
export function validPlan(plan,squads=24){
  // A skirmish uses six. Border.Encounter allows up to 24 per side.
  // Each squad can contribute to at most three distinct channels.
  if(!Number.isInteger(squads)||squads<0||squads>24||!Array.isArray(plan)||plan.length>3*squads)return false;
  const used=[0,0,0];
  for(const row of plan){
    if(!Array.isArray(row)||row.length!==4||!row.every(Number.isFinite))return false;
    const [mask,a,x,y]=row,k=channel(a);
    if(!Number.isInteger(a)||!(a>=0&&a<=5||a>=10&&a<=15)||
       !Number.isInteger(mask)||mask<1||mask>=2**squads||(used[k]&mask)||
       (a===1?(x<1||x>199||y<1||y>199):x!==0||y!==0))return false;
    used[k]|=mask;
  }
  return true;
}

export function planned(plan){
  const units=[];
  for(const [mask,action,x,y] of plan||[]){
    let row=-(count(mask)-1)*.5;
    for(let q=0;q<24&&(1<<q)<=mask;q++){
      if(!(mask&1<<q))continue;
      const unit=units[q]??={};
      if(action>=10)unit.form=action-10;
      else if(action===5)unit.fire=true;
      else{
        unit.order=action;
        // Same nine-tile spacing and edge constraint as Program.Order.
        if(action===1)unit.move=[x,Math.max(1,Math.min(199,y+row++*9))];
      }
    }
  }
  return units;
}
// For a single thumb, the hero can march with one advancing formation.
// Prefer the closest melee unit. Never change a manual order to keep up.
export function escort(frame,{able,ranged},current=-1){
  let moving=0,waiting=0;
  for(let q=0;q<Math.min(frame[4],24);q++){
    if(!(able&1<<q))continue;
    const order=frame[Q+STRIDE*q+8];
    if(order===0)waiting|=1<<q;
    if(order===1||order===2)moving|=1<<q;
  }
  const idle=!!able&&able===waiting;
  const candidates=idle?able:moving;
  const front=(candidates&~ranged)||candidates;
  let best=Infinity,unit=-1;
  for(let q=0;q<Math.min(frame[4],24);q++){
    if(!(front&1<<q))continue;
    const j=Q+STRIDE*q,d=(frame[j]-frame[8])**2+(frame[j+1]-frame[9])**2;
    if(d<best||q===current){best=d;unit=q}
    if(q===current)break;
  }
  return {unit,idle};
}
// Overview badges are also selectable. Keep the projected troop positions
// intact, offset only the labels. Prefer the previous direction for a moving
// unit so a one-pixel change doesn't flip its label across the formation.
const offsets=[[0,0]];
for(let r=1;r<=8;r++){
  for(let i=0;i<r*8;i++){
    const angle=i*Math.PI/(4*r);
    offsets.push([Math.round(24*r*Math.sin(angle)),Math.round(24*r*Math.cos(angle))]);
  }
}
export function placeBadges(marks,heroes,left,top,width,height,previous=[]){
  const labels=[],avoid=[];
  for(const m of marks)if(m.side)avoid.push({x:m.x,y:m.y,r:17});
  for(const h of heroes){
    // Diamond above the commander, health bar, then the commander himself.
    avoid.push({x:h.x,y:h.y-h.size-(h.side?0:11),r:18},{x:h.x,y:h.y-5,r:16});
  }
  for(const m of marks){
    if(m.side)continue;
    const last=previous.find(b=>b.q===m.q);
    let best=Infinity,slot;
    for(const [dx,dy] of offsets){
      const cost=dx*dx+dy*dy;
      if(cost>best+50)break;
      const x=Math.max(left+12,Math.min(left+width-12,m.x+dx));
      const y=Math.max(top+12,Math.min(top+height-12,m.y+dy));
      if(labels.some(b=>(b.x-x)**2+(b.y-y)**2<23**2))continue;
      const overlap=avoid.some(b=>(b.x-x)**2+(b.y-y)**2<b.r*b.r);
      const score=cost+(overlap?2400:0)+(last&&(last.dx!==dx||last.dy!==dy)?40:0);
      if(score>=best)continue;
      best=score;slot={q:m.q,x,y,dx,dy,mark:m};
    }
    if(slot)labels.push(slot);
  }
  return labels;
}
export function badgeAt(labels,x,y,able){
  let q=-1,best=19**2;
  for(const b of labels){
    if(!(able&1<<b.q))continue;
    const d=(x-b.x)**2+(y-b.y)**2;
    if(d<best){q=b.q;best=d}
  }
  return q;
}
export function verdict(frame){
  const winner=frame[1];
  if(winner===2)return '두 군대가 더 싸울 수 없거나 교전이 길게 멈춰 무승부가 됐어요.';
  return (winner===0?'적군':'아군')+'에 싸우거나 다시 집결할 수 있는 부대가 남지 않았어요.';
}
