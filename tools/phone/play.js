'use strict';
const el = id => document.getElementById(id);
const main = document.querySelector('main'), canvas = el('game'), ctx = canvas.getContext('2d', {alpha:false});
const panel=el('panel');
const hasModal=typeof panel.showModal==='function';
function closePanel(){
    if(hasModal) panel.close();
    else {panel.removeAttribute('open');main.classList.remove('blocked')}
}
function openPanel(){
    releaseAll();
    if(hasModal) panel.showModal();
    else {panel.setAttribute('open','');main.classList.add('blocked')}
}
const held = new Set(), touches = new Map(), moves = new Set();
let lease, ws, connecting = false, session = 0, arrows = false, first, lastFrame;
let queue = [], sending = false, longPress = 0, point, mouse = 0, pinch, joystick;
const captions = {
    save:['f5','빠른 저장'], load:['f9','불러오기'], pause:['space','유세 정지'], battle:['p','전투 정지'],
    close:['escape','메뉴'], leave:['v','들판'], quick:['r','기술 2'], rally:['q','집결'], duel:['t','일기토'],
    left:['[','시점 왼쪽'], right:[']','시점 오른쪽'], far:['pgdn','시점 낮게'], near:['pgup','시점 높게'],
    angle:['f8','전장 시점'], home:['home','원위치'], one:['1','1'],two:['2','2'],three:['3','3'],four:['4','4'],
    five:['5','5'],six:['6','6'],seven:['7','7'],eight:['8','8'],nine:['9','9'],
    zero:['0','0'], erase:['backspace','한 칸 삭제'], help:['f1','도움말'], battleHelp:['f10','전투 조작']
};
const request = (url, opts = {}) => fetch(url, {cache:'no-store', ...opts,
    headers:{'X-Hanul':lease || 'new', 'Content-Type':'application/json'}, credentials:'same-origin'});
function status(text) { el('status').textContent=text; }
function showCover(label,message) {
    releaseAll();
    session++;
    if(ws) ws.close();
    if(panel.hasAttribute('open')) closePanel();
    ws=lease=null;
    connecting=false;
    queue=[];
    main.hidden=true;
    el('cover').hidden=false;
    el('start').disabled=false;
    el('start').textContent=label;
    status(message);
}
async function display(blob, id) {
    const img=new Image();
    const object=URL.createObjectURL(blob);
    try {
        img.src=object;
        await img.decode();
        if(id!==session) return;
        if(img.naturalWidth!==1280 || img.naturalHeight!==720) throw Error('frame');
        ctx.drawImage(img,0,0);
        lastFrame=Date.now();
        if(first){
            first=false; connecting=false; main.hidden=false; el('cover').hidden=true;
        }
    } finally {URL.revokeObjectURL(object)}
}
async function httpFrames(id) {
    let after=-1;
    while(id===session){
        try {
            const reply=await request('/frame?after='+after);
            if(id!==session) return;
            if(!reply.ok) {
                showCover('다시 연결',reply.status===409?'다른 탭에서 연결했거나 게임이 일시 정지됐습니다.':'플레이를 다시 시작할 수 있습니다.');
                return;
            }
            if(reply.status===204){if(!first)lastFrame=Date.now();continue}
            after=reply.headers.get('X-Frame');
            await display(await reply.blob(),id);
        } catch {
            if(id===session) showCover('다시 연결','네트워크 연결을 확인해 주세요.');
            return;
        }
    }
}
// An ordered connection owns one reference image. A fresh socket starts
// with every tile, and HTTP always gets ordinary self-contained JPEGs.
function jpegFrame(buffer, tiles) {
    const sizes=new DataView(buffer);
    const count=sizes.getUint16(0);
    if(count===0xffd8) {
        tiles.length=0;
        return new Blob([buffer],{type:'image/jpeg'});
    }
    if(!count || count>2048) throw Error('tile count');
    const source=new Uint8Array(buffer);
    let offset=2+count*2, total=0;
    for(let i=0;i<count;i++) {
        const n=sizes.getUint16(2+i*2);
        // Copy just the changed interval so one static corner cannot retain
        // a whole packet from an old frame.
        if(n) tiles[i]=source.slice(offset,offset+n);
        else if(!tiles[i]) throw Error('missing tile');
        total+=tiles[i].length;
        offset+=n;
    }
    if(offset!==buffer.byteLength || count!==tiles.length || total>3*1024*1024) throw Error('incomplete frame');
    // Giving the decoder a single buffer avoids hundreds of Blob parts per frame.
    const image=new Uint8Array(total);
    let at=0;
    for(const part of tiles) {image.set(part,at);at+=part.length}
    return new Blob([image],{type:'image/jpeg'});
}
function connect(id) {
    const url=new URL('/live?tiles=1',location.href);
    url.protocol=location.protocol==='https:'?'wss:':'ws:';
    const socket=new WebSocket(url);
    socket.binaryType='arraybuffer';
    const tiles=[];
    let decoding=Promise.resolve();
    const timeout=setTimeout(()=>{if(ws!==socket) socket.close()},3500);
    socket.onopen=()=>{ if(id===session) socket.send(lease); else socket.close() };
    socket.onmessage=e=>{
        if(id!==session) return;
        if(e.data==='live'){if(!first)lastFrame=Date.now();return}
        if(e.data==='ready'){ws=socket;clearTimeout(timeout);return}
        decoding=decoding.then(()=>display(jpegFrame(e.data,tiles),id)).then(()=>{
            if(socket.readyState===WebSocket.OPEN) socket.send('ack');
        }).catch(()=>socket.close());
    };
    socket.onclose=()=>{
        clearTimeout(timeout);
        if(id!==session) return;
        ws=null;
        releaseAll();
        httpFrames(id);
    };
}
el('start').onclick=async()=>{
    if(connecting) return;
    connecting=true;
    el('start').disabled=true;
    el('start').textContent='불러오는 중…';
    status('잠시 후 게임 화면이 열립니다.');
    const id=++session;
    first=true; lastFrame=Date.now();
    try{
        const http=location.search.includes('transport=http');
        const response=await request(http?'/start':'/start?tiles=1',{method:'POST'});
        if(id!==session) return;
        if(!response.ok) throw Error('start');
        lease=(await response.json()).lease;
        if(http) httpFrames(id); else connect(id);
    }catch{if(session===id) showCover('다시 시도','게임에 연결하지 못했습니다.')}
};
setInterval(()=>{
    if((connecting||lease) && Date.now()-lastFrame>35000 && !document.hidden)
        showCover('다시 연결','게임 화면에 연결하지 못했습니다.');
},2500);
async function drain(){
    if(sending) return;
    sending=true;
    const current=lease;
    try{
        while(queue.length && current && current===lease) {
            const batch=queue.splice(0,64);
            const r=await request('/input',{method:'POST',body:JSON.stringify(batch),
                keepalive:batch.some(e=>e[0]==='reset')});
            if(!r.ok) throw Error('input');
        }
    }catch{if(current && lease===current) showCover('다시 연결','연결이 끊겼습니다.')}
    finally{
        sending=false;
        if(lease && queue.length) drain();
    }
}
function input(...events){
    if(!lease) return;
    if(ws?.readyState===WebSocket.OPEN){
        ws.send(JSON.stringify(events));return;
    }
    for(const event of events) {
        if(event[0]==='move' && queue[queue.length-1]?.[0]==='move') queue.pop();
        queue.push(event);
    }
    drain();
}
function key(k,down){
    if(held.has(k)===down) return;
    if(down) held.add(k); else held.delete(k);
    input(['key',k,down]);
}
function clickKey(k){input(['key',k,true],['key',k,false])}
function stopMouse(){
    clearTimeout(longPress);
    if(mouse) input(['button',mouse,false]);
    mouse=0; point=null;
}
function releaseAll(){
    // WebKit can cancel a redundant POST as a page is leaving. Send one
    // release only for actual held inputs, including a dragged mouse button.
    const pressed=held.size || mouse;
    clearTimeout(longPress);
    mouse=0; point=null; pinch=null;
    held.clear();
    clearStick();
    touches.clear();
    if(pressed) input(['reset']);
    document.querySelectorAll('.down').forEach(b=>b.classList.remove('down'));
}
function coords(e){
    const b=canvas.getBoundingClientRect();
    return [Math.round((e.clientX-b.left)/b.width*1280),Math.round((e.clientY-b.top)/b.height*720)];
}
function zoom(){
    const [a,b]=[...touches.values()];
    if(!a||!b)return;
    const distance=Math.hypot(a[0]-b[0],a[1]-b[1]);
    if(!pinch) pinch=distance;
    if(Math.abs(distance-pinch)>64){
        input(['move',Math.round((a[0]+b[0])/2),Math.round((a[1]+b[1])/2)],['wheel',distance>pinch?1:-1]);
        pinch=distance;
    }
}
canvas.oncontextmenu=e=>e.preventDefault();
canvas.onpointerdown=e=>{
    e.preventDefault();
    canvas.setPointerCapture(e.pointerId);
    const p=coords(e);touches.set(e.pointerId,p);
    if(touches.size>1){stopMouse();zoom();return}
    point=p;
    input(['move',...p]);
    if(e.pointerType==='mouse') {
        mouse=e.button+1;input(['button',mouse,true]);return;
    }
    longPress=setTimeout(()=>{
        if(!point || touches.size!==1) return;
        mouse=3;
        input(['move',...p],['button',3,true]);
        navigator.vibrate?.(15);
    },460);
};
canvas.onpointermove=e=>{
    const p=coords(e);
    if(!touches.has(e.pointerId)) {
        if(e.pointerType==='mouse' && !touches.size) input(['move',...p]);
        return;
    }
    touches.set(e.pointerId,p);
    if(touches.size>1){zoom();return}
    if(!point)return;
    if(!mouse && Math.hypot(p[0]-point[0],p[1]-point[1])>14) {
        clearTimeout(longPress);
        mouse=1; input(['move',...point],['button',1,true]);
    }
    if(mouse) input(['move',...p]);
};
function releasePointer(e){
    if(!touches.delete(e.pointerId)) return;
    if(!touches.size){
        if(point && !mouse && e.type==='pointerup') input(['move',...point],['button',1,true],['button',1,false]);
        stopMouse();
        pinch=null;
    }
}
canvas.onpointerup=canvas.onpointercancel=canvas.onlostpointercapture=releasePointer;
canvas.onwheel=e=>{e.preventDefault();input(['move',...coords(e)],['wheel',e.deltaY<0?1:-1])};
for(const btn of document.querySelectorAll('[data-key]')){
    const k=btn.dataset.key;
    btn.onpointerdown=e=>{
        e.preventDefault();
        btn.setPointerCapture(e.pointerId);
        btn.classList.add('down');key(k,true);
    };
    btn.onpointerup=btn.onpointercancel=btn.onlostpointercapture=()=>{
        btn.classList.remove('down');key(k,false);
    };
    btn.onclick=e=>{if(e.detail===0) clickKey(k)};
}
const stick=el('stick'),cap=stick.querySelector('b');
function clearStick(){
    for(const k of moves) key(k,false);
    moves.clear();
    joystick=null;
    cap.style.transform='';
}
function moveStick(e){
    if(e.pointerId!==joystick) return;
    const rect=stick.getBoundingClientRect();
    const x=(e.clientX-rect.left)/rect.width*2-1, y=(e.clientY-rect.top)/rect.height*2-1;
    const scale=Math.max(1,Math.hypot(x,y));
    cap.style.transform='translate('+(-50+x/scale*55)+'%,'+(-50+y/scale*55)+'%)';
    const names=arrows?['up','left','down','right']:['w','a','s','d'];
    [-y,-x,y,x].forEach((axis,i)=>{
        const down=axis/scale>.35, k=names[i];
        if(moves.has(k)===down) return;
        if(down)moves.add(k);else moves.delete(k);
        key(k,down);
    });
}
stick.onpointerdown=e=>{
    if(joystick!=null) return;
    joystick=e.pointerId;
    stick.setPointerCapture(joystick);moveStick(e);
};
stick.onpointermove=moveStick;
stick.onpointercancel=stick.onlostpointercapture=stick.onpointerup=e=>{
    if(joystick===e.pointerId)clearStick();
};
el('mode').onclick=()=>{
    clearStick();arrows=!arrows;
    el('mode').textContent=arrows?'방향키':'이동';
    el('mode').setAttribute('aria-pressed',String(arrows));
};
function resizeGame(big){
    releaseAll();
    main.classList.toggle('big',big);
    el('restore').hidden=!big;
}
el('expand').onclick=()=>resizeGame(true);
el('restore').onclick=()=>resizeGame(false);
el('extras').onclick=openPanel;
el('close').onclick=closePanel;
for(const [k,name] of Object.values(captions)){
    const b=document.createElement('button');
    b.textContent=name;
    b.onclick=()=>{closePanel();clickKey(k)};
    el('shortcuts').appendChild(b);
}
el('fullscreen').hidden=!document.fullscreenEnabled;
el('fullscreen').onclick=async()=>{
    closePanel();
    if(document.fullscreenElement) await document.exitFullscreen();
    else await document.documentElement.requestFullscreen();
};
const convert={Enter:'return',Escape:'escape',ArrowLeft:'left',ArrowRight:'right',ArrowUp:'up',ArrowDown:'down',
    ' ':'space',Tab:'tab',Shift:'shift',PageUp:'pgup',PageDown:'pgdn'};
function physical(e){
    if(panel.hasAttribute('open')){
        if(!hasModal && e.key==='Escape' && e.type==='keydown') closePanel();
        return;
    }
    if(main.hidden || e.metaKey || e.ctrlKey || e.altKey)return;
    const k=convert[e.key]||e.key.toLowerCase();
    if(!/^(?:[a-z0-9=\[\].,-]|f(?:[1-9]|10)|return|escape|shift|up|down|left|right|home|space|tab|pgup|pgdn|backspace)$/.test(k))return;
    e.preventDefault();
    key(k,e.type==='keydown');
}
window.addEventListener('keydown',physical);
window.addEventListener('keyup',physical);
window.addEventListener('blur',releaseAll);
document.addEventListener('visibilitychange',()=>{
    if(document.hidden && lease) showCover('이어하기','게임에 다시 연결합니다.');
});
window.addEventListener('pagehide',releaseAll);
