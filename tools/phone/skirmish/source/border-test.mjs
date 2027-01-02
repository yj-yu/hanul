import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
import {cultures} from '../dist/cultures.js';
import {dotnet} from '../dist/_framework/dotnet.js';

const time=()=>Math.floor(performance.now());
const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
const board=()=>JSON.parse(core.ReadBorder());
try{
 let now=time();
 const data=readFileSync(new URL('../dist/data/border.zip',import.meta.url));
 core.LoadBorderAssets(new Uint8Array(data));
 console.log('catalogue ms',time()-now);
 now=time();
 core.OpenBorder(0,3,'',false);
 let city=board();
 console.log('towns',city.towns.map(t=>t.id+t.name).join(' '),'armies',city.armies.map(a=>[a.id,a.side,a.leader,a.area,a.strength].join(':')).join(' '),'ms',time()-now);
 assert.equal(city.towns.length,10);
 assert.equal(city.side,0);assert.equal(city.towns[city.seat].name,'바람재');
 assert.equal(city.victor,-1);
 const army=city.armies.find(a=>a.side===0&&a.node===city.seat);
 const enemy=city.armies.find(a=>a.side===1);
 assert.equal(core.OrderBorder('go',enemy.id,city.seat),false);
 assert(core.OrderBorder('tax',2,0));
 assert.equal(board().tax,2);
 const projects=JSON.parse(core.Projects(city.seat));console.log('projects',projects.length,projects[0]?.name,city.silver);
 if(projects.some(x=>x.available)){
   const p=projects.find(x=>x.available);
   assert(core.OrderBorder('build',city.seat,p.id));
   const built=board();
   const working=built.towns[city.seat];
   assert.equal(working.project,p.name);
   assert.deepEqual(working.work,{paid:p.price,refund:Math.floor(p.price/2),hold:0,raided:false});
   const checkpoint=core.KeepBorder();
   assert(core.OrderBorder('cancel',city.seat,0));
   assert.equal(board().silver,built.silver+working.work.refund);
   assert.equal(board().towns[city.seat].work,null);
   core.OpenBorder(0,3,checkpoint,false);
   assert.deepEqual(board(),built);
   assert.ok(working.hurry>0&&working.hurry<=built.silver);
   assert(core.OrderBorder('hurry',city.seat,0));
   const rushed=board();
   const paid=p.price+working.hurry;
   assert.equal(rushed.silver,built.silver-working.hurry);
   assert.equal(rushed.towns[city.seat].days,1);
   assert.equal(rushed.towns[city.seat].work.paid,paid);
   assert.equal(rushed.towns[city.seat].work.refund,Math.floor(paid/2));
   assert.equal(core.OrderBorder('hurry',city.seat,0),false);
   assert(core.OrderBorder('cancel',city.seat,0));
   assert.equal(board().silver,rushed.silver+Math.floor(paid/2));
   core.OpenBorder(0,3,checkpoint,false);
   console.log('Construction balance and refunds verified',p.price,working.hurry,Math.floor(paid/2));
 }
 assert(core.OrderBorder('go',army.id,enemy.node));
 now=time();
 core.AdvanceBorder(300);
 city=board();
 console.log('march',city.tick,city.armies.find(x=>x.id===army.id).path,'ms',time()-now);
 assert.notEqual(city.armies.find(x=>x.id===army.id).state,0);
 now=time();
 const file=core.KeepBorder();
 console.log('save bytes',file.length,'ms',time()-now);
 now=time();
 core.OpenBorder(0,3,file,false);
 assert.deepEqual(board(),city);
 console.log('restored ms',time()-now);
 let encounter;
 now=time();
 for(let i=0;i<40&&!encounter;i++){
    core.AdvanceBorder(1500);
    city=board();encounter=city.encounter;
 }
 console.log('encounter',city.tick,encounter,'elapsed',time()-now);
 assert.ok(encounter);
 if(!encounter.playable){
   assert.ok(JSON.parse(core.CloseField(true)).a>0);
   core.OpenBorder(0,3,'',true);
   core.AdvanceBorder(1);city=board();encounter=city.encounter;
   assert.ok(encounter?.playable);
 }
 if(encounter){
   const latest=core.KeepBorder();
   core.OpenBorder(0,3,latest,false);
   assert.deepEqual(board(),city);
   if(encounter.playable){
     const promise=encounter.pledges.find(p=>p.kind===1);
     const units=core.DeployPledged(promise?.kind??0).split(',');
     assert.equal(core.Field().length,40000);
     console.log('field',units.join(' '),Array.from(core.Frame()).slice(0,8).join(','));
     core.Order(63,2,0,0);
     for(let i=0;i<80;i++)core.Step(100,0,1);
     const snap=core.Checkpoint();assert.ok(snap.length);
     const before=core.Frame();
     core.OpenBorder(0,3,latest,false);core.DeployPledged(promise?.kind??0);core.Restore(snap);
     assert.deepEqual(core.Frame(),before);
     if(process.argv.includes('--fight')){
       now=time();
       for(let t=80;t<15000&&(t%10||core.Frame()[1]<0);t++){
          core.Step(65,0,t%100===0?16:1);
       }
       console.log('field ending',core.State(),time()-now);
       assert(core.Frame()[1]>=0);
       const report=JSON.parse(core.CloseField(false));
       console.log('player battle',report);
       if(promise){
         assert.deepEqual(report.pledge.terms,promise);
         assert.equal(report.pledge.kept,report.pledge.returned>=promise.required);
       }else assert.equal(report.pledge,null);
       assert.notEqual(board().encounter?.id,encounter.id);
       core.OpenBorder(0,3,latest,false);
     }
   }
   now=time();
   const report=JSON.parse(core.CloseField(true));
   console.log('auto',JSON.stringify(report),time()-now);
   assert.notEqual(board().encounter?.id,encounter.id);
   const after=board();core.OpenBorder(0,3,core.KeepBorder(),false);assert.deepEqual(board(),after);
 }
 core.OpenBorder(1,21,'',true);
 core.AdvanceBorder(100);
 city=board();
 assert.equal(city.towns[city.seat].name,'태경');
 assert.ok(city.encounter?.playable);
 const first=city.armies.find(a=>a.id===city.encounter.ally);
 assert.equal(first.side,1);
 console.log('crossing',city.tick,city.encounter.id,core.EnterField().split(',')[0]);
 if(process.argv.includes('--season')){
   let clashes=0;
   core.OpenBorder(0,3,'',false);
   for(const a of board().armies.filter(a=>a.side===0))assert(core.OrderBorder('delegate',a.id,1));
   while(true){
     const m=board(),day=Math.floor(m.tick/3600);
     if(m.victor>=0||day>60){
       console.log('season',day,clashes,'victor',m.victor);
       assert(day>=48&&clashes>0);
       break;
     }
     if(m.encounter){
       const {ally,rival,playable}=m.encounter;
       if(playable){
          const actual=core.EnterField().split(',');
          const names=[ally,rival].map(id=>cultures[m.armies.find(a=>a.id===id).culture].units);
          assert(actual.every(u=>names.some(n=>n[u])),'Unknown regiment '+actual);
          assert.equal(core.Field().length,40000);
          const frame=core.Frame();
          assert.equal(frame.length,44+frame[4]*19+frame[5]*8+frame[6]*8+frame[7]);
       }
       assert(++clashes<160);
       const report=JSON.parse(core.CloseField(true));
       console.log('clash',clashes,day,m.encounter.region,playable,report.left,report.right);
       assert.notEqual(board().encounter?.id,m.encounter.id);
     }else{
       if(day%4===0){
         const file=core.KeepBorder();core.OpenBorder(0,3,file,false);assert.deepEqual(board(),m);
       }
       assert(core.AdvanceBorder(3600)>m.tick);
     }
   }
 }
 console.log('map OK');
 process.exit(0);
}catch(err){
 console.error(String(err).slice(0,900),err.stack?.slice(0,790));
 process.exit(1);
}
