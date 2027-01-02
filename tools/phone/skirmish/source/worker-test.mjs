// Exercise the real module worker and transferable frame buffer on Node 22+.
import {Worker, parentPort} from 'node:worker_threads';
import {once} from 'node:events';
import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';

if (parentPort) {
  globalThis.self = globalThis;
  const network=globalThis.fetch;
  globalThis.fetch=(path,options)=>path==='./data/border.zip'
    ? Promise.resolve(new Response(readFileSync(new URL('../dist/data/border.zip',import.meta.url))))
    : network(path,options);
  globalThis.postMessage = (message, buffers) => parentPort.postMessage(message, buffers);
  await import('../dist/engine.js');
  parentPort.on('message', data => self.onmessage({data}));
} else {
  const worker = new Worker(new URL(import.meta.url));
  let generation = 1;
  const send = (type, rest = {}) => worker.postMessage({type, generation, ...rest});
  const testLimit = AbortSignal.timeout(90_000);
  async function until(type, matches = () => true) {
    while (true) {
      const [m] = await once(worker, 'message', {signal: testLimit});
      if (m.type === 'error') throw new Error(m.reason);
      if (m.type === type && matches(m)) return m;
    }
  }
  try {
    await until('ready');
    send('start', {left: 0, right: 1, seed: 42, terrain: 0, weather: 0});
    const first = await until('setup');
    assert.equal(first.map.length, 40000);
    assert.equal(first.frame[0], 0);
    assert.equal(first.skills[0].name,'신명 내림');
    assert.equal(first.skills[0].cost,30);
    assert.equal(first.ids.length, first.frame[4]);
    send('order', {mask: 63, action: 2, advance: 37});
    const order = await until('sent');
    assert.equal(order.advance,37);
    assert.equal(order.count, 6);
    send('resume');
    send('move', {x: 100, y: 0});
    send('press', {key: 4});
    send('release', {key: 4});
    const playing = await until('frame', ({frame}) => frame[0] >= 5);
    assert.equal(playing.frame[1], -1);
    assert.ok(playing.frame[8] > first.frame[8]);
    assert.ok(playing.frame[17] > 0);
    send('pause');
    send('order', {mask: 1, action: 14});
    assert.equal((await until('sent')).count, 1);
    send('checkpoint');
    const checkpoint = await until('checkpoint', m => m.request);
    assert.equal(checkpoint.queued[0][1], 14);
    send('resume');
    const resumed = await until('frame', ({frame}) => frame[0] >= playing.frame[0] + 3);
    assert.equal(resumed.frame[44 + 11], 4);
    send('leave');
    generation++;
    send('start', {left: 0, right: 1, seed: 42, terrain: 0, weather: 0, record: checkpoint});
    const saved = await until('setup', item => item.generation === generation);
    assert.equal(saved.frame[0], checkpoint.tick);
    send('resume');
    const after = await until('frame', item => item.generation === generation && item.frame[0] >= resumed.frame[0]);
    assert.equal(after.frame[44+11], 4);
    send('stage',{plan:[[1,3,0,0]]});
    const plan=[[1,0,0,0],[1,15,0,0]];
    send('stage',{plan});
    const draft=await until('checkpoint',m=>m.plan?.length===2);
    assert.deepEqual(draft.plan,plan);
    assert.deepEqual(draft.queued,[]);
    send('resume');
    await new Promise(resolve=>setTimeout(resolve,145));
    send('checkpoint');
    const paused=await until('checkpoint',m=>m.request);
    assert.equal(paused.tick,draft.tick);
    send('leave');
    generation++;
    send('start',{left:0,right:1,seed:42,terrain:0,weather:0,record:paused});
    const planning=await until('setup');
    assert.equal(planning.frame[0],paused.tick);
    assert.equal(planning.frame[44+11],4);
    assert.deepEqual(planning.plan,plan);
    send('execute');
    send('checkpoint');
    const committed=await until('checkpoint',m=>m.request);
    assert.equal(committed.plan,null);
    assert.deepEqual(committed.queued,plan);
    send('resume');
    const done=await until('frame',m=>m.frame[0]>=paused.tick+2);
    assert.equal(done.frame[44+8],0);
    assert.equal(done.frame[44+11],5);
    send('leave');
    generation++;
    send('start', {left: 4, right: 3, seed: 101, terrain: 3, weather: 1});
    const fresh = await until('setup', item => item.generation === generation);
    assert.equal(fresh.frame[0], 0);
    assert.equal(fresh.frame[2], 190);
    send('resume');
    const twice = await until('frame', item => item.generation === generation && item.frame[0] >= 3);
    assert.equal(twice.frame[8], fresh.frame[8]);
    console.log('Worker frame transfer, short tap, orders, resume, restart OK');
    send('leave');
    let ticket=0;
    async function border(op,args={}){
      send('border',{ticket:++ticket,op,...args});
      const reply=await until('border',m=>m.ticket===ticket&&!m.phase);
      assert(!reply.error,reply.error);
      return reply;
    }
    const start=await border('open',{side:0,seed:3,ferry:false});
    assert.equal(start.map.towns.length,10);
    const list=await border('buildings',{town:start.map.seat});
    assert.ok(list.projects.length>1);
    const levy=await border('order',{kind:'tax',a:0,b:0});
    assert(levy.accepted);
    assert.equal(levy.map.tax,0);
    const march=await border('advance',{ticks:150,saveNow:true});
    assert.equal(march.map.tick,151);
    assert.deepEqual((await border('open',{save:march.save,side:0,seed:3})).map,march.map);
    const crossing=await border('open',{side:1,seed:21,ferry:true});
    assert(crossing.map.encounter.playable);
    generation++;
    const offer=crossing.map.encounter.pledges.find(p=>p.kind===1);
    assert.ok(offer);
    send('start',{border:true,pledge:offer.kind});
    const field=await until('setup');
    assert(field.ids[0].startsWith('cheonwon_'));
    send('resume');
    await until('frame',m=>m.frame[0]>=3);
    send('pause');send('checkpoint');
    const record=await until('checkpoint',m=>m.request);
    send('leave');
    await border('open',{save:crossing.save,side:1,seed:21});
    generation++;
    send('start',{border:true,record,pledge:offer.kind});
    assert.equal((await until('setup')).frame[0],record.tick);
    send('leave');
    const samples=[];
    worker.on('message',m=>{if(m.type==='border'&&m.phase==='battle')samples.push(m)});
    const settled=await border('finish',{auto:true,pledge:offer.kind});
    assert.deepEqual(settled.report.pledge.terms,offer);
    assert.equal(settled.report.pledge.kept,settled.report.pledge.returned>=offer.required);
    const promise=settled.report.pledge;
    assert.equal(promise.change,promise.kept?offer.credit:offer.debit);
    assert.equal(promise.regard,promise.kept?offer.witnessGain:offer.witnessLoss);
    assert.ok(samples.length>0);
    const clash=crossing.map.encounter;
    assert.ok([clash.ally,clash.rival].includes(samples[0].first));
    for(const [i,s] of samples.entries()){
      assert.equal(s.first,samples[0].first);
      assert.equal(s.ticket,ticket);
      assert.ok(s.ticks>(samples[i-1]?.ticks??0)&&s.ticks<=6000);
      assert.ok(Number.isInteger(s.a)&&s.a>=0&&s.a<=settled.report.a);
      assert.ok(Number.isInteger(s.b)&&s.b>=0&&s.b<=settled.report.b);
    }
    assert.notEqual(settled.map.encounter?.id,crossing.map.encounter.id);
    assert.equal(settled.report.region,crossing.map.encounter.region);
    assert(settled.save.length);
    console.log('Campaign worker, orders, ferry engagement, restore and outcome OK');
  } finally {
    await worker.terminate();
  }
}
