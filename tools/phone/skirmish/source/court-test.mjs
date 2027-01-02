// Run the officer editor, operations preview and court against the shipped .NET runtime.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {dotnet} from '../dist/_framework/dotnet.js';
import {cultures} from '../dist/cultures.js';
import {syllabus} from '../dist/study.js';
import {fieldAdvice} from '../dist/strategy.js';

const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
const map=()=>JSON.parse(core.ReadBorder());
const court=(a,t)=>JSON.parse(core.Council(a,t));
const routes=id=>JSON.parse(core.Routes(id));
const order=(name,a,b=0)=>assert.equal(core.OrderBorder(name,a,b),true,name);
core.LoadBorderAssets(new Uint8Array(readFileSync(new URL('../dist/data/border.zip',import.meta.url))));
assert.equal(cultures.length,10);
for(const side of cultures.keys()){
  for(let i=0;i<5;i++){
    const body=core.Draft(side,i,88);
    assert.equal(core.Draft(side,i,88),body);
    const d=JSON.parse(body);
    assert.equal(d.stats.reduce((a,b)=>a+b,0),250);
    assert.ok(d.stats.every(x=>x>=10&&x<=85));
    assert.equal(Math.max(...d.stats),d.stats[i]);
    assert.notEqual(d.first,d.second);
    assert.ok(d.tile>=0&&d.tile<8);
  }
}
for(const continent of [false,true]){
  for(const side of continent?[0,1,2,6,7,8,9]:[0,1]){
    const d={...JSON.parse(core.Draft(side,2,55)),family:'류',given:'예솔',female:true,tile:6,age:39};
    core.OpenRealm(side,5,'',false,continent,JSON.stringify(d));
    const initial=map();
    assert.equal(initial.nations[initial.side].culture,side);
    assert.equal(initial.towns.length,continent?60:10);
    assert.equal(initial.raiseMinimum,40);
    for(const t of initial.towns){
      assert.ok(t.canRaise?t.muster>0&&t.muster<=t.recruits:t.muster===0);
    }
    const mine=initial.armies.filter(a=>a.side===initial.side);
    const general=mine.find(a=>a.node===initial.seat);
    assert.ok(general.leader.includes('류')&&general.leader.includes('예솔'),general.leader);
    assert.equal(general.portrait.tile,38);
    const c=court(general.id,initial.seat);
    const sum=c.local.parts.reduce((total,part)=>total+part.value,0);
    assert.equal(c.local.total,Math.max(0,Math.min(sum,100)));
    assert.equal(c.local.total,initial.towns[initial.seat].targetOrder);
    assert.equal(c.local.minimum,20);
    assert.equal(c.local.protected,true);
    const away=initial.towns.find(t=>t.owner!==initial.side&&!t.sea);
    assert.equal(court(general.id,away.id).local,null);
    const person=c.people.find(p=>p.id===general.commander);
    assert.equal(person.age,39);
    assert.equal(person.face.tile,general.portrait.tile);
    assert.equal(person.first,d.first);
    assert.equal(person.second,d.second);
    assert.ok(c.study.length&&c.laws.length);
    assert.equal(initial.totalStudies,c.study.length);
    const known=c.study.filter(x=>x.known).map(x=>x.id);
    assert.deepEqual(known,initial.knownStudies);
    assert.ok(c.wonder?.science>=0);
    const path=syllabus(c.study,c.wonder.science,initial.ledger);
    assert.ok(path&&path.days>=path.ids.length&&Number.isFinite(path.days));
    assert.equal(path.ids.at(-1),c.wonder.science);
    const paid=new Set(known);
    for(const {x} of path.steps){
      assert.ok(!paid.has(x.id));
      assert.ok(x.parents.every(id=>paid.has(id)));
      paid.add(x.id);
    }
    assert.equal(c.envoys.length,initial.nations.length-1);
    const options=routes(general.id);
    assert.equal(options.length,initial.towns.length-1);
    const advice=fieldAdvice(initial,general,options);
    assert.equal(new Set(advice.map(p=>p.route.region)).size,advice.length);
    for(const {route:r,key} of advice){
      assert(options.includes(r));
      assert(r.shortfall==null&&(r.firstEnemy<0||r.firstEnemy===r.region));
      if(key==='attack'){
        assert(general.strength+r.support>r.defenders+r.levy);
        assert(r.hostile&&r.canOccupy&&r.fatigue<75);
      }
    }
    assert.deepEqual(fieldAdvice(initial,general,options.map(r=>({...r,shortfall:0}))),[]);
    assert.deepEqual(fieldAdvice(initial,general,options.map(r=>({...r,firstEnemy:general.node}))),[]);
    assert.equal(options.find(r=>r.region===general.node),undefined);
    assert.equal(core.OrderBorder('envoy',initial.side,4),false);
    assert.equal(core.OrderBorder('lead',initial.armies.find(a=>a.side!==initial.side).id,person.id),false);
    assert.deepEqual(map(),initial);
    const saved=core.KeepBorder();
    core.OpenRealm(0,123,saved,false,!continent,'');
    assert.deepEqual(map(),initial);
    assert.deepEqual(court(general.id,initial.seat),c);
    assert.deepEqual(routes(general.id),options);
  }
}
console.log('50 reproducible drafts and 9 campaign starts, saves, forecasts and seats OK');

core.OpenRealm(0,5,'',false,false,'');
const initial=map(),seat=initial.seat,army=initial.armies.find(a=>a.side===initial.side&&a.node===seat).id;
const report=()=>court(army,seat);
const unit=()=>map().armies.find(a=>a.id===army);
const officer=id=>report().people.find(p=>p.id===id);
const first=report().people.find(p=>p.joins&&p.general&&p.manage);
order('enlist',army,first.id);
assert.equal(officer(first.id).follows,army);
assert.equal(core.OrderBorder('lead',army,first.id),false);
order('dismiss',army,first.id);
assert.equal(officer(first.id).follows,-1);
order('govern',seat,first.id);
assert.equal(map().towns[seat].governor,first.id);
const chosen=report().people.find(p=>p.general&&p.combat&&p.id!==first.id&&p.post!==5);
order('lead',army,chosen.id);
assert.equal(unit().commander,chosen.id);
assert.deepEqual([unit().hp,unit().attack,unit().defense],chosen.combat);
const stranger=report().people.find(p=>p.price>0&&!p.wait&&p.price<=map().silver);
if(stranger){
  order('hire',0,stranger.id);
  const next=officer(stranger.id);
  assert.ok(!next||!next.price||next.wait>0);
}
const topic=report().study.find(d=>d.allowed);
order('study',topic.id);
assert.equal(map().study,topic.name);
const law=report().laws.find(x=>x.allowed);
order('enact',law.id);
assert.ok(report().laws.find(d=>d.id===law.id).active);
order('repeal',law.id);
assert.equal(map().ledger.laws,0);
const envoy=report().envoys.find(e=>e.allowed.includes(4));
const prior=map().silver;
order('envoy',envoy.id,4);
assert.equal(map().silver,prior-50);
console.log('Staff appointments, officer detachment, recruitment, research, laws and envoy OK');

core.OpenRealm(0,3,'',false,false,'');
const route=routes(army).filter(r=>!r.hostile).sort((a,b)=>a.arrival-b.arrival)[0];
order('go',army,route.region);
assert.equal(unit().arrival,route.arrival);
while(map().tick<route.arrival&&!map().encounter){
  const at=map().tick;
  core.AdvanceRealm(900);
  assert.ok(map().tick>at);
}
assert.equal(map().tick,route.arrival);
assert.equal(unit().node,route.region);
console.log('Fast clock stopped on the exact arrival tick',route.arrival);

if(process.argv.includes('--recruit')){
  // The displayed reserve pool includes soldiers left over after squad rounding.
  core.OpenRealm(1,51,'',false,true,'');
  let before,town;
  for(let n=0;n<65;n++){
    before=map();
    if(before.encounter){core.CloseField(true);continue}
    town=before.towns.find(t=>t.canRaise);
    if(town)break;
    core.AdvanceBorder(3600);
  }
  assert.ok(town&&town.muster>0&&town.muster<town.recruits);
  order('recruit',town.id);
  const after=map();
  const army=after.armies.find(a=>a.side===before.side&&!a.militia&&!before.armies.some(old=>old.id===a.id));
  assert.equal(army.node,town.id);
  assert.equal(army.strength,town.muster);
  assert.equal(after.silver,before.silver-town.price);
  assert.equal(after.towns[town.id].recruits,town.recruits-town.muster);
  console.log('Recruitment matches forecast',town.name,army.strength,town.price);
}
