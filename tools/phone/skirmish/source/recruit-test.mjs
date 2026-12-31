// Exercise the same mobile actions that the sheet's delegated taps dispatch.
import assert from 'node:assert/strict';
import {createStrategy} from '../dist/strategy.js';

const board={side:0,limit:2,silver:127,raiseMinimum:40,armies:[],towns:[],date:7,
  ledger:{income:20,upkeep:3,wages:2},tax:1};
let sheet,focus=0;
const orders=[];
const mine=()=>board.armies.filter(a=>a.side===board.side&&!a.militia);
const strategy=createStrategy({
  map:()=>board,mine,active:()=>mine()[0],place:()=>board.towns[focus],label:()=>'천원',
  people:n=>n+'명',location:()=>'태경',close:()=>{sheet=null},ok:()=>'',
  target:id=>{focus=id},details:rows=>rows.flat().join(' '),
  modal:(page,title,body,foot,back)=>{
    sheet={page,title,body:body+foot,back};
    assert.doesNotMatch(sheet.body,/undefined|NaN|null/);
  },
  order:(...args)=>orders.push(args)
});
function see(page,...strings){
  assert.equal(sheet.page,page);
  for(const s of strings)assert.ok(sheet.body.includes(s),s);
}
const act=(action,id)=>assert.equal(strategy.act(action,id),true);
function town(id,props){
  return {id,owner:0,capital:false,name:'고을'+id,sea:false,canRaise:false,
    development:3,recruits:55,price:81,capturing:-1,muster:0,project:'',income:12,order:65,...props};
}
board.towns=[town(0,{owner:1}),town(1,{sea:true}),town(2,{owner:-1})];
for(const enter of ['domain','troops','recruitList','destinations']){
  act(enter);
  see('mapFoothold','보유 고을 없음','전황 계속 보기','map-save','map-parley');
  assert.doesNotMatch(sheet.body,/map-raise|공사 중인 고을/);
}
board.armies.push({id:7,side:0,strength:68,leader:'담진',acting:false,food:5});
act('domain');
see('mapFoothold','map-destinations','68명');
board.armies[0].acting=true;
act('domain');
see('mapFoothold','지휘 위임 중','map-troops');
assert.doesNotMatch(sheet.body,/map-destinations/);
board.armies=[];
board.towns=[
  town(0,{recruits:24}),
  town(1,{canRaise:true,price:92,muster:49}),
  town(2,{canRaise:true,price:72,muster:52}),
  town(3,{capturing:1}),
  town(4,{price:140}),
  town(5,{development:1}),
  town(6,{owner:1}),town(7,{sea:true})
];
act('troops');
see('mapRecruit','2곳','52명 동원','16명 더','13이 더','개발도 3','점령 시도');
assert.ok(sheet.body.indexOf('map-levy-2')<sheet.body.indexOf('map-levy-1'));
assert.doesNotMatch(sheet.body,/고을6|고을7/);
act('levy',2);
see('mapLevy','52명 동원','55명 → 3명','은화 55','map-raiseAt-2');
assert.equal(focus,0);
sheet.back();
see('mapRecruit');
act('raiseAt',0);
act('raiseAt',6);
act('raiseAt',92);
assert.equal(orders.length,0);
act('levy',2);
act('raiseAt',2);
assert.equal(focus,2);
assert.deepEqual(orders.map(o=>o.slice(0,3)),[['recruit',2,0]]);
board.towns.forEach(t=>t.canRaise=false);
board.armies=[{side:0},{side:0},{side:0}];
act('recruitList');
see('mapRecruit','군단 한도 3 / 2','고을 3곳을 더');
console.log('Recruitment order, reserves, cost, back and lost-territory choices OK');
