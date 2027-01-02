import {sheetControls} from './sheets.js';
import {createRealm} from './realm.js';
import {cultures} from './cultures.js';
import {icon,drawIcons} from './icons.js';
import {Field,clamp} from './field.js';
import {Q,STRIDE,formations,orders as orderNames,count,readiness,stage,planned,verdict,escort} from './tactics.js';

const $=id=>document.getElementById(id);
const txt=(id,value)=>{const e=$(id),s=String(value);if(e.textContent!==s)e.textContent=s};
const show=(id,on=true)=>{const el=$(id);if(el.hidden===!!on)el.hidden=!on};
const on=(id,fn)=>$(id).addEventListener('click',fn);
const pref=k=>{try{return localStorage.getItem('hanul-402:'+k)}catch{return null}};
function save(k,v){try{localStorage.setItem('hanul-402:'+k,String(v))}catch{}}
const terrainNames=['평야','강가','해안','숲','구릉','산악','초원','사막','밀림'];
const climate=['맑음','비','안개','눈'];
const planNames=['넓은 전선','좁은 길','화살 방어','기병 방어','양익 포위','정면 돌파'];
const waitText=['군기를 세우는 중','두 군대가 진을 치는 중','전장을 그리는 중'];
const options={left:0,right:1,terrain:0,weather:0};
for(const [key,n] of Object.entries({left:cultures.length,right:cultures.length,terrain:9,weather:4})){
  const i=Number(pref(key));if(pref(key)!==null&&Number.isInteger(i)&&i>=0&&i<n)options[key]=i;
}
if(options.left===options.right)options.right=(options.left+1)%cultures.length;
let run=false,loading=false,halted=false,orders=false,mask=63,aim=false,panel='',speed=1,id=0;
let plan=null,planHistory=[],troops={},selectAll=true;
let now,ids,skills,choice,worker,watchdog,progressTimer,raf,toastTimer,prevFocus=null,ended=false;
let lefty=pref('lefty')==='1',sound=pref('audio')!=='0',context;
const buffers={},lastAudio={};
function armAudio(){
  if(!sound)return;
  try{
    if(!context){
      context=new (window.AudioContext||window.webkitAudioContext)();
      for(const name of ['click','slice','draw','counter','impact','turn','book']){
        fetch('art/'+name+'.mp3').then(r=>r.arrayBuffer())
        .then(data=>context.decodeAudioData(data)).then(buf=>buffers[name]=buf).catch(()=>{});
      }
    }
    if(context.state!=='running')context.resume().catch(()=>{});
  }catch{sound=false}
}
function effect(name,volume=1){
  if(!sound||!context||!buffers[name]||document.hidden)return;
  const t=performance.now();
  if(t-(lastAudio[name]||0)< (name==='impact'?290:80))return;
  lastAudio[name]=t;
  const s=context.createBufferSource(),gain=context.createGain();
  s.buffer=buffers[name];s.playbackRate.value=.94+Math.random()*.12;
  gain.gain.value=(name==='click'?.23:.4)*volume;
  s.connect(gain);gain.connect(context.destination);s.start();
  s.onended=()=>{s.disconnect();gain.disconnect()};
}
const field=new Field($('field'),effect);
const send=(type,data={})=>worker?.postMessage({type,generation:id,...data});
const pad=n=>String(n).padStart(2,'0');
const time=n=>pad(Math.floor(n/1200))+':'+pad(Math.floor(n/20)%60);
function clearNotice(){
  clearTimeout(toastTimer);
  show('flash',false);show('fieldNotice',false);
}
function toast(message,ms=1550){
  clearNotice();
  const where=run&&!panel?'fieldNotice':'flash';
  txt(where,message);show(where);
  toastTimer=setTimeout(()=>show(where,false),ms);
}
function settings(){
  $('app').classList.toggle('lefty',lefty);
  $('sound').innerHTML=icon(sound?'sound':'mute');
  $('sound').setAttribute('aria-pressed',String(sound));
  $('sound').setAttribute('aria-label',sound?'효과음 끄기':'효과음 켜기');
}
function toggleSound(){
  sound=!sound;save('audio',+sound);
  if(sound){armAudio();effect('draw')}
  settings();
}
const slotName='hanul-402:field-v1';
let slot=null,baseRevision=null,saving=false,saveTimer,saveError='',restoring=false;
const battleKey=border=>border?realm.fieldKey():slotName;
function readSlot(border=false){
  try{
    const value=JSON.parse(localStorage.getItem(battleKey(border)));
    const o=value?.choice;
    if(!o||!!o.border!==!!border||typeof value.revision!=='string'||value.revision.length>90||
       typeof value.value!=='string'||value.value.length>2000000||
       !Array.isArray(value.queued)||value.queued.length>256||
       !value.queued.every(a=>Array.isArray(a)&&a.length===4&&a.every(Number.isFinite))||
       !Number.isSafeInteger(value.tick)||value.tick<0)return null;
    for(const [key,limit] of Object.entries({left:cultures.length,right:cultures.length,seed:65536,terrain:9,weather:4})){
      if(!Number.isInteger(o[key])||o[key]<0||o[key]>=limit)return null;
    }
    return value;
  }catch{return null}
}
function saveFailed(reason){
  const first=!saveError;
  saveError=reason||'브라우저 저장 공간이 부족해요.';
  if(saving){
    clearTimeout(saveTimer);saving=false;pauseMenu();
  }
  if(first||panel==='pause')toast(saveError,3000);
  if(panel==='pause')txt('saveState',saveError);
}
function archive(m){
  if(!run||ended)return;
  const previous=readSlot(choice.border);
  if(choice.border&&!realm.inControl()){
    saveFailed('다른 탭에서 저장한 캠페인을 보호하고 있어요.');return;
  }
  // An older tab must not overwrite another tab's more recent battle.
  if((previous?.revision??null)!==baseRevision){
    saveFailed('다른 탭에서 저장한 전투를 보호하고 있어요.');return;
  }
  const revision=Date.now().toString(36)+'-'+Math.random().toString(36).slice(2);
  const data={value:m.value,queued:m.queued,plan:m.plan,tick:m.tick,choice,revision,allies:now[2],enemies:now[3]};
  try{localStorage.setItem(battleKey(choice.border),JSON.stringify(data))}
  catch{saveFailed();return}
  baseRevision=revision;slot=data;saveError='';
  if(panel==='pause')txt('saveState','이 기기에 저장됨　'+time(m.tick));
  if(m.request&&saving){
    saving=false;clearTimeout(saveTimer);
    goHome();toast('전투를 저장했어요.');
  }
}
function forget(){
  try{if(baseRevision&&readSlot(choice.border)?.revision===baseRevision)localStorage.removeItem(battleKey(choice.border))}catch{}
}
function saveHome(){
  if(!run||ended||saving)return;
  saving=true;
  modal('saving','전투 저장 중','<p>이 브라우저에 전투를 저장하고 있어요.</p>','',null);
  send('checkpoint');
  saveTimer=setTimeout(()=>saveFailed('저장이 지연되고 있어요. 다시 시도해 주세요.'),5000);
}
function askNew(){
  slot=readSlot();
  if(!slot){begin();return}
  modal('replace','새 전투를 시작할까요?',
    '<p>'+cultures[slot.choice.left].short+' 대 '+cultures[slot.choice.right].short+'　'+time(slot.tick)+'</p><p>새 전투가 시작되면 이 기기의 이전 전투를 덮어써요.</p>',
    buttonHtml('fresh','새 전투 시작','swords','gold')+buttonHtml('continue','하던 전투 이어하기','play','soft'),prepare);
}
function playSaved(){
  slot=readSlot();
  if(slot){begin(false,slot);return}
  refreshHome();begin();
}
function unreadable(){
  goHome();
  if(choice.border){
    modal('badWar','저장한 전투를 열 수 없어요',
      '<p>이전 전투 기록을 그대로 두었어요. 캠페인 지도에서 이 교전을 다시 시작할 수 있어요.</p>',
      buttonHtml('map-recover','교전 선택으로','flag','gold')+buttonHtml('return','닫기','close','soft'),close);
    return;
  }
  modal('badSave','저장을 읽을 수 없어요',
    '<p>이전 전투가 손상됐거나 다른 버전에서 만든 저장이에요. 새 전투를 시작하기 전까지 이 파일은 그대로 남아요.</p>',
    buttonHtml('prepare','새 전투 설정','flag','gold')+buttonHtml('return','닫기','close','soft'),close);
}
window.addEventListener('storage',e=>{if(!run&&!loading&&e.key===slotName)refreshHome()});
window.addEventListener('pageshow',()=>{if(!run&&!loading)refreshHome()});
const team=(k,right=false)=>{
  const d=cultures[k];
  return '<span class="team'+(right?' r':'')+'"><img alt="" src="art/'+d.id+'.png">'+
   '<span><em>'+(right?'적군':'아군')+'</em><b>'+d.short+'</b></span></span>';
};
function refreshHome(){
  realm.refresh();
  slot=readSlot();
  const o=slot?.choice||options;
  $('match').innerHTML=team(o.left)+'<span class="duel">'+(slot?'<small>저장됨</small><strong>'+time(slot.tick)+'</strong>':icon('swords'))+'</span>'+team(o.right,true);
  $('start').querySelector('[data-icon]').innerHTML=icon(slot?'play':'swords');
  txt('startLabel',slot?'전투 이어하기':'빠른 전투');
  txt('quickTitle',slot?time(slot.tick)+' · '+cultures[o.left].short:cultures[o.left].short+' 대 '+cultures[o.right].short);
  txt('setupLabel',slot?'새 전투':'전장 설정');
  $('choose').setAttribute('aria-label',cultures[o.left].name+' 대 '+cultures[o.right].name+', 전장 설정');
}
function buttonHtml(key,label,glyph,style='row'){
  return '<button class="'+style+'" data-do="'+key+'">'+(glyph?icon(glyph):'')+'<span>'+label+'</span>'+
    (style.startsWith('row')?icon('right'):'')+'</button>';
}
const help=(key,title,note)=>'<div class="help">'+icon(key)+'<span><b>'+title+'</b><small>'+note+'</small></span></div>';
const sheet=sheetControls($,close);
function modal(kind,title,body,foot,back){
  const old=panel;
  clearNotice();
  sheet.remember(old,kind);
  if(!panel)prevFocus=document.activeElement;
  panel=kind;$('modal').dataset.page=kind;txt('caption',title);
  $('paper').innerHTML=body;$('foot').innerHTML=foot;
  $('back').hidden=!back;$('back').onclick=back||null;
  $('home').inert=$('game').inert=$('realm').inert=true;
  show('modal');sheet.reveal(kind,old);
  $('modal').onkeydown=e=>{
    if(e.key!=='Tab')return;
    const nodes=[...$('modal').querySelectorAll('button:not([hidden]):not(:disabled),input:not(:disabled),select:not(:disabled)')];
    if(!nodes.length)return;
    if(e.shiftKey&&document.activeElement===nodes[0]){e.preventDefault();nodes.at(-1).focus()}
    else if(!e.shiftKey&&document.activeElement===nodes.at(-1)){e.preventDefault();nodes[0].focus()}
  };
  if(document.activeElement?.matches(':focus-visible'))$('modal').querySelector('button:not([hidden])')?.focus({preventScroll:true});
}
function close(){
  show('modal',false);panel='';sheet.hide();
  $('home').inert=$('game').inert=$('realm').inert=false;
  if(prevFocus?.isConnected&&prevFocus.matches(':focus-visible'))prevFocus.focus({preventScroll:true});
}
const row=(key,label,value)=>'<button class="setting" data-do="'+key+'" aria-pressed="'+value+'">'+
   icon(key==='audio'?'sound':'hand')+'<span>'+label+'</span><em>'+(value?'켬':'끔')+'</em></button>';
function preferences(){
  modal('settings','게임 설정',row('audio','효과음',sound)+row('lefty','오른쪽 이동 스틱',lefty)+
    '<p class="note">이동 스틱과 공격 버튼의 위치를 맞바꿀 수 있어요.</p>'+
    buttonHtml('credits','만든 사람들','book')+
    '<div class="footnote">천추 0.5.0　/　대륙의 군주</div>',buttonHtml('return','확인','check','gold'),goBack);
}
function credits(){
  modal('credits','만든 사람들',
    '<h3>천추　Heavenspire</h3><p>기획과 감독　Youngjae</p><p>한울의 국경 전쟁과 대륙 전쟁, 실시간 야전을 휴대폰에서 즐길 수 있습니다.</p>'+
    '<h3>효과음</h3><p>Kenney　CC0 1.0</p><h3>글꼴</h3><p>Song Myung　© 2018 The Song Myung Project Authors</p><p>Pretendard　© 2021 Kil Hyung-jin</p>'+
    '<p><a href="./art/OFL-SongMyung.txt">Song Myung 라이선스</a><br><a href="./art/OFL-Pretendard.txt">Pretendard 라이선스</a></p>'+
    '<h3>실행 환경</h3><p>.NET WebAssembly　Microsoft, MIT</p><p><a href="./art/dotnet-license.txt">라이선스</a>　<a href="./art/dotnet-notices.txt">저작권 고지</a></p>',
    buttonHtml('preferences','닫기','check','gold'),preferences);
}
function instructions(){
  const own=cultures[run?choice.left:slot?.choice.left??options.left];
  modal('guide','조작법',
    (run?'':'<h3>캠페인</h3>'+
      help('map','왕국 선택','국경 전쟁은 두 나라와 10개 고을, 대륙 전쟁은 일곱 나라와 60개 고을이 등장해요. 원하는 세력과 장수를 고르세요.')+
      help('undo','나만의 장수 만들기','새 후보를 눌러 두 인물을 비교하세요. 오른쪽 위에서 후보 선택과 능력치 변경을 되돌리거나 다시 적용할 수 있어요.')+
      help('route','행군 계획','부대를 고르고 고을 이름을 누르면 경로가 보여요. 행군 계획에서 병력과 군량을 확인한 뒤 출발하세요.')+
      help('council','조정','안건을 결정하고 연구와 칙령을 선택해요. 조정의 승리 탭에서 남은 목표를 확인하세요.')+
      help('save','전쟁 기록','이 기기에 자동으로 저장해요. 전쟁 기록에서 다른 저장 자리를 고를 수 있어요.')+
      '<h3>실시간 야전</h3>')+
    help('compass','장수 이동','스틱을 끌거나 전장을 한 번 누르면 그곳으로 움직여요.')+
    help('people','전군 진격','모두 대기 중일 때 전군을 공격에 보내고 장수는 가까운 아군과 나란히 가요. 이미 이동 중인 부대에는 동행할 수 있어요.')+
    help('flag','단독 추적','장수만 가까운 적에게 달려가요. 스틱을 움직이거나 멈춤을 누르면 동행과 추적을 끝내요.')+
    help('sword','공격과 돌진','공격을 누르고 있으면 가까운 적을 계속 공격해요. 돌진은 이동하는 쪽으로 나아가요.')+
    help('flag','전술 정지','지휘를 누르면 전투가 멈춰요. 번호를 눌러 부대를 고르고 명령을 정한 뒤 실행하세요. 실시간으로도 지휘할 수 있어요.')+
    help('move','부대별 명령','이동을 누르고 목적지를 짚으세요. 공격은 가까운 적에게 접근하고, 대기는 제자리에서 싸워요. 진형과 불화살은 이동 명령과 함께 쓸 수 있어요.')+
    help('horn','집결과 승패','숫자는 집결로 사기를 회복할 수 있는 주변 부대 수예요. 기력 30을 써요. 싸우거나 재집결할 수 있는 부대가 없으면 패배해요.')+
    help('locate','전장 둘러보기','손가락으로 드래그하거나 두 손가락으로 확대하세요. 왼쪽 위 조준점을 누르면 장수를 따라가요.')+
    '<h3>'+own.name+'의 기술</h3>'+(run?skills:own.skills).map((s,i)=>help(i?'mist':'spark',s.name+(s.rank?' '+s.rank+'단계':'')+'　기력 '+s.cost,s.description)).join('')+
    help('pause','잠시 멈추기','왼쪽 위에서 멈추거나 저장할 수 있어요. 전투는 약 3초마다 이 브라우저에 저장돼요. 저장 공간을 비우면 기록도 사라져요.'),
    buttonHtml('return','알겠어요','check','gold'),goBack);
}
function goBack(){if(run)pauseMenu();else close()}
function tune(which,label,choices){
  return '<div class="tune"><span>'+label+'</span><button aria-label="이전 '+label+'" data-do="'+which+'-">'+icon('left')+
    '</button><b>'+choices[options[which]]+'</b><button aria-label="다음 '+label+'" data-do="'+which+'+">'+icon('right')+'</button></div>';
}
function prepare(){
  function army(key,other){
    const nation=cultures[options[key]];
    return '<button data-do="'+key+'" class="'+(other?'red':'blue')+'"><span>'+(other?'적군':'아군')+'</span>'+
     '<img alt="" src="art/'+nation.id+'.png"><b>'+nation.name+'</b><small>진영 바꾸기　›</small></button>';
  }
  const our=cultures[options.left];
  modal('setup','전장 설정','<div class="roster">'+army('left',false)+army('right',true)+
    '<button class="change" data-do="swap" aria-label="양쪽 진영 맞바꾸기">'+icon('swap')+'</button></div>'+
    tune('terrain','지형',terrainNames)+tune('weather','날씨',climate)+
    '<h3>'+our.name+'의 기술</h3>'+our.skills.map((s,i)=>help(i?'mist':'spark',s.name+' 　기력 '+s.cost,s.description)).join(''),
    buttonHtml('start','전투 시작','swords','gold'),close);
  refreshHome();
  for(const [k,v] of Object.entries(options))save(k,v);
}
function roster(key){
  const rival=key==='left'?'right':'left';
  modal('team',key==='left'?'아군 선택':'적군 선택',cultures.map((n,i)=>
    '<button class="row country'+(i===options[key]?' active':'')+'" data-do="'+key+'-'+i+'">'+
    '<img alt="" src="art/'+n.id+'.png"><span><b>'+n.name+'</b><small>'+n.description+' </small></span>'+
    (i===options[key]?icon('check'):i===options[rival]?icon('swap'):icon('right'))+'</button>').join(''),
    buttonHtml('prepare','돌아가기','left','soft'),prepare);
}
on('sound',()=>{toggleSound();toast(sound?'효과음을 켰어요.':'효과음을 껐어요.')});
on('settings',preferences);on('choose',prepare);on('how',instructions);on('start',playSaved);
document.addEventListener('pointerdown',e=>{
  if(!context&&sound)armAudio();
  if(e.target.closest('button:not(.skill):not(:disabled)'))effect('click');
},{passive:true});
function action(event) {
  const key=event.target.closest('[data-do]')?.dataset.do;
  if(!key)return;
  if(key.startsWith('map-')){realm.action(key);return}
  if(key==='audio'){toggleSound();preferences();return}
  if(key==='lefty'){lefty=!lefty; save('lefty',+lefty);settings();preferences();return}
  if(key==='swap'){[options.left,options.right]=[options.right,options.left];prepare();return}
  if(key==='left'||key==='right'){roster(key);return}
  if(/^(left|right)-\d$/.test(key)){
    const [side,i]=key.split('-'),other=side==='left'?'right':'left';
    if(+i===options[other])options[other]=options[side];
    options[side]=+i;prepare();return;
  }
  if(/^(terrain|weather)[+-]$/.test(key)){
    const kind=key.slice(0,-1),n=kind==='terrain'?9:4;
    options[kind]=(options[kind]+(key.endsWith('+')?1:n-1))%n;prepare();return;
  }
  if(key.startsWith('form-')){issue(Number(key.slice(5))+10);resume();return}
  const acts={preferences,guide:instructions,prepare,start:askNew,fresh:()=>begin(),continue:playSaved,return:goBack,credits,resume,home:goHome,saveHome,
    abandon:()=>{forget();goHome()},
    retry:()=>begin(true),leave:()=>confirmLeave(false),reset:()=>confirmLeave(true),report:summary};
  acts[key]?.();
}
$('modal').addEventListener('click',action);
$('modal').addEventListener('click',e=>{if(e.target===$('modal')&&!$('back').hidden)$('back').click()});
// Rendering is independent of the deterministic 20 Hz worker.
let warm=false, ready=false, chasing=false, target=null,guard=-1,lowHealth=false;
let advanceSequence=0,waitingForAdvance=0;
function getWorker(){
  if(worker)return worker;
  worker=new Worker('./engine.js',{type:'module'});
  worker.onerror=e=>loadFailure(e.message||'전투 환경을 불러올 수 없어요.');
  worker.onmessage=async({data:m})=>{
    if(m.type==='border'){realm.receive(m);return}
    if(m.type==='ready'){ready=true;if(loading)progress(50);return}
    if(m.type==='error'&&(!m.generation||id===m.generation)){loadFailure(m.reason);return}
    if(m.generation!==id)return;
    if(m.type==='checkpoint'){archive(m);return}
    if(m.type==='cannotSave'){saveFailed('현재 전투를 저장할 수 없어요.');return}
    if(m.type==='restoreFailure'){unreadable();return}
    if(m.type==='setup'){
      if(!loading)return;
      ids=m.ids;now=m.frame;skills=m.skills;plan=m.plan??null;planHistory=[];
      progress(65);
      const mine=id;
      try{
        await field.setup(m,choice,n=>{if(mine===id)progress(65+n*30)},()=>loading&&mine===id);
        if(loading&&mine===id)initFight();
      }catch(e){if(mine===id)loadFailure(e.message)}
    }else if(m.type==='frame'&&run){
      now=m.frame;
      field.update(now,speed);
      updateControls();
      if(now[1]>=0)finish();
    }else if(m.type==='sent'){
      if(m.advance){
        if(m.advance!==waitingForAdvance)return;
        waitingForAdvance=0;
        if(m.count)return;
        endChase();updateEnemy();
      }
      const count=Math.abs(m.count);
      const label=m.action===5?(m.count>0?'불화살 켜기':'불화살 끄기'):m.action>=10?formations[m.action-10]:['대기','이동','공격','후퇴','따르기'][m.action];
      toast(count?count+'개 부대에 '+label+' 명령':m.action===5?'사격할 수 있는 부대를 선택하세요.':'명령을 내릴 수 있는 부대가 없어요.');
    }
  };
  return worker;
}
function progress(n){
  $('progressFill').style.width=n+'%';
  txt('loadingHint',waitText[n<48?0:n<63?1:2]);
}
function idleEngine(){
  if(warm||worker||document.hidden)return;
  warm=true;
  if(navigator.connection?.saveData)return;
  try{getWorker()}catch{warm=false}
}
function begin(again=false,record=null,config=null){
  if(loading)return;
  if(run)goHome();
  restoring=!!record;
  baseRevision=(record||readSlot(!!config?.border))?.revision??null;
  saveError='';saving=false;
  choice=config?{...config}:record?{...record.choice}:again===true&&choice?{...choice}:{...options,seed:Math.floor(Math.random()*65000)+1};
  id++;
  const mine=id;
  close();effect('draw');armAudio();
  loading=true;ended=false;
  show('home',false);show('game',false);show('loading');show('flash',false);
  progress(ready?45:7);
  let step=7;
  progressTimer=setInterval(()=>{if(!ready&&mine===id)progress(step=Math.min(43,step+2))},250);
  watchdog=setTimeout(()=>{if(loading&&mine===id)loadFailure('timeout')},45000);
  try{getWorker();send('start',{...choice,record})}catch(e){loadFailure(e.message)}
}
function loadFailure(reason){
  console.warn('전투 로딩',String(reason).slice(0,196));
  worker?.terminate();worker=null;ready=false;
  realm.failure(reason);
  if(!loading&&!run)return;
  goHome();
  modal('failure','연결을 확인해 주세요','<p>전투 파일을 불러오지 못했어요. Safari나 Chrome의 최신 버전에서 다시 시도해 주세요.</p>',
    buttonHtml(choice?.border?'map-entry':restoring?'continue':'start','다시 시도','restart','gold'),close);
}
function cancelLoading(){if(!realm.cancel())goHome()}
on('cancelLoading',cancelLoading);
function goHome(){
  realm.leave();
  clearTimeout(watchdog);clearInterval(progressTimer);cancelAnimationFrame(raf);
  clearTimeout(saveTimer);saving=false;
  clearGestures();send('leave');id++;loading=run=halted=ended=false;
  clearNotice();show('game',false);show('loading',false);show('home');close();
  field.destroy();refreshHome();settings();
}
// Troop art and abilities follow the regiment's culture. The scoreboard
// identifies who it actually fights for, including local outlaws.
function banner(side,full=false){
  const key=choice.houses?.[side]??(side?choice.right:choice.left);
  return key<0?'도적단':cultures[key][full?'name':'short'];
}
function initFight(){
  clearTimeout(watchdog);clearInterval(progressTimer);
  loading=false;run=true;halted=false;ended=false;orders=false;aim=false;speed=1;selectAll=true;
  guard=-1;waitingForAdvance=0;lowHealth=false;
  troops=readiness(now);
  mask=troops.able;field.mask=mask;field.plan=[];
  txt('allyLabel',banner(0));txt('foeLabel',banner(1));
  txt('speed','1×');
  for(let i=0;i<2;i++){
    const skill=skills[i],b=$('skill'+(i+1)),name=b.querySelector('.name');
    b.hidden=!skill;if(!skill)continue;
    const shorter={'신명 내림':'신명','산신의 안개':'안개','천문관의 날읽기':'날읽기','검가 맹서':'맹서','거인의 포효':'포효','늪의 인내':'인내','해가면의 위엄':'위엄','놋쇠 햇빛':'햇빛'};
    name.textContent=shorter[skill.name]||skill.name.replaceAll(' ','').slice(0,3);
    b.title=skill.name;
    b.setAttribute('aria-label',skill.name+' 사용');
  }
  show('loading',false);show('home',false);show('game');show('orders',false);
  show('heroControls');show('hint',false);show('command');
  $('command').firstElementChild.innerHTML=icon('flag');
  txt('commandLabel','지휘');reflectZoom();
  if(plan)switchOrderMode(true,false);
  else {drawMode();field.resize()}
  updateControls();
  if(document.hidden)pauseMenu();else {
    if(!plan)send('resume');
    effect('draw');
    if(plan)toast('저장한 명령을 검토하고 실행하세요.');
    else if(restoring)toast('저장한 전투를 이어가요.　'+time(now[0]));
    else toast(terrainNames[choice.terrain]+'　/　'+climate[choice.weather]+'　　스틱을 끌어 이동하세요',2400);
    raf=requestAnimationFrame(draw);
  }
}
let lastPaint=0;
function draw(t){
  if(!run||halted||ended)return;
  // A paused battlefield only needs path and marker animation. Avoid
  // repainting hundreds of idle characters at the display's peak frequency.
  if(!plan||t-lastPaint>=50||pointers.size){
    field.paint(t);lastPaint=t;
    if(!plan)steer();
  }
  raf=requestAnimationFrame(draw);
}
function freeze(){
  if(!run||halted)return;
  halted=true;send('pause');cancelAnimationFrame(raf);clearGestures();clearNotice();
}
function resume(){
  if(!run||ended)return;
  close();halted=false;if(!plan)send('resume');
  cancelAnimationFrame(raf);raf=requestAnimationFrame(draw);
}
function pauseMenu(){
  if(!run||ended)return;
  freeze();
  const label=saveError|| (slot?.revision===baseRevision&&slot?'이 기기에 저장됨　'+time(slot.tick):'자동 저장 중');
  modal('pause','일시정지','<p id="saveState">'+label+'</p>'+buttonHtml('saveHome','저장하고 첫 화면으로','save')+
    buttonHtml('report','전황 보기','list')+buttonHtml('guide','조작법','book')+
    buttonHtml('preferences','게임 설정','gear')+
    (choice.border?'<p class="note">캠페인의 야전이에요. 저장하면 첫 화면에서 이어갈 수 있어요.</p>':
      buttonHtml('reset','다시 전투','restart')+buttonHtml('leave','전투 포기','close','row danger')),
    buttonHtml('resume','계속하기','play','gold'),resume);
}
function confirmLeave(restart){
  modal('leave',restart?'다시 시작할까요?':'전투를 끝낼까요?',
    '<p>'+(restart?'처음부터 다시 시작하면 진행 중인 전투를 덮어써요.':'진행 중인 전투와 자동 저장 기록을 지워요.')+'</p>',
    buttonHtml(restart?'retry':'abandon',restart?'처음부터 다시 전투':'전투 포기하고 나가기',restart?'restart':'home','gold')+
    buttonHtml('resume','계속 플레이','play','soft'),pauseMenu);
}
function summary(){
  freeze();
  const lines=(ally)=>{
    const nation=cultures[ally?choice.left:choice.right];
    let list='<h3>'+(ally?'아군 · ':'적군 · ')+banner(ally?0:1,true)+'　'+now[ally?2:3]+'명</h3><div class="report'+(ally?'':' enemy')+'">';
    for(let i=0;i<now[4];i++){
      const j=Q+i*STRIDE;
      if(Boolean(now[j+3])===ally)continue;
      const condition=['정상','동요','패주','전멸'][now[j+7]];
      list+='<div><span>'+nation.units[ids[i]][0].replace(nation.short+' ','')+'</span><b>'+now[j+4]+' / '+now[j+5]+'</b><em>'+condition+'</em></div>';
    }
    return list+'</div>';
  };
  modal('report','전황 보기','<p>전투 시간　'+time(now[0])+'　  장수 처치 수　'+now[21]+'</p>'+lines(true)+lines(false),
    buttonHtml('resume',plan?'명령으로 돌아가기':'전투 재개',plan?'left':'play','gold'),resume);
}
function finish(){
  if(ended)return;
  ended=true;freeze();field.paint(performance.now()+75);
  if(choice.border){realm.finish(false,verdict(now));return}
  forget();
  const win=now[1]===0,even=now[1]===2;
  const hero=cultures[win||even?choice.left:choice.right];
  const n=Number(pref('fights')||0)+1,v=Number(pref('wins')||0)+(win?1:0);
  save('fights',n);save('wins',v);
  modal('over',even?'무승부':win?'승리':'패배',
    '<div class="result"><img alt="" src="art/'+hero.id+'.png"><div><h2>'+(even?'두 군대가 물러났습니다':hero.name+' 승리')+
    '</h2><p>전투 시간　'+time(now[0])+'</p></div></div><p class="debrief">'+verdict(now)+'</p><div class="report"><div><span>아군 잔류</span><b>'+now[2]+'명</b></div><div><span>적군 잔류</span><b>'+now[3]+'명</b></div><div><span>내 장수의 처치 수</span><b>'+now[21]+'</b></div><div><span>이 기기 전적</span><b>'+n+'전 '+v+'승</b></div></div>',
    buttonHtml('retry','다시 전투','restart','gold')+buttonHtml('home','첫 화면으로','home','soft'),null);
}
on('pause',pauseMenu);on('report',summary);
on('timeButton',()=>{
  speed=speed===1?2:speed===2?.5:1;
  if(!plan)txt('speed',speed+'×');
  send('speed',{value:speed});toast((plan?'재개 후 ':'전투 속도 ')+speed+'배');
});
document.addEventListener('visibilitychange',()=>{if(document.hidden&&run&&!halted&&!ended)pauseMenu()});
window.addEventListener('pagehide',()=>{if(run&&!halted&&!ended)pauseMenu()});
function cooldown(name,ticks,cost){
  const b=$(name),counter=b.querySelector('b');
  const label=ticks>0?String(Math.ceil(ticks/20)):now[13]<cost?'기력':'';
  if(counter.textContent!==label){
    counter.textContent=label;b.classList.toggle('busy',!!label);
  }
}
function updateControls(){
  txt('aCount',now[2]);txt('eCount',now[3]);txt('clock',time(now[0]));
  $('balance').style.width=(now[2]*100/Math.max(1,now[2]+now[3]))+'%';
  $('life').style.width=(Math.max(0,now[11])/now[12]*100)+'%';
  txt('health',Math.max(0,now[11])+' / '+now[12]);txt('energy',Math.floor(now[13]));
  $('breath').style.width=(now[13]/now[14]*100)+'%';
  if(skills[0])cooldown('skill1',now[19],skills[0].cost);
  if(skills[1])cooldown('skill2',now[20],skills[1].cost);
  cooldown('dash',now[17],20);cooldown('rally',now[18],30);
  const previous=troops;
  troops=readiness(now);
  if(now[24]&&now[11]/now[12]<.3&&!lowHealth){
    lowHealth=true;toast('장수 체력이 낮아요. 스틱으로 물러나세요.',2000);
  }
  if(!now[24]&&!orders){
    switchOrderMode(true,false);
    toast('장수가 쓰러졌어요. 부대를 지휘하세요.',2300);
  }
  if(orders)txt('commandLabel','장수 '+Math.max(0,Math.ceil(now[11]*100/now[12]))+'%');
  show('command',!!now[24]&&!plan?.length);
  show('rally',!!now[24]&&!plan);
  txt('rallyLabel',troops.help?'집결 '+count(troops.help):'집결');
  if(!!troops.help!==!!previous.help||$('rally').dataset.ready===undefined)
    $('rally').dataset.ready=!!troops.help;
  const critical=troops.help&(troops.shaken|troops.recover);
  if(critical!==(previous.help&(previous.shaken|previous.recover)))$('rally').classList.toggle('rescue',!!critical);
  if(!halted&&!plan&&now[24]&&critical&&!now[18]&&now[13]>=30&&
    !(previous.help&(previous.shaken|previous.recover)))toast('가까운 부대가 흔들려요. 지금 집결하세요.',1800);
  updateEnemy();
  if(orders)updateSquads();
}
function drawMode(){
  $('game').classList.toggle('planning',!!plan);
  txt('speed',plan?'정지':speed+'×');
  show('holdClock',orders&&!plan);
  show('planState',!!plan);
  show('undoOrder',!!plan?.length);
  show('execute',!!plan);
  if(orders)txt('commandLabel','장수 '+Math.max(0,Math.ceil(now[11]*100/now[12]))+'%');
  show('command',!!now[24]&&!plan?.length);
  show('rally',!!now[24]&&!plan);
  txt('planState',plan?.length?'전술 정지 · '+plan.length+'개 명령':'전술 정지 중');
  txt('executeLabel',plan?.length?'명령 실행':'전투 재개');
  field.plan=planned(plan);
}
function editPlan(rows){
  plan=rows;
  send('stage',{plan});
  setAim(false);drawMode();updateSquads();
}
function holdClock(){
  clearGestures();clearNotice();
  planHistory=[];
  editPlan([]);
}
function execute(){
  if(!plan)return;
  const n=plan.length;
  plan=null;planHistory=[];send('execute');
  setAim(false);drawMode();updateSquads();
  if(!halted)send('resume');
  if(n)toast(n+'개 명령을 함께 실행했어요.',1000);
}
function switchOrderMode(value,byHand=true){
  clearGestures();clearNotice();
  if(!value&&plan){
    if(plan.length){toast('명령을 실행하거나 되돌린 뒤 장수로 돌아가세요.');return}
    execute();
  }
  orders=value;field.setOrders(orders);setAim(false);
  show('heroControls',!orders);show('orders',orders);
  txt('commandLabel',orders?'장수':'지휘');
  $('command').querySelector('span').innerHTML=icon(orders?'hero':'flag');
  if(orders){
    field.goal=null;
    renderSquads();
    if(byHand)holdClock();
  }else {field.home();reflectZoom()}
  drawMode();updateEnemy();
  field.resize();
}
function applyText(el,text){if(el.textContent!==text)el.textContent=text}
function disable(el,state){if(el.disabled!==state)el.disabled=state}
function updateSquads(){
  const {able,ranged,flaming}=troops;
  if(selectAll)mask=able;else mask&=able;
  if(!mask&&aim)setAim(false);
  field.mask=mask;
  const n=count(mask);
  txt('selected',able?'선택 '+n+' / '+count(able):troops.recover?'재집결 필요':'지휘 불가');
  const all=$('all'),full=!!mask&&able===mask;
  if(all.getAttribute('aria-pressed')!==String(full))all.setAttribute('aria-pressed',String(full));
  disable(all,!able);disable($('formation'),!mask);
  let shared=-1,fire=flaming;
  for(const b of $('platoons').children){
    const q=+b.dataset.squad,j=Q+q*STRIDE,bit=1<<q,change=field.plan[q];
    const picked=!!(mask&bit),state=now[j+7],alive=now[j+4];
    const formation=change?.form??now[j+11];
    if(picked&&shared!==formation)shared=shared===-1?formation:-2;
    if(change?.fire)fire^=bit;
    if(picked!==b.classList.contains('picked')){
      b.classList.toggle('picked',picked);b.setAttribute('aria-pressed',String(picked));
    }
    disable(b,!(able&bit));
    const order=orderNames[change?.order??now[j+8]]||'대기';
    const text=!alive?'이탈':state===2?(troops.recover&bit?'집결 가능':'패주'):
      state===1?'동요 · '+order:order+(fire&bit?' · 불':'');
    applyText(b.children[1],alive+' / '+now[j+5]);
    applyText(b.children[2],text);
    if(b.dataset.status!==String(state))b.dataset.status=state;
    if(!!change!==b.classList.contains('draft'))b.classList.toggle('draft',!!change);
    const morale=String(Math.round(clamp(now[j+6],0,100)));
    if(b.dataset.morale!==morale){
      b.dataset.morale=morale;b.style.setProperty('--morale',morale+'%');
    }
    const description=(q+1)+'부대 '+b.dataset.name+' '+alive+'명, 사기 '+morale+', '+text+', '+formations[formation]+(change?' 예약':'');
    if(b.getAttribute('aria-label')!==description)b.setAttribute('aria-label',description);
  }
  txt('lineup',shared>=0?formations[shared]:'진형');
  for(const b of $('orderPad').children){
    const action=+b.dataset.order;
    disable(b,!mask||(action===4&&!now[24])||(action===5&&!(mask&ranged)));
    if(action===5){
      const on=!!(mask&ranged)&&!(mask&ranged&~fire);
      if(b.getAttribute('aria-pressed')!==String(on)){
        b.setAttribute('aria-pressed',String(on));
        applyText(b.lastElementChild,on?'불 끄기':'불화살');
      }
    }
  }
}
function renderSquads(){
  const local=cultures[choice.left],total=field.allyCount;
  let html='';
  for(let q=0;q<total;q++){
    const name=local.units[ids[q]][0],short=name.replace(local.short+' ','');
    html+='<button data-squad="'+q+'" data-name="'+name+'" aria-pressed="false">'+
      '<span><i>'+(q+1)+'</i>'+short+'</span><b></b><small></small></button>';
  }
  const strip=$('platoons');
  const overflow=total>6;
  strip.classList.toggle('scrolling',overflow);
  strip.style.setProperty('--cols',overflow?3:total>4?Math.ceil(total/2):total);
  strip.classList.toggle('large',total>4);
  strip.innerHTML=html;strip.scrollTop=0;
  let pad='';
  for(const [n,title,key] of [[1,'이동','move'],[2,'공격','swords'],[0,'대기','shield'],[4,'따르기','flag'],[5,'불화살','fire'],[3,'후퇴','undo']]){
    pad+='<button data-order="'+n+'">'+icon(key)+'<span>'+title+'</span></button>';
  }
  $('orderPad').innerHTML=pad;
  drawMode();updateSquads();
}
function setAim(on){
  aim=on;
  show('hint',on);
  show('planState',!on&&!!plan);
  show('holdClock',!on&&orders&&!plan);
  $('orderPad').querySelector('[data-order="1"]')?.classList.toggle('picked',on);
}
function issue(action,x,y){
  if(!mask){toast('먼저 부대를 선택하세요.');return}
  clearNotice();
  if(action===1&&x===undefined){setAim(!aim);return}
  setAim(false);
  if(plan){
    planHistory.push(plan);if(planHistory.length>32)planHistory.shift();
    editPlan(stage(plan,action===5?mask&troops.ranged:mask,action,x,y,troops.flaming));
  }else send('order',{mask,action,x,y});
  effect('draw');
}
on('holdClock',holdClock);on('execute',execute);
on('undoOrder',()=>editPlan(planHistory.pop()??plan.slice(0,-1)));
on('command',()=>switchOrderMode(!orders));
on('all',()=>{selectAll=true;setAim(false);updateSquads()});
on('hint',()=>setAim(false));
on('formation',()=>{
  if(!mask){toast('먼저 부대를 선택하세요.');return}
  freeze();
  modal('formation','부대 진형',formations.map((name,i)=>buttonHtml('form-'+i,name+'　'+planNames[i],
    $('lineup').textContent===name?'check':'flag')).join(''),
    buttonHtml('resume','돌아가기','left','soft'),resume);
});
$('platoons').onclick=e=>{
  const b=e.target.closest('[data-squad]');
  if(!b||b.disabled)return;
  const q=+b.dataset.squad;
  if(mask===troops.able)mask=1<<q;else mask^=1<<q;
  selectAll=mask===troops.able;
  if(mask===1<<q){
    const j=Q+q*STRIDE;
    if(!field.wide){field.focus=false;field.cx=now[j];field.cy=now[j+1]}
    field.pin(now[j],now[j+1]);
  }
  setAim(false);updateSquads();
};
$('orderPad').onclick=e=>{
  const b=e.target.closest('[data-order]');
  if(b&&!b.disabled)issue(+b.dataset.order);
};
function reflectZoom(){
  $('zoom').innerHTML=icon(field.wide?'shrink':'expand');
  $('zoom').setAttribute('aria-label',field.wide?'가까이 보기':'전장 전체 보기');
}
on('zoom',()=>{field.overview();reflectZoom()});
on('recenter',()=>{field.home();reflectZoom()});

const heldKeys=new Map(),touchKeys=new Map(),pointers=new Map();
let stickId=null,steering=[0,0],multi=false;
// Follow a visible combatant only until the hero is in melee range.
function endChase(){
  if(!chasing&&guard<0)return;
  guard=-1;waitingForAdvance=0;chasing=false;
  $('advance').setAttribute('aria-pressed','false');
  $('pursuit').setAttribute('aria-pressed','false');
  txt('pursuitLabel','단독 추적');
  field.goal=null;steerTo(0,0);
}
function updateEnemy(){
  if(orders||!now[24]){target=null;endChase();show('pursuit',false);show('advance',false);return}
  const ux=now[8],uy=now[9];
  let d2=Infinity;
  target=null;
  const consider=j=>{
    const dx=now[j]-ux,dy=now[j+1]-uy,r=dx*dx+dy*dy;
    if(r<d2){d2=r;target=[now[j],now[j+1]]}
  };
  if(now[42])consider(26);
  for(let i=field.first;i<field.after;i+=8){
    const j=Q+now[i+3]*STRIDE;
    if(now[i+2]===0&&now[j+3]&&!now[j+9])consider(i);
  }
  if(chasing&&(!target||d2<=1.25*1.25))endChase();
  if(chasing)field.goal=target;
  const {unit,idle}=escort(now,troops,guard);
  // A frame queued before the order can still show a waiting formation.
  // Only a frame after the worker acknowledges this order can end its escort.
  if(guard>=0&&!waitingForAdvance){
    const j=Q+guard*STRIDE;
    if(!(troops.able&1<<guard)||![1,2].includes(now[j+8])){
      endChase();toast('동행하던 부대가 멈췄어요.',1200);
    }else{
      // Stay near the formation instead of running alone into the enemy line.
      const x=now[j],y=now[j+1],close=(x-ux)**2+(y-uy)**2<=1.5**2;
      if(close||d2<=1.25**2){field.goal=null;steerTo(0,0)}
      else field.goal=[x,y];
    }
  }
  txt('advanceLabel',guard>=0?'동행 멈춤':idle?'전군 진격':'아군 동행');
  show('advance',guard>=0||!chasing&&unit>=0);
  show('pursuit',chasing||guard<0&&!!target&&d2>1.6*1.6);
}
on('advance',()=>{
  if(guard>=0){endChase();updateEnemy();return}
  if(stickId!==null||halted||orders||!now[24])return;
  const {unit,idle}=escort(now,troops);
  if(unit<0)return;
  endChase();field.home();reflectZoom();
  guard=unit;
  if(idle){
    waitingForAdvance=++advanceSequence;
    send('order',{mask:troops.able,action:2,advance:waitingForAdvance});
  }
  $('advance').setAttribute('aria-pressed','true');
  txt('advanceLabel','동행 멈춤');show('pursuit',false);
  toast((unit+1)+'부대와 동행해요. 가까워지면 공격을 누르세요.',1950);
});
on('pursuit',()=>{
  if(chasing){endChase();updateEnemy();return}
  if(!target||stickId!==null||halted||orders||guard>=0)return;
  field.home();reflectZoom();
  chasing=true;field.goal=target;
  $('pursuit').setAttribute('aria-pressed','true');txt('pursuitLabel','멈춤');
  toast('적이 가까워지면 공격을 누르세요.',1600);
});
function steerTo(x,y){
  if(x===steering[0]&&y===steering[1])return;
  steering=[x,y];send('move',{x,y});
}
function steer(){
  if(!field.goal||stickId!==null)return;
  const [x,y]=field.goal,dx=x-now[8],dy=y-now[9],d=Math.hypot(dx,dy);
  if(d<.5||orders||!now[24]){field.goal=null;steerTo(0,0);return}
  steerTo(Math.round(dx/d*100),Math.round(dy/d*100));
}
function centerStick(){
  stickId=null;$('stick').style.transform='';$('drive').classList.remove('active');steerTo(0,0);
}
function clearGestures(){
  endChase();centerStick();pointers.clear();multi=false;field.goal=null;
  for(const v of touchKeys.values())v.button.classList.remove('pressed');
  heldKeys.clear();touchKeys.clear();send('clear');
}
function drive(e){
  const r=$('drive').firstElementChild.getBoundingClientRect(),m=r.width*.325;
  const dx=e.clientX-r.left-r.width*.5,dy=e.clientY-r.top-r.height*.5;
  const d=Math.hypot(dx,dy),mag=Math.min(1,m/(d||1));
  const x=dx*mag,y=dy*mag;
  $('stick').style.transform='translate('+x+'px,'+y+'px)';
  if(d<6)steerTo(0,0);else steerTo(Math.round(x/m*100),Math.round(y/m*100));
}
const joystick=$('drive');
joystick.onpointerdown=e=>{
  if(stickId!==null||halted)return;
  e.preventDefault();stickId=e.pointerId;
  joystick.setPointerCapture(e.pointerId);joystick.classList.add('active');
  endChase();field.goal=null;field.home();reflectZoom();drive(e);
};
joystick.onpointermove=e=>{if(e.pointerId===stickId)drive(e)};
for(const ev of ['pointerup','pointercancel','lostpointercapture'])joystick.addEventListener(ev,e=>{if(e.pointerId===stickId)centerStick()});
const actions={attack:1,dash:4,rally:8,skill1:16,skill2:32};
function press(button,key,token){
  if(!run||halted||plan||touchKeys.has(token)||!now[24])return;
  if(key===4&&!steering[0]&&!steering[1]&&!field.goal){
    toast('스틱으로 이동하면서 돌진을 누르세요.',1250);return;
  }
  if(key===8&&!troops.help){toast(troops.recover?'패주한 부대 가까이에서 집결하세요.':'주위에 사기를 회복할 부대가 없어요.');return}
  const busy=button.querySelector('b')?.textContent;
  if(busy&&key!==1){
    toast(busy==='기력'?'기력이 부족해요.':busy+'초 후에 다시 쓸 수 있어요.',850);return;
  }
  touchKeys.set(token,{key,button});button.classList.add('pressed');
  send('press',{key});
}
function release(token){
  const v=touchKeys.get(token);if(!v)return;
  touchKeys.delete(token);
  if([...touchKeys.values()].some(k=>k.key===v.key))return;
  v.button.classList.remove('pressed');send('release',{key:v.key});
}
for(const [buttonId,key] of Object.entries(actions)){
  const b=$(buttonId);
  b.onpointerdown=e=>{e.preventDefault();b.setPointerCapture(e.pointerId);press(b,key,e.pointerId)};
  for(const event of ['lostpointercapture','pointercancel','pointerup'])b.addEventListener(event,e=>release(e.pointerId));
  b.onclick=e=>{if(e.detail===0){press(b,key,buttonId);release(buttonId)}};
}
const canvas=$('field');
canvas.oncontextmenu=e=>e.preventDefault();
canvas.onpointerdown=e=>{
  if(halted)return;
  canvas.setPointerCapture(e.pointerId);
  pointers.set(e.pointerId,{x:e.clientX,y:e.clientY,u:e.clientX,v:e.clientY,moved:false});
  if(pointers.size>1)multi=true;
};
canvas.onpointermove=e=>{
  const contact=pointers.get(e.pointerId);if(!contact)return;
  const dx=e.clientX-contact.x,dy=e.clientY-contact.y;
  if(!contact.moved&&Math.hypot(e.clientX-contact.u,e.clientY-contact.v)<5&&!multi)return;
  contact.moved=true;
  if(pointers.size===2){
    const other=[...pointers.values()].find(v=>v!==contact);
    const a=Math.hypot(other.x-contact.x,other.y-contact.y),b=Math.hypot(other.x-e.clientX,other.y-e.clientY);
    if(a>12&&b>12){field.pinch(b/a);reflectZoom()}
  }else if(!multi)field.move(dx,dy);
  contact.x=e.clientX;contact.y=e.clientY;
};
function endPoint(e){
  const contact=pointers.get(e.pointerId);if(!contact)return;
  const tap=!contact.moved&&!multi&&e.type==='pointerup';
  pointers.delete(e.pointerId);
  if(!pointers.size)multi=false;
  if(!tap||!run||halted)return;
  const position=field.point(e.clientX,e.clientY);
  if(!position)return;
  const [x,y]=position;
  if(orders){
    if(aim){issue(1,x,y);field.pin(x,y);return}
    let nearest=field.badge(e.clientX,e.clientY,troops.able),best=28;
    if(nearest<0)for(let q=0;q<field.allyCount;q++){
      const j=Q+q*STRIDE,d=Math.hypot((x-now[j])*field.scale,(y-now[j+1])*field.sy);
      if(d<best&&(troops.able&1<<q)){best=d;nearest=q}
    }
    if(nearest>=0){mask=1<<nearest;selectAll=false;updateSquads();field.pin(now[Q+nearest*STRIDE],now[Q+nearest*STRIDE+1])}
    else toast('이동을 먼저 누른 뒤 목적지를 선택하세요.');
  }else if(stickId===null){
    endChase();field.goal=[x,y];field.pin(x,y);
    if(!field.wide)field.focus=true;
  }
}
for(const type of ['pointerup','pointercancel','lostpointercapture'])canvas.addEventListener(type,endPoint);
canvas.onwheel=e=>{e.preventDefault();field.pinch(Math.exp(-e.deltaY*.001));reflectZoom()};
window.addEventListener('blur',clearGestures);
function moveKeys(){
  const x=Number(heldKeys.has('KeyD'))-Number(heldKeys.has('KeyA'));
  const y=Number(heldKeys.has('KeyS'))-Number(heldKeys.has('KeyW'));
  endChase();field.goal=null;steerTo(100*x,100*y);
}
const keyBindings={Space:'attack',ShiftLeft:'dash',KeyQ:'skill1',KeyE:'skill2',KeyR:'rally'};
window.addEventListener('keydown',e=>{
  if(e.repeat)return;
  if(e.code==='Escape'){
    if(realm.cancel())return;
    if(loading)goHome();
    else if(panel){if(!$('back').hidden)$('back').click()}
    else if(run)pauseMenu();
    else if(realm.visible())realm.menu();
    return;
  }
  if(!run||halted)return;
  if(e.code==='KeyC'&&now[24])switchOrderMode(!orders);
  if(orders)return;
  if(/^Key[ASWD]$/.test(e.code)){heldKeys.set(e.code,true);field.home();reflectZoom();moveKeys()}
  const buttonId=keyBindings[e.code];
  if(buttonId){e.preventDefault();press($(buttonId),actions[buttonId],e.code)}
});
window.addEventListener('keyup',e=>{if(heldKeys.delete(e.code))moveKeys();release(e.code)});
for(let i=0;i<13;i++){
  const petal=document.createElement('i');
  petal.style.cssText='--x:'+((i*13)%66-7)+'%;--delay:'+(i*-1.72)+'s;--duration:'+(10+i%6)+'s';
  $('petals').append(petal);
}
const realm=createRealm({$,txt,on,show,icon,help,toast,modal,close,buttonHtml,goHome,readSlot,effect,climate,terrainNames,
  sendMap:m=>getWorker().postMessage(m),
  startField:(config,record)=>begin(false,record,config),
  eraseField:()=>{try{localStorage.removeItem(battleKey(true))}catch{}}
});
drawIcons();settings();refreshHome();
window.addEventListener('load',()=>setTimeout(idleEngine,450),{once:true});
