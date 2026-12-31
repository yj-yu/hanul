import {cultures} from './cultures.js';
import {esc,command,tile,portrait,representative} from './marshal.js';
import {icon} from './icons.js';

// Preserve both pre-slot keys as slot one, including a field already in progress.
const root='hanul-402:border-v1',selected=root+'-active',slots=[0,1,2];
const suffix=i=>i?':'+i:'';
const landKey=i=>root+suffix(i);
const name=v=>cultures[v.culture].short;
const days=v=>Math.floor(v.tick/3600)+1;
const mode=v=>v.continent?'대륙':'국경';
const detail=v=>mode(v)+' · '+days(v)+'일째'+(v.ended?' · 종전':v.inBattle?' · 교전 중':Number.isInteger(v.lands)?' · 고을 '+v.lands+'곳':'');
function read(i){
  try{
    const v=JSON.parse(localStorage.getItem(landKey(i)));
    if(!v||typeof v.save!=='string'||v.save.length<10||v.save.length>6000000||
      typeof v.revision!=='string'||typeof v.campaign!=='string'||!Number.isSafeInteger(v.tick)||v.tick<0||
      !Number.isInteger(v.side)||v.side<0||v.side>(v.continent?6:1))return null;
    v.culture??=v.side;
    if(!Number.isInteger(v.culture)||!cultures[v.culture])return null;
    return v;
  }catch{return null}
}
export function createArchives({$,txt,show,modal,close,readSlot,load,create,toast}){
  let index=0,choosing=false;
  try{index=Number(localStorage.getItem(selected))}catch{}
  if(!slots.includes(index)||!read(index))index=slots.find(i=>read(i))??0;
  // Browsing an empty slot must not change which campaign the title will resume.
  let committed=index;
  const current=()=>read(index);
  function leave(){
    index=read(committed)?committed:slots.find(i=>read(i))??0;
    choosing=false;
    close();refresh();
  }
  const fieldKey=()=>'hanul-402:border-field'+suffix(index);
  const remember=()=>{committed=index;try{localStorage.setItem(selected,String(index))}catch{}};
  const record=v=>name(v)+' · '+detail(v);
  const description=()=>{
    const v=current();
    return v?'기록 '+(index+1)+'　'+record(v):'';
  };
  function refresh(){
    const v=current(),battle=v?.inBattle&&readSlot(true);
    const fighting=battle&&battle.choice.campaign===v.campaign&&battle.choice.warId===v.encounter;
    txt('warLabel',!v?'캠페인 시작':v.ended?'전쟁 결과':fighting?'전투 이어하기':'캠페인 이어하기');
    $('war').classList.toggle('has-save',!!v);
    txt('archivesLabel',v?'새 캠페인 · 저장 '+(index+1):'새 캠페인 · 불러오기');
    show('warSummary',!!v);
    if(v)$('warSummary').innerHTML=portrait(v.portrait||representative(v.culture))+
      '<span><b>'+name(v)+(v.leader?' · '+esc(v.leader):'')+'</b><small>'+detail(v)+'</small></span>'+icon('right');
  }
  function entry(){
    const v=current();
    if(v)load(v);else create();
  }
  function archives(pick=false){
    choosing=pick;
    const rows=slots.map(i=>{
      const v=read(i);
      if(!v)return tile('empty-'+i,'plus','새 캠페인','기록 '+(i+1)+' · 빈 자리','','free');
      const body=tile((pick?'replace-':'load-')+i,portrait(v.portrait||representative(v.culture)),
        name(v)+(v.leader?' · '+esc(v.leader):''),detail(v),pick?'선택':'계속',i===index?'chosen':'');
      return '<div class="lower-head"><h3>기록 '+(i+1)+(i===index?' · 선택됨':'')+'</h3>'+
        (!pick?command('empty-'+i,'새로 시작','','link'):'')+'</div>'+body;
    }).join('');
    modal('archives',pick?'저장할 자리 선택':'전쟁 기록',rows+
      '<p class="note">이 기기의 브라우저에 캠페인 3개와 빠른 전투 1개를 따로 저장해요. 브라우저 데이터를 지우면 기록도 사라져요.</p>',
      command('dismiss','첫 화면','home'),leave);
  }
  function act(key,i){
    if(key==='dismiss'){leave();return true}
    if(key==='archives'){archives(true);return true}
    if(!slots.includes(i))return false;
    if(!['load','empty','replace'].includes(key))return false;
    index=i;
    if(key==='load'){
      const v=current();
      if(v)load(v);else{archives();toast('다른 탭에서 기록이 바뀌었어요.')}
    }else create(key==='replace'||choosing);
    return true;
  }
  function write(v){
    localStorage.setItem(landKey(index),JSON.stringify(v));
    remember();
  }
  return {leave,refresh,entry,act,archives,write,current,description,remember,fieldKey,
    matches:key=>key===landKey(index)||key===null};
}
