import {cultures} from './cultures.js';
import {createAtlas} from './atlas.js';

const key='hanul-402:border-v1',dayTicks=3600,hourTicks=150;
const taxes=['낮음','보통','높음'];
const rates=[1,3,6];
const keygen=()=>Date.now().toString(36)+'-'+Math.random().toString(36).slice(2);
const date=m=>m.season+' '+m.day+'일';
const hour=m=>String(m.hour).padStart(2,'0')+'시';
const landCount=m=>m.towns.filter(t=>t.owner===m.side).length;
const people=n=>n.toLocaleString('ko-KR')+'명';
const label=i=>cultures[i]?.short||'도적단';
const image=i=>'<img alt="" src="art/'+cultures[i].id+'.png">';
const details=rows=>'<div class="report">'+rows.map(([k,v])=>
  '<div><span>'+k+'</span><b>'+v+'</b></div>').join('')+'</div>';
const text=value=>String(value).replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
function read(){
  try{
    const v=JSON.parse(localStorage.getItem(key));
    if(v&&typeof v.save==='string'&&v.save.length>10&&v.save.length<6000000&&
      typeof v.revision==='string'&&typeof v.campaign==='string'&&
      Number.isSafeInteger(v.tick)&&v.tick>=0&&(v.side===0||v.side===1))return v;
  }catch{}
  return null;
}
export function createRealm(api){
  const {$,txt,on,show,toast,icon,help,modal,close,buttonHtml,sendMap,goHome,startField,
    readSlot,effect,terrainNames,climate}=api;
  const actionButton=(a,t,g,s='row')=>buttonHtml('map-'+a,t,g,s);
  const ok=(t='지도로 돌아가기')=>actionButton('back',t,'check','gold');
  const atlas=createAtlas({$,icon,select:chooseTown});
  let map,armyId=-1,townId=0,side=0,revision=null,campaign=null,savedTick=-1,saveError='';
  let rate=0,auto=false,timer,serial=0,pending=null,openId=0,opening=false,delay,waitingFor='',saveOnStop=false;
  let plan=null,future=null,manual=false;
  const visible=()=>!$('realm').hidden;
  const mine=()=>map.armies.filter(a=>a.side===map.side&&!a.militia);
  const force=id=>map.armies.find(a=>a.id===id);
  const location=a=>map.towns[a.node]?.name||map.towns[a.area]?.name||'이동 중';
  const active=()=>force(armyId);
  const place=()=>map.towns[townId];
  const moving=a=>a?.state===1;
  const goal=a=>a?.path.at(-1)??a?.edge;
  const inControl=()=>(read()?.revision??null)===revision;
  function refresh(){
    const v=read();
    const record=v?.inBattle&&readSlot(true);
    const fighting=record&&record.choice.campaign===v.campaign&&record.choice.warId===v.encounter;
    txt('warLabel',v?label(v.side)+' · '+(fighting?'전투 이어하기':'이어서 플레이'):'캠페인 시작');
    $('war').classList.toggle('has-save',!!v);
  }
  function store(value){
    const old=saveError;
    if(!inControl()){
      saveError='다른 탭의 저장을 보호하고 있어요.';
    }else{
      const next=keygen();
      try{
        localStorage.setItem(key,JSON.stringify({campaign,revision:next,save:value,
          side:map.side,tick:map.tick,armyId,townId,encounter:map.encounter?.id,inBattle:!!map.encounter}));
        revision=next;savedTick=map.tick;saveError='';
      }catch{saveError='저장 공간이 부족해요. 이 브라우저를 닫기 전에 확인해 주세요.'}
    }
    if(saveError&&old!==saveError)toast(saveError,3500);
    return !saveError;
  }
  function entry(){
    const file=read();
    if(!file){side=0;setup();return}
    const own=cultures[file.side],resume=readSlot(true);
    const battle=file.inBattle&&resume?.choice.campaign===file.campaign&&resume.choice.warId===file.encounter;
    modal('campaign','국경 전쟁',
      '<div class="chapter">'+image(file.side)+'<div><small>저장한 캠페인</small><h2>'+own.name+'</h2>'+
      '<p>개전 '+(Math.floor(file.tick/dayTicks)+1)+'일째 · '+(battle?'야전 진행 중':file.inBattle?'전투 대기 중':'전략 지도')+'</p></div></div>'+
      actionButton('new','새 캠페인 설정','flag')+
      '<p class="note">빠른 전투와 캠페인은 이 브라우저에 따로 저장돼요.</p>',
      actionButton('continue',battle?'전투 이어하기':'캠페인 이어하기','play','gold'),close);
  }
  function setup(){
    modal('newCampaign','국경 전쟁',
      '<div class="story"><span>바람재에서 태경까지</span><h2>열 고을을 놓고 벌이는 전쟁</h2></div>'+
      '<h3>지휘할 진영</h3><div class="roster banners">'+[0,1].map(i=>
        '<button class="'+(i===0?'blue':'red')+'" data-do="map-side-'+i+'" aria-pressed="'+(i===side)+'">'+
        image(i)+'<b>'+cultures[i].name+'</b><small>수도 · '+(i===0?'바람재':'태경')+'</small>'+
        (i===side?icon('check'):'')+'</button>').join('')+'</div>'+
      '<p class="note">부대를 보내 고을 6곳을 차지하세요. 48일이 지나면 승패를 판정해요. 매나루에서는 첫 야전을 바로 지휘할 수 있어요.</p>',
      actionButton('start','지도에서 시작','map','gold')+actionButton('cross','매나루 전투로 시작','swords','soft'),read()?entry:close);
  }
  let replacing=null;
  function confirm(ferry){
    const v=read();replacing=v?.revision??null;
    if(v){
      modal('replaceWar','새 캠페인을 시작할까요?',
        '<p>'+label(v.side)+'의 '+(Math.floor(v.tick/dayTicks)+1)+'일째 기록과 진행 중인 캠페인 전투를 덮어써요. 빠른 전투는 그대로 남아요.</p>',
        actionButton(ferry?'freshcross':'fresh','새 캠페인 시작','flag','gold')+
        actionButton('continue','기존 캠페인 이어하기','play','soft'),setup);
    }else open(null,ferry);
  }
  function stage(n,description){
    $('progressFill').style.width=n+'%';txt('loadingHint',description);
  }
  function request(op,args={}){
    if(pending)return Promise.reject(Error('map busy'));
    const ticket=++serial;
    return new Promise((resolve,reject)=>{
      const timer=setTimeout(()=>failure('map request timed out'),op==='open'?90000:45000);
      pending={ticket,resolve,reject,timer,op};
      try{sendMap({type:'border',op,ticket,...args})}catch(err){failure(err)}
    });
  }
  function failure(reason){
    if(!pending)return;
    clearTimeout(pending.timer);
    const reject=pending.reject;
    pending=null;reject(Error(String(reason).slice(0,240)));
  }
  function receive(m){
    if(m.ticket!==pending?.ticket)return;
    if(m.phase){
      if(m.phase==='download')stage(21,'처음 한 번, 고을과 장수 정보를 받아요.');
      if(m.phase==='catalogue')stage(45,'두 진영과 군대를 준비하고 있어요.');
      if(m.phase==='world')stage(89,'지도 위에 고을을 놓고 있어요.');
      return;
    }
    if(m.error){failure(m.error);return}
    clearTimeout(pending.timer);
    const done=pending.resolve;pending=null;done(m);
  }
  function hideLoading(){
    clearInterval(delay);opening=false;
    show('loading',false);$('loading').classList.remove('land');
    txt('loadingLabel','전장으로 가는 중');
  }
  function cancel(){
    if(!opening)return false;
    openId++;hideLoading();
    if(pending){failure('cancel');try{sendMap({type:'cancelBorder'})}catch{}}
    goHome();return true;
  }
  async function open(file,ferry=false,ignoreField=false){
    if(opening||pending)return;
    if(!file&&replacing!==(read()?.revision??null)){
      entry();toast('다른 탭에서 저장한 캠페인을 확인해 주세요.');return;
    }
    const which=++openId;
    plan={file,ferry};
    opening=true;auto=false;saveOnStop=false;future=null;
    revision=(file||read())?.revision??null;
    campaign=file?.campaign||keygen();savedTick=-1;saveError='';
    close();effect('book');show('flash',false);show('home',false);show('realm',false);
    $('loading').classList.add('land');
    show('loading');txt('loadingLabel',file?'전쟁 기록을 펼치는 중':'국경으로 향하는 중');
    stage(8,'열 고을의 지도를 불러와요.');
    delay=setInterval(()=>{
      const p=parseInt($('progressFill').style.width,10);
      if(p>=45&&p<83)$('progressFill').style.width=(p+1)+'%';
    },370);
    try{
      const [reply]=await Promise.all([
        request('open',{side,seed:Math.floor(Math.random()*65000)+1,save:file?.save||'',ferry}),
        atlas.preload()
      ]);
      if(which!==openId)return;
      map=reply.map;side=map.side;
      armyId=mine().find(a=>a.id===file?.armyId)?.id??mine()[0]?.id??-1;
      townId=map.towns[file?.townId]?.id??map.towns[map.seat]?.id??0;
      rate=0;manual=false;
      if(file)savedTick=map.tick;
      else store(reply.save);
      hideLoading();atlas.reset();reveal();
      if(!ignoreField&&file&&battleRecord()){fight();return}
      if(!file&&ferry&&map.encounter?.playable){fight();return}
      if(!eventScreen()&&!file&&!saveError)toast('고을을 누르면 목적지로 선택해요.',2400);
    }catch(error){
      if(which!==openId)return;
      if(pending){failure('cancel');try{sendMap({type:'cancelBorder'})}catch{}}
      hideLoading();fault(error);
    }
  }
  function fault(error){
    console.warn('국경 전쟁',String(error).slice(0,180));
    stop();goHome();
    modal('campaignError','국경 전쟁을 열 수 없어요',
      '<p>네트워크와 브라우저 저장 공간을 확인해 주세요. 이전에 저장한 기록은 유지돼요.</p>',
      actionButton('again','다시 시도','restart','gold')+actionButton('entry','캠페인 선택','map','soft'),close);
  }
  function reveal(){
    close();show('home',false);show('game',false);show('realm');paint();
  }
  function paint(){
    if(!map)return;
    if(!active()||active().side!==map.side||active().militia)armyId=mine()[0]?.id??-1;
    const a=active(),t=place(),target=goal(a),march=moving(a);
    txt('date',date(map));txt('hour',hour(map)+' · '+(auto?'진행 중':'멈춤'));
    txt('silver',map.silver.toLocaleString('ko-KR'));txt('lands',landCount(map)+' / '+map.towns.length);
    const avatar='art/'+cultures[map.side].id+'.png';
    if($('crest').getAttribute('src')!==avatar)$('crest').setAttribute('src',avatar);
    txt('commander',a?.leader||'부대 모집');
    txt('strength',a?people(a.strength)+' · '+(a.acting?'위임':march?'행군 중':location(a)):'지휘할 군대 없음');
    txt('destination',t.name);
    $('townInfo').className=t.owner===map.side?'own':t.owner<0?'neutral':'foe';
    txt('townStatus',(t.owner===map.side?'아군':t.owner<0?'중립':'적군')+' · '+(t.capital?'수도':terrainNames[t.terrain]));
    let caption='행군할 고을을 선택하세요',glyph='pin',muted=true;
    if(map.encounter){caption='전투 확인';glyph='swords';muted=false}
    else if(map.victor>=0){caption='전쟁 결과';glyph='flag'}
    else if(!a){caption='내 고을에서 부대 모집';glyph='flag'}
    else if(a.acting){caption='지휘권 가져오기';glyph='flag';muted=false}
    else if(march&&target===t.id){
      caption=auto?'행군 멈추기':t.name+' 행군 계속';glyph=auto?'pause':'play';muted=false;
    }else if(a.node!==t.id){
      caption=t.name+(t.owner>=0&&t.owner!==map.side?' 공격':' 이동');glyph=t.owner>=0&&t.owner!==map.side?'swords':'move';muted=false;
    }else if(manual){caption=t.name+' 살펴보기';glyph='keep'}
    if($('march').dataset.caption!==caption){
      $('march').innerHTML=icon(glyph)+'<span>'+text(caption)+'</span>';
      $('march').dataset.caption=caption;
    }
    $('march').classList.toggle('nudge',muted);
    txt('mapSpeed',rates[rate]+'×');txt('flowLabel',auto?'일시정지':'시간 진행');
    if(auto!==$('flow').classList.contains('running')){
      $('flow').classList.toggle('running',auto);
      $('flow').firstElementChild.innerHTML=icon(auto?'pause':'play');
    }
    $('flow').disabled=map.victor>=0||!!map.encounter;
    atlas.update(map,townId,armyId);
  }
  function stop(){
    auto=false;clearTimeout(timer);
    if(visible())paint();
  }
  function act(fn){
    if(!visible())return;
    stop();
    if(pending){
      if(pending.op==='advance'){future=fn;saveOnStop=true}
      return;
    }
    fn();
  }
  function chooseTown(id){
    act(()=>{
      townId=id;manual=true;
      const a=active();
      if(a?.node===id||!a){paint();townPanel();return}
      paint();effect('turn');
    });
  }
  function march(){
    const a=active(),t=place();
    if(eventScreen())return;
    if(!a){domain();return}
    if(a.acting){order('delegate',armyId,0);return}
    if(moving(a)&&goal(a)===townId){
      if(auto)act(()=>order('halt',armyId));
      else play();
    }else if(a.node===t.id){
      act(()=>manual?townPanel():destinations());
    }else act(()=>order('go',armyId,townId));
  }
  function play(){
    if(auto||pending||map.encounter||map.victor>=0)return;
    auto=true;paint();advance();
  }
  async function advance(hours=0){
    if(pending||!visible())return;
    const before=active(),from=map.tick;
    const ticks=hours?hours*hourTicks:hourTicks*rates[rate];
    const saveNow=hours>0||from+ticks-savedTick>=6*hourTicks;
    try{
      const reply=await request('advance',{ticks,saveNow});
      map=reply.map;
      const arrived=moving(before)&&!moving(active());
      if(map.encounter||arrived||map.victor>=0||from===map.tick)stop();
      if(reply.save)store(reply.save);
      else if(!auto||saveOnStop)await checkpoint();
      saveOnStop=false;
      const next=future;future=null;paint();
      if(eventScreen())return;
      if(next){next();return}
      if(arrived&&active())toast(location(active())+' 도착');
      if(auto)timer=setTimeout(()=>advance(),230);
    }catch(err){fault(err)}
  }
  async function checkpoint(){
    if(pending)return false;
    if(savedTick===map.tick&&!saveError){
      const record=read();
      if(record?.revision===revision&&record.armyId===armyId&&record.townId===townId)return true;
      if(record?.revision===revision&&record)return store(record.save);
    }
    const reply=await request('snapshot');
    return store(reply.save);
  }
  function flow(){
    if(auto)act(()=>{checkpoint().catch(fault)});
    else play();
  }
  function background(){
    if(!visible())return;
    stop();
    if(pending)saveOnStop=true;else checkpoint().catch(fault);
  }
  async function order(kind,a,b=0){
    if(pending||!visible())return;
    stop();close();
    const old=map;
    try{
      const reply=await request('order',{kind,a,b});
      map=reply.map;
      if(kind==='recruit'){
        const recruited=mine().find(u=>!old.armies.some(o=>o.id===u.id));
        if(recruited)armyId=recruited.id;
      }
      store(reply.save);paint();
      if(eventScreen())return;
      if(!reply.accepted||kind==='go'&&!moving(force(a))&&force(a)?.node!==b){
        toast('현재 이 명령을 실행할 수 없어요.');return;
      }
      effect('draw');
      if(kind==='go'){play();return}
      const messages={halt:'다음 고을에서 멈춰요.',tax:'세율을 바꿨어요.',build:'공사를 시작했어요.',
        delegate:b?'부대 지휘를 맡겼어요.':'직접 지휘해요.',recruit:'새 부대를 모집했어요.'};
      if(!saveError)toast(messages[kind]);
    }catch(err){fault(err)}
  }
function menu(){
    const state=saveError||('이 기기 · '+(Math.floor(map.tick/dayTicks)+1)+'일째 '+hour(map));
    modal('mapMenu','국경 전쟁',
      '<div class="chapter">'+image(map.side)+'<div><small>'+text(state)+'</small><h2>'+cultures[map.side].name+'</h2>'+
      '<p>고을 '+landCount(map)+'곳　야전군 '+mine().length+' / '+map.limit+'</p></div></div>'+
      actionButton('save','저장하고 첫 화면으로','save')+
      actionButton('guide','승리 조건과 조작법','book')+actionButton('calendar','시간 조절','clock')+
      actionButton('tax','국고와 세금','coins'),
      ok(),close);
  }
  function guide(){
    modal('mapGuide','국경 전쟁 길잡이',
      help('keep','승리 조건','개전 후 48일이 지나면 판정해요. 열 고을 중 6곳 이상을 다스리거나 전쟁에서 상대 세력을 몰아내세요.')+
      help('flag','부대 선택','왼쪽 아래 부대에서 지휘할 장수를 선택해요. 청록색 깃발은 아군, 붉은 깃발은 적군이에요.')+
      help('pin','이동과 공격','지도에서 고을을 선택하고 아래쪽 명령을 누르세요. 주둔 병력은 고을 위의 숫자로 보여요.')+
      help('swords','야전 지휘','두 군대가 만나면 직접 싸울지 맡길지 정할 수 있어요. 공성전과 다른 세력끼리의 전투는 자동으로 계산해요.')+
      help('coins','내정과 건설','내정에서 고을을 고르고 공사를 시작해 보세요. 세율을 내리면 치안에, 올리면 세수에 유리해요.')+
      help('clock','시간 조절','행군을 시작하면 시간이 흐르고 도착하거나 교전하면 멈춰요. 위쪽 날짜를 누르면 시간을 한 번씩 넘겨요.')+
      help('save','자동 저장','명령과 교전, 진행 중 6시간 간격으로 이 기기에 기록해요. 브라우저 데이터를 지우면 기록도 사라져요.'),
      ok(),menu);
  }
  function calendar(){
    modal('mapTime','시간 조절',
      '<p>개전 '+(Math.floor(map.tick/dayTicks)+1)+'일째　'+date(map)+' '+hour(map)+'</p>'+
      '<h3>진행 속도</h3>'+segments('rate',rates.map(n=>n+'×'),rate)+
      '<h3>한 번에 넘기기</h3>'+segments('skip',['1시간','6시간','하루'],-1)+
      '<p class="note">도중에 교전이 일어나면 그 시점에서 멈춰요.</p>',
      actionButton('play','시간 진행','play','gold'),close);
  }
  function segments(prefix,names,selected){
    return '<div class="segments">'+names.map((name,i)=>
      '<button data-do="map-'+prefix+'-'+i+'" aria-pressed="'+(selected===i)+'">'+name+'</button>').join('')+'</div>';
  }
  function funds(){
    const silver=map.towns.filter(t=>t.owner===map.side).reduce((v,t)=>v+t.income,0);
    modal('mapTax','국고와 세금',
      details([['보유한 은화',map.silver],['고을 하루 수입',silver],['보유 고을',landCount(map)+'곳']])+
      '<h3>세율</h3>'+segments('tax',taxes,map.tax)+
      '<p class="note">세율을 누르면 바로 바뀌어요. 세율을 내리면 치안이 좋아지고, 올리면 수입이 늘어요.</p>',
      ok(),close);
  }
  function troops(){
    const list=mine();
    modal('mapForces','부대 선택',
      '<p>야전군 '+list.length+' / '+map.limit+'　지휘할 부대를 선택하세요.</p>'+
      list.map(a=>'<button data-do="map-unit-'+a.id+'" class="row country troop'+(a.id===armyId?' active':'')+'">'+
        image(map.side)+'<span><b>'+text(a.leader)+' · '+people(a.strength)+'</b>'+
        '<small>'+text(moving(a)?(map.towns[goal(a)]?.name||'목적지')+' 행군 중':location(a)+' 주둔')+
        (a.acting?' · 위임':'')+'<br>사기 '+a.morale+'　피로 '+a.fatigue+'　군량 '+a.food+'</small></span>'+
        icon(a.id===armyId?'check':'right')+'</button>').join('')+
      (active()?'<h3>'+text(active().leader)+' 지휘</h3>'+
        (moving(active())?actionButton('halt','다음 고을에서 정지','pause'):'')+
        actionButton('auto',active().acting?'지휘권 가져오기':'부대 지휘 맡기기','flag'):'')+
      actionButton('domain','부대 모집할 고을 찾기','keep'),ok(),close);
  }
  function unit(id){
    const a=force(id);if(!a)return;
    close();armyId=id;townId=(moving(a)?goal(a):a.area)??map.seat;
    manual=false;paint();toast(text(a.leader)+' 부대 선택');
  }
  function townRows(towns,destination=false){
    return towns.map(t=>{
      const ally=t.owner===map.side,faction=t.owner<0?'중립':ally?'아군':'적군';
      const sub=destination?[faction,terrainNames[t.terrain],t.capital?'수도':''].filter(Boolean).join(' · '):
        t.project?t.project+' 건설 · '+t.days+'일 남음':t.canRaise?'모집 가능 · 은화 '+t.price:'은화 +'+t.income+' · 치안 '+t.order;
      return '<button data-do="map-'+(destination?'target':'town')+'-'+t.id+'" class="row settlement'+(ally?'':' red')+'">'+
        icon(t.capital?'keep':'pin')+'<b>'+t.name+'</b><span>'+text(sub)+'</span>'+icon('right')+'</button>';
    }).join('');
  }
  function destinations(){
    const a=active();
    if(!a)return domain();
    const places=map.towns.filter(t=>t.id!==a.node);
    modal('mapDestinations','행군할 고을',
      '<p>'+text(a.leader)+' · '+people(a.strength)+'　'+text(location(a))+' 출발</p>'+
      townRows(places,true),actionButton('back','지도에서 선택','map','soft'),close);
  }
  function domain(){
    const towns=map.towns.filter(t=>t.owner===map.side);
    modal('mapDomain','내정',
      '<div class="purse">'+icon('coins')+'<b>은화 '+map.silver+'</b>'+
      '<button data-do="map-tax">세율 '+taxes[map.tax]+icon('right')+'</button></div>'+
      '<h3>고을 관리 · '+towns.length+'곳</h3>'+townRows(towns)+
      '<p class="note">야전군 '+mine().length+' / '+map.limit+'　모집하려면 수도 또는 개발도 3 이상의 고을에 충분한 예비병과 은화가 필요해요.</p>',
      ok(),close);
  }
  function townPanel(){
    const t=place(),own=t.owner===map.side,a=active(),garrison=map.armies.filter(f=>f.node===townId);
    const toward=a&&a.node!==townId&&!a.acting&&goal(a)!==townId;
    const rows=[['영주',label(t.owner)+(t.capital?' · 수도':'')],['성벽 · 개발도',t.walls+' · '+t.development],['식량 · 예비병',t.food+' · '+t.recruits],['치안 · 수입',t.order+' · 은화 '+t.income]];
    modal('mapTown',t.name+' · '+terrainNames[t.terrain],
      details(rows)+
      (garrison.length?'<h3>주둔 부대</h3>'+garrison.map(f=>{
        const title=text(f.leader)+' · '+people(f.strength);
        return f.side===map.side&&!f.militia?actionButton('unit-'+f.id,title+' 지휘','flag'):'<p>'+title+'</p>';
      }).join(''):'')+
      (t.capturing>=0?'<p class="note">'+label(t.capturing)+' 점령 시도 중</p>':'')+
      (own?'<h3>내정</h3>'+(t.buildings.length?'<p>'+t.buildings.map(text).join(' · ')+'</p>':'')+
        (t.project?'<p>'+text(t.project)+' 건설 중　'+t.days+'일 남음</p>':actionButton('build','건물 짓기','keep'))+
        (t.canRaise?actionButton('raise','부대 모집 · 은화 '+t.price,'flag'):'<p class="note">야전군 '+mine().length+' / '+map.limit+' · 지금은 모집할 수 없어요.</p>'):''),
      toward?actionButton('go',t.name+(own?' 이동':' 공격'),'move','gold'):ok(),close);
  }
  async function builds(){
    if(pending)return;
    const t=place();
    try{
      const {projects}=await request('buildings',{town:t.id});
      if(!visible()||$('modal').hidden)return;
      modal('mapBuild',t.name+' 건설',
        '<p>은화 '+map.silver+'　'+(projects.length?'건물을 누르면 바로 공사를 시작해요.':'지금 지을 수 있는 건물이 없어요.')+'</p>'+
        projects.map(p=>'<button class="row project" data-do="map-project-'+p.id+'" '+(p.available?'':'disabled')+'>'+
          icon('keep')+'<span><b>'+text(p.name)+'</b><small>'+text(p.detail)+'</small></span>'+
          '<span class="price">은화 '+p.price+'<small>'+p.days+'일</small></span></button>').join(''),
        actionButton('info','고을로 돌아가기','left','soft'),townPanel);
    }catch(err){fault(err)}
  }
  function eventScreen(){
    if(map.victor>=0){
      stop();
      const win=map.victor===map.side;
      modal('endWar',win?'전쟁에서 승리했어요':'전쟁이 끝났어요',
        '<div class="result">'+image(map.victor)+'<div><h2>'+label(map.victor)+' 승리</h2><p>개전 '+(Math.floor(map.tick/dayTicks)+1)+'일째</p></div></div>'+
        details([['내 고을',landCount(map)+' / 10'],['국고','은화 '+map.silver]]),
        actionButton('home','첫 화면으로','home','gold')+actionButton('new','다른 캠페인 시작','flag','soft'),null);
      return true;
    }
    if(!map.encounter)return false;
    stop();encounter();return true;
  }
  function battleRecord(){
    const v=readSlot(true),c=v?.choice;
    return c?.campaign===campaign&&c.warId===map.encounter?.id&&c.seed===map.seed?v:null;
  }
  function encounter(){
    const e=map.encounter,left=force(e.ally),right=force(e.rival),t=map.towns[e.region];
    const player=e.playable;
    const panel=f=>'<div class="combatant">'+(cultures[f.culture]?image(f.culture):icon('swords'))+
      '<b>'+text(f.leader)+'</b><strong>'+people(f.strength)+'</strong><small>'+label(f.side)+' · 사기 '+f.morale+'</small></div>';
    const task=player?'장수를 직접 조작하거나 전투를 지휘관에게 맡기세요.':
      e.siege?'공성전은 지휘관이 진행해요.':'이 전투는 지휘관이 맡아요.';
    modal('mapClash',t.name+(e.siege?' 공성전':' 전투'),
      '<div class="meeting">'+panel(left)+icon('swords')+panel(right)+'</div>'+
      '<p>'+terrainNames[t.terrain]+' · '+climate[e.weather]+'　'+task+'</p>'+
      (battleRecord()?actionButton('resetfield','이 전투 처음부터','restart'):'')+
      actionButton('save','저장하고 첫 화면으로','save'),
      (player?actionButton('battle',battleRecord()?'전투 이어하기':'직접 전투','swords','gold'):'')+
      actionButton('resolve',player?'전투 맡기기':'전투 결과 보기','flag',player?'soft':'gold'),null);
  }
  function fight(ignore=false){
    const e=map.encounter;if(!e?.playable)return;
    stop();const a=force(e.ally),b=force(e.rival);
    armyId=a.id;townId=e.region;
    const record=ignore?null:battleRecord();
    close();show('realm',false);
    startField({border:true,campaign,warId:e.id,left:a.culture,right:b.culture,
      terrain:map.towns[e.region].terrain,seed:map.seed,weather:e.weather},record);
  }
  function resolve(){
    if(!map.encounter?.playable){finish(true);return}
    modal('mapAsk','전투를 맡길까요?',
      '<p>지휘관끼리 싸운 결과가 바로 지도에 적용돼요. 이 교전의 직접 전투 기록도 종료돼요.</p>',
      actionButton('simulate','전투 맡기기','flag','gold')+actionButton('encounter','돌아가기','left','soft'),encounter);
  }
  async function finish(automatic=false){
    if(!map?.encounter||pending)return;
    stop();
    const prev=battleRecord();
    modal('mapResolving','전투 정산 중','<p>남은 병력과 전투 결과를 지도에 반영하고 있어요.</p><div class="shimmer"></div>','',null);
    try{
      const m=await request('finish',{auto:automatic});
      const report=m.report,t=map.towns[report.region];
      map=m.map;
      const saved=store(m.save);
      if(saved&&prev&&readSlot(true)?.revision===prev.revision)api.eraseField();
      if(!automatic)goHome();
      reveal();refresh();
      const winner=report.winner===0?report.sideA:report.sideB;
      const even=report.winner!==0&&report.winner!==1;
      const title=even?'무승부':label(winner)+' 승리';
      const rows=[[label(report.sideA)+' 생존',report.left+' / '+report.a+'명'],[label(report.sideB)+' 생존',report.right+' / '+report.b+'명']];
      if(report.sideB===side)rows.reverse();
      modal('mapOutcome',t.name+' 전투',
        '<div class="result">'+(cultures[winner]&&!even?image(winner):icon('flag'))+'<div><h2>'+title+'</h2>'+
        '<p>'+(automatic?'지휘관에게 맡긴 전투':'직접 지휘한 전투')+'</p></div></div>'+
        details(rows)+(saveError?'<p class="note">'+text(saveError)+'</p>':''),
        actionButton('result','지도 확인','map','gold'),null);
    }catch(err){fault(err)}
  }
  async function saveExit(){
    try{
      if(await checkpoint()){goHome();toast('캠페인을 저장했어요.');return}
      modal('mapSaveError','저장을 확인해 주세요','<p>'+text(saveError)+'</p>',
        actionButton('save','다시 저장','save','gold')+actionButton('home','저장하지 않고 나가기','home','soft'),()=>{close();eventScreen()});
    }catch(err){fault(err)}
  }
  function action(key){
    const [name,value]=key.slice(4).split('-'),n=Number(value);
    const actions={
      entry,continue:()=>{const previous=read();if(previous)open(previous);else entry()},
      new:()=>{side=0;setup()},side:()=>{side=n;setup()},
      start:()=>confirm(false),cross:()=>confirm(true),fresh:()=>open(null,false),freshcross:()=>open(null,true),
      again:()=>{if(read())open(read());else if(plan)open(plan.file,plan.ferry);else entry()},
      back:close,save:saveExit,home:goHome,guide,calendar,rate:()=>{rate=n;paint();calendar()},
      skip:()=>{close();advance([1,6,24][n])},play:()=>{close();play()},
      unit:()=>unit(n),domain,town:()=>{townId=n;manual=true;paint();townPanel()},target:()=>{townId=n;manual=true;close();paint()},
      info:townPanel,build:builds,project:()=>order('build',townId,n),raise:()=>order('recruit',townId),
      tax:()=>{if(value===undefined)funds();else order('tax',n)},
      go:()=>order('go',armyId,townId),halt:()=>order('halt',armyId),
      auto:()=>order('delegate',armyId,active().acting?0:1),
      recover:()=>{const file=read();if(file)open(file,false,true);else entry()},
      resetfield:()=>modal('restartWar','전투를 다시 시작할까요?',
        '<p>이 야전의 처음으로 돌아가요. 지도와 빠른 전투의 기록은 그대로 남아요.</p>',
        actionButton('restartfield','처음부터 다시 전투','restart','gold')+
        actionButton('encounter','돌아가기','left','soft'),encounter),
      restartfield:()=>fight(true),battle:fight,resolve,simulate:()=>finish(true),encounter,result:()=>{close();eventScreen()}
    };
    actions[name]?.();
  }
  on('war',entry);on('march',march);on('flow',flow);
  on('pace',()=>{rate=(rate+1)%rates.length;paint();toast('시간 진행 '+rates[rate]+'배',950)});
  for(const [id,handler] of Object.entries({court:menu,domain,day:calendar,treasury:funds,manage:domain,
    pickForce:troops,forces:troops,townInfo:townPanel}))on(id,()=>act(handler));
  document.addEventListener('visibilitychange',()=>{if(document.hidden)background()});
  window.addEventListener('pagehide',background);
  window.addEventListener('storage',e=>{if(e.key===key){refresh();if(visible())background()}});
  return {refresh,receive,failure,action,visible,cancel,finish,inControl,menu:()=>act(menu),
    leave:()=>{clearTimeout(timer);auto=false;show('realm',false)}};
}
