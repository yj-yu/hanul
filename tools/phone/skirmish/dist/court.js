import {esc,money,signed,stats,traits,styles,specialty,portrait,command,tile,tabs,bars,combat} from './marshal.js';
import {icon} from './icons.js';

const posts=['재야','자녀','궁정','지휘관','태수','군주','포로','용병장','두목','동료'];
const standing=['전쟁','평화','동맹'];
const envoys=['선전포고','강화 제안','방어 동맹','동맹 파기','선물','포로 송환','배상금 요구','영토 요구'];
const schools=['국정','경제','군사','학문'];
const factors=['은화','치안','전국 치안','개발','학문','예비병','식량','명성','전쟁 피로','권위','신앙'];
const pages=['안건','연구','칙령','일지','승리'];
const hold=x=>x?'':'disabled';
const tag=(s,cls='')=>'<span class="'+cls+'">'+s+'</span>';
const code=(s,cls='')=>'<p class="tip '+cls+'">'+s+'</p>';
const note=s=>'<p class="note">'+s+'</p>';
const header=(s,hint='')=>'<div class="lower-head"><h3>'+s+'</h3><small>'+hint+'</small></div>';
const title=(name,detail,subtitle,pic='')=>'<div class="itinerary">'+pic+'<div><small>'+detail+'</small><h2>'+name+'</h2>'+
  (subtitle?'<p>'+subtitle+'</p>':'')+'</div></div>';
const progress=(name,points,limit,hint)=>'<div class="progressline"><b>'+name+'</b><strong>'+points+' / '+limit+
  '</strong><div><i style="width:'+Math.min(100,Math.max(0,points)*100/Math.max(1,limit))+'%"></i></div><small>'+hint+'</small></div>';

export function createCouncil(ui){
  const {$,modal,close,map,active,place,force,nation,ask,journal,landCount,order,ok,details,location,label,people}=ui;
  let data,filter=0,personId=-1,sortBy=-1,page=0,branch=-1,selected=-1,diplomat=-1;
  const person=id=>data.people.find(p=>p.id===id);
  const timeLeft=due=>Math.max(0,due-map().date)+'일 남음';
  const town=i=>esc(map().towns[i]?.name||'이동 중');
  const mine=()=>map().side;
  const hasTown=()=>place().owner===mine();
  function open(render){
    ask(c=>{data=c;render()});
  }
  function staff(tab=0){
    filter=tab;sortBy=-1;
    open(roster);
  }
  function post(p){
    if(p.follows>=0)return '부관 · '+esc(force(p.follows)?.leader||'');
    if(p.army>=0)return '지휘관 · '+esc(location(force(p.army)||{}));
    if(p.governor>=0)return town(p.governor)+' 태수';
    return posts[p.post]+' · '+town(p.here);
  }
  const power=(p,s)=>stats[s]+' '+p.stats[s];
  function roster(){
    const a=active(),t=place();
    const current=filter===1?a?.commander:filter===2?t.governor:-1;
    const lead=person(current);
    const list=data.people.filter(p=>filter===0?p.post!==0:filter===1?p.general||p.joins||p.follows>=0&&p.follows===a?.id:
      filter===2?p.manage:p.post===0);
    const score=p=>sortBy>=0?p.stats[sortBy]:filter===1?p.trust:filter===2?p.stats[3]:filter===3?p.chance:Math.max(...p.stats);
    list.sort((a,b)=>score(b)-score(a)||a.id-b.id);
    const profile=p=>tile('person-'+p.id,portrait(p.face),esc(p.name),post(p)+'<br>'+traits[p.first]+' · '+traits[p.second],
      p.id===current?'현직':sortBy>=0?power(p,sortBy):filter===3?(p.wait?p.wait+'일 뒤':p.chance+'%'):filter===1?
        (p.follows>=0?'부관':'적성 '+p.trust):power(p,filter===2?3:specialty(p)),p.id===current?'chosen':'');
    const who=filter===1?(a?'군단 · '+esc(a.leader):'지휘할 군단 없음'):filter===2?town(t.id)+' 태수':filter===3?'주변 재야 인재':'우리 장수';
    let intro='';
    if(filter===1)intro=a?tile('troops','flag',textArmy(a),'다른 부대로 전환','부관 '+data.people.filter(p=>p.follows===a.id).length+' / 3')+
      note('지휘 적성은 능력치에 전공, 현지 경험, 동료 관계와 신뢰를 더한 값이에요.') :
      ui.recruitmentLink();
    if(filter===2)intro=!landCount(map())?ui.recruitmentLink():tile('domain','keep',town(t.id),hasTown()?'태수를 임명할 고을 변경':'내 고을을 먼저 선택하세요.',hasTown()?'치안 '+t.order:'');
    if(filter===3)intro=code('국고 '+money(map().silver)+' · 등용을 거절한 인재에게는 나중에 다시 제안할 수 있어요.');
    modal('mapStaff','장수',
      tabs('roster',[[0,'장수록'],[1,'군단 배치'],[2,'태수'],[3,'등용']],filter)+intro+
      (lead?profile(lead):'')+header(who,list.length+'명')+
      tabs('sort',[[5,filter===1?'적성':filter===3?'확률':'추천'],...stats.map((s,i)=>[i,s])],sortBy<0?5:sortBy)+
      (list.length?list.map(profile).join(''):code(filter===1?'주둔지에서 임명할 수 있어요.':filter===2?'이곳에 임명할 인재가 없어요.':'내 땅과 부대가 닿은 곳에 재야 인재가 없어요.')),
      ok(),close);
  }
  const textArmy=a=>esc(a.leader)+' · '+people(a.strength);
  function officer(id){
    personId=id;
    const p=person(id),a=active(),t=place(),free=p.post===0;
    if(!p)return roster();
    const prev=a&&[a.hp,a.attack,a.defense];
    const actions=[];
    if(free){
      const enough=!p.wait&&p.price<=map().silver;
      actions.push(tile('hire','coins','등용 제안',p.wait?p.wait+'일 뒤 다시 제안할 수 있어요.':'성공 확률 '+p.chance+'% · 보유 은화 '+money(map().silver),
        '은화 '+p.price,'',hold(enough)));
    }else{
      if(p.general)actions.push(tile('appoint-0','flag','지휘관으로 임명',textArmy(a)+' 부대에 배치','적성 '+p.trust));
      if(p.joins)actions.push(tile('appoint-1','shield','부관으로 배치',textArmy(a)+' 부대 지원'));
      if(p.follows>=0)actions.push(tile('appoint-2','left','부관 해임',esc(force(p.follows)?.leader)+' 부대에서 궁정으로'));
      if(p.manage)actions.push(tile('appoint-3','keep',town(t.id)+' 태수로 임명','현재 태수 · '+esc(t.official||'없음'),power(p,3)));
      if(p.army>=0)actions.push(tile('unit-'+p.army,'map','이 부대 선택','지도로 돌아가 직접 지휘'));
      if(p.governor>=0)actions.push(tile('town-'+p.governor,'keep',town(p.governor)+' 살펴보기','현재 통치하는 고을'));
    }
    if(filter===2)actions.reverse();
    modal('officer',esc(p.name),
      '<div class="commanderScene">'+portrait(p.face)+'<div><small>'+post(p)+'</small><h2>'+esc(p.name)+'</h2>'+
      '<div class="tags">'+tag(p.age+'세')+tag(traits[p.first])+tag(traits[p.second])+'</div></div></div>'+
      header(styles[specialty(p)],free?'재야 인재':'충성 '+p.loyalty+'　스트레스 '+p.stress)+bars(p.stats)+
      (p.combat?header('현재 부대에서의 전투력',p.army===a?.id?'현 지휘관':esc(a?.leader)+' 대비')+
        combat(p.combat,p.army===a?.id?null:prev):'')+
      (free?'':note('계급 '+p.rank+'　전투 '+p.battles+'회　승리 '+p.won+'회'))+
      (actions.join('')||code('지금은 이 장수에게 새 임무를 맡길 수 없어요.')),
      command('roster-'+filter,'장수 목록','left'),roster);
  }
  function appoint(i){
    const p=person(personId),a=active(),t=place();
    const kind=['lead','enlist','dismiss','govern'][i];
    const warnings=[];
    if(i===0)warnings.push(esc(a.leader)+'에게서 지휘권을 넘겨받아요.');
    if(i===3&&t.official)warnings.push(esc(t.official)+' 대신 '+town(t.id)+'을 다스려요.');
    if(p.governor>=0)warnings.push(town(p.governor)+'의 태수 자리는 비게 돼요.');
    const label=['지휘관 임명','부관 배치','부관 해임','태수 임명'][i];
    modal('appoint',label,title(esc(p.name),post(p),i===3?town(t.id):esc((i===2?force(p.follows):a)?.leader)+' 부대',portrait(p.face))+
      (i===0?combat(p.combat,[a.hp,a.attack,a.defense]):'')+(warnings.length?code(warnings.join('<br>')):''),
      command('job-'+i,label,'check','gold')+command('person-'+p.id,'돌아가기','left'),()=>officer(p.id));
  }
  function job(i){
    const p=person(personId),target=i===3?place().id:i===2?p.follows:active().id;
    order(['lead','enlist','dismiss','govern'][i],target,p.id,{glyph:'people',place:i===3,after:()=>open(roster)});
  }
function desk(index){
    page=index??(map().affairs.length?0:!map().study?1:0);
    branch=-1;open(cabinet);
  }
  function cabinet(){
    const m=map();
    const body=[agenda,research,decrees,chronicle,victory][page]();
    modal('mapCabinet','조정',tabs('desk',pages.map((s,i)=>[i,s+(i===0&&m.affairs.length?' '+m.affairs.length:'')]),page)+body,ok(),close);
  }
  function agenda(){
    const m=map(),incoming=data.offers.filter(o=>o.to===mine());
    return header('결정할 안건',data.matters.length+'건')+
      data.matters.map(x=>tile('matter-'+x.id,'scroll',esc(x.name),town(x.region),timeLeft(x.due))).join('')+
      (incoming.length?tile('parley','treaties','외교 서신','답신을 기다리고 있어요.',incoming.length+'건'):'')+
      (!incoming.length&&!data.matters.length?code('지금 처리할 안건이 없어요. 새 안건이 들어오면 시간 진행이 멈춰요.'):'')+
      header('국정 요약',m.date+1+'일째')+
      tile('desk-1','book',m.study?esc(m.study)+' 연구 중':'연구할 기술 선택',
        '학문 '+m.ledger.learning+' · 하루 +'+m.ledger.rate,'완료 '+m.learned)+
      tile('desk-2','scales','시행 중인 칙령',data.laws.filter(l=>l.active).map(l=>esc(l.name)).join(' · ')||'효과와 유지비 확인',m.ledger.laws+' / '+m.ledger.slots)+
      tile('desk-4','crown','승리 조건','영토 · 번영 · 천추',landCount(m)+' / '+m.goal)+
      tile('desk-3','scroll','전쟁 일지',esc(journal()[0]?.note||'최근 전투와 명령'));
  }
  function matter(id){
    const x=data.matters.find(x=>x.id===id);if(!x)return cabinet();
    const choices=x.choices.map((c,i)=>{
      const effects=c.impact.map((v,j)=>v?factors[j]+' '+signed(v):'').filter(Boolean);
      if(c.rebels)effects.push('반란 발생');
      if(c.chance<100)effects.push('효과 확률 '+c.chance+'%');
      return tile('answer-'+id+'-'+i,'scroll',esc(c.name),
        [esc(c.detail),effects.join(' · ')].filter(Boolean).join('<br>'),c.allowed?'':'은화 부족','',hold(c.allowed));
    });
    modal('mapMatter',esc(x.name),header(town(x.region),timeLeft(x.due))+
      '<p>'+esc(x.detail)+'</p>'+choices.join('')+
      note('기한이 지나면 첫 번째 선택이 적용돼요. 선택하면 바로 결정돼요.'),command('desk-0','나중에 결정','clock'),cabinet);
  }
  const researchDays=x=>{
    const l=map().ledger;
    return l.rate?Math.max(1,Math.ceil((x.cost-l.learning)/l.rate))+'일':'학문 필요';
  };
  function research(){
    const m=map(),l=m.ledger;
    const list=data.study.filter(x=>branch<0||x.branch===branch)
      .sort((a,b)=>Number(b.current)-Number(a.current)||Number(b.allowed)-Number(a.allowed)||Number(a.known)-Number(b.known)||a.level-b.level||a.cost-b.cost);
    const now=data.study.find(x=>x.current);
    return (now?progress(esc(m.study),l.learning,l.cost,'하루 +'+l.rate+' · 완료까지 약 '+researchDays(now)):
      code('보유 학문 '+l.learning+' · 매일 +'+l.rate+'　연구할 기술을 선택하세요.'))+
      tabs('branch',[[4,'전체'],...schools.map((s,i)=>[i,s])],branch<0?4:branch)+
      list.map(x=>tile('research-'+x.id,x.known?'check':'book',esc(x.name),
        schools[x.branch]+' '+x.level+'단계 · '+(x.needs.length?esc(x.needs.join(', '))+' 필요':esc(x.effects||x.detail)),
        x.current?'진행 중':x.known?'완료':x.allowed?researchDays(x):'미해금',x.current?'chosen':x.known?'muted':'')).join('');
  }
  function researchDetail(id){
    const x=data.study.find(s=>s.id===id);
    if(!x)return;
    const m=map();
    const enabled=x.allowed&&!x.current&&!x.known;
    const desc=x.current?'진행 중':x.known?'연구 완료':enabled?(m.study?'연구 변경':'연구 시작'):'선행 연구 필요';
    modal('research',esc(x.name),
      header(schools[x.branch]+' '+x.level+'단계',x.known?'완료':'약 '+researchDays(x))+
      '<p>'+esc(x.detail)+'</p>'+(x.effects?code(esc(x.effects),'bonus'):'')+
      (x.known?'':progress('학문',m.ledger.learning,x.cost,'하루 +'+m.ledger.rate))+
      (x.needs.length?header('선행 기술')+x.needs.map(name=>{
        const t=data.study.find(d=>d.name===name);
        return t?tile('research-'+t.id,'book',esc(t.name),'선행 기술 살펴보기'):note(esc(name));
      }).join(''):'')+(enabled&&m.study?note(esc(m.study)+' 연구를 멈추고 바꿔요. 쌓아 둔 학문은 유지돼요.'):''),
      command('study-'+id,desc,'book','gold',hold(enabled)),cabinet);
  }
  function restriction(law){
    if(law.active||law.allowed)return '';
    if(law.requires)return esc(law.requires)+' 연구 필요';
    if(law.wait)return law.wait+'일 뒤 다시 시행 가능';
    if(map().ledger.laws>=map().ledger.slots)return '다른 칙령을 철회해야 해요.';
    return '은화 '+law.daily*10+' 이상 필요';
  }
  function decrees(){
    const l=map().ledger;
    const list=[...data.laws].sort((a,b)=>Number(b.active)-Number(a.active)||Number(b.allowed)-Number(a.allowed)||a.daily-b.daily);
    return header('칙령 '+l.laws+' / '+l.slots,'보유 은화 '+money(map().silver))+
      list.map(x=>tile('law-'+x.id,x.active?'check':'scales',esc(x.name),restriction(x)||esc(x.effects||x.detail),
        x.active?'시행 중':x.daily?'하루 −'+x.daily:'무상',x.active?'chosen':'')).join('');
  }
  function law(id){
    const x=data.laws.find(s=>s.id===id);
    if(!x)return;
    modal('mapLaw',esc(x.name),
      '<p>'+esc(x.detail)+'</p>'+(x.effects?code(esc(x.effects),'bonus'):'')+
      details([['하루 유지비','은화 '+x.daily],['철회 후 대기',x.cooldown+'일'],['국고','은화 '+money(map().silver)]])+
      (restriction(x)?code(restriction(x),'danger'):'')+
      (x.active?note('철회하면 효과가 사라지며 '+x.cooldown+'일 동안 같은 칙령을 내릴 수 없어요.'):note('하루 유지비의 10배를 국고에 보유해야 해요.')),
      command(x.active?'repeal-'+id:'enact-'+id,x.active?'칙령 철회':'칙령 시행','scales','gold',hold(x.active||x.allowed)),cabinet);
  }
  function chronicle(){
    return header('전쟁 일지','최근 50건')+(journal().length?'<div class="chronicle">'+journal().map(event=>{
      const link=map().towns[event.town],glyph=['flag','swords','alert','coins','book','people','council','pin','treaties','keep','move'].includes(event.glyph)?event.glyph:'scroll';
      const tag=link?'button':'div';
      return '<'+tag+(link?' data-do="map-target-'+event.town+'"':'')+'>'+icon(glyph)+
        '<span><small>'+(Math.floor(event.tick/3600)+1)+'일째 '+String(Math.floor(event.tick/150)%24).padStart(2,'0')+'시</small>'+
        '<b>'+esc(event.note)+'</b></span>'+(link?icon('right'):'')+'</'+tag+'>';
    }).join('')+'</div>':note('아직 기록된 사건이 없어요.'));
  }
  function victory(){
    const m=map(),l=m.ledger,left=m.minDay-m.date;
    return '<div class="panorama victory"><small>'+(left>0?'첫 판정까지 '+left+'일':'매일 승리 조건 판정')+
      '</small><h2>'+label(m.side)+'의 길</h2><p>세 가지 중 하나를 이루세요.</p></div>'+
      progress('영토',landCount(m),m.goal,'고을 '+m.goal+'곳을 다스리거나 다른 모든 세력을 몰아내세요.')+
      progress('번영',l.wealth,l.needed,'평균 치안 '+l.order+' / '+l.orderGoal+'도 함께 달성해야 해요.')+
      progress('천추',Math.max(0,l.wonder),l.wonderGoal,'세력 고유의 불가사의를 완성하고 '+l.wonderGoal+'일 동안 지키세요.')+
      header('세력별 영토')+m.nations.map(n=>[n,m.towns.filter(t=>t.owner===n.id&&!t.sea).length]).sort((a,b)=>b[1]-a[1]).map(([n,count])=>
        tile(n.id===m.side?'domain':'envoy-'+n.id,portrait(n.face),esc(n.name),people(n.strength),count+'곳',n.id===m.side?'chosen':'')).join('');
  }
function parley(){
    open(diplomacy);
  }
  function terms(o){
    const paying=o.from===mine()?o.kind===1:o.kind!==1;
    return [envoys[o.kind],esc(o.subject),o.silver?'은화 '+money(o.silver)+(paying?' 지급':' 수령'):''].filter(Boolean).join(' · ');
  }
  function diplomacy(){
    const m=map(),inbox=data.offers.filter(o=>o.to===mine()),outbox=data.offers.filter(o=>o.from===mine());
    modal('mapParley','외교',
      (inbox.length?header('받은 제안',inbox.length+'건')+inbox.map(o=>
        tile('offer-'+o.id,portrait(nation(o.from).face),label(o.from),terms(o),timeLeft(o.due),'chosen')).join(''):'')+
      header('다른 세력','국고 '+money(m.silver))+
      m.nations.filter(n=>n.id!==m.side).sort((a,b)=>a.relation-b.relation||b.strength-a.strength)
        .map(n=>tile('envoy-'+n.id,portrait(n.face),esc(n.name),'병력 '+people(n.strength)+'　호감 '+signed(n.opinion),
          n.truce&&n.relation===1?'휴전 '+n.truce+'일':standing[n.relation],n.relation===0?'hostile':'')).join('')+
      (outbox.length?header('보낸 제안')+outbox.map(o=>code(label(o.to)+' · '+terms(o)+' · '+timeLeft(o.due))).join(''):'')+
      note('현재의 호감과 전황으로 수락 가능성을 가늠해요. 사절이 도착하면 결과가 달라질 수 있어요.'),
      ok(),close);
  }
  function offer(id){
    const o=data.offers.find(o=>o.id===id&&o.to===mine());if(!o)return diplomacy();
    modal('mapOffer','외교 제안',
      title(esc(nation(o.from).name),timeLeft(o.due),terms(o),portrait(nation(o.from).face))+
      code(['','전쟁을 끝내고 휴전 기간에 들어가요.','공격받으면 서로 돕는 동맹을 맺어요.','','',
        '몸값을 지불하고 포로를 귀환시켜요.','배상금을 내고 전쟁을 끝내요.','요구한 영토를 넘기고 전쟁을 끝내요.'][o.kind])+
      (!o.allowed?code('국고가 부족하거나 제안 조건이 달라져 수락할 수 없어요.','danger'):'')+
      note('보유 은화 '+money(map().silver)+' · 거절하면 상대 세력의 호감이 3 낮아져요.'),
      command('accept-'+id,'수락','check','gold',hold(o.allowed))+command('reject-'+id,'거절','close'),diplomacy);
  }
  const envoyDetails=(n,kind)=>[
    '즉시 전쟁을 시작해요. 상대 동맹도 참전할 수 있어요.',
    '수락하면 전쟁이 끝나고 휴전 기간에 들어가요.',
    '상대가 공격받으면 함께 참전해요.',
    '동맹이 즉시 끝나고 상대의 호감이 낮아져요.',
    '은화 50을 바로 전달해 호감을 5 높여요.','',
    '강화 조건으로 배상금 '+money(n.tribute)+'을 요구해요.',
    town(n.goal)+'을 넘기는 조건으로 강화를 제안해요.',
    '상대가 수락하면 은화 100을 주고 휴전해요.'][kind];
  function envoy(id){
    const n=nation(id),e=data.envoys.find(v=>v.id===id);if(!n||!e)return;
    diplomat=id;
    const actions=e.allowed.flatMap(i=>i===1?[1,8]:[i]);
    const chances={1:e.acceptPeace,2:e.acceptPact,8:e.acceptPaidPeace};
    const caption=n.seat>=0?town(n.seat):'영토 없음';
    modal('mapEmbassy',esc(n.name),
      title(esc(n.ruler||n.name),standing[n.relation]+' · '+caption,'보유 병력 '+people(n.strength),portrait(n.face))+
      details([['상대 호감',signed(n.opinion)],['상대 전쟁 피로',n.fatigue],
        ...(n.relation===0?[['현재 전황',signed(n.warScore)],['전쟁 목표',n.goal>=0?town(n.goal):'없음']]:n.truce?[['휴전',n.truce+'일 남음']]:[])])+
      header('사절 파견','보유 은화 '+money(map().silver))+
      actions.map(i=>{
        const enough=map().silver>=(i===4?50:i===8?100:0);
        const hint=!enough?'은화 부족':i in chances?(chances[i]?'수락 유력':'수락 희박'):'';
        return tile('send-'+i,i===0?'swords':i===4?'coins':'treaties',i===8?'강화 제안 · 은화 100':envoys[i],
          envoyDetails(n,i),hint,'',hold(enough));
      }).join('')+
      (!actions.length?code('지금은 사절을 보낼 수 없어요.'):'')+
      (n.seat>=0?tile('target-'+n.seat,'map','수도 위치 확인',town(n.seat)):''),command('parley','외교로 돌아가기','left'),diplomacy);
  }
  function send(i){
    const n=nation(diplomat);
    modal('embassyConfirm',i===8?'강화 제안':envoys[i],
      title(esc(n.name),standing[n.relation],'호감 '+signed(n.opinion),portrait(n.face))+
      code(envoyDetails(n,i),i===0||i===3?'danger':'')+note('보유 은화 '+money(map().silver)),
      command('issue-'+i,i===0?'선전포고':i===3?'동맹 파기':'사절 파견','treaties','gold')+
      command('envoy-'+n.id,'돌아가기','left'),()=>envoy(n.id));
  }
  function act(key,n,k){
    const foreign={after:parley,glyph:'treaties'};
    const domestic={after:()=>open(cabinet),glyph:'council'};
    const actions={
      staff:()=>staff(n),roster:()=>{if(n!==filter)sortBy=-1;filter=n;roster()},
      sort:()=>{sortBy=n===5?-1:n;roster()},person:()=>officer(n),appoint:()=>appoint(n),job:()=>job(n),
      hire:()=>order('hire',0,personId,{glyph:'people',after:()=>open(roster)}),
      desk:()=>{page=n;branch=-1;open(cabinet)},matter:()=>matter(n),answer:()=>order('answer',n,k,domestic),
      branch:()=>{branch=n===4?-1:n;cabinet()},research:()=>researchDetail(n),study:()=>order('study',n,0,{...domestic,glyph:'book'}),
      law:()=>law(n),enact:()=>order('enact',n,0,domestic),repeal:()=>order('repeal',n,0,domestic),
      parley,offer:()=>offer(n),accept:()=>order('accept',n,0,foreign),reject:()=>order('reject',n,0,foreign),
      envoy:()=>envoy(n),send:()=>send(n),issue:()=>order(n===8?'peacePaid':'envoy',diplomat,n===8?1:n,foreign)
    };
    if(!Object.hasOwn(actions,key))return false;
    actions[key]();return true;
  }
  return {act,staff,parley,desk};
}
