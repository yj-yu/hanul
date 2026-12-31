import assert from 'node:assert/strict';
import {dotnet} from '../dist/_framework/dotnet.js';

const runtime = await dotnet.create();
const core = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Program;
const step = t => {
  if (t === 0) core.Order(63, 2, 0, 0);
  if (t === 343) core.Order(1, 14, 0, 0);
  core.Step(65, 0, t%100===0 ? 16 : 1);
};
try {
  for (const [team, terrain, weather, tick] of [[0,0,0,22],[4,3,2,252],[1,5,3,410],[0,0,0,782],[6,6,3,60],[7,4,1,60],[8,7,0,60],[9,8,2,60]]) {
    const start = () => core.Start(team, (team+1)%(team<6?6:10), 42, terrain, weather);
    start();
    for (let i=0;i<tick;i++) step(i);
    const before=core.Frame();
    const then=performance.now();
    const file=core.Checkpoint();
    const elapsed=performance.now()-then;
    for (let i=tick;i<tick+100;i++) step(i);
    const baseline=core.State();
    start();
    core.Restore(file);
    assert.deepEqual(core.Frame(), before, 'Restored field differs from the paused one');
    for (let i=tick;i<tick+100;i++) step(i);
    assert.equal(core.State(), baseline, 'AI or state differed after continuing');
    start();
    const bad = file.slice(0,30)+(file[30]==='a'?'b':'a')+file.slice(31);
    assert.throws(()=>core.Restore(bad));
    console.log('resume',team,tick,file.length,elapsed.toFixed(2)+'ms',baseline);
  }
  process.exit(0);
} catch (error) {
  console.error(String(error).slice(0,420),error.stack?.slice(-580));
  process.exit(1);
}
