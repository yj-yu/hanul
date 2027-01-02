import {esc as text,money,signed,command,portrait,tile,tabs,combat} from './marshal.js';
import {icon} from './icons.js';
import {scout,approaching,bannerName,allegianceOf,strengthAtArrival,nextForce,territory,fronts,alternatives,footholdPending,defencePlan,reinforcements,defenceWindow,rivals,reliefMargin,hourTicks,captureTime} from './front.js';

const taxes=['낮음','보통','높음'];
const stat=(s,n,cls='')=>'<div class="'+cls+'"><small>'+s+'</small><b>'+n+'</b></div>';
const row=(...values)=>'<div class="values">'+values.join('')+'</div>';
const bill=(n)=>'<span class="'+(n<0?'loss':'gain')+'">'+signed(n)+'</span>';
const head=(title,note='')=>'<div class="lower-head"><h3>'+title+'</h3><small>'+note+'</small></div>';
const line=(s,cls='tip')=>'<p class="'+cls+'">'+s+'</p>';
const cost=n=>'은화 '+money(n);
const block=ok=>ok?'':'disabled';

// Only propose destinations the current army can reach with supplies. Each
// suggestion describes one observable reason and opens the normal forecast.
export function fieldAdvice(m,a,options){
  const nearby=options.filter(r=>!m.towns[r.region].sea&&r.shortfall==null&&
    (r.firstEnemy<0||r.firstEnemy===r.region)).sort((x,y)=>x.arrival-y.arrival||x.region-y.region);
  const friendly=r=>m.towns[r.region].owner===m.side;
  const troops=r=>r.defenders+r.levy;
  const contact=r=>scout(m,r.region).inbound;
  const relief=r=>{
    if(a.strength<20||a.strength+r.support<troops(r)+contact(r))return false;
    const {deadline,posted}=reinforcements(m,r.region);
    return deadline==null||r.arrival<deadline&&!posted.some(x=>x.underway&&x.army!==a);
  };
  const fallback=(a.strength<20||a.fatigue>=75||a.morale<30)&&
    nearby.find(r=>friendly(r)&&!troops(r)&&!contact(r)&&m.towns[r.region].capturing<0);
  const rally=!fallback&&nearby.find(r=>friendly(r)&&m.towns[r.region].capturing>=0&&relief(r));
  const sentry=a.node>=0&&scout(m,a.node).inbound>0;
  const assault=!fallback&&!sentry&&nearby.find(r=>r.hostile&&r.canOccupy&&r.fatigue<75&&a.strength+r.support>troops(r)+contact(r));
  const empty=!fallback&&!sentry&&nearby.find(r=>m.towns[r.region].owner<0&&r.canOccupy&&!troops(r)&&!contact(r)&&r.fatigue<75);
  const front=!sentry&&(nearby.find(r=>friendly(r)&&!r.defenders&&m.towns[r.region].capturing<0&&contact(r)&&relief(r))||
    nearby.find(r=>friendly(r)&&!r.defenders&&m.towns[r.region].capturing<0&&
    relief(r)&&m.towns[r.region].links.some(id=>m.nations[m.towns[id]?.owner]?.relation===0)));
  const picks=[];
  if(fallback)picks.push({route:fallback,key:'rest',glyph:'keep',goal:'안전한 복귀',reason:'적 접근이 없는 아군 고을'});
  if(rally)picks.push({route:rally,key:'rally',glyph:'shield',goal:'수비 지원',reason:'적군이 점령 중인 아군 고을'});
  if(assault)picks.push({route:assault,key:'attack',glyph:'swords',goal:'공격',reason:'아군 '+money(a.strength+assault.support)+'명 · '+(troops(assault)?'적군 '+money(troops(assault))+'명':'현재 주둔군 없음')+(contact(assault)?' · 적군 '+money(contact(assault))+'명 접근':'')});
  if(empty)picks.push({route:empty,key:'claim',glyph:'flag',goal:'영토 확장',reason:'지금 주둔군이 없는 중립 고을'});
  if(front&&!fallback)picks.push({route:front,key:'guard',glyph:'keep',goal:'전선 방어',reason:contact(front)?'적군 '+money(contact(front))+'명 접근 중':'적진과 맞닿은 아군 고을'});
  return picks;
}

export function createStrategy(ui){
  const {$,modal,close,help,visible,order,active,place,map,location,moving,mine,goal,route,routes,
    nation,label,allegiance,eta,people,details,ok,terrainNames,request,staff,target,ask}=ui;
  let destTab=0,homeTab=0,projects=[],selected=-1;
  const own=t=>t.owner===map().side;
  const title=t=>text(t.name)+(t.capital?' · 수도':'');
  const capacity=()=>mine().length+' / '+map().limit;
  const delta=l=>l.income-l.upkeep-l.wages;
  const moneyButton=()=>'<button class="purse" data-do="map-tax">'+icon('coins')+
    '<b>'+cost(map().silver)+'</b><span>하루 '+bill(delta(map().ledger))+'　세율 '+taxes[map().tax]+'</span>'+icon('right')+'</button>';
  function funds(){
    ask(c=>{
      const m=map(),l=m.ledger;
      modal('mapTax','국고와 세금',
        '<div class="budget"><small>보유 은화</small><h2>'+icon('coins')+money(m.silver)+'</h2><p>하루 예상 수지 '+bill(delta(l))+'</p></div>'+
        row(stat('세입',signed(l.income),'gain'),stat('유지비',signed(-l.upkeep)),stat('급료',signed(-l.wages)))+
        (l.unpaid?line('급료가 밀려 장수의 충성도가 낮아질 수 있어요.','tip danger'):'')+
        head('세율 조정','누르면 바로 적용')+
        taxes.map((s,i)=>tile('tax-'+i,i===m.tax?'check':'coins',s,
          '수입 '+signed(c.taxEffect[i])+'%　목표 치안 '+signed(c.taxOrder[i]),i===m.tax?'적용 중':'',i===m.tax?'chosen':'')).join('')+
        line('세율은 모든 고을에 적용돼요. 다른 효과가 함께 적용되므로 실제 수입은 고을마다 달라요.','note'),
        command('domain','내 고을 보기','keep','gold'),close);
    });
  }
  // An army can outlive its last town. Only the simulation can declare an end to the war.
  const holdings=()=>map().towns.filter(t=>own(t)&&!t.sea);
  function recruitmentLink(){
    const towns=holdings(),ready=towns.filter(t=>t.canRaise).length;
    if(!towns.length)return tile('foothold','flag',mine().length?'거점 확보':'전황 보기',
      mine().length?'남은 군단으로 고을을 확보하세요.':'보유 고을과 야전군이 없어요.');
    if(mine().length>=map().limit)return tile('recruitList','flag','부대 모집','군단 한도를 늘리는 조건을 확인하세요.','한도 도달');
    return tile('recruitList','flag','부대 모집',ready?'동원할 병력과 필요한 은화를 비교하세요.':'예비병과 고을별 모집 조건을 확인하세요.',
      ready?ready+'곳 가능':'조건 확인',ready?'muted':'');
  }
  function foothold(){
    if(holdings().length)return domain();
    const m=map(),a=active(),army=mine(),canMarch=a&&!a.acting;
    modal('mapFoothold',army.length?'거점 확보':'전황 보기',
      '<div class="panorama continent"><small>개전 '+(m.date+1)+'일째 · '+text(label(m.side))+'</small>'+
      '<h2>보유 고을 없음</h2><p>'+(army.length?'군단은 남아 있어요. 부대를 모집하려면 먼저 고을을 확보하세요.':
        '지휘할 야전군이 없어요. 전황을 지켜보거나 저장한 뒤 다른 캠페인을 시작할 수 있어요.')+'</p></div>'+
      row(stat('야전군',army.length+'개'),stat('병력',people(army.reduce((n,f)=>n+f.strength,0))),stat('은화',money(m.silver)))+
      (a?tile('troops',portrait(a.portrait),text(a.leader)+' · '+people(a.strength),
        text(location(a))+' · 군량 '+a.food+'일',a.acting?'지휘 위임 중':'군단 변경'):'')+
      tile('desk-4','crown','세력별 영토','고을 수와 남은 병력을 확인하세요.')+
      tile('parley','treaties','외교','다른 세력과 주고받은 제안을 확인하세요.')+
      tile('save','save','저장하고 첫 화면으로','전쟁 기록에서 다른 저장 자리를 고를 수 있어요.'),
      army.length?command(canMarch?'destinations':'troops',canMarch?'행군지 선택':'군단 지휘',canMarch?'route':'flag','gold'):
        command('play','전황 계속 보기','play','gold'),close);
  }
  function recruitList(){
    const m=map(),towns=holdings();
    if(!towns.length)return foothold();
    const ready=towns.filter(t=>t.canRaise).sort((a,b)=>(b.muster||0)-(a.muster||0)||a.price-b.price||a.id-b.id);
    const waiting=towns.filter(t=>!t.canRaise).sort((a,b)=>Number(b.capital)-Number(a.capital)||
      Number(b.development>=3)-Number(a.development>=3)||b.recruits-a.recruits||a.id-b.id);
    const full=mine().length>=m.limit;
    modal('mapRecruit','부대 모집',
      row(stat('모집 가능',ready.length+'곳',ready.length?'gain':''),stat('군단',capacity()),stat('은화',money(m.silver)))+
      (ready.length?head('지금 모집 가능','병력이 많은 순')+
        ready.map(t=>tile('levy-'+t.id,t.capital?'crown':'flag',title(t),
          '예비병 '+people(t.recruits)+(t.muster?' 중 '+people(t.muster)+' 동원':''),cost(t.price),'muted')).join(''):
        line(full?capacityNote():'수도나 개발도 3 이상인 고을에 예비병 '+people(m.raiseMinimum??40)+' 이상이 필요해요.','tip'))+
      (waiting.length?head('지금은 모집 불가','고을을 눌러 상세 보기')+
        waiting.map(t=>tile('checkTown-'+t.id,'keep',title(t),full?'예비병 '+people(t.recruits):barrier(t),
          t.capturing>=0?'공격받는 중':'개발도 '+t.development)).join(''):''),
      ok(),close);
  }
  function capacityNote(){
    const need=mine().length*3-holdings().length;
    return '군단 한도 '+capacity()+' · 고을 '+Math.max(1,need)+'곳을 더 확보하면 한 부대를 모집할 자리가 생겨요.';
  }
  function levy(id,back=recruitList){
    const m=map(),t=m.towns[id];
    if(!t?.canRaise||!own(t)||t.sea)return recruitList();
    modal('mapLevy','모집 계획',
      '<div class="mini-scene"><small>'+title(t)+' · 새 야전군</small><h2>'+(t.muster?people(t.muster)+' 동원':'부대 모집')+'</h2></div>'+
      details([['군단',mine().length+' → '+(mine().length+1)+' / '+m.limit],
        ['고을 예비병',people(t.recruits)+(t.muster?' → '+people(Math.max(0,t.recruits-t.muster)):'')],
        ['모집 비용',cost(t.price)],['모집 후 국고',cost(m.silver-t.price)]])+
      line('모집이 끝나면 새 부대가 선택돼요. 군단 지휘에서 장수를 배치하세요.','note'),
      command('raiseAt-'+id,'모집하기 · '+cost(t.price),'flag','gold'),back);
  }
  function raiseAt(id){
    const t=map().towns[id];
    if(!t?.canRaise||!own(t)||t.sea)return recruitList();
    target(id,false,true);
    order('recruit',id,0,{place:true,glyph:'flag',after:troops});
  }
  // A plan is never a command. Switching the army here keeps the destination
  // selected, with a fresh route forecast, until the player confirms it.
  // Carry the exact parent view through drills. Never infer it from
  // ownership: a friendly town can also open directly from the map.
  let returnFromCompare=close,returnFromTown=close,returnFromPlan=close;
  const reopenTown=()=>townPanel(returnFromTown);
  const restorePlan=back=>()=>preview(moving(active())&&goal(active())===place().id,false,back);
  function showInfo(){
    const page=$('modal').dataset.page;
    if(page==='mapPlan')return townPanel(restorePlan(returnFromPlan));
    if(page==='mapCompare'){
      const back=returnFromCompare;
      return townPanel(()=>compare(back));
    }
    reopenTown();
  }
  function compare(back){
    const t=place(),a=active(),m=map(),list=alternatives(m,t.id);
    returnFromCompare=back;
    const another=list.some(x=>x.available&&x.army!==a);
    const post=defencePlan(m).get(t.id);
    const last=rivals(m).find(v=>v.gate===t.id);
    const covering=post?.posted.find(v=>v.underway);
    const finalGate=last?line('여기를 내주면 '+label(last.id)+'의 정복 목표가 달성돼요. '+(last.days===1?'매일 자정에 승리를 판정해요.':last.days+'일 뒤부터 매일 승리를 판정해요.'),'tip danger'):'';
    const stationed=list.some(x=>x.there&&x.army===a&&!a.acting);
    const {defenders,first}=scout(m,t.id);
    const rows=list.map(({army:f,r,there,underway,arrival,fatigue,shortage,available})=>{
      const selected=f===a;
      const where=f.acting?'지휘 위임':there?'주둔 중':underway?'이곳으로 행군 중':
        moving(f)?text(m.towns[goal(f)]?.name)+' 행군 중':text(location(f))+' 출발';
      const margin=available&&reliefMargin(arrival,post?.deadline);
      const inTime=margin&&arrival<post.deadline;
      const behind=first!=null&&arrival>first;
      const caution=[shortage!=null?'군량 부족':'',r?.firstEnemy>=0&&r.firstEnemy!==t.id?'적진 경유':'',
        fatigue>=75?'높은 피로':'',moving(f)&&!underway?'기존 행군 변경':'',
        margin&&arrival>=post.deadline?(covering?'선발대 방어 필요':margin):
          behind&&!inTime?'적군이 먼저 도착':''].filter(Boolean).join(' · ');
      const priority=post?.pick?.army===f;
      const sub=(priority?'<strong class="gain">추천 · </strong>':'')+where+(selected?' · 선택됨':'')+'<br>사기 '+f.morale+' · '+
        (available?'도착 피로 '+fatigue:'피로 '+f.fatigue)+(caution?'<br><strong class="loss">'+caution+'</strong>':'')+
        (inTime?'<br><strong class="'+(post.deadline-arrival<hourTicks?'narrow-margin':'gain')+'">'+margin+'</strong>':'');
      return tile((there?'local-':'lead-')+f.id,portrait(f.portrait),text(f.leader)+' · '+people(f.strength),sub,
        available?eta(arrival):f.acting?'위임':there?'주둔군 이동':'불가',selected?'chosen':'',block(available||there&&!f.acting));
    }).join('');
    const intro=allegiance(t)+' · '+terrainNames[t.terrain]+(defenders?' · 적 주둔 '+people(defenders):'');
    const levy=own(t)&&t.canRaise&&t.muster>0;
    const militia=own(t)&&!levy&&t.recruits>=20&&!m.armies.some(f=>f.node===t.id&&allegianceOf(f)===m.side);
    modal('mapCompare',text(t.name)+' 군단 비교',
      '<div class="mini-scene"><small>'+intro+'</small><h2>'+text(t.name)+'</h2></div>'+finalGate+approach(t)+
      (post?.later?line('이 중 '+people(post.later)+'은 예상 점령 시각보다 늦게 와요. 먼저 도착할 병력 기준으로 지원을 추천해요.','note'):'')+
      (post?.deadline!=null?line('성벽 '+t.walls+'단계 · 방어가 없으면 약 '+eta(post.deadline)+' 후 점령될 수 있어요.','note'):'')+
      (levy?tile('musterHere','flag','현지 모집 · '+people(t.muster),'출발 없이 이곳에 새 군단을 만들 수 있어요.',cost(t.price)):
        militia&&post?.deadline!=null?line('예비병 '+people(t.recruits)+' · 주둔군이 없을 때 적이 머물면 수비대가 소집될 수 있어요.','note'):'')+
      head('도착 순서','군단 '+list.length+'개')+rows+line(another?
        '군단을 누르면 이 고을까지의 계획을 다시 보여줘요. 출발은 계획에서 결정하세요.':
        '행군할 수 있는 군단을 골라 경로를 살펴보세요.','note'),
      (stationed?command('play','주둔 유지하고 진행','play','gold'):'')+
      command('info',text(t.name)+' 정보','keep',stationed?'soft':'gold'),back);
  }
  function threat(id,fromBrief=false){
    target(id,false,true);
    compare(fromBrief?brief:close);
  }
  function compareButton(){
    if(mine().length<2)return '';
    return command('compare','군단별 도착 시간 비교','swap','compare-armies');
  }
  function brief(){
    const m=map(),list=mine(),{held,secured,left,remaining}=territory(m);
    const pressure=fronts(m,place().id),response=defencePlan(m,pressure);
    const ready=list.filter(f=>!f.acting&&f.state===0&&!footholdPending(m,f)&&m.towns[f.node]?.capturing!==m.side);
    const assigned=list.filter(f=>!f.acting&&(moving(f)||footholdPending(m,f)||m.towns[f.node]?.capturing===m.side));
    const safe=ready.filter(f=>!pressure.some(p=>p.town.id===f.node||response.get(p.town.id)?.pick?.army===f));
    const first=safe.find(f=>f===active())||safe[0];
    const ideas=first?fieldAdvice(m,first,m.routes?.[first.id]||[]):[];
    const pick=pressure.length?ideas.find(k=>k.key==='rest'):ideas[0];
    const l=m.ledger,income=delta(l);
    const rows=pressure.map(({town:t,inbound,danger,minor,first,deadline,rival})=>{
      const post=response.get(t.id),pick=post.pick;
      const relief=post.posted.find(x=>x.underway);
      const arrival=pick?.arrival??relief?.arrival;
      const timing=arrival==null?'':post.deadline!=null&&post.deadline-arrival<=hourTicks*2?reliefMargin(arrival,post.deadline):eta(arrival);
      const action=pick?'지원 추천 · '+text(pick.army.leader)+' '+timing:
        relief?text(relief.army.leader)+' 지원 중 · '+timing:
        post.friendly?'아군 '+people(post.friendly)+' 주둔':
        minor?'접근 중인 병력만으로는 점령 불가':t.owner===m.side?'제때 도착할 지원군 부족':'행군 경로 확인';
      return tile('threat-'+t.id,danger?'alert':relief?'shield':'swords',
        text(t.name)+' · '+(rival!=null?'패배 위험':danger?'점령 위기':'적 '+people(inbound)+' 접근'),action,
        danger?'점령까지 약 '+eta(deadline):first?'선두 '+eta(first)+' 후':'대응',relief||minor?'muted':'threat');
    }).join('');
    const suggested=pick?tile('assign-'+first.id+'-'+pick.route.region,pick.glyph,
      pick.goal+' · '+text(m.towns[pick.route.region].name),
      text(first.leader)+' '+people(first.strength)+' · '+eta(pick.route.arrival)+' 거리','계획','suggested '+pick.key):'';
    const marching=assigned.map(f=>{
      const march=moving(f),t=m.towns[march?goal(f):f.node];
      if(!t)return '';
      return tile(march?'assign-'+f.id+'-'+t.id:'town-'+t.id,portrait(f.portrait),
        text(t.name)+(march?' 행군 중':t.capturing===m.side?' 점령 중':' 점령 준비'),text(f.leader)+' · '+people(f.strength),
        march?eta(f.arrival):Math.floor(100*t.capture/captureTime(t))+'%');
    }).join('');
    const goalText=l.wonder>=0?'천추 수비 · '+Math.max(0,l.wonderGoal-l.wonder)+'일 남음':secured?'확보한 영토를 지키세요':held?'고을 '+remaining+'곳 더 확보하세요':'새 거점을 확보하세요';
    const reserved=ui.studies().length;
    const study=!m.study&&m.learned<m.totalStudies;
    const urgent=rivals(m).find(v=>v.gate<0);
    const decisions=m.affairs.length+m.offers.length;
    modal('mapBrief','작전 회의',
      '<button data-do="map-desk-4" class="mission"><span><small>'+label(m.side)+' · '+(left?'첫 판정까지 '+left+'일':'매일 판정')+
      '</small><b>'+goalText+'</b></span><em>'+held+' / '+m.goal+'</em>'+icon('right')+
      '<i style="width:'+Math.min(100,held*100/Math.max(1,m.goal))+'%"></i></button>'+
      (urgent?tile('desk-4','alert',label(urgent.id)+' · '+urgent.type+' 승리 임박','판정까지 약 '+urgent.days+'일','확인','threat'):'')+
      (pressure.length?head('전선 경보 '+pressure.length+'곳','고을을 눌러 대응')+rows:'')+(decisions?tile('desk-0','council','결정 대기 '+decisions+'건','안건 '+m.affairs.length+'건 · 외교 제안 '+m.offers.length+'건'):'')+
      head('군단 운용',ready.length+'개 대기 · '+assigned.length+'개 작전 중')+
      (!held?tile('foothold','keep','거점 확보','머물 고을을 찾고 병력을 재건하세요.'):
        !list.length?recruitmentLink():suggested)+marching+
      (list.length?tile('troops','flag','군단 지휘','직접 명령하거나 지휘를 맡기세요.',capacity()):'')+
      head('나라 살림','국고 '+money(m.silver))+
      (study||m.study?tile('desk-1','book',study?(reserved?'연속 연구 예약':'연구할 기술 선택'):text(m.study)+' 연구 중',
        '학문 '+l.learning+' · 하루 +'+l.rate,reserved?reserved+'개 남음':study?'선택':'연구'):'')+
      tile('domain','keep',income<0?'적자 해소':'고을 관리','세율 '+taxes[m.tax]+' · 치안 '+l.order,
        '하루 '+bill(income)),
      assigned.length?command('play','시간 진행','play','gold'):ok(),close);
  }
  function troops(queued=false){
    const a=active(),list=mine();
    if(!list.length)return recruitList();
    const marching=queued?list.filter(moving):[],busy=queued&&moving(a);
    const alert=queued&&fronts(map()).length;
    modal('mapForces','군단 지휘',
      (queued?'<p class="tip bonus">'+(busy?'명령을 내렸어요. 진행을 누르면 시간이 흘러요.':
        text(a.leader)+' 부대 차례예요. 이어서 행군지를 선택하세요.')+'</p>':'')+
      (alert?tile('brief','alert','전선 경보 '+alert+'곳','지원군과 도착 시간 확인','작전','threat'):'')+
      head('야전군 '+capacity(),holdings().length?command('recruitList','부대 모집','plus','link enlist'):
        command('foothold','거점 확보','flag','link enlist'))+
      list.map(f=>{
        const dest=map().towns[goal(f)],march=moving(f);
        const where=march?text(dest?.name||'목적지')+'까지 '+eta(f.arrival):text(location(f))+' 주둔';
        return tile('unit-'+f.id,portrait(f.portrait),text(f.leader)+' · '+people(f.strength),
          where+'<br>사기 '+f.morale+'　피로 '+f.fatigue+'　군량 '+f.food+'일',f.acting?'위임':f===a?'지휘 중':'',f===a?'chosen':'');
      }).join('')+
      (a?head(text(a.leader)+' 부대',people(a.strength)+' / '+people(a.maximum))+
        combat([a.hp,a.attack,a.defense])+
        tile('staff-1','people','지휘관과 부관','교체할 장수의 능력과 전투력 비교')+
        (moving(a)?tile('halt','pause','행군 중지','다음 고을에 도착하면 정지해요.'):'')+
        (a.acting?line('이 부대는 지휘가 위임돼 있어요. 지휘권을 가져오면 직접 행군지를 고를 수 있어요.','note'):
          tile('auto','flag','자동 지휘 맡기기','이 부대가 스스로 목적지를 정해요.')):''),
      (busy?command('play','시간 진행','play','gold'):a?.acting?command('auto','지휘권 가져오기','flag','gold'):
        command('destinations',queued?text(a.leader)+' 행군지 선택':'행군지 선택','route','gold'))+
        (queued&&!busy&&marching.length?command('play','현재 명령으로 진행','play'):'')+
        (busy?command('back','지도에서 대기','map'):''),close);
  }
  function destinations(tab=-1){
    if(!active())return recruitList();
    if(active().acting)return troops();
    const a=active(),m=map();
    const advice=fieldAdvice(m,a,routes());
    if(tab===-1||tab===4&&!advice.length)tab=advice.length?4:0;
    destTab=tab;
    const filters=[[0,'거리순'],[1,'적군'],[2,'아군'],[3,'그 외']];
    if(advice.length)filters.unshift([4,'추천']);
    const list=tab===4?[]:routes().filter(r=>!tab||(tab===1?r.hostile:tab===2?own(m.towns[r.region]):!r.hostile&&!own(m.towns[r.region])))
      .sort((a,b)=>a.arrival-b.arrival);
    modal('mapDestinations','행군지 선택',
      line(text(a.leader)+' · '+people(a.strength)+'　'+text(location(a))+(moving(a)?' 인근':' 출발'))+
      (a.strength<20?line('20명 미만이면 고을을 점령할 수 없어요. 아군 고을에서도 잔여 병력이 예비병으로 돌아갈 수 있어요.','tip danger'):'')+
      tabs('destinations',filters,tab)+
      (tab===4?advice.map(({route:r,goal,reason,glyph,key})=>{
        const t=m.towns[r.region];
        return tile('plan-'+t.id,glyph,goal+' · '+text(t.name),reason+
          (r.fatigue>=75?'<br>도착할 때 피로가 높아요.':''),eta(r.arrival),'suggested '+key);
      }).join('')+line('현재 군량으로 도착하고 도중에 적진을 지나지 않는 작전이에요. 눌러서 경로와 병력을 확인하세요.','note'):
      list.length?list.map(r=>{
        const t=m.towns[r.region],incoming=scout(m,t.id).inbound,extra=r.shortfall!=null?' · 군량 부족':r.firstEnemy>=0&&r.firstEnemy!==t.id?' · 적진 경유':'';
        return tile('plan-'+t.id,r.hostile?'swords':t.capital?'keep':'pin',title(t),
          allegiance(t)+' · '+terrainNames[t.terrain]+(r.hostile?' · 적군 '+people(r.defenders+r.levy):'')+(incoming?' · '+people(incoming)+' 접근':'')+extra,
          eta(r.arrival),t.id===place().id?'chosen':'');
      }).join(''):line('지금 갈 수 있는 고을이 없어요.','note')),
      command('back','지도에서 선택','map'),close);
  }
  function approach(t){
    const m=map(),list=approaching(m,t.id);
    if(!list.length)return '';
    const seen=scout(m,t.id);
    const forces=list.map(f=>bannerName(f,label)+' '+people(f.strength)+' · '+
      (f.arrival>m.tick?'약 '+eta(f.arrival)+' 뒤':'도착 시간 미상'));
    if(own(t)&&!seen.eligible)forces.push('이 병력만으로는 점령할 수 없어요.');
    return '<div class="incoming">'+icon('alert')+'<div><b>적군 '+people(seen.inbound)+' 접근 중</b>'+
      '<small>'+forces.join('<br>')+'</small></div></div>';
  }
  function strength(a,r,when){
    if(!r)return '';
    const {allies,friendly:reinforcing,incoming:enRoute,ours,theirs}=strengthAtArrival(map(),a,r,when);
    if(!r.hostile&&!theirs&&!reinforcing)return '';
    const share=Math.round(100*ours/Math.max(1,ours+theirs));
    const friendly=[r.support||reinforcing?'선택 '+people(a.strength):'선택한 군단',r.support?'주둔 '+people(r.support):'',
      ...allies.map(f=>text(f.leader)+' '+people(f.strength)+' ('+eta(f.arrival)+')')].filter(Boolean);
    const deployed=[r.defenders?'주둔 '+people(r.defenders):'',r.levy?'민병 '+people(r.levy):'',
      enRoute?'먼저 도착 '+people(enRoute):''].filter(Boolean);
    return (reinforcing||enRoute||r.support?head('도착 시점의 병력','교전은 부대별로 진행'):'')+
      '<div class="forecast"><b>'+(reinforcing?'예상 ':'')+'아군 '+people(ours)+'</b><b>'+(r.levy||enRoute?'예상 ':'')+'적군 '+people(theirs)+'</b>'+
      '<div class="ratio" aria-hidden="true"><i style="width:'+share+'%"></i></div>'+
      '<small>'+friendly.join('<br>')+'</small><small>'+(deployed.join('<br>')||'현재 주둔군 없음')+'</small></div>'+
      (reinforcing||enRoute?line('현지 병력의 합계예요. 먼저 싸운 부대는 병력이 줄어들 수 있어요.','note'):'');
  }
  function preview(ongoing=false,fromList=false,back=null){
    const a=active(),t=place(),r=route(),m=map();
    if(!a||a.acting)return troops();
    returnFromPlan=back||(fromList?()=>destinations(destTab):close);
    if(!r&&!ongoing)return townPanel(returnFromPlan);
    const when=ongoing?a.arrival:r.arrival, fatigue=ongoing?a.fatigueAtGoal:r.fatigue, shortage=ongoing?a.hungry:r.shortfall;
    const path=ongoing?[...(a.node<0&&a.edge>=0&&a.edge!==a.path[0]?[a.edge]:[]),...a.path]:r.path;
    const risk=r?.firstEnemy>=0&&r.firstEnemy!==t.id;
    const battle=r?.hostile||r?.defenders>0;
    const seen=scout(m,t.id),gate=seen.first,deadline=defenceWindow(m,t,seen);
    const support=own(t)&&(seen.defenders||seen.inbound||deadline!=null);
    const title=support?'지원':battle?'공격':'행군',next=nextForce(m,a);
    const margin=reliefMargin(when,deadline);
    const early=deadline!=null&&when>=deadline&&reinforcements(m,t.id).posted.find(v=>v.underway&&v.army!==a);
    const last=rivals(m).find(v=>v.gate===t.id);
    const notes=[
      last?'이 고을을 잃으면 '+label(last.id)+'의 정복 목표가 달성돼요.':null,
      early?text(early.army.leader)+' 부대가 먼저 방어해야 해요. 실패하면 '+margin+' 예상이에요.':
        margin&&when>=deadline?margin+' 예상 · 다른 군단이 먼저 막아야 해요.':
        gate!=null&&gate<when?'적군이 우리보다 먼저 도착할 수 있어요.':null,
      !ongoing&&m.towns[a.node]?.owner===m.side&&Math.min(m.towns[a.node].order,m.towns[a.node].targetOrder)<20&&
        a.strength>=20&&!m.armies.some(f=>f!==a&&f.node===a.node&&f.side===m.side&&f.strength>=20)?
        text(location(a))+'의 치안이 20 미만일 때 주둔군이 없으면 반란이 일어날 수 있어요.':null,
      !ongoing&&a.node>=0&&scout(m,a.node).inbound?text(location(a))+'에 적군이 다가오고 있어요. 수비할 병력을 확인하세요.':null,
      shortage!=null?eta(shortage)+' 뒤 군량이 부족해져요.':null,
      risk?text(m.towns[r.firstEnemy].name)+'에서 먼저 교전할 수 있어요.':null,
      fatigue>=75?'도착할 때 피로가 높아요. 근처에서 쉬어 가세요.':null,
      !own(t)&&!t.sea&&r&&!r.hostile&&t.owner>=0?'평화 또는 동맹 상태에서는 점령할 수 없어요.':null,
      r&&!own(t)&&r.hostile&&!r.canOccupy?'점령하려면 전투 뒤 병력이 20명 이상이어야 해요.':null
    ].filter(Boolean);
    const detail=[['목적지',allegiance(t)+' · '+terrainNames[t.terrain]+(t.walls?' · 성벽 '+t.walls:'')],
      ['군량',a.food+'일분 보유'+(!ongoing?(r.rationHours?' · '+r.rationHours+'시간분 필요':' · 추가 소모 없음'):'')]];
    if(r?.canOccupy)detail.push(['예상 점령 시간',r.captureHours+'시간 · 현 성벽 기준']);
    modal('mapPlan',text(t.name)+' '+(ongoing?'행군 중':title+' 계획'),
      '<div class="itinerary">'+portrait(a.portrait)+'<div><small>'+text(a.leader)+' · '+people(a.strength)+'</small>'+
      '<h2>'+text(location(a))+' '+icon('move')+' '+text(t.name)+'</h2></div></div>'+
      row(stat('도착까지',eta(when)),stat('사기',a.morale),stat('예상 피로',fatigue,fatigue>=75?'loss':''))+
      (margin&&when<deadline?line('예상 '+margin+' · 성벽 '+t.walls+'단계 기준',deadline-when<hourTicks?'tip':'tip bonus'):'')+
      strength(a,r,when)+approach(t)+compareButton()+
      (notes.length?line(notes.join('<br>'),'tip danger'):'')+
      (path.length>1?'<div class="path">'+path.map(i=>'<span class="'+(nation(m.towns[i]?.owner)?.relation===0?'loss':'')+'">'+
        text(m.towns[i]?.name)+'</span>').join(icon('right'))+'</div>':'')+
      details(detail)+line(battle?'현재 전황이에요. 이동 중에 지원군이 오거나 성벽이 높아질 수 있어요.':'이동 중 적의 위치와 지원군이 달라질 수 있어요.','note')+
      tile('info','keep',text(t.name)+' 살펴보기','태수와 주둔 부대, 건물 확인')+
      (ongoing?tile('destinations','route','행군지 변경','새 경로를 선택하세요.'):''),
      (ongoing?command('play','행군 계속','play','gold')+command('halt','다음 고을에서 정지','pause'):
        command('go',title+' 시작',title==='지원'?'shield':battle?'swords':'move','gold')+
        command('queue',next?'명령 후 '+text(next.leader)+' 지휘':'명령만 내리고 대기','flag')),returnFromPlan);
  }
  function domain(tab=0){
    homeTab=tab;
    const towns=holdings();
    if(!towns.length)return foothold();
    const order=[(a,b)=>b.income-a.income,(a,b)=>a.order-b.order,(a,b)=>b.recruits-a.recruits,(a,b)=>a.days-b.days][tab];
    const list=towns.filter(t=>tab!==3||t.project).sort(order);
    modal('mapDomain','내정',
      moneyButton()+head('내 고을 '+towns.length+'곳','군단 '+capacity())+
      tabs('domain',[[0,'수입'],[1,'낮은 치안'],[2,'예비병'],[3,'공사 중']],tab)+
      (list.length?list.map(t=>tile('town-'+t.id,t.capital?'crown':t.capturing>=0?'alert':'keep',title(t),
        t.project?text(t.project)+' 건설 · '+t.days+'일 남음':'수입 +'+t.income+'　치안 '+t.order+'　예비병 '+t.recruits,
        t.capturing>=0?'수비 필요':t.canRaise?'모집 가능':t.official?text(t.official):'태수 없음',place()===t?'chosen':'' )).join(''):
        line('지금 공사 중인 고을이 없어요.'))+
      recruitmentLink(),
      ok(),close);
  }
  function barrier(t){
    if(t.capturing>=0)return '적의 점령 시도를 막아야 해요.';
    if(mine().length>=map().limit)return capacityNote();
    if(!t.capital&&t.development<3)return '수도 외에는 개발도 3 이상이 필요해요.';
    const minimum=map().raiseMinimum??40;
    if(t.recruits<minimum)return '예비병이 '+(minimum-t.recruits)+'명 더 필요해요.'+(t.recruitment>0?' 하루 +'+t.recruitment+'명':'');
    if(t.price>map().silver)return '은화 '+(t.price-map().silver)+'이 더 필요해요.';
    return '적이 가까이 있어 지금은 모집할 수 없어요.';
  }
  function civic(){
    ask(c=>{
      const t=place(),l=c.local,m=map();
      if(!l)return reopenTown();
      const risk=Math.min(t.order,t.targetOrder)<l.risk;
      const taxTarget=Math.min(100,Math.max(0,l.total+c.taxOrder[0]-c.taxOrder[m.tax]));
      const sorted=l.parts.slice().sort((a,b)=>a.value-b.value);
      const rows=sorted.map(p=>[text(p.name),bill(p.value)]);
      const next=t.order+Math.sign(t.targetOrder-t.order)*(Math.abs(t.targetOrder-t.order)>20?2:1);
      const pace=l.needed&&l.rate?Math.max(1,Math.ceil((l.needed-l.growth)/l.rate)):0;
      const guide=l.protected?'주둔군이 치안 악화로 인한 반란과 이탈을 막고 있어요.':
        '치안 '+l.risk+' 미만이면 반란이 일어날 수 있어요. '+l.minimum+'명 이상인 군단 하나를 주둔시키면 예방할 수 있어요.';
      const growth=!l.needed?'최고 개발도':l.rate?'현재 속도로 약 '+pace+'일 남음':'개발 정체';
      modal('mapCivic',text(t.name)+' 치안과 성장',
        row(stat('현재 치안',t.order),stat('내일 예상',next,next<t.order?'loss':next>t.order?'gain':''),
          stat('목표 치안',t.targetOrder,t.targetOrder<l.risk?'loss':''))+
        (risk||l.protected?line(guide,'tip '+(l.protected?'bonus':'danger')):'')+
        (risk&&!l.protected&&mine().length?command('compare','주둔할 군단 찾기','shield','compare-armies'):'')+
        (risk||!t.official?tile('staff-2','people',t.official?'태수 교체 검토':'태수 임명',t.official?'현재 '+text(t.official)+' · 정무 비교':'높은 정무가 치안과 수입에 도움이 돼요.'):'')+
        (m.tax!==0&&taxTarget>t.targetOrder?tile('tax','coins','세율 조정 검토','낮은 세율에서 이곳의 목표 치안 '+taxTarget+' · 모든 고을에 적용'):'')+
        head('목표 치안의 원인','합계 '+l.total+(l.total!==t.targetOrder?' → '+t.targetOrder:''))+
        (l.recovery>0?line('점령 직후의 불만은 시간이 지나면서 줄어요.','note'):'')+details(rows)+
        noteGrowth(t,l,growth)+line('치안은 매일 목표에 1~2씩 가까워져요. 치안이 '+l.defect+' 이하면 옛 세력으로 돌아설 수도 있어요.','note'),
        command('info','고을로 돌아가기','left','gold'),reopenTown);
    });
  }
  function noteGrowth(t,l,growth){
    const rate=l.rate?'하루 +'+l.rate:'하루 0';
    return head('개발도 '+t.development,growth)+(!l.needed?'':details([['개발 진척',l.growth+' / '+l.needed],['현재 속도',rate]]));
  }
  function townPanel(back=close){
    returnFromTown=back;
    const t=place(),a=active(),m=map(),ours=own(t);
    const garrison=m.armies.filter(f=>f.node===t.id);
    const toward=!!route()&&a&&!a.acting;
    const sub=[t.owner>=0?label(t.owner):'',allegiance(t),terrainNames[t.terrain]].filter(Boolean).join(' · ');
    const progress=t.capturing>=0?Math.floor(100*t.capture/captureTime(t)):0;
    const pause=workHold(t);
    const timing=pause||(t.days===1?'내일 완공 예정':t.days+'일 남음 · 단축 또는 취소');
    const construction=t.project?tile('construction','keep',text(t.project)+' 공사 중',timing,t.hurry>0&&!pause?'단축 '+cost(t.hurry):'공사 관리') :
      tile('build','keep','건물 짓기',t.buildings.length?t.buildings.map(text).join(' · '):'공사비와 효과 비교',cost(m.silver));
    modal('mapTown',title(t),
      '<div class="mini-scene"><small>'+sub+'</small><h2>'+title(t)+'</h2></div>'+
      approach(t)+compareButton()+(t.capturing>=0?line(label(t.capturing)+' 점령 진행 중 · '+progress+'%','tip danger'):'')+
      row(stat('수입',signed(t.income)),stat('치안',t.order),stat('성벽',t.walls))+
      (ours?tile('civic','scales','목표 치안 '+t.targetOrder+' · 성장',
        t.order<20?'치안 불안 · 주둔군과 원인을 확인하세요.':t.targetOrder<20?'치안 악화 예상 · 원인과 대응 확인':'치안 변화와 다음 개발까지 남은 기간',
        t.order<t.targetOrder?'상승':t.order>t.targetOrder?'하락':'유지',Math.min(t.order,t.targetOrder)<20?'hostile':'mini'):'')+
      details([['개발도',t.development],['식량',t.food+' / '+t.capacity],['예비병',people(t.recruits)+' · 하루 '+signed(t.recruitment)]])+
      (ours?tile('staff-2','people','태수 · '+text(t.official||'없음'),t.official?'정무와 기여도 비교':'정무가 높은 인재를 찾아 임명하세요.')+construction+
        (t.canRaise?tile('raise','flag','부대 모집',(t.muster?people(t.muster)+' 동원 · ':'')+'군단 '+capacity(),cost(t.price)):line('모집 불가 · '+barrier(t),'note')):
        (t.official?line('태수 · '+text(t.official)):'')+(t.buildings.length?line(t.buildings.map(text).join(' · '),'note'):''))+
      (garrison.length?head('주둔 부대',garrison.length+'개')+garrison.map(f=>{
        const caption=text(f.leader)+' · '+people(f.strength);
        return f.side===m.side&&!f.militia?tile('unit-'+f.id,portrait(f.portrait),caption,'사기 '+f.morale+'　피로 '+f.fatigue,a===f?'선택됨':'지휘'):
          '<div class="rowline">'+portrait(f.portrait)+'<b>'+caption+'</b><small>'+bannerName(f,label)+'</small></div>';
      }).join(''):''),
      toward?command('preview',own(t)&&(scout(m,t.id).inbound||route().defenders)?'지원 계획':route().hostile?'공격 계획':'행군 계획','route','gold'):ok(),
      back);
  }
  function workHold(t){
    if(t.capturing>=0)return '점령 시도로 공사 중단';
    if(t.work?.raided)return '약탈로 공사 중단';
    if(t.work?.hold>0)return '공사 보류 · 최대 '+t.work.hold+'일';
    return '';
  }
  function construction(){
    const t=place(),m=map();
    if(!t.project||!t.work)return reopenTown();
    const pause=workHold(t);
    modal('construction',text(t.project)+' 건설',
      details([['고을',text(t.name)],['남은 공사 기간',t.days+'일'],['지금까지 낸 비용',cost(t.work.paid)],['보유 은화',money(m.silver)]])+
      (pause?line(pause+' · 공사가 재개돼야 완공할 수 있어요.','tip danger'):'')+
      (t.hurry>0&&t.capturing<0?tile('reviewHurry','clock',pause?'남은 공사를 하루로 단축':'내일 완공',
        m.silver<t.hurry?cost(t.hurry-m.silver)+' 부족':'공사 기간 '+(t.days-1)+'일 단축',cost(t.hurry),'',block(m.silver>=t.hurry)):
        pause?'':line(t.days===1?'내일 완공 예정이에요.':'지금은 기간을 단축할 수 없어요.'))+
      tile('askCancel','restart','공사 취소','단축 비용을 포함해 절반을 돌려받아요.',cost(t.work.refund)+' 환급','caution'),
      command('info','고을로 돌아가기','left'),reopenTown);
  }
  function reviewHurry(){
    const t=place(),m=map();
    if(!t.project||!t.work||t.days<2||t.hurry<=0||t.capturing>=0)return reopenTown();
    modal('reviewHurry','공사를 앞당길까요?',
      head(title(t),'보유 '+cost(m.silver))+
      details([['건물',text(t.project)],['완공까지',t.days+'일 → 1일'],['추가 비용',cost(t.hurry)],
        ['지출 후 국고',cost(m.silver-t.hurry)],['단축 후 취소 시 환급액',cost(Math.floor((t.work.paid+t.hurry)/2))]])+
      line(workHold(t)?'공사가 재개되면 하루 뒤 완공돼요.':'점령 시도나 약탈이 없으면 내일 완공돼요.','note'),
      command('hurry',cost(t.hurry)+'로 '+(t.days-1)+'일 단축','clock','gold',block(m.silver>=t.hurry&&t.capturing<0))+
      command('construction','돌아가기','left'),construction);
  }
  function cancelBuild(){
    const t=place(),m=map();
    if(!t.project||!t.work)return reopenTown();
    const {paid,refund}=t.work;
    modal('cancelBuild','공사를 취소할까요?',
      details([['고을',text(t.name)],['건물',text(t.project)],['남은 공사 기간',t.days+'일'],
        ['이미 낸 비용',cost(paid)],['돌려받지 못하는 금액',cost(paid-refund)],['환급액',cost(refund)],['취소 후 국고',cost(m.silver+refund)]])+
      line('지금까지의 공사 진도가 모두 사라져요.','tip danger'),
      command('cancelBuild','공사 취소','restart','soft caution')+command('construction','계속 건설','keep','gold'),construction);
  }
  async function builds(){
    const t=place(),m=map();
    try{
      const response=await request('buildings',{town:t.id});
      if(!visible()||$('modal').hidden||$('modal').dataset.page!=='mapTown'||place()!==t)return;
      projects=response.projects.sort((a,b)=>Number(b.available)-Number(a.available)||a.price-b.price);
      const caption=projects.length?'건물을 선택해 공사비와 효과를 확인하세요.':'지금은 지을 수 있는 건물이 없어요.';
      modal('mapBuild',text(t.name)+' 건설',head('보유 은화 '+money(m.silver))+
        line(caption,'note')+projects.map(p=>tile('project-'+p.id,'keep',text(p.name),
          p.days+'일 · 유지비 '+p.upkeep+' / 일'+(p.available?'':' · 자금 부족')+
          (p.effects?'<br>'+text(p.effects):''),cost(p.price))).join(''),command('info','고을로 돌아가기','left'),reopenTown);
    }catch(err){ui.fault(err)}
  }
  function project(id){
    const p=projects.find(p=>p.id===id);if(!p)return;
    selected=id;
    modal('buildConfirm',text(p.name),line(text(p.detail))+(p.effects?line(text(p.effects),'tip bonus'):'')+
      details([['고을',text(place().name)],['공사 기간',p.days+'일'],['유지비','하루 '+cost(p.upkeep)],
        ['공사비',cost(p.price)],['잔액',bill(map().silver-p.price)]]),
      command('construct',p.available?cost(p.price)+'로 착공':'은화 부족','keep','gold',block(p.available)),
      ()=>buildList());
  }
  function buildList(){
    reopenTown();builds();
  }
  function act(key,n,k){
    const targetTown=place().id;
    const buildFeedback={after:reopenTown,place:true,glyph:'keep'};
    const actions={
      brief,threat:()=>threat(n,true),lastGate:()=>{target(n,false,true);compare(()=>ui.desk(4))},
      compare:()=>{
        const page=$('modal').dataset.page;
        const back=returnFromTown;
        compare(page==='mapCivic'?civic:page==='mapTown'?()=>townPanel(back):restorePlan(returnFromPlan));
      },
      local:()=>{if(ui.lead(n))destinations()},
      lead:()=>{
        if(!ui.lead(n))return compare(returnFromCompare);
        const back=returnFromCompare;
        preview(moving(active())&&goal(active())===targetTown,false,()=>compare(back));
      },
      assign:()=>{
        if(!ui.lead(n))return brief();
        target(k,false,true);
        preview(moving(active())&&goal(active())===k,false,brief);
      },
      troops,domain:()=>domain(Number.isInteger(n)?n:0),destinations:()=>destinations(Number.isInteger(n)?n:-1),
      town:()=>{
        const page=$('modal').dataset.page;
        target(n,false,true);
        townPanel(page==='mapDomain'?()=>domain(homeTab):page==='mapBrief'?brief:close);
      },
      musterHere:()=>{
        const back=returnFromCompare;
        levy(targetTown,()=>compare(back));
      },
      civic,info:showInfo,build:builds,project:()=>project(n),construct:()=>order('build',targetTown,selected,buildFeedback),
      construction,reviewHurry,hurry:()=>order('hurry',targetTown,0,buildFeedback),askCancel:cancelBuild,cancelBuild:()=>order('cancel',targetTown,0,buildFeedback),
      foothold,recruitList,levy:()=>levy(n),raise:()=>levy(targetTown,reopenTown),raiseAt:()=>raiseAt(n),
      checkTown:()=>{target(n,false,true);townPanel(recruitList)},
      tax:()=>Number.isInteger(n)?n===map().tax?funds():order('tax',n,0,{glyph:'coins',after:funds}):funds(),
      plan:()=>{target(n,false,true);preview(false,true)},
      preview:()=>{
        const back=returnFromTown;
        preview(moving(active())&&goal(active())===targetTown,false,()=>townPanel(back));
      },
      go:()=>order('go',active().id,targetTown,{place:true,glyph:'move'}),
      queue:()=>order('go',active().id,targetTown,{wait:true,place:true,glyph:'move'})
    };
    if(!Object.hasOwn(actions,key))return false;
    actions[key]();return true;
  }
  return {act,brief,threat,domain,funds,troops,destinations,townPanel,preview,foothold,recruitList,recruitmentLink};
}
