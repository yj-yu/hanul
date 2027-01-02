(()=> {
const out=m=>window.webkit.messageHandlers.proof.postMessage(String(m));
addEventListener("error",e=>out("Error "+e.message+" "+e.filename+":"+e.lineno),true);
addEventListener("unhandledrejection",e=>out("Rejected "+String(e.reason)));
const delay=ms=>new Promise(r=>setTimeout(r,ms));
const $=id=>document.getElementById(id);
async function until(test,s,n=420){
 for(let i=0;i<n;i++){if(test())return;await delay(100)}
 throw Error(s+' '+$('caption').textContent+' '+$('loadingHint').textContent);
}
async function snap(label){
 await document.fonts.ready;
 await delay(410);
 const modal=!$('modal').hidden;
 const root=modal?$('panel'):[...document.querySelectorAll('#home,#realm,#game,#loading')].find(e=>!e.hidden);
 const rect=n=>[n.x,n.y,n.width,n.height].map(Math.round).join(',');
 const inputs=[...root.querySelectorAll('button,input')].filter(b=>b.clientWidth&&!b.closest('[hidden]'));
 out('UI '+label+' '+root.innerText.split('\n').join(' ').slice(0,135));
 for(const b of inputs){
  const box=b.getBoundingClientRect(),name=b.id||b.getAttribute('data-do')||b.innerText;
  if(box.width<41||box.height<40||((box.right<0||box.left>=innerWidth)&&!b.closest('.many,.pills'))||b.scrollWidth>b.clientWidth+3)
    out('size '+name+' '+rect(box)+' '+b.scrollWidth);
 }
 if(modal)out('paper '+rect($('paper').getBoundingClientRect())+' total='+$('paper').scrollHeight+' footer='+rect($('foot').getBoundingClientRect()));
 return new Promise(resolve=>{window.finishFrame=resolve;out('snap-'+label)});
}
async function tap(k){
 let b;
 await until(()=>{b=[...document.querySelectorAll('button')].find(n=>!n.closest('[hidden]')&&(n.id===k||n.dataset.do==='map-'+k||n.dataset.do===k)&&(!$('modal').hidden?n.closest('#modal'):true));
 return b&&!b.closest('[hidden]')&&!b.disabled},'missing '+k,80);
 b.scrollIntoView({block:"nearest",inline:"nearest"});
 b.click();await delay(120)
}
const page=k=>until(()=>!$('modal').hidden&&$('modal').dataset.page===k,k);
const item=(prefix,allow=()=>true)=>[...$('panel').querySelectorAll('[data-do^="map-'+prefix+'"]')].find(x=>!x.disabled&&allow(x));
async function pick(prefix,allow){
 await until(()=>item(prefix,allow),'no option '+prefix,80);
 await tap(item(prefix,allow).dataset.do);
}
let full;
async function size(kind){
 out('size-'+kind);
 await until(()=>innerWidth===(kind==='full'?full:kind==='short'?375:320),'resize '+kind,40);
 await delay(220)
}
async function play(){
 full=innerWidth;out(navigator.userAgent+' '+innerWidth+'x'+innerHeight+' '+devicePixelRatio);
 await snap('01-title');
 await tap('war');await page('newCampaign');await tap('side-1');await snap('02-setup');
 await tap('craft');await page('craft');
 for(const [i,s] of [['make-family','한'],['make-given','이솔']]){$(i).value=s;$(i).dispatchEvent(new Event('input'))}
 await tap('sex-1');await tap('face-2');await snap('03-officer');
 await tap('pane-1');await tap('style-0');await snap('04-stats');
 const stats=()=>Array.from({length:5},(_,i)=>Number($('stat-'+i).value));
 const base=stats();
 await tap('add-1');await page('transfer');await tap('amount-10');await tap('from-0');
 await snap('04b-transfer');await tap('transfer');await page('craft');
 if(stats()[0]!==base[0]-10||stats()[1]!==base[1]+10||stats().reduce((a,b)=>a+b)!==250)throw Error('point transfer');
 await tap('undoDraft');
 if(String(stats())!==String(base))throw Error('point undo');
 await tap('redoDraft');
 if(stats()[0]!==base[0]-10)throw Error('point redo');
 await tap('pane-2');await tap('slot-1');await pick('trait-',x=>x.getAttribute('aria-pressed')==='false');await snap('04c-traits');
 await tap('reroll');await page('candidate');await snap('05-compare');
 await tap('keepPick');await tap('apply');await page('newCampaign');await tap('start');
 await until(()=>!$('realm').hidden,'map load');await snap('06-realm');
 if(!$('commander').textContent.includes('이솔'))throw Error('officer mismatch');
 await tap('brief');await page('mapBrief');await snap('06b-brief');await tap('back');
 await tap('march');await page('mapDestinations');await snap('07-targets');
 document.querySelector('[data-do^="map-plan-"]').click();await page('mapPlan');await snap('08-plan');
 await tap('compare');await page('mapCompare');await snap('08b-compare');
 await pick('lead-',e=>!e.classList.contains('chosen'));await page('mapPlan');await snap('08c-changed');
 await tap('back');await page('mapCompare');await tap('back');await page('mapPlan');
 await tap('queue');await delay(700);await snap('09-next');
 if(!$('modal').hidden)await tap('back');
 if(!$('modal').hidden)await tap('closeSheet');
 await tap('court');await tap('save');await until(()=>!$('home').hidden,'saved');await snap('10-continue');
 await tap('records');await tap('empty-1');await page('newCampaign');await tap('side-1');await tap('cross');
 await until(()=>!$('game').hidden,'battle load');await delay(1100);await snap('11-battle');
 await tap('advance');await delay(260);
 if($('advance').getAttribute('aria-pressed')!=='true')throw Error('escort not selected');
 await snap('11b-advance');
 await tap('command');await delay(130);await snap('12-orders');
 const order=n=>document.querySelector('[data-order="'+n+'"]').click();
 const squad=i=>document.querySelector('[data-squad="'+i+'"]').click();
 const before=$('clock').innerText;order(2);squad(2);order(5);order(0);squad(2);squad(3);
 await tap('formation');await tap('form-5');
 await tap('zoom');await snap('13-wide');
 if($('clock').innerText!==before)throw Error('not paused');
 await tap('pause');await tap('saveHome');await until(()=>!$('home').hidden,'saved field');
 await tap('records');await snap('14-archives');
 await tap('back');
 if($('home').hidden)await tap('closeSheet');
 await tap('war');await until(()=>!$('game').hidden||!$('modal').hidden,'load');
 if(!($('modal').hidden)){out('restore '+$('modal').innerText.slice(0,116));await tap('battle')}
 await until(()=>!$('game').hidden,'field restore');
 await snap('15-restored');
 if($('execute').hidden||$('clock').innerText!==before)throw Error('lost plan');
 await tap('execute');await delay(550);await snap('16-executed');
 await tap('command');await tap('pause');await tap('saveHome');await until(()=>!$('home').hidden,'saved field');
 await tap('records');await tap('empty-2');await page('newCampaign');await tap('world-1');await tap('side-1');
 await snap('18-world');await tap('start');await until(()=>!$('realm').hidden,'world');
 await snap('19-capital');
 // Check the balance against what the player saw, without reading game state.
 const coins=el=>Number(el.textContent.replace(/[^0-9]/g,''));
 const figure=label=>{
   const row=[...$('paper').querySelectorAll('.report div')].find(e=>e.querySelector('span')?.textContent===label);
   if(!row)throw Error('missing amount '+label);
   return coins(row.querySelector('b'));
 };
 await tap('townInfo');await page('mapTown');await tap('build');await page('mapBuild');
 await pick('project-');await page('buildConfirm');await tap('construct');await page('mapTown');
 const beforeRush=coins($('silver'));
 await tap('construction');await tap('reviewHurry');await page('reviewHurry');await snap('19b-hurry');
 const balance=figure('지출 후 국고'),refund=figure('단축 후 취소 시 환급액');
 await tap('back');await page('construction');
 if(coins($('silver'))!==beforeRush)throw Error('charged on preview');
 await tap('reviewHurry');await tap('hurry');await page('mapTown');
 if(coins($('silver'))!==balance)throw Error('incorrect payment');
 await tap('construction');await tap('askCancel');await page('cancelBuild');await snap('19c-refund');
 if(figure('환급액')!==refund||figure('취소 후 국고')!==balance+refund)throw Error('incorrect refund');
 await tap('construction');await tap('askCancel');await tap('cancelBuild');await page('mapTown');
 if(coins($('silver'))!==balance+refund||!item('build'))throw Error('cancel balance');
 await tap('closeSheet');await tap('cabinet');await page('mapCabinet');
 await tap('desk-1');await page('mapCabinet');await pick('research-');await page('research');await snap('20-research');
 await pick('study-');await page('mapCabinet');
 await tap('desk-4');await page('mapCabinet');await snap('20b-victory');
 await pick('pathTo-');await page('syllabus');await snap('20c-path');
 await pick('topic-');await page('research');await tap('back');await page('syllabus');
 await pick('reserve-');await page('mapCabinet');await until(()=>item('pathTo-'),'study schedule');
 await snap('20d-scheduled');await tap('back');
 await tap('day');await tap('skip-0');await until(()=>!$('day').innerText.includes('00시')&&$('modal').hidden,'first hour');
 await tap('mapZoom');await snap('21-front');
 await tap('brief');await page('mapBrief');await snap('22-alerts');await pick('threat-');await page('mapCompare');await snap('23-relief');
 await tap('closeSheet');await tap('staff');await page('mapStaff');await tap('roster-2');await snap('24-government');
 if(item('freeOnly')){
    await tap('freeOnly');
    const candidate=item('person-',el=>!el.classList.contains('chosen'));
    if(candidate){
      await tap(candidate.dataset.do);await page('officer');await tap('appoint-3');await page('appoint');
      await snap('24b-appointment');await tap('job-3');await page('mapStaff');
    }
 }
 await tap('back');
 await tap('townInfo');await page('mapTown');
 if(item('civic')){
   await tap('civic');await page('mapCivic');await snap('24c-civic');
 }
 await tap('closeSheet');
 await tap('day');await page('mapTime');await tap('guards-1');if(!item('skip-3'))throw Error('7 day skip missing');
 await snap('24d-time');await tap('back');
 await tap('staff');await page('mapStaff');await tap('roster-1');
 if(!$('paper').querySelector('.ratings'))throw Error('no field stats');
 await snap('24e-commanders');await tap('back');
 await size('short');await snap('25-short');await size('compact');await snap('26-compact');
 await size('full');await tap('court');await tap('save');await until(()=>!$('home').hidden,'save continent');
 await tap('war');await until(()=>!$('realm').hidden,'reload world');
 await tap('day');await page('mapTime');
 if(item('guards-1')?.getAttribute('aria-pressed')!=='true')throw Error('lost guard preference');
 await tap('back');await tap('cabinet');await page('mapCabinet');await tap('desk-1');
 await pick('pathTo-');await page('syllabus');await tap('clearStudy');await page('mapCabinet');
 if(item('pathTo-'))throw Error('queue not cleared');
 await tap('back');await tap('court');await tap('save');await until(()=>!$('home').hidden,'archive world');
 await tap('records');await tap('load-0');await until(()=>!$('realm').hidden,'resume first');
 for(let i=0;i<10&&!item('pledge-1');i++){
   if(!$('modal').hidden)break;
   await tap('day');await tap('skip-2');
   await until(()=>!$('modal').hidden||(!$('flow').disabled&&!$('flow').classList.contains('running')),'day');
   await delay(380);
 }
 if(item('pledge-1')){
   await tap('pledge-1');await snap('29-pledge');
   await tap('save');await until(()=>!$('home').hidden,'pledge save');await tap('war');await page('mapClash');
   if(item('pledge-1')?.getAttribute('aria-pressed')!=='true')throw Error('lost pledge');
   await tap('resolve');await tap('simulate');
   if($('modal').dataset.page==='mapResolving')await snap('29b-progress');
   await page('mapOutcome');await snap('30-report');
   if(!$('paper').textContent.includes('생환 서약'))throw Error('no pledge result');
   await tap('result');await delay(400);
 }
 if(!$('modal').hidden&&item('save'))await tap('save');
 else{await tap('court');await tap('save')}
 await until(()=>!$('home').hidden,'saved first');
 await tap('start');await until(()=>!$('game').hidden,'quick');
 await tap('command');await snap('17-quick');await size('compact');await snap('27-narrow');await size('short');await snap('28-small');
 await size('full');out('PASS');
}
addEventListener('load',()=>play().catch(async e=>{out('stop '+e.message);try{await snap('last')}catch{}out('FAILED '+String(e).slice(0,170))}),{once:true});
})();
