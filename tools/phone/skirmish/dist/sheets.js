// Mobile sheets share one scroll area. Remember list positions, never a transient
// dialog or its DOM. A new campaign, an order and a new menu all start clean.
export function sheetControls($,close){
  const modal=$('modal'),panel=$('panel'),paper=$('paper'),back=$('back');
  const bar=panel.querySelector('header'),exit=$('closeSheet');
  const lists=new Set(['mapBrief','mapStaff','mapCabinet','mapDomain','mapRecruit','mapDestinations','mapBuild','mapParley','mapForces','newCampaign','team']);
  const nested=new Set(['officer','appoint','mapMatter','research','syllabus','mapLaw','mapOffer','mapEmbassy','embassyConfirm',
    'mapPlan','mapCompare','mapBrief','mapLevy','mapTown','mapCivic','mapBuild','buildConfirm','construction','reviewHurry','mapGuide']);
  const positions=new Map();
  const key=page=>page+':'+Array.from(paper.querySelectorAll('.pills [aria-pressed="true"]'),e=>e.dataset.do).join('/');
  let drag=null;
  exit.onclick=close;
  function clearDrag(){
    drag=null;
    panel.style.removeProperty('transform');
    panel.classList.remove('pulling');
  }
  bar.addEventListener('pointerdown',e=>{
    if(!e.isPrimary||e.button!==0||back.hidden||e.target.closest('button')||drag)return;
    drag={id:e.pointerId,x:e.clientX,y:e.clientY};
    bar.setPointerCapture?.(e.pointerId);
  });
  bar.addEventListener('pointermove',e=>{
    if(drag?.id!==e.pointerId)return;
    const dy=e.clientY-drag.y;
    if(!panel.classList.contains('pulling')&&Math.abs(e.clientX-drag.x)>Math.max(14,dy))return clearDrag();
    if(dy>5)panel.classList.add('pulling');
    panel.style.transform='translateY('+Math.min(115,Math.max(0,dy*.75))+'px)';
  });
  bar.addEventListener('pointerup',e=>{
    if(drag?.id!==e.pointerId)return;
    const dy=e.clientY-drag.y,done=dy>66&&dy>Math.abs(e.clientX-drag.x);
    clearDrag();
    if(done&&!back.hidden)back.click();
  });
  for(const event of ['pointercancel','lostpointercapture'])bar.addEventListener(event,e=>{
    if(e.pointerId===drag?.id)clearDrag();
  });
  const viewport=window.visualViewport;
  // iOS Safari can pan the visual viewport without resizing the layout viewport.
  function fitKeyboard(){
    const input=document.activeElement,app=$('app').getBoundingClientRect();
    const editing=viewport&&!modal.hidden&&paper.contains(input)&&input.matches('input:not([type=range])');
    const gap=editing?Math.max(0,app.bottom-viewport.offsetTop-viewport.height):0;
    const top=editing?Math.max(0,viewport.offsetTop-app.top):0;
    const compact=editing&&gap+top>85;
    modal.classList.toggle('typing',!!compact);
    modal.style.bottom=compact?gap+'px':'';
    modal.style.top=compact?top+'px':'';
    if(!compact)return;
    const box=input.getBoundingClientRect(),view=paper.getBoundingClientRect();
    const pad=Math.max(6,Math.min(60,(view.height-box.height)*.4));
    if(box.bottom+pad>view.bottom)paper.scrollTop+=box.bottom+pad-view.bottom;
    else if(box.top-pad<view.top)paper.scrollTop+=box.top-pad-view.top;
  }
  if(viewport){
    let frame=0;
    const fit=()=>{
      if(!frame)frame=requestAnimationFrame(()=>{frame=0;fitKeyboard()});
    };
    for(const event of ['resize','scroll'])viewport.addEventListener(event,fit);
    for(const event of ['focusin','focusout'])paper.addEventListener(event,fit);
  }
  function hide(){
    positions.clear();clearDrag();
    modal.classList.remove('typing');
    modal.style.bottom=modal.style.top='';
  }
  function remember(old,next){
    clearDrag();
    if(lists.has(old)&&old!==next)positions.set(key(old),paper.scrollTop);
  }
  function reveal(page,old){
    exit.hidden=back.hidden||$('realm').hidden||!nested.has(page);
    $('undoDraft').hidden=$('redoDraft').hidden=page!=='craft';
    bar.classList.toggle('draggable',!back.hidden);
    paper.scrollTop=old!==page?positions.get(key(page))||0:0;
    for(const item of paper.querySelectorAll('.pills [aria-pressed="true"]')){
      const row=item.parentElement;
      if(row.scrollWidth>row.clientWidth)row.scrollLeft=Math.max(0,item.offsetLeft-row.offsetLeft-(row.clientWidth-item.offsetWidth)/2);
    }
    if(viewport)fitKeyboard();
  }
  return {remember,reveal,hide};
}
