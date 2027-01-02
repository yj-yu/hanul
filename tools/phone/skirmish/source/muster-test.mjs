// Exercise the officer editor's public actions using a small sheet adapter.
// Input events and the draft generator use the same paths as the phone.
import assert from 'node:assert/strict';
import {dotnet} from '../dist/_framework/dotnet.js';
import {createMuster} from '../dist/marshal.js';

const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
const noop=()=>{};
const field=()=>({
  style:{setProperty:noop},dataset:{},scrollTop:0,setAttribute:noop,
  querySelector:s=>s==='span'?{}:null,querySelectorAll:()=>[]
});
const fields={modal:field(),paper:field(),undoDraft:field(),redoDraft:field()};
const $=id=>fields[id];
let seed=88;
const muster=createMuster({
  $,cancelRoll:noop,effect:noop,slot:()=>null,
  request:async(op,{side,style})=>{
    assert.equal(op,'draft');
    return {draft:JSON.parse(core.Draft(side,style,seed++))};
  },
  modal(page,title,html,footer,back){
    for(const id of Object.keys(fields))if(!['modal','paper','undoDraft','redoDraft'].includes(id))delete fields[id];
    $('modal').dataset.page=page;
    $('modal').back=back;
    $('paper').scrollTop=0;
    for(const [,id] of (html+footer).matchAll(/\bid="([^"]+)"/g))fields[id]=field();
  },
  toast:message=>assert.ok(!message.includes('실패')&&!message.includes('못했어요'),message)
});
function type(id,value){
  const box=$(id);
  box.value=String(value);box.oninput();
}
const act=(key,i)=>assert.equal(muster.act(key,i),true);
const page=expected=>assert.equal($('modal').dataset.page,expected);
const stats=()=>[0,1,2,3,4].map(i=>+$('stat-'+i).value);

muster.fresh(1,true);
act('craft');await Promise.resolve();page('craft');
const original=$('officerName').textContent;
for(const value of ['ㅎ','해','해ㅅ','해솔'])type('make-given',value);
type('make-age',50);
act('undo');assert.ok($('officerName').textContent.includes('해솔'));
act('undo');assert.equal($('officerName').textContent,original);
assert.ok($('undoDraft').disabled);
act('redo');act('redo');act('pane',1);
const initial=stats();
$('paper').scrollTop=174;
for(const step of [1,2,5])type('stat-2',initial[2]-step);
$('stat-2').onchange();
assert.ok($('applyOfficer').disabled);
act('undo');assert.deepEqual(stats(),initial);assert.equal($('paper').scrollTop,174);
act('redo');assert.equal(stats()[2],initial[2]-5);
act('style',0);await Promise.resolve();
assert.ok(stats()[0]>=74&&!$('applyOfficer').disabled);
act('undo');assert.ok($('applyOfficer').disabled);
act('redo');const trained=stats();
act('add',1);page('transfer');
act('amount',10);act('from',0);
$('modal').back();page('craft');assert.deepEqual(stats(),trained);
act('add',1);act('amount',10);act('from',0);act('transfer');page('craft');
const traded=[trained[0]-10,trained[1]+10,...trained.slice(2)];
assert.deepEqual(stats(),traded);
assert.equal(stats().reduce((s,x)=>s+x),250);
act('undo');assert.deepEqual(stats(),trained);
act('redo');assert.deepEqual(stats(),traded);
act('undo');assert.deepEqual(stats(),trained);
act('reroll');await Promise.resolve();page('candidate');
act('takePick');page('craft');act('undo');
assert.deepEqual(stats(),trained);
assert.ok($('officerName').textContent.includes('해솔'));
act('pane',0);type('make-family','강');
assert.ok($('redoDraft').disabled);
act('apply');page('newCampaign');
const appointed=muster.options().draft;
assert.equal(appointed.age,50);
assert.equal(appointed.given,'해솔');
act('side',6);assert.equal(muster.options().draft,null);
act('side',1);assert.deepEqual(muster.options().draft,appointed);
act('default');assert.equal(muster.options().draft,null);
act('side',6);act('side',1);assert.equal(muster.options().draft,null);
act('default');assert.deepEqual(muster.options().draft,appointed);
act('craft');type('make-family','최');$('modal').back();
assert.equal(muster.options().draft.family,'강');
const nextTrait=Array.from({length:12},(_,i)=>i).find(i=>i!==appointed.first&&i!==appointed.second);
act('craft');act('pane',2);act('slot',1);act('trait',nextTrait);act('apply');
assert.equal(muster.options().draft.first,appointed.first);
assert.equal(muster.options().draft.second,nextTrait);
muster.fresh(1,true);assert.equal(muster.options().draft,null);
console.log('Commander editing, history, appointment and faction isolation OK');
