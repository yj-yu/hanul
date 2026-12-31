import {cultures} from './cultures.js';
import {createAtlas} from './atlas.js';
import {createArchives} from './archives.js';
import {createMuster,esc as text,command,portrait,tile,money,signed} from './marshal.js';
import {createCouncil} from './court.js';
import {createStrategy} from './strategy.js';

const hourTicks=150,dayTicks=3600,rates=[1,3,6];
const keygen=()=>Date.now().toString(36)+'-'+Math.random().toString(36).slice(2);
const date=m=>m.season+' '+m.day+'일';
const hour=m=>String(m.hour).padStart(2,'0')+'시';
const people=n=>money(n)+'명';
const landCount=m=>m.towns.filter(t=>t.owner===m.side&&!t.sea).length;
const details=rows=>'<div class="report">'+rows.map(([k,v])=>
  '<div><span>'+k+'</span><b>'+v+'</b></div>').join('')+'</div>';

export function createRealm(api){
  const {$,txt,on,show,toast,icon,help,modal,close,buttonHtml,sendMap,goHome,startField,
    readSlot,effect,terrainNames,climate}=api;
  const actionButton=(a,t,g,s='row')=>buttonHtml('map-'+a,t,g,s);
  const ok=(t='지도로 돌아가기')=>command('back',t,'check','gold');
  const atlas=createAtlas({$,icon,select:chooseTown,toast});
  let map,armyId=-1,townId=0,revision=null,campaign=null,savedTick=-1,saveError='';
  let rate=0,auto=false,timer,serial=0,pending=null,openId=0,opening=false,delay,waitingFor='',saveOnStop=false;
  let plan=null,future=null,manual=false,remote=false,journal=[],news=null,horizon=0;
  const visible=()=>!$('realm').hidden;
  const mine=()=>map.armies.filter(a=>a.side===map.side&&!a.militia);
  const force=id=>map.armies.find(a=>a.id===id);
  const location=a=>map.towns[a.node]?.name||map.towns[a.area]?.name||'이동 중';
  const active=()=>force(armyId);
  const place=()=>map.towns[townId];
  const moving=a=>a?.state===1;
  const goal=a=>a?.path.at(-1)??a?.edge;
  const nation=i=>map.nations[i];
  const label=i=>cultures[nation(i)?.culture]?.short||'도적단';
  const image=i=>portrait(nation(i)?.face);
  const title=()=>map.continent?'대륙 전쟁':'국경 전쟁';
  const allegiance=t=>t.owner===map.side?'아군':t.owner<0?'중립':['적군','평화','동맹'][nation(t.owner).relation];
  const routes=()=>map.routes?.[armyId]||[];
  const route=(id=townId)=>routes().find(r=>r.region===id);
  const eta=tick=>{
    const h=Math.max(1,Math.ceil((tick-map.tick)/hourTicks));
    return (h>=24?Math.floor(h/24)+'일 ':'')+(h%24?h%24+'시간':'');
  };
  const library=createArchives({...api,load:open,create:keep=>keep?muster.setup():muster.fresh()});
  const {current:read,refresh,entry}=library;
  const inControl=()=>(read()?.revision??null)===revision;
  const muster=createMuster({...api,request,cancelRoll,onStart:confirm,slot:library.description,records:()=>library.archives()});
  const ops={...api,ask,map:()=>map,journal:()=>journal,landCount,request,order,fault,visible,active,place,location,moving,
    mine,goal,force,route,routes,nation,label,allegiance,eta,people,details,ok,unit,chooseTown,march,paint,menu,
    target:(id,info,planning=false)=>{
      townId=id;manual=true;
      if(!info&&!planning)close();
      paint();atlas.focus(id);
      if(info)strategy.townPanel();
    },
    staff:filter=>council.staff(filter),desk:tab=>council.desk(tab),townPanel:()=>strategy.townPanel(),
    recruitmentLink:()=>strategy.recruitmentLink()};
  const council=createCouncil(ops);
  const strategy=createStrategy(ops);
  async function ask(render){
    if(pending)return;
    const origin=$('modal').hidden?null:$('modal').dataset.page;
    try{
      const {council:data}=await request('council',{army:armyId,town:townId});
      if(visible()&&origin===($('modal').hidden?null:$('modal').dataset.page))render(data);
      if(saveOnStop){saveOnStop=false;await checkpoint()}
    }catch(error){fault(error)}
  }
  function store(value){
    const old=saveError;
    if(!inControl()){
      saveError='다른 탭의 저장을 보호하고 있어요.';
    }else{
      const next=keygen();
      try{
        library.write({campaign,revision:next,save:value,continent:map.continent,culture:nation(map.side).culture,
          side:map.side,tick:map.tick,armyId,townId,encounter:map.encounter?.id,inBattle:!!map.encounter,
          ended:map.victor>=0,leader:active()?.leader,portrait:active()?.portrait,lands:landCount(map),journal});
        revision=next;savedTick=map.tick;saveError='';
      }catch{saveError='저장 공간이 부족해요. 비공개 탭인지 확인하고 이 창을 유지해 주세요.'}
    }
    if(saveError&&old!==saveError)toast(saveError,3500);
    return !saveError;
  }
  let replacing=null;
  function confirm(ferry){
    const v=read();replacing=v?.revision??null;
    if(v){
      modal('replaceWar','기존 기록을 덮어쓸까요?',
        '<p>'+text(library.description())+'</p><p>이 자리에 저장된 캠페인과 진행 중인 야전이 사라져요. 다른 자리의 기록과 빠른 전투는 유지돼요.</p>',
        command('archives','저장할 자리 바꾸기','save','gold')+
        command(ferry?'freshcross':'fresh','덮어쓰고 시작','restart','soft caution'),muster.setup);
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
  function cancelRoll(){
    if(pending?.op==='draft')failure('cancel');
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
      if(m.phase==='catalogue')stage(45,'세력과 군대를 준비하고 있어요.');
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
    goHome();library.leave();return true;
  }
  async function open(file,ferry=false,ignoreField=false){
    if(opening)return;
    cancelRoll();
    if(pending)return;
    if(!file&&replacing!==(read()?.revision??null)){
      library.archives();toast('다른 탭에서 저장한 캠페인을 확인해 주세요.');return;
    }
    const which=++openId;
    const spec=file?{side:file.culture,continent:!!file.continent}:muster.options();
    plan={file,ferry};
    opening=true;auto=false;saveOnStop=false;future=null;news=null;remote=false;
    revision=(file||read())?.revision??null;
    campaign=file?.campaign||keygen();savedTick=-1;saveError='';
    journal=Array.isArray(file?.journal)?file.journal.slice(0,50).filter(i=>i&&typeof i.note==='string'&&Number.isInteger(i.tick)):[];
    close();effect('book');show('flash',false);show('home',false);show('realm',false);
    $('loading').classList.add('land');
    show('loading');txt('loadingLabel',file?'기록을 펼치는 중':spec.continent?'대륙으로 향하는 중':'국경으로 향하는 중');
    stage(8,(spec.continent?'60':'10')+'개 고을의 지도를 불러와요.');
    delay=setInterval(()=>{
      const p=parseInt($('progressFill').style.width,10);
      if(p>=45&&p<83)$('progressFill').style.width=(p+1)+'%';
    },370);
    try{
      const [reply]=await Promise.all([
        request('open',{...spec,seed:Math.floor(Math.random()*65000)+1,save:file?.save||'',ferry}),
        atlas.preload(spec.continent)
      ]);
      if(which!==openId)return;
      map=reply.map;remote=reply.remote;
      armyId=mine().find(a=>a.id===file?.armyId)?.id??(ferry?map.encounter?.ally:null)??
        mine().find(a=>a.node===map.seat)?.id??mine()[0]?.id??-1;
      townId=map.towns[file?.townId]?.id??map.towns[map.seat]?.id??0;
      rate=0;manual=false;
      if(!file)log(label(map.side)+'의 기치 아래 '+title()+' 시작','flag');
      reports(reply);
      if(file&&!reply.reports.length){savedTick=map.tick;library.remember()}
      else store(reply.save);
      hideLoading();atlas.reset();reveal();
      if(!ignoreField&&file&&battleRecord()){fight();return}
      if(!file&&ferry&&map.encounter?.playable){fight();return}
      eventScreen();
    }catch(error){
      if(which!==openId)return;
      if(pending){failure('cancel');try{sendMap({type:'cancelBorder'})}catch{}}
      hideLoading();fault(error);
    }
  }
  function fault(error){
    console.warn('캠페인',String(error).slice(0,180));
    stop();goHome();
    modal('campaignError','캠페인을 열 수 없어요',
      '<p>네트워크와 브라우저 저장 공간을 확인해 주세요. 마지막으로 저장한 기록은 유지돼요.</p>',
      command('again','다시 시도','restart','gold')+command('archivesAll','전쟁 기록','save'),close);
  }
  function reveal(){
    close();show('home',false);show('game',false);show('realm');paint();
  }
  function log(note,glyph='scroll',town=-1,tick=map.tick){
    journal.unshift({tick,glyph,note,town});
    if(journal.length>50)journal.pop();
  }
  function reports(reply){
    remote=!!reply.remote;
    for(const r of reply.reports||[]){
      const winner=r.winner===0?r.sideA:r.sideB;
      log(map.towns[r.region].name+' 전투 · '+(r.winner<0||r.winner>1?'무승부':label(winner)+' 승리'),'swords',r.region,r.tick);
    }
  }
  function watch(old,reply){
    map=reply.map;reports(reply);
    if(!active()||active().side!==map.side||active().militia)armyId=mine()[0]?.id??-1;
    let important=false;
    const report=(line,glyph='scroll',town=-1)=>{
      log(line,glyph,town);important=true;news={line,glyph,town};
    };
    if(map.learned>old.learned)report((old.study||'새 기술')+' 연구 완료','book');
    if(map.ledger.unpaid&&!old.ledger.unpaid)report('급료가 밀렸어요. 국고를 살펴보세요.','coins');
    for(const t of map.towns){
      const v=old.towns[t.id],own=t.owner===map.side;
      if(v.owner!==t.owner){
        if(own||v.owner===map.side)report(t.name+(own?' 점령':' 상실'),own?'flag':'alert',t.id);
        else log(t.name+' · '+(t.owner<0?'중립':label(t.owner)+' 점령'),'flag',t.id);
      }else if(own&&t.capturing!==v.capturing&&t.capturing>=0)report(t.name+'에 적군이 진입했어요.','alert',t.id);
      else if(own&&v.project&&!t.project&&t.buildings.length>v.buildings.length)report(t.name+' · '+v.project+' 완공','keep',t.id);
    }
    for(const n of map.nations)if(n.relation!==old.nations[n.id]?.relation)
      report(label(n.id)+' · '+['전쟁 발발','평화 회복','동맹 체결'][n.relation],'treaties');
    if(map.affairs.some(i=>!old.affairs.includes(i)))report('새 안건이 올라왔어요.','council');
    if(map.offers.some(i=>!old.offers.includes(i)))report('답신을 기다리는 사절이 있어요.','treaties');
    return important;
  }
  function headline(){
    if(saveError)return ['alert',saveError,menu];
    if(remote)return ['swords','다른 전선의 전투 정산 중',()=>{}];
    if(map.affairs.length)return ['council','결정을 기다리는 안건 '+map.affairs.length+'건',()=>council.desk(0)];
    if(map.offers.length)return ['treaties','다른 세력의 제안 '+map.offers.length+'건',()=>council.parley()];
    if(!landCount(map))return ['alert',active()?'보유 고을 없음 · 거점 확보':'고을과 군단 없음 · 전황 보기',strategy.foothold];
    if(!active()){
      const ready=map.towns.filter(t=>t.canRaise).length;
      return ['flag',ready?'부대 모집 가능 · '+ready+'곳':'야전군 없음 · 모집 조건 확인',strategy.recruitList];
    }
    const threatened=map.towns.find(t=>t.owner===map.side&&t.capturing>=0);
    if(threatened)return ['alert',threatened.name+' 수비 지원 필요',()=>ops.target(threatened.id,true)];
    if(news){
      const n=news;
      return [n.glyph,n.line,()=>{
        news=null;paint();
        if(n.town>=0)ops.target(n.town,true);
        else if(n.glyph==='book')council.desk(1);
        else if(n.glyph==='coins')strategy.funds();
        else if(n.glyph==='treaties')council.parley();
        else council.desk(3);
      }];
    }
    if(map.ledger.unpaid)return ['coins','급료 부족 · 수입과 지출 확인',strategy.funds];
    if(!map.study&&map.learned<map.totalStudies)return ['book','연구할 기술 선택 · 하루 학문 +'+map.ledger.rate,()=>council.desk(1)];
    return ['crown','영토 승리까지 '+Math.max(0,map.goal-landCount(map))+'곳 · 승리 조건',()=>council.desk(4)];
  }
  function paint(){
    if(!map)return;
    const a=active(),t=place(),target=goal(a),march=moving(a),r=route();
    txt('date',date(map));txt('hour',hour(map)+' · '+(auto?'진행':'멈춤'));
    txt('silver',money(map.silver));txt('lands',landCount(map)+' / '+map.goal);
    const badge=portrait(a?.portrait||nation(map.side).face);
    if($('crest').dataset.badge!==badge){$('crest').innerHTML=badge;$('crest').dataset.badge=badge}
    const noBase=!a&&!landCount(map);
    txt('commander',a?.leader||(noBase?nation(map.side).name:'지휘할 부대 없음'));
    txt('strength',a?people(a.strength)+' · '+(a.acting?'위임':march?'행군 중':location(a)):noBase?'보유 고을 없음':'고을별 모집 조건 확인');
    txt('destination',t.name);
    $('townInfo').className=t.owner===map.side?'own':nation(t.owner)?.relation===0?'foe':'neutral';
    txt('townStatus',allegiance(t)+' · '+(t.capital?'수도':terrainNames[t.terrain]));
    let caption='행군지 선택',glyph='route',tip='';
    if(map.encounter){caption=remote?'전투 정산 중':'전투 확인';glyph='swords'}
    else if(map.victor>=0){caption='전쟁 결과';glyph='flag'}
    else if(!a){caption=noBase?'전황 보기':'부대 모집';glyph=noBase?'map':'flag'}
    else if(a.acting){caption='직접 지휘';glyph='flag'}
    else if(march&&target===t.id){
      caption=auto?'행군 중지':'행군 정보';glyph=auto?'pause':'route';
      tip='도착까지 '+eta(a.arrival)+'　·　피로 '+a.fatigueAtGoal+(a.hungry!=null?'　·　군량 부족':'');
    }else if(a.node!==t.id){
      caption=!r?'고을 정보':r.hostile?'공격 계획':march?'경로 변경':'이동 계획';
      glyph=!r?'keep':r.hostile?'swords':'move';
      if(r)tip=eta(r.arrival)+' 거리　·　'+(r.hostile?'적군 '+people(r.defenders+r.levy):'도착 피로 '+r.fatigue)+
        (r.shortfall!=null?'　·　군량 부족':r.firstEnemy>=0&&r.firstEnemy!==t.id?'　·　적진 경유':'');
    }else if(t.capturing===map.side){
      caption='점령 진행';glyph='flag';
      tip=t.name+' 점령까지 약 '+eta(map.tick+Math.max(1,t.walls)*4*hourTicks-t.capture);
    }else if(manual){caption='고을 정보';glyph='keep'}
    txt('routeTip',tip);show('routeTip',!!tip);
    const alert=map.affairs.length+map.offers.length;
    show('notices',alert>0);txt('notices',alert);
    const [newsIcon,line]=headline();
    show('dispatchNews');
    if($('dispatchNews').dataset.line!==line){
      $('dispatchNews').innerHTML=icon(newsIcon)+'<span>'+text(line)+'</span>'+icon('right');
      $('dispatchNews').dataset.line=line;
      $('dispatchNews').classList.toggle('priority',newsIcon==='alert'||alert>0);
    }
    if($('march').dataset.caption!==caption){
      $('march').innerHTML=icon(glyph)+'<span>'+text(caption)+'</span>';
      $('march').dataset.caption=caption;
    }
    txt('mapSpeed',rates[rate]+'×');txt('flowLabel',auto?'정지':'진행');
    if(auto!==$('flow').classList.contains('running')){
      $('flow').classList.toggle('running',auto);
      $('flow').firstElementChild.innerHTML=icon(auto?'pause':'play');
    }
    $('flow').disabled=map.victor>=0||!!map.encounter;
    atlas.update(map,townId,armyId);
  }
  function stop(){
    auto=false;horizon=0;clearTimeout(timer);
    if(visible())paint();
  }
  function act(fn){
    if(!visible())return;
    stop();
    if(remote||pending){
      if(remote||pending.op==='advance'){future=fn;saveOnStop=true}
      if(remote&&!pending)eventScreen();
      return;
    }
    fn();
  }
  function chooseTown(id){
    act(()=>{
      const twice=manual&&townId===id;
      townId=id;manual=true;paint();
      const a=active();
      if(twice||a?.node===id||!a){strategy.townPanel();return}
      effect('turn');
    });
  }
  function unit(id){
    const a=force(id);if(!a||a.side!==map.side||a.militia)return;
    close();armyId=id;townId=(moving(a)?goal(a):a.area)??map.seat;
    manual=false;paint();atlas.center();toast(a.leader+' 부대 선택');
  }
  function march(){
    const was=auto;
    act(()=>{
      const a=active(),t=place();
      if(eventScreen())return;
      if(!a){strategy.recruitList();return}
      if(a.acting){order('delegate',armyId,0);return}
      if(moving(a)&&goal(a)===townId){
        if(was)order('halt',armyId);
        else strategy.preview(true);
      }else if(a.node===t.id){
        if(t.capturing===map.side)play();
        else if(manual)strategy.townPanel();else strategy.destinations();
      }else if(route())strategy.preview();
      else strategy.townPanel();
    });
  }
  function play(hours=0){
    if(auto||pending||map.encounter||map.victor>=0)return;
    horizon=hours?map.tick+hours*hourTicks:0;
    news=null;auto=true;paint();advance();
  }
  async function advance(){
    const until=horizon;
    if(pending||!visible())return;
    const before=map,from=map.tick;
    const batch=map.continent?3:6;
    const ticks=remote?0:Math.min(until?until-from:hourTicks*rates[rate],hourTicks*batch);
    const saveNow=!!until&&from+ticks>=until||from+ticks-savedTick>=6*hourTicks;
    try{
      const reply=await request('advance',{ticks:Math.max(0,ticks),saveNow});
      const change=watch(before,reply);
      const arrived=before.armies.filter(a=>a.side===map.side&&!a.acting&&moving(a)&&force(a.id)&&!moving(force(a.id)));
      if(arrived.length&&!map.encounter){
        for(const old of arrived){
          const a=force(old.id);
          log(a.leader+' · '+location(a)+' 도착','pin',a.node);
        }
      }
      if(map.encounter&&!remote||change||arrived.length||map.victor>=0||
         !remote&&from===map.tick&&!reply.reports.length||until&&map.tick>=until)stop();
      if(reply.save)store(reply.save);
      else if(!auto||saveOnStop)await checkpoint();
      if(saveError)stop();
      saveOnStop=false;
      const next=future;future=null;paint();
      if(eventScreen()){if(remote&&map.victor<0)future=next;return}
      if(next){next();return}
      if(arrived.length&&!change&&!saveError)toast(location(force(arrived[0].id))+' 도착');
      if(auto)timer=setTimeout(advance,until?0:rate===2&&map.continent?30:190);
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
    stop();future=null;
    if(pending)saveOnStop=true;else checkpoint().catch(fault);
  }
  async function order(kind,a,b=0,options={}){
    if(pending||!visible())return;
    stop();close();
    const old=map;
    try{
      const reply=await request('order',{kind,a,b});
      const pause=watch(old,reply);
      if(kind==='recruit'){
        const recruited=mine().find(u=>!old.armies.some(o=>o.id===u.id));
        if(recruited)armyId=recruited.id;
      }
      const failed=!reply.accepted||kind==='go'&&!moving(force(a))&&force(a)?.node!==b;
      const messages={halt:'다음 고을에서 멈춰요.',tax:'세율을 바꿨어요.',build:place().name+' · '+place().project+' 착공',
        delegate:b?'부대 지휘를 맡겼어요.':'직접 지휘해요.',recruit:'새 부대를 모집했어요.',go:active()?.leader+' · '+place().name+' 출발',
        hurry:place().name+' · 내일 완공 예정',cancel:'공사를 중단했어요.',lead:active()?.leader+' · 지휘관 임명',
        govern:place().name+' 태수 · '+place().official,enlist:'장수가 부대에 합류했어요.',dismiss:'부대에서 해임했어요.',
        hire:'등용을 제안했어요.',study:map.study+' 연구 시작',enact:'칙령을 시행했어요.',repeal:'칙령을 철회했어요.',
        accept:'제안을 받아들였어요.',reject:'제안을 거절했어요.',answer:'안건을 처리했어요.',
        envoy:label(a)+'에 사절을 보냈어요.',peacePaid:label(a)+'에 강화 조건을 보냈어요.'};
      let message=options.message||messages[kind];
      if(kind==='hire'&&!failed){
        const {council:c}=await request('council',{army:armyId,town:townId});
        const p=c.people.find(x=>x.id===b);
        message=p?(p.post===0?p.name+' · 등용 거절':p.name+' · 등용 성공'):'등용 제안 완료';
      }
      if(!failed&&message)log(message,options.glyph||'scroll',options.place?townId:-1);
      store(reply.save);paint();
      if(eventScreen())return;
      if(failed){toast('명령을 수행할 수 없어요. 현재 조건을 다시 확인하세요.');return}
      effect('draw');
      if(kind==='go'&&!options.wait&&!pause&&!saveError){play();return}
      if(kind==='go'&&options.wait){strategy.troops();return}
      if(!saveError&&message)toast(message);
      if(options.after&&!pause)options.after();
    }catch(err){fault(err)}
  }
  function menu(){
    const state=saveError||('이 기기 · '+(map.date+1)+'일째 '+hour(map));
    modal('mapMenu',title(),
      '<div class="chapter">'+image(map.side)+'<div><small>'+text(state)+'</small><h2>'+text(nation(map.side).name)+'</h2>'+
      '<p>고을 '+landCount(map)+'곳　야전군 '+mine().length+' / '+map.limit+'</p></div></div>'+
      tile('desk-4','crown','승리 조건','영토 · 번영 · 불가사의',landCount(map)+' / '+map.goal)+
      tile('desk-3','scroll','전쟁 일지',text(journal[0]?.note||'최근 전투와 명령'))+
      actionButton('guide','조작법과 도움말','book')+actionButton('calendar','시간 조절','clock')+
      actionButton('tax','국고와 세금','coins'),
      actionButton('save','저장하고 첫 화면으로','save','gold'),close);
  }
  function guide(){
    modal('mapGuide',title()+' 길잡이',
      help('keep','승리 조건','개전 후 '+map.minDay+'일이 지나면 영토와 번영을 판정해요. 고을 '+map.goal+'곳을 다스리거나 조정에서 다른 승리 조건을 확인하세요.')+
      help('flag','부대 선택','하단 군단에서 부대를 고르세요. 군사 지도에서 청록색은 아군, 붉은색은 적군이에요. 겹친 지도 아이콘을 누르면 표시가 바뀌어요.')+
      help('pin','이동과 공격','고을 이름이나 주둔 병력을 누르고 행군 계획을 여세요. 여러 부대에 명령만 내린 뒤 함께 출발할 수 있어요.')+
      help('swords','야전 지휘','군대가 만나면 직접 싸울지 맡길지 정할 수 있어요. 공성전과 다른 세력끼리의 전투는 자동으로 계산해요.')+
      help('flag','부대 모집','군단에서 부대 모집을 열면 고을별 동원 인원과 비용이 보여요. 계획을 확인한 뒤 모집을 눌러야 은화를 써요.')+
      help('people','장수와 태수','장수에서 지휘관을 교체하거나 부관을 배치하세요. 태수를 바꾸려면 내정에서 고을을 먼저 선택하세요.')+
      help('council','조정과 외교','안건을 처리하고 연구와 칙령을 선택하세요. 외교로 평화와 동맹을 제안하거나 영토를 요구할 수 있어요.')+
      help('clock','시간 조절','행군을 시작하면 시간이 흐르고 도착하거나 교전하면 멈춰요. 상단 날짜에서 한 번에 넘길 시간을 정할 수 있어요.')+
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

  function campaignResult(){
    const win=map.victor===map.side,id=map.victor;
    const winner=text(label(id)),total=map.towns.filter(t=>!t.sea).length;
    const count=i=>map.towns.filter(t=>!t.sea&&t.owner===i).length;
    const held=count(id);
    const reason=map.victoryType===1?(held>=map.goal?held+'곳을 차지해 영토 목표 '+map.goal+'곳을 달성했어요.':
        '마지막까지 영토를 보유한 유일한 세력이에요.'):
      map.victoryType===2?'번영과 평균 치안이 모두 승리 기준을 충족했어요.':
      map.victoryType===3?'세력의 불가사의를 완성하고 필요한 기간 동안 지켜냈어요.':'전쟁이 끝났어요.';
    const how=['승리','정복 승리','번영 승리','천추 승리'][map.victoryType]||'승리';
    const shares=map.nations.map(n=>({id:n.id,lands:count(n.id)}))
      .sort((a,b)=>b.lands-a.lands||a.id-b.id);
    const rows=shares.map(n=>'<div class="territory-row'+(n.id===map.side?' mine':'')+'">'+
      '<b>'+text(label(n.id))+(n.id===map.side?' · 나':'')+'</b><span>'+n.lands+'곳</span>'+
      '<div aria-hidden="true"><i style="width:'+Math.round(100*n.lands/Math.max(1,total))+'%"></i></div></div>').join('');
    modal('endWar',win?'전쟁에서 승리했어요':'전쟁이 끝났어요',
      '<div class="panorama victory"><small>'+title()+' · 개전 '+(map.date+1)+'일째</small><h2>'+winner+' '+how+
      '</h2><p>'+reason+'</p></div>'+
      details([['내 고을',landCount(map)+' / '+total],['국고','은화 '+money(map.silver)]])+
      '<h3>세력별 영토</h3>'+rows+
      (saveError?'<p class="tip danger">'+text(saveError)+'</p>':''),
      saveError?command('save','저장 확인','save','gold'):
        command('home','첫 화면으로','home','gold')+command('new','다른 캠페인 시작','flag'),null);
  }
  function survivors(side,after,before){
    const share=Math.min(100,Math.max(0,Math.round(100*after/Math.max(1,before))));
    return '<div class="after-battle'+(side===map.side?' mine':'')+'"><b>'+text(label(side))+' 생존</b>'+
      '<span>'+money(after)+' / '+people(before)+'</span><div aria-hidden="true"><i style="width:'+share+'%"></i></div></div>';
  }
  function eventScreen(){
    if(map.victor>=0){
      stop();
      campaignResult();
      return true;
    }
    if(!map.encounter)return false;
    if(remote){
      clearTimeout(timer);
      if(!document.hidden)timer=setTimeout(()=>{if(visible()&&remote&&!pending&&!document.hidden)advance()},25);
      return true;
    }
    stop();encounter();return true;
  }
  function battleRecord(){
    const v=readSlot(true),c=v?.choice;
    return c?.campaign===campaign&&c.warId===map.encounter?.id&&c.seed===map.seed?v:null;
  }
  function encounter(){
    const e=map.encounter,left=force(e.ally),right=force(e.rival),t=map.towns[e.region];
    const player=e.playable;
    const panel=f=>'<div class="combatant">'+portrait(f.portrait||nation(f.side)?.face)+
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
    close();atlas.release();show('realm',false);
    startField({border:true,campaign,warId:e.id,commanders:[a.portrait,b.portrait],left:a.culture,right:b.culture,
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
      watch(map,m);
      const winner=report.winner===0?report.sideA:report.sideB;
      const even=report.winner!==0&&report.winner!==1;
      const title=even?'무승부':label(winner)+' 승리';
      log(t.name+' 전투 · '+title,'swords',t.id);
      const saved=store(m.save);
      if(saved&&prev&&readSlot(true)?.revision===prev.revision)api.eraseField();
      if(!automatic)goHome();
      reveal();refresh();
      const rows=[survivors(report.sideA,report.left,report.a),survivors(report.sideB,report.right,report.b)];
      if(report.sideB===map.side)rows.reverse();
      modal('mapOutcome',t.name+' 전투',
        '<div class="result">'+(nation(winner)&&!even?image(winner):icon('flag'))+'<div><h2>'+title+'</h2>'+
        '<p>'+(automatic?'지휘관에게 맡긴 전투':'직접 지휘한 전투')+'</p></div></div>'+
        rows.join('')+(map.victor<0&&!active()?'<p class="note">'+(landCount(map)?'남은 야전군이 없어요. 지도에서 부대 모집을 확인하세요.':
          '보유 고을과 야전군이 없어요. 지도에서 전황 보기를 열어 보세요.')+'</p>':'')+(saveError?'<p class="note">'+text(saveError)+'</p>':''),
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
    const [name,value,extra]=key.slice(4).split('-'),n=Number(value),k=Number(extra);
    if(library.act(name,n)||muster.act(name,n))return;
    if(visible()&&(strategy.act(name,n,k)||council.act(name,n,k)))return;
    const actions={
      entry,new:()=>{goHome();library.archives()},archivesAll:()=>library.archives(),
      fresh:()=>open(null,false),freshcross:()=>open(null,true),
      again:()=>{if(read())open(read());else if(plan)open(plan.file,plan.ferry);else entry()},
      back:close,save:saveExit,home:goHome,guide,calendar,rate:()=>{rate=n;paint();calendar()},
      skip:()=>{close();play([1,6,24][n])},play:()=>{close();play()},
      unit:()=>unit(n),town:()=>ops.target(n,true),target:()=>ops.target(n,false),
      halt:()=>order('halt',armyId),auto:()=>order('delegate',armyId,active().acting?0:1),
      recover:()=>{const file=read();if(file)open(file,false,true);else entry()},
      resetfield:()=>modal('restartWar','전투를 다시 시작할까요?',
        '<p>이 야전의 처음으로 돌아가요. 지도와 빠른 전투의 기록은 그대로 남아요.</p>',
        command('restartfield','처음부터 다시 전투','restart','gold')+
        command('encounter','돌아가기','left'),encounter),
      restartfield:()=>fight(true),battle:fight,resolve,simulate:()=>finish(true),encounter,result:()=>{close();eventScreen()}
    };
    if(Object.hasOwn(actions,name))actions[name]();
  }
  on('war',entry);on('records',()=>library.archives());on('warSummary',()=>library.archives());
  on('march',march);on('flow',flow);
  on('pace',()=>{rate=(rate+1)%rates.length;paint();toast('시간 진행 '+rates[rate]+'배',950)});
  const {domain,funds,troops,townPanel}=strategy;
  for(const [id,handler] of Object.entries({court:menu,domain:()=>council.desk(4),day:calendar,treasury:funds,manage:domain,
    pickForce:troops,forces:troops,townInfo:townPanel,parley:council.parley,staff:()=>council.staff(0),cabinet:()=>council.desk(),
    dispatchNews:()=>headline()[2]()}))on(id,()=>act(handler));
  document.addEventListener('visibilitychange',()=>{
    if(document.hidden){atlas.release();background()}
    else resumeReports();
  });
  window.addEventListener('pagehide',background);
  function resumeReports(){
    if(visible()&&remote&&!pending&&$('modal').hidden)eventScreen();
  }
  window.addEventListener('pageshow',resumeReports);
  window.addEventListener('storage',e=>{if(library.matches(e.key)){refresh();if(visible())background()}});
  return {refresh,receive,failure,action,visible,cancel,finish,inControl,fieldKey:library.fieldKey,menu:()=>act(menu),
    leave:()=>{atlas.release();clearTimeout(timer);auto=false;horizon=0;future=null;show('realm',false)}};
}
