// Phone operations are derived from the visible road traffic, never the
// opposing commander's orders. Exercise timing without stepping a campaign.
import assert from 'node:assert/strict';
import {scout,bannerName,fronts,rivals,approaching,alternatives,changesOnRoute,defencePlan,
  defenceWindow,reinforcements,footholdPending,nextForce,territory,aftermath,
  delegatedGuard,captureTime,strengthAtArrival,reliefMargin} from '../dist/front.js';
import {fieldAdvice} from '../dist/strategy.js';

const town=(id,owner=0)=>({id,name:'T'+id,owner,links:[],capturing:-1,walls:1,capture:0});
const unit=(id,node=0,extra={})=>({id,node,side:0,state:0,edge:-1,path:[],strength:95,acting:false,...extra});
const enemy=(id,gate,arrival,strength=95,side=1)=>unit(id,-1,{edge:gate,arrival,side,state:1,strength});
const route=(region,arrival,extra={})=>({region,arrival,firstEnemy:-1,fatigue:16,defenders:0,
  shortfall:null,levy:0,support:0,canOccupy:false,hostile:false,...extra});
const m={tick:150,side:0,date:1,minDay:48,goal:3,victor:-1,
  nations:[{relation:1},{relation:0},{relation:2}],
  towns:[town(0),town(1),town(2),town(3),town(4,1),town(5,1)],armies:[],routes:{}};
const a=unit(3),b=unit(8),c=unit(9,3,{acting:true});
m.armies.push(a,b,c,unit(10,1,{militia:true}),enemy(11,1,1200),enemy(12,2,450),enemy(13,1,300,99,2));
m.routes[3]=[route(1,1550),route(2,700)];
m.routes[8]=[route(2,850)];
assert.equal(captureTime(town(0)),600);
assert.equal(reliefMargin(21216,21260),'점령 17분 전 도착');
assert.equal(reliefMargin(21259,21260),'점령 1분 미만 전 도착');
assert.equal(reliefMargin(21260,21260),'점령과 동시 도착 예상');
assert.equal(reliefMargin(22010,21260),'점령 5시간 후 도착');
assert.equal(reliefMargin(21216,null),'');
assert.deepEqual(fronts(m).map(x=>x.town.id),[2,1]);
assert.equal(scout(m,1).inbound,95);
assert.equal(nextForce(m,a),b);
const snapshot=structuredClone(m);
const plans=defencePlan(m);
// The fastest column is the only one able to rescue gate 1. Gate 2
// should accept the second arrival, still before the capture deadline.
assert.equal(plans.get(2).pick.army,b);
assert.equal(plans.get(1).pick.army,a);
assert.deepEqual(m,snapshot);
m.towns[1].capturing=1;m.towns[1].capture=240;
assert.equal(fronts(m)[0].town.id,1);
assert.equal(reinforcements(m,1).deadline,510);
assert.equal(defencePlan(m).get(1).pick,undefined);
m.towns[1].capturing=-1;m.towns[1].capture=0;
const underway=unit(6,-1,{state:1,edge:2,arrival:750,fatigueAtGoal:19});
m.armies.push(underway);
const post=reinforcements(m,2);
assert.equal(post.friendly,95);
assert.equal(post.deficit,0);
assert.equal(post.options.length,0);
assert.equal(alternatives(m,2).find(x=>x.army===underway).arrival,750);
underway.arrival=post.deadline;
assert.equal(reinforcements(m,2).friendly,0,'arrival on the expiry tick is not a safe promise');
underway.arrival=750;underway.hungry=510;
assert.equal(reinforcements(m,2).friendly,0);
m.armies.pop();
for(const danger of [{shortfall:400},{fatigue:75},{firstEnemy:4},{arrival:1050}]){
  m.routes[8]=[route(2,800,danger)];
  assert.equal(defencePlan(m).get(2).pick.army,a);
  assert.equal(defencePlan(m).get(1).pick,undefined);
}
// Neither two small armies nor an independent outlaw can take land.
m.armies.push(enemy(14,3,280,12),enemy(15,3,450,19),enemy(16,3,450,95,-1));
assert.equal(fronts(m).at(-1).minor,true);
assert.equal(reinforcements(m,3).deadline,null);
m.armies.push(enemy(17,3,500,45),enemy(18,3,280,5));
const seen=scout(m,3);
assert.equal(seen.lead,17);
assert.equal(seen.first,280);
assert.equal(seen.occupier,500);
assert.equal(defenceWindow(m,m.towns[3],seen),1100);
assert.deepEqual(approaching(m,3).map(x=>x.id),[14,18,15,16,17]);
const mercenary=enemy(19,3,275,43,-1);
mercenary.outlaw=false;
assert.equal(bannerName(mercenary,()=>''),'무소속');
m.armies.push(mercenary);
assert.equal(scout(m,3).first,280);
mercenary.allegiance=1;
assert.equal(bannerName(mercenary,id=>'세력 '+id),'세력 1 용병');
assert.equal(scout(m,3).first,275);

// A 65-soldier column and a much later force of 95 should not make
// the first relief action look impossible. A tie is still risky.
const waves={...m,date:43,armies:[unit(28,1,{strength:45}),unit(29,0,{strength:35}),
  enemy(30,1,450,65),enemy(31,1,1051,95)],routes:{29:[route(1,920)]}};
const detail=reinforcements(waves,1);
assert.equal(detail.later,95);
assert.equal(detail.deficit,20);
assert.equal(detail.deadline,1050);
assert.equal(detail.options[0].army.id,29);
waves.armies.at(-1).arrival=1050;
assert.equal(reinforcements(waves,1).deficit,115);
assert.equal(reinforcements(waves,1).options.length,0);
assert.equal(rivals({...waves,date:42}).length,0);
assert.deepEqual(rivals(waves),[{id:1,type:'정복',gate:1,now:false,held:2,days:5}]);
const final=structuredClone(waves);
final.date=80;
final.armies=[];
assert.deepEqual(rivals(final),[]);
final.towns[1].capturing=1;
assert.equal(rivals(final)[0].now,true);
assert.equal(fronts(final)[0].rival,1);
final.towns[1].owner=1;
final.towns[1].capturing=-1;
assert.deepEqual(rivals(final),[{id:1,type:'정복',gate:-1,held:3,days:1}]);
final.towns[1].owner=0;
final.ledger={needed:80,orderGoal:55};
Object.assign(final.nations[1],{wealth:80,order:54,wonder:1,wonderGoal:7});
assert.deepEqual(rivals(final),[]);
final.nations[1].wonder++;
assert.equal(rivals(final)[0].type,'천추');
assert.equal(rivals(final)[0].days,5);
final.nations[1].order++;
assert.equal(rivals(final)[0].type,'번영');
final.nations[1].wonder=6;
assert.equal(rivals(final)[0].type,'천추');
const small=structuredClone(waves);
small.armies=small.armies.slice(0,3);
small.armies[2].strength=19;
assert.deepEqual(rivals(small),[]);
small.armies[2].strength=20;
small.nations[1].relation=1;
assert.deepEqual(rivals(small),[]);

const old=structuredClone(m);
old.armies[0]=unit(3,-1,{state:1,path:[3,4],edge:3});
const changed=structuredClone(old);
changed.armies.push(enemy(29,4,430,45));
assert.deepEqual(changesOnRoute(old,changed),[{army:3,id:4,type:'접근',amount:45}]);
const arrived=structuredClone(changed);
Object.assign(arrived.armies.at(-1),{node:4,state:0,path:[],edge:-1});
assert.deepEqual(changesOnRoute(changed,arrived),[]);
arrived.towns[4].walls++;
assert.equal(changesOnRoute(changed,arrived)[0].type,'성벽');
assert.equal(footholdPending(m,unit(12,4)),true);
assert.equal(footholdPending(m,unit(12,4,{strength:19})),false);
assert.equal(footholdPending(m,unit(12,0)),false);
// At Nakun, another army is already advancing. Only include it if it
// arrives in time; the garrison is already represented by route.support.
const vanguard=unit(21,-1,{state:1,edge:4,arrival:400,strength:75});
const main=unit(22,2,{strength:70});
const local=unit(23,4,{strength:30});
const late=unit(24,-1,{state:1,edge:2,path:[4],arrival:701,strength:70});
const battle={...m,armies:[vanguard,main,local,late,enemy(25,4,700,45),enemy(26,4,780,30)]};
const toGate=route(4,700,{defenders:75});
assert.deepEqual(strengthAtArrival(battle,main,toGate,700),{
  allies:[vanguard],friendly:75,incoming:45,ours:145,theirs:120
});
assert.equal(strengthAtArrival(battle,main,{...toGate,support:30},700).ours,175);
assert.equal(strengthAtArrival(battle,main,toGate,399).ours,70);
assert.equal(strengthAtArrival(battle,vanguard,toGate,700).ours,75);
const weak=unit(3,1,{strength:4});
const safe=fieldAdvice(m,weak,[route(0,600),route(4,490,{hostile:true,defenders:10})]);
assert.equal(safe[0].key,'rest');
assert.ok(!safe.some(x=>x.key==='attack'||x.key==='rally'));
assert.equal(territory(m).remaining,0);
assert.ok(!territory(m).label.includes('0곳'));
assert.equal(territory(m).left,47);
assert.equal(territory({...m,date:49}).left,0);

old.encounter={id:4,ally:8,rival:11};
const gone=structuredClone(old);
gone.armies[1]=unit(8,-1,{state:1,edge:1,path:[0],strength:8});
const report={winner:0,sideA:1,sideB:0,left:59,right:8,region:2};
const end=aftermath(old,gone,report);
assert.equal(end.win,false);
assert.equal(end.survivors,8);
assert.equal(end.army,gone.armies[1]);
assert.equal(end.focus,0);
assert.equal(aftermath(old,gone,{...report,winner:2}).win,null);
gone.armies.splice(1,1);
assert.equal(aftermath(old,gone,report).army,undefined);

assert.equal(delegatedGuard(old,true),false);
old.encounter.ally=10;
assert.equal(delegatedGuard(old,false),false);
assert.equal(delegatedGuard(old,true),true);
assert.equal(delegatedGuard(old,true,4),false);
assert.equal(delegatedGuard({...old,victor:0},true),false);
old.encounter.pledges=[{kind:1}];
assert.equal(delegatedGuard(old,true),false);
console.log('Fronts, occupation, relief deadlines, retreat and militia policy OK');
