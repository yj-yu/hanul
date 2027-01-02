// Route intelligence comes from the same board the player can see. Only count
// troops already on an incoming road, never read a rival's future orders.
export const hourTicks=150;
export const captureTime=t=>Math.max(1,t.walls)*4*hourTicks;
export const destination=a=>a?.path?.at(-1)??a?.edge;
export const marching=a=>a?.state===1;
export const allegianceOf=f=>f.allegiance??f.side;
export const bannerName=(f,label)=>allegianceOf(f)<0&&f.outlaw===false?'무소속':
  label(allegianceOf(f))+(f.side<0&&allegianceOf(f)>=0?' 용병':'');
const hostile=(m,f)=>{
  const side=allegianceOf(f);
  return side>=0?side!==m.side&&m.nations[side]?.relation===0:f.outlaw!==false;
};
const gateColumn=(m,id,f)=>hostile(m,f)&&f.node<0&&f.edge===id&&marching(f);
const canTake=f=>allegianceOf(f)>=0&&f.strength>=20;
export function approaching(m,id){
  const eta=f=>f.arrival>m.tick?f.arrival:Infinity;
  return m.armies.filter(f=>gateColumn(m,id,f)).sort((a,b)=>eta(a)-eta(b)||a.id-b.id);
}
// Present only visible arrivals before the selected army. A supporting
// army already in town is in PlanMarch.Support and must not be counted twice.
export function strengthAtArrival(m,a,r,when){
  const allies=m.armies.filter(f=>f.id!==a.id&&f.side===m.side&&!f.militia&&marching(f)&&
    f.node!==r.region&&destination(f)===r.region&&f.arrival>m.tick&&f.arrival<=when)
    .sort((x,y)=>x.arrival-y.arrival||x.id-y.id);
  const friendly=allies.reduce((n,f)=>n+f.strength,0);
  const incoming=approaching(m,r.region).filter(f=>f.arrival>m.tick&&f.arrival<=when)
    .reduce((n,f)=>n+f.strength,0);
  return {allies,friendly,incoming,ours:a.strength+r.support+friendly,theirs:r.defenders+r.levy+incoming};
}
export function scout(m,id){
  let defenders=0,inbound=0,first=null,occupier=null,lead=0,eligible=false;
  for(const f of m.armies){
    if(f.node===id&&hostile(m,f))defenders+=f.strength;
    else if(gateColumn(m,id,f)){
      inbound+=f.strength;
      // Capture needs a single qualifying army. Small remnants from
      // different battles and independent outlaws cannot pool their men.
      const capable=canTake(f);
      if(capable)eligible=true;
      if(f.arrival<=m.tick||!(f.arrival>0))continue;
      if(first===null||f.arrival<first){first=f.arrival;lead=f.strength}
      else if(f.arrival===first)lead+=f.strength;
      if(capable&&(occupier===null||f.arrival<occupier))occupier=f.arrival;
    }
  }
  return {defenders,inbound,first,lead,occupier,eligible};
}
// The public victory table is checked once each dawn. Mark individual
// last-gate threats without inferring any unrevealed marching orders.
export function rivals(m){
  const held=Array(m.nations.length).fill(0),list=[];
  for(const t of m.towns)if(!t.sea&&t.owner>=0)held[t.owner]++;
  const earliest=Math.max(1,m.minDay-m.date);
  for(let id=0;id<m.nations.length;id++){
    const n=m.nations[id];
    if(id===m.side||!n||!held[id])continue;
    const secured=held[id]>=m.goal||held.every((v,i)=>!v||i===id);
    const wonder=n.wonder>=0?Math.max(1,n.wonderGoal-n.wonder):Infinity;
    const rich=n.wealth>=m.ledger?.needed&&n.order>=m.ledger?.orderGoal;
    const type=secured?'정복':wonder<=earliest?'천추':rich?'번영':wonder<=5?'천추':'';
    const days=type==='천추'?Math.max(earliest,wonder):earliest;
    if(type&&days<=5)list.push({id,type,days,held:held[id],gate:-1});
    if(secured||earliest>5||held[id]+1<m.goal&&!(held[m.side]===1&&held.filter(Boolean).length===2))continue;
    for(const t of m.towns){
      if(t.sea||t.owner!==m.side)continue;
      const now=t.capturing===id;
      const atRisk=now||m.armies.some(f=>allegianceOf(f)===id&&hostile(m,f)&&canTake(f)&&
        (f.node===t.id&&t.capturing===id||gateColumn(m,t.id,f)));
      if(atRisk)list.push({id,type:'정복',days:earliest,held:held[id],gate:t.id,now});
    }
  }
  return list.sort((a,b)=>a.days-b.days||Number(b.gate<0)-Number(a.gate<0)||Number(!!b.now)-Number(!!a.now)||a.id-b.id);
}
// Report threats to friendly land, occupation forces and current objectives
// even when the troops were already visible before the last simulation step.
export function fronts(m,selected=-1,opponents=rivals(m)){
  const watched=new Set(),posts=new Set(),threats=[];
  const gates=new Map(opponents.filter(r=>r.gate>=0).map(r=>[r.gate,r.id]));
  for(const a of m.armies){
    if(a.side!==m.side||a.militia)continue;
    if(a.node>=0)posts.add(a.node);
    if(marching(a))watched.add(destination(a));
  }
  for(const town of m.towns){
    const {id,owner,capturing}=town;
    const home=owner===m.side,occupied=posts.has(id)||capturing===m.side;
    if(!home&&!occupied&&!watched.has(id))continue;
    const {inbound,first,lead,eligible}=scout(m,id);
    const danger=home&&capturing>=0&&capturing!==m.side;
    if(!danger&&!inbound)continue;
    const minor=home&&!danger&&!eligible;
    const priority=(danger?3:minor?-1:home?2:occupied?1:0)+(gates.has(id)?5:0);
    const deadline=danger?m.tick+captureTime(town)-town.capture:first??Infinity;
    threats.push({town,inbound,danger,minor,priority,first,lead,deadline,rival:gates.get(id)});
  }
  return threats.sort((a,b)=>b.priority-a.priority||a.deadline-b.deadline||
    b.inbound-a.inbound||Number(b.town.id===selected)-Number(a.town.id===selected)||a.town.id-b.town.id);
}

export function alternatives(m,id){
  const candidates=[];
  for(const army of m.armies){
    if(army.side!==m.side||army.militia)continue;
    const r=m.routes?.[army.id]?.find(row=>row.region===id);
    const there=army.node===id&&!marching(army);
    const underway=marching(army)&&destination(army)===id;
    const arrival=there?m.tick:underway?army.arrival:r?.arrival;
    const fatigue=there?army.fatigue:underway?army.fatigueAtGoal:r?.fatigue;
    const shortage=underway?army.hungry:r?.shortfall;
    const available=!army.acting&&!there&&(underway||!!r);
    candidates.push({army,r,there,underway,arrival,fatigue,shortage,available});
  }
  return candidates.sort((a,b)=>Number(b.available)-Number(a.available)||
    (a.arrival??Infinity)-(b.arrival??Infinity)||b.army.strength-a.army.strength||a.army.id-b.army.id);
}

// The window is an estimate, not a promised conquest time. An ongoing
// siege can be interrupted and the other player can change their route.
export function defenceWindow(m,town,seen){
  if(town.owner!==m.side)return null;
  if(town.capturing>=0&&town.capturing!==m.side)return m.tick+captureTime(town)-town.capture;
  return seen.occupier==null?null:seen.occupier+captureTime(town);
}
// A 12 h arrival and a 12 h siege can be just a few ticks apart. Round
// spare time down and never promise the simultaneous arrival to be safe.
export function reliefMargin(arrival,deadline){
  if(!Number.isFinite(arrival)||!Number.isFinite(deadline))return '';
  const delta=deadline-arrival;
  if(!delta)return '점령과 동시 도착 예상';
  const minutes=Math.floor(Math.abs(delta)*60/hourTicks);
  const margin=minutes>=60?Math.floor(minutes/60)+'시간':minutes?minutes+'분':'1분 미만';
  return delta>0?'점령 '+margin+' 전 도착':'점령 '+margin+' 후 도착';
}
export function reinforcements(m,id){
  const t=m.towns[id],seen=scout(m,id),deadline=defenceWindow(m,t,seen);
  const list=alternatives(m,id);
  const posted=list.filter(x=>x.there||x.underway&&x.arrival>=m.tick&&
    (deadline==null||x.arrival<deadline)&&x.shortage==null);
  const friendly=posted.reduce((s,x)=>s+x.army.strength,0);
  // Later columns still matter, but they cannot prevent an earlier rescue.
  const later=deadline==null?0:approaching(m,id).filter(f=>f.arrival>deadline)
    .reduce((n,f)=>n+f.strength,0);
  const deficit=seen.defenders+seen.inbound-later-friendly;
  const options=deadline==null||deficit<=0?[]:list.filter(x=>x.available&&x.r&&!x.underway&&
    x.army.state===0&&!footholdPending(m,x.army)&&x.army.strength>=Math.max(20,deficit)&&
    x.arrival<deadline&&x.shortage==null&&x.fatigue<75&&(x.r.firstEnemy<0||x.r.firstEnemy===id)&&
    !scout(m,x.army.node).inbound);
  return {posted,friendly,deadline,deficit,later,options};
}

// Match idle commanders to the most urgent gates. If a later post has only
// one possible relief force, move the earlier post to its next viable option.
// This is advice only. No orders are sent and the clock never advances here.
export function defencePlan(m,pressure=fronts(m)){
  const posts=new Map(),byArmy=new Map();
  for(const {town} of pressure)posts.set(town.id,reinforcements(m,town.id));
  function assign(post,seen){
    for(const free of [true,false]){
      for(const option of post.options){
        const id=option.army.id,taken=byArmy.get(id);
        if(seen.has(id)||free===!!taken)continue;
        seen.add(id);
        if(taken&&!assign(taken,seen))continue;
        post.pick=option;byArmy.set(id,post);return true;
      }
    }
    return false;
  }
  for(const post of posts.values())assign(post,new Set());
  return posts;
}

export function footholdPending(m,a){
  const t=m.towns[a?.node];
  return !!t&&a.state===0&&!a.militia&&!a.acting&&!t.sea&&t.owner!==m.side&&
    (t.owner<0||m.nations[t.owner]?.relation===0)&&a.strength>=20;
}

export function nextForce(m,leader){
  const units=m.armies,here=units.indexOf(leader);
  for(let i=1;i<units.length;i++){
    const a=units[(here+i)%units.length];
    if(a.side===m.side&&!a.militia&&!a.acting&&a.state===0&&
        !footholdPending(m,a)&&m.towns[a.node]?.capturing!==m.side&&m.routes?.[a.id]?.length)return a;
  }
}
export function changesOnRoute(old,m){
  const alerts=[];
  for(const army of m.armies){
    if(army.side!==m.side||army.acting||army.militia||!marching(army))continue;
    const id=destination(army),town=m.towns[id],was=old.towns[id];
    const past=old.armies.find(p=>p.id===army.id);
    if(!town||!was||!past)continue;
    const now=scout(m,id),previous=scout(old,id);
    // A column reaching the gate was already counted while approaching.
    const current=now.defenders+now.inbound,prior=previous.defenders+previous.inbound;
    const issue=current>prior?[now.inbound>previous.inbound?'접근':'증원',current-prior]:
      town.owner!==m.side&&m.nations[town.owner]?.relation===0&&town.walls>was.walls?
        ['성벽',town.walls]:null;
    if(issue)alerts.push({id,army:army.id,type:issue[0],amount:issue[1]});
  }
  return alerts;
}
export function territory(m){
  const held=m.towns.filter(t=>t.owner===m.side&&!t.sea).length;
  const left=Math.max(0,m.minDay-m.date),remaining=Math.max(0,m.goal-held);
  const secured=held>0&&(!remaining||!m.towns.some(t=>!t.sea&&t.owner>=0&&t.owner!==m.side));
  const label=secured?left?'판정까지 '+left+'일 · 영토 지키기':'영토 목표 달성 · 다음 판정':
    '영토 목표까지 '+remaining+'곳'+(left?' · 판정까지 '+left+'일':' · 매일 판정');
  return {held,left,remaining,secured,label};
}
// Only the elapsed-time command can delegate a new militia engagement.
// An existing field save, a proper army, or a promise always keeps control.
export function delegatedGuard(m,policy,fieldId){
  const e=m.encounter;
  if(policy!==true||!e||m.victor>=0||e.id===fieldId||e.pledges?.length)return false;
  return m.armies.some(a=>a.id===e.ally&&a.side===m.side&&a.militia===true);
}
// A retreat may already be in progress when the result is posted. Select the
// actual surviving force, including the second army in a multi-army operation.
export function aftermath(before,m,result){
  const ally=before.encounter.ally;
  const original=before.armies.find(a=>a.id===ally&&a.side===before.side&&!a.militia);
  const army=original&&m.armies.find(a=>a.id===original.id&&a.side===m.side&&!a.militia);
  const winner=result.winner===0?result.sideA:result.winner===1?result.sideB:null;
  const win=winner===null?null:winner===m.side;
  const survivors=result.sideA===m.side?result.left:result.right;
  const route=marching(army)&&m.towns[destination(army)];
  const focus=route?.id??m.towns[army?.node]?.id??result.region;
  return {win,survivors,army,original,route,focus};
}
