import assert from 'node:assert/strict';
import {Q,STRIDE,unitCount,readiness,stage,planned,validPlan,escort,placeBadges,badgeAt} from '../dist/tactics.js';

let queued=stage([],15,1,72,100);
const spread=planned(queued);
assert.deepEqual(spread.map(u=>u.move[1]),[86.5,95.5,104.5,113.5]);
const before=structuredClone(queued);
let next=stage(queued,5,2);
assert.deepEqual(queued,before);
assert.deepEqual(next,[[10,1,72,100],[5,2,0,0]]);
next=stage(next,15,11);
next=stage(next,8,15);
const units=planned(next);
assert.deepEqual(units.map(u=>u.order),[2,1,2,1]);
assert.deepEqual(units.map(u=>u.form),[1,1,1,5]);
assert.deepEqual(units[1].move,[72,95.5]);
assert.deepEqual(planned(stage([],7,1,100,199)).map(u=>u.move[1]),[190,199,199]);
assert.deepEqual(planned(stage([],7,1,100,1)).map(u=>u.move[1]),[1,1,10]);
assert.ok(validPlan(next,4));
assert.ok(!validPlan(next,3));
for(const mask of [0,-1,2.5,2**24,Infinity])assert.ok(!validPlan([[mask,2,0,0]]));
for(const row of [[1,1,100,201],[1,1,0,100],[1,7,0,0],[1,16,0,0],[1,0,1,0],
  [1,2,NaN,0],[1,2,0],[1,'1',10,15]]){
  assert.ok(!validPlan([row]));
}
assert.ok(!validPlan([[1,1,33,33],[3,2,0,0]]));
assert.ok(validPlan(Array.from({length:72},(_,i)=>[1<<(i%24),[2,5,12][i/24|0],0,0])));

// Ranged toggle uses actual live fire state, not an assumed common state.
// All on -> all off -> on again, starting with only one archer lit.
const ignite=stage([],6,5,0,0,2);
assert.deepEqual(ignite,[[4,5,0,0]]);
assert.deepEqual(stage(ignite,6,5,0,0,2),[[2,5,0,0]]);
assert.deepEqual(stage(ignite,4,5,0,0,2),[]);
const divide=stage(ignite,2,5,0,0,2);
assert.equal(divide.length,2);assert.ok(validPlan(divide));

const frame=new Float32Array(Q+48*STRIDE);
frame[4]=48;frame[8]=100;frame[9]=90;
function make(q,dy,state,flags,action=0){
  const j=Q+q*STRIDE;
  frame[j]=100;frame[j+1]=90+dy;frame[j+3]=Number(q>=5);frame[j+4]=20;
  frame[j+7]=state;frame[j+8]=action;frame[j+18]=flags;
}
make(0,9,1,6);make(1,2,0,1);make(2,3,0,1);make(3,8,0,0);make(4,8,2,2);
make(5,1,0,0);make(32,0,0,0,2); // id 32 would alias mask bit 0.
frame[Q+STRIDE+12]=1;
const state=readiness(frame);
assert.equal(unitCount(frame),5);
assert.deepEqual(state,{able:15,ranged:6,flaming:2,shaken:1,recover:17,help:1});
assert.deepEqual(escort(frame,state),{unit:3,idle:true});
make(3,8,0,0,3); // no automatic attack during retreat
assert.deepEqual(escort(frame,state),{unit:-1,idle:false});
make(0,9,1,6,2);make(1,2,0,1,1);
assert.deepEqual(escort(frame,state),{unit:0,idle:false});
make(3,8,0,0,1);
assert.equal(escort(frame,state,0).unit,0);
assert.equal(escort(frame,state).unit,3);

// Resolve the original collision between squads 1, 3 and 5. Exhaustive
// selection at each rendered label catches taps mapped back to its neighbour.
const points=[[138,253],[138,211],[124,253],[130,301],[112,253],[134,173]];
for(const [x,y,n] of [[0,0,6],[300,240,24],[100,100,24],[2,2,24]]){
  const marks=Array.from({length:n},(_,q)=>({q,x:x||points[q][0],y:y||points[q][1],side:0}));
  marks.push({q:n,x:215,y:100,side:1});
  const set=placeBadges(marks,[{x:131,y:250,size:14}],0,0,308,246);
  assert.equal(set.length,n);
  assert.deepEqual(placeBadges(marks,[{x:131,y:250,size:14}],0,0,308,246,set),set);
  for(const b of set){
    assert.ok(b.x>=12&&b.y>=12&&b.x<=296&&b.y<=234);
    assert.equal(badgeAt(set,b.x,b.y,0xffffff),b.q);
    assert.equal(badgeAt(set,b.x,b.y,0),-1);
    for(const other of set)if(other!==b)assert.ok(Math.hypot(other.x-b.x,other.y-b.y)>=23);
  }
}
console.log('Staged moves, fire, formation, escort, readiness and tactical overview OK');
