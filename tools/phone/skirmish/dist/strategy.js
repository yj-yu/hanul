import {esc as text,money,signed,command,portrait,tile,tabs,combat} from './marshal.js';
import {icon} from './icons.js';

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
  const rally=nearby.find(r=>friendly(r)&&m.towns[r.region].capturing>=0);
  const assault=nearby.find(r=>r.hostile&&r.canOccupy&&r.fatigue<75&&a.strength+r.support>troops(r));
  const empty=nearby.find(r=>m.towns[r.region].owner<0&&r.canOccupy&&!troops(r)&&r.fatigue<75);
  const front=nearby.find(r=>friendly(r)&&!r.defenders&&m.towns[r.region].capturing<0&&
    m.towns[r.region].links.some(id=>m.nations[m.towns[id]?.owner]?.relation===0));
  const picks=[];
  if(rally)picks.push({route:rally,key:'rally',glyph:'shield',goal:'수비 지원',reason:'적군이 점령 중인 아군 고을'});
  if(assault)picks.push({route:assault,key:'attack',glyph:'swords',goal:'공격',reason:'아군 '+money(a.strength+assault.support)+'명 · 예상 적군 '+money(troops(assault))+'명'});
  if(empty)picks.push({route:empty,key:'claim',glyph:'flag',goal:'영토 확장',reason:'지금 주둔군이 없는 중립 고을'});
  if(front)picks.push({route:front,key:'guard',glyph:'keep',goal:'전선 방어',reason:'적진과 맞닿은 아군 고을'});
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
  function troops(){
    const a=active(),list=mine();
    if(!list.length)return recruitList();
    modal('mapForces','군단 지휘',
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
      a?.acting?command('auto','지휘권 가져오기','flag','gold'):command('destinations','행군지 선택','route','gold'),close);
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
      tabs('destinations',filters,tab)+
      (tab===4?advice.map(({route:r,goal,reason,glyph,key})=>{
        const t=m.towns[r.region];
        return tile('plan-'+t.id,glyph,goal+' · '+text(t.name),reason+
          (r.fatigue>=75?'<br>도착할 때 피로가 높아요.':''),eta(r.arrival),'suggested '+key);
      }).join('')+line('현재 군량으로 도착하고 도중에 적진을 지나지 않는 작전이에요. 눌러서 경로와 병력을 확인하세요.','note'):
      list.length?list.map(r=>{
        const t=m.towns[r.region],extra=r.shortfall!=null?' · 군량 부족':r.firstEnemy>=0&&r.firstEnemy!==t.id?' · 적진 경유':'';
        return tile('plan-'+t.id,r.hostile?'swords':t.capital?'keep':'pin',title(t),
          allegiance(t)+' · '+terrainNames[t.terrain]+(r.hostile?' · '+people(r.defenders+r.levy):'')+extra,
          eta(r.arrival),t.id===place().id?'chosen':'');
      }).join(''):line('지금 갈 수 있는 고을이 없어요.','note')),
      command('back','지도에서 선택','map'),close);
  }
  function strength(a,r){
    if(!r||!r.hostile&&!r.defenders)return '';
    const ours=a.strength+r.support,theirs=r.defenders+r.levy;
    const share=Math.round(100*ours/Math.max(1,ours+theirs));
    const friendly=r.support?people(a.strength)+' + 지원 '+people(r.support):'선택한 군단';
    const enemy=r.levy?'민병 '+people(r.levy)+' 소집 예상':r.defenders?'현재 주둔군':'현재 주둔군 없음';
    return '<div class="forecast"><b>아군 '+people(ours)+'</b><b>적군 '+people(theirs)+'</b>'+
      '<div class="ratio" aria-hidden="true"><i style="width:'+share+'%"></i></div>'+
      '<small>'+friendly+'</small><small>'+enemy+'</small></div>';
  }
  function preview(ongoing=false,fromList=false){
    const a=active(),t=place(),r=route(),m=map();
    if(!a||a.acting)return troops();
    if(!r&&!ongoing)return townPanel();
    const when=ongoing?a.arrival:r.arrival, fatigue=ongoing?a.fatigueAtGoal:r.fatigue, shortage=ongoing?a.hungry:r.shortfall;
    const path=ongoing?[...(a.node<0&&a.edge>=0&&a.edge!==a.path[0]?[a.edge]:[]),...a.path]:r.path;
    const risk=r?.firstEnemy>=0&&r.firstEnemy!==t.id;
    const battle=r?.hostile||r?.defenders>0;
    const title=battle?'공격':'행군';
    const notes=[
      shortage!=null?eta(shortage)+' 뒤 군량이 부족해져요.':null,
      risk?text(m.towns[r.firstEnemy].name)+'에서 먼저 교전할 수 있어요.':null,
      fatigue>=75?'도착할 때 피로가 높아요. 근처에서 쉬어 가세요.':null,
      !own(t)&&!t.sea&&r&&!r.hostile&&t.owner>=0?'평화 또는 동맹 상태에서는 점령할 수 없어요.':null,
      r&&r.hostile&&!r.canOccupy?'점령하려면 전투 뒤 병력이 20명 이상이어야 해요.':null
    ].filter(Boolean);
    const detail=[['목적지',allegiance(t)+' · '+terrainNames[t.terrain]+(t.walls?' · 성벽 '+t.walls:'')],
      ['군량',a.food+'일분 보유'+(!ongoing?' · '+r.rationHours+'시간분 필요':'')]];
    if(!battle&&r?.support)detail.push(['아군 주둔',people(r.support)]);
    if(r?.canOccupy)detail.push(['점령 소요',r.captureHours+'시간']);
    modal('mapPlan',text(t.name)+' '+(ongoing?'행군 중':title+' 계획'),
      '<div class="itinerary">'+portrait(a.portrait)+'<div><small>'+text(a.leader)+' · '+people(a.strength)+'</small>'+
      '<h2>'+text(location(a))+' '+icon('move')+' '+text(t.name)+'</h2></div></div>'+
      row(stat('도착까지',eta(when)),stat('사기',a.morale),stat('예상 피로',fatigue,fatigue>=75?'loss':''))+
      strength(a,r)+
      (notes.length?line(notes.join('<br>'),'tip danger'):'')+
      (path.length>1?'<div class="path">'+path.map(i=>'<span class="'+(nation(m.towns[i]?.owner)?.relation===0?'loss':'')+'">'+
        text(m.towns[i]?.name)+'</span>').join(icon('right'))+'</div>':'')+
      details(detail)+line(battle?'병력만 비교한 값이에요. 장수와 사기, 지원군에 따라 승패가 달라져요.':'이동 중 적의 위치와 지원군이 달라질 수 있어요.','note')+
      tile('info','keep',text(t.name)+' 살펴보기','태수와 주둔 부대, 건물 확인')+
      (ongoing?tile('destinations','route','행군지 변경','새 경로를 선택하세요.'):''),
      (ongoing?command('play','행군 계속','play','gold')+command('halt','다음 고을에서 정지','pause'):
        command('go',title+' 시작',battle?'swords':'move','gold')+
        command('queue','명령만 내리고 다음 부대 선택','flag')),fromList?()=>destinations(destTab):close);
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
  function townPanel(back){
    const t=place(),a=active(),m=map(),ours=own(t);
    const garrison=m.armies.filter(f=>f.node===t.id);
    const toward=!!route()&&a&&!a.acting;
    const sub=[t.owner>=0?label(t.owner):'',allegiance(t),terrainNames[t.terrain]].filter(Boolean).join(' · ');
    const progress=t.capturing>=0?Math.floor(100*t.capture/(600*Math.max(1,t.walls))):0;
    const construction=t.project?tile('construction','keep',text(t.project)+' 공사 중',t.days+'일 남음 · 단축 또는 취소',t.hurry>0?cost(t.hurry):'') :
      tile('build','keep','건물 짓기',t.buildings.length?t.buildings.map(text).join(' · '):'공사비와 효과 비교',cost(m.silver));
    modal('mapTown',title(t),
      '<div class="mini-scene"><small>'+sub+'</small><h2>'+title(t)+'</h2></div>'+
      (t.capturing>=0?line(label(t.capturing)+' 점령 진행 중 · '+progress+'%','tip danger'):'')+
      row(stat('수입',signed(t.income)),stat('치안',t.order+' → '+t.targetOrder),stat('성벽',t.walls))+
      details([['개발도',t.development],['식량',t.food+' / '+t.capacity],['예비병',people(t.recruits)+' · 하루 '+signed(t.recruitment)]])+
      (ours?tile('staff-2','people','태수 · '+text(t.official||'없음'),'정무가 높은 인재를 찾아 임명하세요.')+construction+
        (t.canRaise?tile('raise','flag','부대 모집',(t.muster?people(t.muster)+' 동원 · ':'')+'군단 '+capacity(),cost(t.price)):line('모집 불가 · '+barrier(t),'note')):
        (t.official?line('태수 · '+text(t.official)):'')+(t.buildings.length?line(t.buildings.map(text).join(' · '),'note'):''))+
      (garrison.length?head('주둔 부대',garrison.length+'개')+garrison.map(f=>{
        const caption=text(f.leader)+' · '+people(f.strength);
        return f.side===m.side&&!f.militia?tile('unit-'+f.id,portrait(f.portrait),caption,'사기 '+f.morale+'　피로 '+f.fatigue,a===f?'선택됨':'지휘'):
          '<div class="rowline">'+portrait(f.portrait)+'<b>'+caption+'</b><small>'+label(f.side)+'</small></div>';
      }).join(''):''),
      toward?command('preview',route().hostile?'공격 계획':'행군 계획','route','gold'):ok(),
      back||(ours?()=>domain(homeTab):close));
  }
  function construction(){
    const t=place(),m=map();
    if(!t.project)return townPanel();
    modal('construction',text(t.project)+' 건설',
      details([['고을',text(t.name)],['남은 기간',t.days+'일'],['보유 은화',money(m.silver)]])+
      (t.hurry>0?tile('hurry','clock','내일 완공','공사 기간 '+(t.days-1)+'일 단축',cost(t.hurry),'',block(m.silver>=t.hurry&&t.capturing<0)):
        line(t.days===1?'내일 완공 예정이에요.':'지금은 기간을 단축할 수 없어요.'))+
      tile('askCancel','restart','공사 취소','지금까지 낸 공사비의 절반을 돌려받아요.','','caution'),
      command('info','고을로 돌아가기','left'),townPanel);
  }
  function cancelBuild(){
    modal('cancelBuild','공사를 중단할까요?',
      line(text(place().project)+' 건설이 중단돼요. 낸 공사비의 절반만 돌려받아요.'),
      command('cancelBuild','공사 중단','restart','soft caution')+command('construction','계속 건설','keep','gold'),construction);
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
          (p.effects?'<br>'+text(p.effects):''),cost(p.price))).join(''),command('info','고을로 돌아가기','left'),townPanel);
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
    townPanel();builds();
  }
  function act(key,n){
    const targetTown=place().id;
    const buildFeedback={after:townPanel,place:true,glyph:'keep'};
    const actions={
      troops,domain:()=>domain(Number.isInteger(n)?n:0),destinations:()=>destinations(Number.isInteger(n)?n:-1),
      info:townPanel,build:builds,project:()=>project(n),construct:()=>order('build',targetTown,selected,buildFeedback),
      construction,hurry:()=>order('hurry',targetTown,0,buildFeedback),askCancel:cancelBuild,cancelBuild:()=>order('cancel',targetTown,0,buildFeedback),
      foothold,recruitList,levy:()=>levy(n),raise:()=>levy(targetTown,townPanel),raiseAt:()=>raiseAt(n),
      checkTown:()=>{target(n,false,true);townPanel(recruitList)},
      tax:()=>Number.isInteger(n)?n===map().tax?funds():order('tax',n,0,{glyph:'coins',after:funds}):funds(),
      plan:()=>{target(n,false,true);preview(false,true)},preview:()=>preview(moving(active())&&goal(active())===targetTown),
      go:()=>order('go',active().id,targetTown,{place:true,glyph:'move'}),
      queue:()=>order('go',active().id,targetTown,{wait:true,place:true,glyph:'move'})
    };
    if(!Object.hasOwn(actions,key))return false;
    actions[key]();return true;
  }
  return {act,domain,funds,troops,destinations,townPanel,preview,foothold,recruitList,recruitmentLink};
}
