'use strict';

const el = id => document.getElementById(id);
const main = document.querySelector('main');
const canvas = el('game'), viewport = el('screen'), ctx = canvas.getContext('2d', {alpha:false});
const fingers = new Map(), moves = new Map();
const request = (url, opts = {}) => fetch(url, {cache:'no-store', ...opts,
    headers:{'X-Hanul':lease || 'new', 'Content-Type':'application/json'}, credentials:'same-origin'});
const status = text => { el('status').textContent = text; };
let lease, ws, polling, connecting = false, session = 0, first, lastFrame, height = 720;
let queue = [], sending = false, pending = false, editing = false, ignorePrompt = 0;

function fit() {
    if (editing) return;
    // The portrait stream contains up to 800 points. Only the bottom padding is
    // cropped. No distortion or separate web controller to keep in sync.
    const box = getComputedStyle(document.body);
    const px = name => parseFloat(box.getPropertyValue(name)) || 0;
    const width = document.body.clientWidth - px('padding-left') - px('padding-right');
    const available = document.body.clientHeight - px('padding-top') - px('padding-bottom');
    if (width <= 0 || available <= 0) return;
    const scale = Math.min(width / 360, available / 556);
    const next = Math.max(556, Math.min(800, Math.floor(available / scale)));
    if (next !== height) {
        releaseAll();
        height = next;
        input(['size', height]);
    }
    viewport.style.width = (360 * scale) + 'px';
    viewport.style.height = (height * scale) + 'px';
}
new ResizeObserver(fit).observe(document.body);
window.addEventListener('resize', fit);
window.visualViewport?.addEventListener('resize', fit);
fit();

function showCover(label,message) {
    releaseAll();
    session++;
    polling?.abort();
    polling=null;
    if (ws) ws.close();
    ws = lease = null;
    connecting = false;
    queue = [];
    editing = false;
    el('name').blur();
    el('keyboard').hidden = true;
    main.hidden = true;
    el('cover').hidden = false;
    el('start').disabled = false;
    el('label').textContent = label;
    status(message);
}

function promptName(message) {
    if (editing || !/^edit:[0-4]$/.test(message || '') || Date.now() < ignorePrompt) return;
    releaseAll();
    editing = true;
    const field = Number(message.slice(-1));
    el('field').textContent = ['이름','성씨','직접 말하기','이름이나 할 일 검색','보물 찾기'][field];
    el('name').maxLength = field < 2 ? 16 : 48;
    el('name').enterKeyHint = field >= 3 ? 'search' : 'done';
    el('name').value = '';
    el('keyboard').hidden = false;
    el('name').focus();
}

function dismissName(name) {
    if (!editing) return;
    ignorePrompt = Date.now() + 350;
    input(name ? ['name', name] : ['cancel-name']);
    el('name').blur();
    el('keyboard').hidden = true;
    editing = false;
    requestAnimationFrame(fit);
}
el('cancel').onclick = () => dismissName();
el('rename').onsubmit = e => {
    e.preventDefault();
    const value = el('name').value.trim();
    if (value && !/[\p{C}\p{Z}]/u.test(value.replaceAll(' ',''))) dismissName(value);
    else el('name').focus();
};

async function display(blob, id) {
    const img=new Image();
    const object=URL.createObjectURL(blob);
    try {
        img.src=object;
        await img.decode();
        if(id!==session) return;
        if(img.naturalWidth!==canvas.width || img.naturalHeight!==canvas.height) throw Error('frame');
        ctx.drawImage(img,0,0);
        lastFrame=Date.now();
        if(first){
            first=false; connecting=false; main.hidden=false; el('cover').hidden=true;
        }
    } finally {URL.revokeObjectURL(object)}
}
async function httpFrames(id) {
    const controller = new AbortController();
    polling = controller;
    let after=-1;
    while(id===session){
        try {
            const reply=await request('/frame?after='+after, {signal:controller.signal});
            if(id!==session) return;
            if(!reply.ok) {
                showCover('다시 연결',reply.status===409?'다른 탭에서 연결했거나 게임이 일시 정지됐습니다.':'플레이를 다시 시작할 수 있습니다.');
                return;
            }
            promptName(reply.headers.get('X-Edit'));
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
    if(count!==900) throw Error('tile count');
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
        if(typeof e.data==='string'){promptName(e.data);return}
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
    el('label').textContent='불러오는 중…';
    status('잠시 후 게임 화면이 열립니다.');
    const id=++session;
    first=true; lastFrame=Date.now();
    try{
        const http=location.search.includes('transport=http');
        fit();
        const size=height;
        const response=await request('/start?height='+size+(http?'':'&tiles=1'),{method:'POST'});
        if(id!==session) return;
        if(!response.ok) throw Error('start');
        lease=(await response.json()).lease;
        if(document.hidden){leaveGame();return}
        if(size!==height) input(['size',height]);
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
        const prev=queue[queue.length-1];
        if(event[0]==='m' && prev?.[0]==='m' && prev[1]===event[1]) queue.pop();
        queue.push(event);
    }
    drain();
}

function flush() {
    pending = false;
    if (moves.size) input(...moves.values());
    moves.clear();
}

function releaseAll() {
    const active = fingers.size;
    fingers.clear();
    moves.clear();
    if (active) input(['reset']);
}

function position(e) {
    const box = viewport.getBoundingClientRect();
    const x = Math.max(0, Math.min(360,(e.clientX-box.left)*360/box.width));
    const y = Math.max(0, Math.min(height,(e.clientY-box.top)*height/box.height));
    return [Math.round(x*10)/10,Math.round(y*10)/10];
}

function ripple([x,y]) {
    const node = document.createElement('i');
    node.className = 'pulse';
    node.style.left = (x/360*100)+'%';
    node.style.top = (y/height*100)+'%';
    viewport.append(node);
    setTimeout(() => node.remove(),320);
}

canvas.addEventListener('pointerdown', e => {
    e.preventDefault();
    if (!lease || editing || e.button!==0 || fingers.has(e.pointerId)) return;
    let id = 0;
    const used = new Set(fingers.values());
    while (used.has(id)) id++;
    if (id>=16) return;
    canvas.setPointerCapture(e.pointerId);
    fingers.set(e.pointerId,id);
    const at = position(e);
    ripple(at);
    input(['d',id,...at]);
});
canvas.addEventListener('pointermove', e => {
    const id = fingers.get(e.pointerId);
    if (id===undefined) return;
    e.preventDefault();
    moves.set(id,['m',id,...position(e)]);
    if (!pending) { pending = true; requestAnimationFrame(flush); }
});
function end(e) {
    const id = fingers.get(e.pointerId);
    if (id===undefined) return;
    fingers.delete(e.pointerId);
    const last = moves.get(id);
    moves.delete(id);
    const at = position(e);
    const up = [e.type==='pointerup'?'u':'c',id,...at];
    if (last) input(last,up); else input(up);
}
for (const ev of ['pointerup','pointercancel','lostpointercapture']) canvas.addEventListener(ev,end);
canvas.oncontextmenu = e => e.preventDefault();
window.addEventListener('keydown',e => {
    if (!lease || e.key!=='Escape' || e.repeat) return;
    e.preventDefault();
    if (editing) dismissName(); else input(['back']);
});
window.addEventListener('blur',releaseAll);
function leaveGame() {
    if (!lease) return;
    // End the outstanding long poll before /pause invalidates this lease.
    // Resetting the controls on the server also releases any held fingers.
    polling?.abort();
    fingers.clear();
    moves.clear();
    // This request keeps its own lease even if another phone connects first.
    // If the OS cuts the network, the server's idle timer is the fallback.
    request('/pause',{method:'POST',keepalive:true}).catch(()=>{});
    showCover('계속 플레이','다시 연결하면 진행 중인 게임을 이어갑니다.');
}
document.addEventListener('visibilitychange',() => {
    if (document.hidden) leaveGame();
    else fit();
});
window.addEventListener('pagehide',leaveGame);
