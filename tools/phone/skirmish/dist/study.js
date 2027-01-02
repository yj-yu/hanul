// One doctrine can finish at each dawn. Shared prerequisites are paid for
// once, and the remaining learning is carried into the following day.
export function syllabus(studies,goal,{learning,rate}){
  const index=new Map(studies.map(d=>[d.id,d]));
  const ordered=[],taken=new Set(),path=new Set();
  function visit(id){
    const x=index.get(id);
    if(!x||path.has(id))return false;
    if(x.known||taken.has(id))return true;
    path.add(id);
    for(const before of x.parents)if(!visit(before))return false;
    taken.add(id);path.delete(id);ordered.push(x);
    return true;
  }
  if(!visit(goal)||!ordered.length)return null;
  // Keep an active prerequisite first even if it belongs to a later branch.
  const current=ordered.findIndex(x=>x.current);
  if(current>0)ordered.unshift(ordered.splice(current,1)[0]);
  let days=0,points=learning,total=0;
  const steps=ordered.map(x=>{
    total+=x.cost;
    const span=points>=x.cost?1:rate>0?Math.ceil((x.cost-points)/rate):Infinity;
    if(Number.isFinite(span))points+=rate*span-x.cost;
    days+=span;
    return {x,span,days};
  });
  return {steps,total,days,ids:ordered.map(d=>d.id),first:ordered[0],goal:index.get(goal)};
}

// This is a player preference stored with each campaign, separate from the
// simulation's knowledge. A new manual order always supersedes a reservation.
export function remainingStudies(ids,m){
  if(!Array.isArray(ids)||ids.length>m.totalStudies||new Set(ids).size!==ids.length||
     !ids.every(id=>Number.isInteger(id)&&id>=0&&id<65536)||m.victor>=0)return [];
  const remaining=ids.filter(id=>!m.knownStudies.includes(id));
  if(m.studyId>=0&&remaining[0]!==m.studyId)return [];
  return remaining;
}
export function nextStudy(ids,m){
  if(!ids.length||m.encounter||m.victor>=0||m.studyId>=0)return -1;
  return ids[0];
}
