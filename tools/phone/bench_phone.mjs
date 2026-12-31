// Measure a fixed input stream on a *built* copy of the phone game. Report Node
// process CPU for simulation + transfer data preparation. This does not measure
// rendering, UI, downloads, or phone frame rates. Use fresh processes per sample.
import {strict as assert} from 'node:assert';
import {resolve} from 'node:path';
import {pathToFileURL} from 'node:url';

const base=process.argv[2] || new URL('./skirmish/dist/',import.meta.url);
const runtimeURL=typeof base==='string'
  ? pathToFileURL(resolve(base,'_framework/dotnet.js')) : new URL('_framework/dotnet.js',base);
const {dotnet}=await import(runtimeURL);
const runtime=await dotnet.create();
const core=(await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;

function sample(side,limit){
  const opposing=(side+1)%6,seed=42+side,terrain=[0,1,3,4,6,7][side],weather=side%4;
  core.Start(side,opposing,seed,terrain,weather);
  core.Order(63,2,0,0);
  const start=process.cpuUsage();
  let ticks=0,projectiles=0;
  while(ticks<limit){
    core.Step(65,0,ticks%100===0?16:1);
    const frame=core.Frame();
    ticks++;
    projectiles+=frame[6];
    if(frame[1]!==-1)break;
  }
  const {user,system}=process.cpuUsage(start);
  const state=core.State();
  assert.equal(Number(state.split(' ')[0]),ticks);
  return {side,opposing,seed,terrain,weather,ticks,projectiles,state,cpuMicroseconds:user+system};
}

sample(1,250);
const results=Array.from({length:6},(_,i)=>sample(i,i===0?3900:560));
assert.equal(results[0].state,'3724 0 66 119 1 845ee679ad1b7b7a');
process.stdout.write(JSON.stringify(results)+'\n',()=>process.exit(0));
