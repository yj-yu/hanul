import assert from 'node:assert/strict';
import {dotnet} from '../dist/_framework/dotnet.js';
try {
 const runtime=await dotnet.create();
 const x=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
 for(let i=0;i<10;i++){
    const units=x.Start(i,(i+1)%(i<6?6:10),42+i,[0,1,3,4,6,7][i%6],i%4).split(',');
    const map=x.Field();
    assert.equal(map.length,40000);
    let p=x.Frame();
    assert.equal(p[0],0);assert.equal(p[1],-1);assert(p[2]===216||p[2]===190);
    assert.equal(p[4],units.length);
    assert.equal(p[5],p[2]+p[3]);
    assert.equal(p.length,44+p[4]*18+p[5]*8+p[6]*8+p[7]);
    console.log('layout',i,p[2],p[3],p.length,p[8],p[9],p[11],p[44+6]);
    for(const order of [1,2,3,4,5,10,14,15,0]) {
       assert(x.Order(0x3f,order,130,93)>0);
       x.Step(100,0,1);
       p=x.Frame();
       if(order!=5 && order<5)assert.equal(p[44+8],order);
    }
 }
 const interval=Number(process.argv[2]||200);
 x.Start(0,1,42,0,0);
 assert.equal(x.Order(63,2,0,0),6);
 let start=performance.now(),t=0,p;let proj=0;
 for(;t<interval;t++){
    x.Step(65,0,t%100===0?16:1);
    p=x.Frame();proj+=p[6];
    assert.equal(p.length,44+p[4]*18+p[5]*8+p[6]*8+p[7]);
    if(p[1]!==-1)break;
 }
 if(interval>=3724)assert.equal(x.State(), '3724 0 66 119 1 845ee679ad1b7b7a');
 console.log('ms/tick',((performance.now()-start)/Math.max(1,t)).toFixed(2),'projectile frames',proj,x.State());
 process.exit(0);
}catch(e){console.error(String(e).slice(0,610),e.stack?.slice(0,555));process.exit(1)}
