// The exact Heavenspire skirmish runs apart from rendering and touch input.
import { dotnet } from './_framework/dotnet.js';
import {validPlan,unitCount} from './tactics.js';
import {delegatedGuard} from './front.js';

let core, runtime, timer, generation = 0, started = false;
let walking = [0,0], held = 0, taps = 0, speed = 1, next = 0, active = false;

let queued=[],plan=null,squads=0,tick=0,lastSaved=0,saveDraft;
const cancelDraftSave=()=>clearTimeout(saveDraft);
function checkpoint(request=false){
  cancelDraftSave();
  // Orders issued while the simulation is paused have not reached the world yet.
  try{
    const value=core.Checkpoint();
    if(value){
      postMessage({type:'checkpoint',generation,request,tick,value,queued,plan});
      lastSaved=tick;
    }else if(request){
      postMessage({type:'cannotSave',generation,request});
    }
  }catch{postMessage({type:'cannotSave',generation,request})}
}
function order(mask,action,x,y){
  const n=core.Order(mask,action,x,y);
  if(n)queued.push([mask,action,x,y]);
  return n;
}

function fail(error) {
  stop();
  postMessage({type:'error', generation, reason: String(error).slice(0,220)});
}
function stop(){
  active=false;
  cancelDraftSave();clearTimeout(timer);
  walking=[0,0]; held=taps=0;
}
function snapshot(type, extra={}) {
  const frame = new Float32Array(core.Frame());
  // Transferring the buffer detaches this view in the worker.
  const playing = frame[1] < 0;
  tick=frame[0];
  postMessage({type,generation,frame,...extra}, [frame.buffer]);
  return playing;
}
function run(){
  if (!active) return;
  try {
    const now=performance.now();
    let n=0;
    // Limit catch-up if WebKit suspended this page while the player was away.
    while(now >= next && n++ < 2) {
      core.Step(walking[0],walking[1],held|taps);
      taps=0;queued.length=0;
      next+=50/speed;
    }
    if (n && !snapshot('frame')) {stop();return}
    if(n && (tick-lastSaved>=60||lastSaved===-1))checkpoint();
    const after=performance.now();
    if (next < after-70) next=after;
    timer=setTimeout(run, Math.max(1,next-after));
  } catch (error) {fail(error)}
}
let liveReport;
const loaded = dotnet.create().then(async r=>{
  runtime=r;
  runtime.setModuleImports('combat',{update:(ticks,a,b,first)=>liveReport?.(ticks,a,b,first)});
  core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
  postMessage({type:'ready'});
});
loaded.catch(fail);

// A campaign is loaded on demand. Keep one authoritative world, even while
// the player is fighting on the field, and serialize changes on this worker.
let mapEpoch=0, catalogueLoaded=false, fetching;
async function border(e) {
  const current=++mapEpoch;
  const reply=data=>{if(current===mapEpoch)postMessage({type:'border',ticket:e.ticket,...data})};
  const simulate=pledge=>{
    let sent=-Infinity;
    liveReport=(ticks,a,b,first)=>{
      const now=performance.now();
      if(now-sent<115)return;
      sent=now;
      reply({phase:'battle',ticks,a,b,first});
    };
    try{return JSON.parse(core.ObserveBattle(pledge))}
    finally{liveReport=null}
  };
  try {
    await loaded;
    if(current!==mapEpoch)return;
    const out={};
    switch(e.op){
      case 'open':
        stop();started=false;
        if(!catalogueLoaded){
          reply({phase:'download'});
          fetching=new AbortController();
          const response=await fetch('./data/border.zip',{signal:fetching.signal});
          if(!response.ok)throw Error('campaign download '+response.status);
          const bytes=new Uint8Array(await response.arrayBuffer());
          if(current!==mapEpoch)return;
          fetching=null;
          reply({phase:'catalogue'});
          core.LoadBorderAssets(bytes);
          catalogueLoaded=true;
        }
        reply({phase:'world'});
        core.OpenRealm(e.side,e.seed,e.save||'',!!e.ferry,!!e.continent,e.draft?JSON.stringify(e.draft):'');
        if(!e.save&&e.ferry)core.AdvanceBorder(1);
        break;
      case 'draft': reply({draft:JSON.parse(core.Draft(e.side,e.style,e.seed))});return;
      case 'council': reply({council:JSON.parse(core.Council(e.army,e.town))});return;
      case 'advance':
        // A ResearchCommand advances exactly one tick. Return that full frame
        // before another fast-forward, including any decisions or arrivals.
        if(e.ticks>0&&Number.isInteger(e.nextStudy)&&e.nextStudy>=0){
          out.scheduled=core.OrderBorder('study',e.nextStudy,0);
          if(out.scheduled)break;
        }
        core.AdvanceRealm(e.ticks);break;
      case 'order': out.accepted=core.OrderBorder(e.kind,e.a,e.b);break;
      case 'buildings': reply({projects:JSON.parse(core.Projects(e.town))});return;
      case 'snapshot': break;
      case 'finish':
        stop();started=false;
        out.report=e.auto?simulate(e.pledge??0):JSON.parse(core.CloseField(false));
        break;
      default: throw Error('unknown campaign operation');
    }
    // Distant courts fight on their own. Bound each batch so a player can pause, save,
    // or choose a new order even in a crowded opening week on the continent.
    out.map=JSON.parse(core.ReadBorder());
    const entrusted=()=>e.op==='advance'&&delegatedGuard(out.map,e.autoGuards,e.fieldId);
    const remote=()=>out.map.encounter&&(entrusted()||[out.map.encounter.ally,out.map.encounter.rival].every(id=>
      out.map.armies.find(a=>a.id===id)?.side!==out.map.side));
    out.reports=[];
    if(e.op==='advance'&&e.ticks===0&&remote()&&out.map.victor<0){
      const report=simulate(0);
      out.reports.push({...report,tick:out.map.tick,guard:entrusted()});
      out.map=JSON.parse(core.ReadBorder());
    }
    out.remote=!!remote();out.guarding=entrusted();
    if(e.op!=='advance'||e.scheduled!=null||e.saveNow||out.map.encounter||out.reports.length||out.map.victor>=0)
      out.save=core.KeepBorder();
    if(e.op!=='snapshot'&&!out.map.encounter&&out.map.victor<0){
      // One path table per mobile army. Forecast before the tap so movement feels instant.
      out.map.routes={};
      for(const a of out.map.armies)if(a.side===out.map.side&&!a.militia&&!a.acting)
        out.map.routes[a.id]=JSON.parse(core.Routes(a.id));
    }
    reply(out);
  } catch(error) { reply({error:String(error).slice(0,240)}) }
}

self.onmessage = async ({data:e})=>{
  try {
    if(e.type==='cancelBorder'){mapEpoch++;fetching?.abort();return}
    if(e.type==='border'){await border(e);return}
    if (e.type==='start'){
      mapEpoch++;
      stop();
      started=false;
      const id=generation=e.generation;
      await loaded;
      if(id!==generation)return;
      const ids=(e.border?core.DeployPledged(e.pledge??0):core.Start(e.left,e.right,e.seed,e.terrain,e.weather)).split(',');
      queued=[];plan=null;lastSaved=-1;
      squads=unitCount(core.Frame());
      if(e.record){
        try{
          core.Restore(e.record.value);
          for(const args of e.record.queued)order(...args);
          lastSaved=e.record.tick;
          if(validPlan(e.record.plan,squads))plan=e.record.plan;
        }catch{
          postMessage({type:'restoreFailure',generation});
          return;
        }
      }
      speed=1;
      started=true;
      snapshot('setup',{ids,plan,skills:JSON.parse(core.ActiveSkills()),map: new Uint8Array(core.Field())});
      return;
    }
    if (generation!==e.generation || !started) return;
    switch(e.type) {
      case 'pause': stop();checkpoint();break;
      case 'checkpoint': checkpoint(true);break;
      case 'stage':
        // Drafts are separate from core.Submit. Undo and reload must never
        // leave obsolete commands in the simulation's queue.
        if(!validPlan(e.plan,squads))throw Error('invalid field plan');
        stop();plan=e.plan;
        saveDraft=setTimeout(()=>checkpoint(),180);
        break;
      case 'execute':
        if(plan){
          cancelDraftSave();
          for(const args of plan)order(...args);
          plan=null;lastSaved=-1;
        }
        break;
      case 'resume': if(!active&&!plan){active=true;next=performance.now()+50/speed;run()} break;
      case 'speed': speed=e.value; break;
      case 'move': walking=[e.x,e.y]; break;
      case 'press': if(active){held|=e.key;taps|=e.key} break;
      case 'release': held&=~e.key; break;
      case 'clear': held=taps=0;walking=[0,0];break;
      case 'order': {
        if(plan)break;
        const count=order(e.mask,e.action,e.x||0,e.y||0);
        postMessage({type:'sent',generation,count,action:e.action,advance:e.advance});
        break;
      }
      case 'leave': stop();started=false;break;
    }
  } catch(error){fail(error)}
};
