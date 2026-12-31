import {cultures} from './cultures.js';
import {icon} from './icons.js';

export const esc=value=>String(value??'').replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
export const money=n=>Number(n).toLocaleString('ko-KR');
export const signed=n=>(n>0?'+':'')+money(n);
export const stats=['무력','지략','통솔','정무','매력'];
export const styles=['선봉장','책사','총사령관','행정가','외교관'];
export const traits=['용맹','신중','충직','야심','탐욕','학구','매력','잔혹','경건','방랑','고집','인자'];
export const colors=['#ff9c83','#a5baff','#78e4cf','#ffd489','#e7adf0'];
const effects=['강한 공격과 높은 체력으로 선두에서 싸워요.','연구와 계책에 강하고 부대를 지휘할 수 있어요.',
  '통솔이 높아 장수가 직접 나설 때 방어력이 올라요.','태수로 임명하면 고을의 수입과 징병에 도움이 돼요.',
  '설득과 교섭에 재능이 있어요.'];
export const specialty=p=>p.stats.indexOf(Math.max(...p.stats));
export const asFace=(p,side)=>({culture:side,female:p.female,tile:(p.female?24:0)+(p.age<35?0:p.age<50?8:16)+p.tile});
export const fullName=(p,side)=>(cultures[side].familyFirst?[p.family,p.given]:[p.given,p.family])
  .map(v=>v.trim()).join(cultures[side].separator);
export const face=(p,cls='')=>{
  const group=cultures[p?.culture]?.id;
  if(!group||!Number.isInteger(p.tile)||p.tile<0||p.tile>=48)return '<span class="face blank '+cls+'">'+icon('swordsman')+'</span>';
  return '<span class="face '+cls+'" aria-hidden="true" style="background-image:url(data/court-'+group+'.webp);background-position:'+
    (p.tile%8)*100/7+'% '+Math.floor(p.tile/8)*20+'%"></span>';
};
export const portrait=(p,k='')=>'<span class="portrait '+k+'">'+face(p)+'</span>';
export const command=(key,title,kind,cls='soft',attributes='')=>'<button class="'+cls+'" data-do="map-'+key+'" '+attributes+'>'+
  (kind?icon(kind):'')+'<span>'+title+'</span></button>';
export const tile=(key,kind,title,sub,end='',cls='',attrs='')=>
  '<button class="option '+cls+'" data-do="map-'+key+'" '+attrs+'>'+
  (kind?.startsWith('<')?kind:icon(kind))+'<span><b>'+title+'</b>'+(sub?'<small>'+sub+'</small>':'')+
  '</span>'+(end?'<em>'+end+'</em>':'')+(!attrs.includes('disabled')?icon('right'):'')+'</button>';
export const tabs=(prefix,options,active)=>'<div class="pills">'+options.map(([id,name])=>
  command(prefix+'-'+id,name,'','pill','aria-pressed="'+(id===active)+'"')).join('')+'</div>';
export const bars=values=>'<div class="stats">'+values.map((v,i)=>'<div style="--tint:'+colors[i]+';--stat:'+Math.min(100,v)+'%"><span>'+
  stats[i]+'</span><i></i><b>'+v+'</b></div>').join('')+'</div>';
export const combat=(values,before)=>'<div class="values battle-numbers">'+['체력','공격','방어'].map((s,i)=>{
  const diff=before?values[i]-before[i]:0;
  return '<div>'+icon(['heart','sword','shield'][i])+'<span>'+s+'</span><b>'+values[i]+'</b>'+
    (diff?'<em class="'+(diff>0?'gain':'loss')+'">'+signed(diff)+'</em>':'')+'</div>';
}).join('')+'</div>';
export const empires=[0,1,2,6,7,8,9];
const seats=['바람재','태경','카스미노',null,null,null,'로엔가르드','하늘 호수','미르자반','타라푸라'];
const fFlags=[3,24,25,0,1,24,2,24,0,1];
export const representative=culture=>({culture,tile:fFlags[culture]??0});
const herald=(side,cls='')=>portrait(representative(side),cls);
const fullCombat=p=>[
  Math.max(100,Math.floor(p.base[0]*(30+p.stats[0])/100)),
  Math.max(5,Math.floor(p.base[1]*(30+p.stats[0])/100)),
  Math.max(0,p.base[2]+Math.trunc((p.stats[2]-50)/10))
];
const sum=p=>p.stats.reduce((a,b)=>a+b,0);

export function createMuster({$,modal,request,cancelRoll,toast,effect,close,onStart,slot,records}){
  let side=0,wide=false,draft=null,edit=null,style=2,pane=0,busy=false,change=0;
  let proposal=null,returnScroll=0;
  const flag=()=>cultures[side];
  // Only the current new-campaign sheet owns these choices. Browsing other
  // factions must not throw away the commander appointed for this one.
  const appointments=new Map(),past=[],future=[];
  let editingField=null;
  const clone=p=>({...p,stats:[...p.stats]});
  const snapshot=(label,scroll=$('paper').scrollTop)=>({label,scroll,edit:clone(edit),style,pane});
  function clearHistory(){
    past.length=future.length=0;editingField=null;
  }
  function note(label,field=null,scroll){
    // A whole drag or a run of text (including Korean composition) is one edit.
    if(field&&editingField===field)return;
    editingField=field;
    past.push(snapshot(label,scroll));
    if(past.length>50)past.shift();
    future.length=0;
  }
  function historyButtons(){
    for(const [id,stack,action] of [['undoDraft',past,'되돌리기'],['redoDraft',future,'다시 실행']]){
      const button=$(id);
      button.disabled=!stack.length;
      const label=(stack.length?stack.at(-1).label+' ':'')+action;
      button.setAttribute('aria-label',label);button.title=label;
    }
  }
  function revert(from,to){
    if(!edit||!from.length||$('modal').dataset.page!=='craft')return;
    change++;cancelRoll();busy=false;
    const prev=from.pop();
    to.push(snapshot(prev.label));
    edit=prev.edit;pane=prev.pane;style=prev.style;
    draw();$('paper').scrollTop=prev.scroll;
    toast(prev.label+(from===past?' 되돌림':' 다시 적용'),1200);
  }
  const reset=()=>{change++;cancelRoll();draft=edit=proposal=null;pane=0;busy=false;clearHistory()};
  function fresh(index=0,continent=false){
    appointments.clear();
    reset();side=index;wide=continent;setup();
  }
  function country(index){
    if(side!==index){
      reset();side=index;
      const prior=appointments.get(side);
      if(prior?.active)draft=prior.person;
    }
    setup();
  }
  function setup(){
    const info=flag(),who=draft?esc(fullName(draft,side)):'';
    const picking=wide?empires:[0,1];
    const header='<div class="panorama '+(wide?'continent':'border')+'"><small>'+(wide?'봄 · 7개 세력':'가을 · 2개 세력')+
      '</small><h2>'+(wide?'대륙 전쟁':'국경 전쟁')+'</h2><p>'+(wide?'60개 고을을 두고 싸우며 동맹과 휴전으로 판도를 바꾸세요.':'돌골과 백수관 사이에서 첫 전선을 정하세요.')+'</p></div>';
    const countries=picking.map(i=>'<button data-do="map-side-'+i+'" aria-pressed="'+(i===side)+'">'+herald(i)+
      '<span><b>'+cultures[i].short+'</b><small>'+seats[i]+'</small></span>'+(i===side?icon('check'):'')+'</button>').join('');
    const details='<div class="nation-peek">'+
      '<b>'+info.name+'</b><p>'+esc(info.description)+'</p><small>'+icon('keep')+
      (wide?(side===1?14:side===7?6:8):5)+'고을　'+icon('flag')+(wide?'3':'2')+'개 군단　'+
      icon('spark')+esc(info.skills[0].name)+'</small></div>';
    const commander=tile('craft',draft?portrait(asFace(draft,side)):'swordsman',draft?who:'나만의 장수 만들기',
      draft?styles[specialty(draft)]+' · '+draft.age+'세 · '+traits[draft.first]+' · '+traits[draft.second]:'바로 시작하면 장수가 자동 배정돼요.',draft?'편집':'선택','new-general');
    const condition='개전 48일 이후 '+(wide?'36':'6')+'개 고을을 차지하거나 나라를 번영시키면 승리해요.';
    const existing=slot();
    modal('newCampaign','새 캠페인',
      tabs('world',[[0,'국경 전쟁'],[1,'대륙 전쟁']],+wide)+header+
      '<div class="lower-head"><h3>내 세력</h3>'+(wide?'<small>옆으로 넘겨 선택</small>':'<small>첫 플레이 추천</small>')+'</div>'+
      '<div class="countries '+(wide?'many':'')+'">'+countries+'</div>'+details+commander+
      (appointments.has(side)?command('default',draft?'장수 자동 배정으로 변경':'내 장수 다시 임명',draft?'':'undo','link'):'')+
      '<p class="note">'+condition+'</p>'+
      (existing?tile('archives','save','저장할 자리 바꾸기',existing,'','mini'):''),
      command('start',wide?'대륙에서 시작':'지도에서 시작','map','gold')+
      (wide?'':command('cross','매나루 야전으로 시작','swords')),records||close);
    const active=$('paper').querySelector('.countries [aria-pressed="true"]');
    if(active&&wide)active.parentElement.scrollLeft=Math.max(0,active.offsetLeft-active.parentElement.offsetLeft-90);
  }

  async function roll(what='new',nextStyle=style){
    if(busy)return;
    const stamp=++change;
    busy=true;
    if(!edit)modal('roll','장수 만들기','<p>장수 후보를 찾고 있어요.</p><div class="shimmer"></div>','',()=>{reset();setup()});
    try{
      const {draft:p}=await request('draft',{side,style:nextStyle,seed:Math.floor(Math.random()*2000000000)});
      if(stamp!==change)return;
      if(what==='candidate'){
        proposal=p;busy=false;compare();return;
      }
      if(what!=='new')note({stats:'능력치 배분',name:'이름 변경',traits:'성격 변경'}[what]);
      style=nextStyle;
      if(what==='new')edit=p;
      if(what==='stats'){edit.stats=p.stats}
      if(what==='name'){edit.given=p.given;edit.family=p.family}
      if(what==='traits'){edit.first=p.first;edit.second=p.second}
      busy=false;
      draw(what!=='new');
    }catch(e){
      if(stamp===change){
        busy=false;
        if(!edit)setup();
        toast('후보를 불러오지 못했어요. 잠시 후 다시 시도하세요.');
      }
    }
  }
  // Keep the live form (including an unfinished allocation) intact until the
  // player chooses a new candidate. Back also cancels an outstanding reroll.
  function finishComparison(choose=false){
    change++;cancelRoll();busy=false;
    if(choose&&proposal){
      note('후보 선택',null,returnScroll);
      edit=proposal;style=specialty(edit);pane=0;returnScroll=0;
    }
    proposal=null;draw();$('paper').scrollTop=returnScroll;
  }
  function compare(){
    const next=proposal;
    const card=(p,label)=>'<article><b>'+label+'</b><div class="candidateArt">'+face(asFace(p,side))+'</div>'+
      '<h3>'+esc(fullName(p,side)||'이름 미정')+'</h3><small>'+styles[specialty(p)]+'　'+
      (Number.isInteger(p.age)&&p.age>=16&&p.age<=60?p.age+'세':'나이 미정')+'</small>'+
      '<div class="tags"><span>'+traits[p.first]+'</span><span>'+traits[p.second]+'</span></div></article>';
    const score=n=>'<i><span style="width:'+n*100/85+'%"></span></i>';
    const rows=stats.map((s,i)=>{
      const a=edit.stats[i],b=next.stats[i];
      return '<div style="--tint:'+colors[i]+'"><b>'+a+'</b>'+score(a)+'<span>'+s+'</span>'+score(b)+'<b>'+b+'</b></div>';
    }).join('');
    modal('candidate','후보 비교',
      '<div class="candidates">'+card(edit,'현재 인물')+card(next,'새 후보')+'</div>'+
      '<div class="compareStats">'+rows+'</div>'+
      command('reroll','다른 후보 보기','dice','soft'),
      '<div class="pair">'+command('keepPick','현재 유지','left')+
      command('takePick','후보 선택','check','gold')+'</div>',()=>finishComparison());
  }
  function craft(){
    pane=0;clearHistory();
    const current=draft||appointments.get(side)?.person;
    if(!current){roll('new',2);return}
    edit=clone(current);style=specialty(edit);draw();
  }
  function identity(){
    const field=(name,key,max=12)=>'<label>'+name+'<input id="make-'+key+'" autocomplete="off" maxlength="'+max+'" value="'+
      esc(edit[key])+'" aria-label="'+name+'"></label>';
    const fields=[field('성씨','family'),field('이름','given')];
    return '<div class="names">'+(flag().familyFirst?fields:fields.reverse()).join('')+command('names','이름 변경','dice','dice')+'</div>'+
      '<div class="identity">'+tabs('sex',[[0,'남성'],[1,'여성']],+edit.female)+
      '<label>나이<input id="make-age" inputmode="numeric" type="number" min="16" max="60" value="'+edit.age+'" aria-label="나이">세</label></div>'+
      '<div class="lower-head"><h3>얼굴</h3><small>16~60세 · 나이에 따라 변화</small></div>'+
      '<div class="faces">'+Array.from({length:8},(_,n)=>'<button data-do="map-face-'+n+'" aria-label="초상 '+(n+1)+
       '" aria-pressed="'+(edit.tile===n)+'">'+face(asFace({...edit,tile:n},side))+(edit.tile===n?icon('check'):'')+'</button>').join('')+'</div>';
  }
  function distribution(){
    const points=250-sum(edit);
    return '<div class="lower-head"><h3>육성 방향</h3>'+command('rollstats','다시 배분','dice','link')+'</div>'+
      tabs('style',styles.map((s,i)=>[i,s]),style)+
      '<p class="tip">'+effects[style]+'</p><div class="lower-head"><b>능력치</b><small id="pool">남은 점수 '+points+' / 250</small></div>'+
      '<div class="assign">'+edit.stats.map((n,i)=>'<div style="--tint:'+colors[i]+'"><b>'+stats[i]+'</b>'+
       command('sub-'+i,'','minus','dec','aria-label="'+stats[i]+' 낮추기"')+
       '<input id="stat-'+i+'" type="range" min="10" max="85" value="'+n+'" aria-label="'+stats[i]+'">'+
       command('add-'+i,'','add','inc','aria-label="'+stats[i]+' 높이기"')+
       '<output id="number-'+i+'">'+n+'</output></div>').join('')+'</div>'+
      '<p class="note">먼저 한 능력을 낮추고 다른 능력을 올리세요. 각 능력은 10부터 85까지 조정할 수 있어요.</p>';
  }
  function traitsPage(){
    const notes=['전열에 서고 무력이 성장해요.','신중하게 판단하고 지략이 성장해요.','쉽게 주군의 곁을 떠나지 않아요.',
      '명성과 높은 지위를 원해요.','은화에 마음이 움직여요.','나이가 들어도 지략이 성장해요.',
      '사람들의 호감을 얻기 쉬워요.','포로 처형에 거리낌이 없어요.','신앙을 중시해요.',
      '정착한 뒤에도 길을 떠나고 싶어 해요.','충성도가 천천히 변해요.','궁정에서 호감을 얻어요.'];
    return '<div class="lower-head"><h3>성격 두 가지</h3>'+command('rolltraits','다시 뽑기','dice','link')+'</div>'+
      '<p class="tip">새 성격을 누르면 먼저 고른 성격이 바뀌어요.</p><div class="persona">'+traits.map((s,i)=>{
        const selected=edit.first===i?1:edit.second===i?2:0;
        return '<button data-do="map-trait-'+i+'" aria-pressed="'+!!selected+'"><b>'+s+(selected?'<i>'+selected+'</i>':'')+
          '</b><small>'+notes[i]+'</small></button>';
      }).join('')+'</div>';
  }

  function changes(){
    const points=250-sum(edit);
    const legalName=s=>s.trim()&&s.length<=16&&!/[\u0000-\u001f\u007f\ud800-\udfff]/.test(s);
    return !legalName(edit.family)||!legalName(edit.given)?'성씨와 이름을 확인해 주세요.':
      !Number.isInteger(edit.age)||edit.age<16||edit.age>60?'나이를 16~60세로 입력하세요.':
      points?'능력치 '+points+'점을 더 배분하세요.':'';
  }
  function sync(){
    historyButtons();
    const error=changes();
    const done=$('applyOfficer');
    if(done){done.disabled=!!error;done.querySelector('span').textContent=error||'장수로 임명'}
    const name=$('officerName');
    if(name)name.textContent=fullName(edit,side);
    if($('craftFace'))$('craftFace').innerHTML=face(asFace(edit,side));
    if($('stars'))$('stars').textContent=styles[specialty(edit)];
    if($('basePower'))$('basePower').innerHTML=combat(fullCombat(edit));
    if($('pool'))$('pool').textContent='남은 점수 '+(250-sum(edit))+' / 250';
    edit.stats.forEach((n,i)=>{
      const input=$('stat-'+i);
      if(input){
        input.value=n;input.style.setProperty('--level',((n-10)*100/75)+'%');
        $('number-'+i).textContent=n;
      }
    });
  }
  function distribute(i,value,field=null){
    const want=Math.min(85,Math.max(10,value));
    const amount=Math.min(want,250-sum(edit)+edit.stats[i]);
    if(amount!==want)toast('다른 능력을 낮추면 점수를 옮길 수 있어요.',1600);
    if(amount!==edit.stats[i])note('능력치 조정',field);
    edit.stats[i]=amount;sync();
  }
  function draw(keep=false){
    editingField=null;
    const scroll=keep?$('paper').scrollTop:0;
    const top='<div class="commanderScene"><span id="craftFace"></span><div><small>'+flag().name+
      '　<span id="stars"></span></small><h2 id="officerName"></h2><div class="tags"><span>'+traits[edit.first]+
      '</span><span>'+traits[edit.second]+'</span></div></div></div>'+
      '<div id="basePower"></div><p class="preGear">장비와 혈통 효과를 더하기 전의 기본 전투력</p>';
    modal('craft','장수 만들기',top+tabs('pane',[[0,'인물'],[1,'능력'],[2,'성격']],pane)+
      [identity,distribution,traitsPage][pane](),'<div class="pair">'+command('reroll','새 후보','dice')+
      command('apply','장수로 임명','check','gold','id="applyOfficer"')+'</div>',()=>{
        change++;cancelRoll();busy=false;edit=null;setup();
      });
    sync();
    $('paper').scrollTop=scroll;
    if(pane===0){
      for(const field of ['given','family','age']){
        const input=$('make-'+field);
        input.onblur=()=>{editingField=null};
        input.oninput=()=>{
          const value=field==='age'&&input.value!==''?Number(input.value):input.value;
          if(edit[field]!==value)note(field==='age'?'나이 변경':'이름 변경',input);
          edit[field]=value;sync();
          if(field==='age'){
            const all=$('paper').querySelectorAll('.faces button .face');
            all.forEach((e,i)=>{e.style.backgroundPosition=(i*100/7)+'% '+Math.floor(asFace(edit,side).tile/8)*20+'%'});
          }
        };
      }
    }
    if(pane===1)edit.stats.forEach((v,i)=>{
      const slider=$('stat-'+i);
      slider.oninput=()=>distribute(i,Number(slider.value),slider);
      slider.onchange=slider.onblur=slider.onpointercancel=()=>{editingField=null};
    });
  }
  function act(key,n){
    const actions={
      world:()=>{wide=!!n;country(!wide&&side>1?0:side)},
      side:()=>country(n),
      default:()=>{
        const prior=appointments.get(side);
        if(!prior)return;
        prior.active=!draft;draft=prior.active?prior.person:null;
        setup();
      },craft,
      undo:()=>revert(past,future),redo:()=>revert(future,past),
      start:()=>onStart(false),cross:()=>onStart(true),
      pane:()=>{pane=n;draw()},
      face:()=>{if(edit.tile!==n){note('얼굴 선택');edit.tile=n;draw(true)}},
      sex:()=>{if(edit.female!==!!n){note('성별 변경');edit.female=!!n;draw(true)}},
      style:()=>roll('stats',n),
      names:()=>roll('name'),rollstats:()=>roll('stats'),rolltraits:()=>roll('traits'),
      reroll:()=>{
        if(!proposal)returnScroll=$('paper').scrollTop;
        roll('candidate',Math.floor(Math.random()*styles.length));
      },
      keepPick:()=>finishComparison(),takePick:()=>finishComparison(true),
      sub:()=>distribute(n,edit.stats[n]-1),add:()=>distribute(n,edit.stats[n]+1),
      trait:()=>{if(n!==edit.first&&n!==edit.second){note('성격 변경');edit.first=edit.second;edit.second=n;draw(true)}},
      apply:()=>{
        const error=changes();if(error){toast(error);return}
        change++;cancelRoll();busy=false;draft=edit;edit=null;clearHistory();
        appointments.set(side,{person:draft,active:true});
        effect('book');setup();
      }
    };
    if(!Object.hasOwn(actions,key))return false;
    actions[key]();return true;
  }
  return {act,setup,fresh,options:()=>({side,continent:wide,draft})};
}
