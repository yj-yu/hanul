#!/usr/bin/env python3
"""Personal phone controller for one Linux Hanul build and its own private X display."""
import argparse
import asyncio
import contextlib
import ctypes
import json
import logging
import os
from pathlib import Path
import secrets
import shutil
import signal
import string
import subprocess
import tempfile
import time
from urllib.parse import urlsplit

from aiohttp import WSMsgType, web

if __package__:
    from . import jpeg_tiles
else:
    import jpeg_tiles


ROOT = Path(__file__).resolve().parent
PUBLIC = {'/': ROOT / 'index.html', '/play.css': ROOT / 'play.css', '/play.js': ROOT / 'play.js',
          '/cover.png': ROOT / 'cover.png',
          **{f'/icon-{n}.png': ROOT / f'icon-{n}.png' for n in (180, 192, 512)},
          '/mark.svg': ROOT / 'mark.svg', '/manifest.webmanifest': ROOT / 'manifest.webmanifest'}
KEYS = {k: ord(k) for k in string.ascii_lowercase + string.digits + '[]=-.,'}
KEYS.update({'up': 0xff52, 'left': 0xff51, 'down': 0xff54, 'right': 0xff53,
             'return': 0xff0d, 'escape': 0xff1b, 'shift': 0xffe1, 'tab': 0xff09,
             'space': 32, 'home': 0xff50, 'pgup': 0xff55, 'pgdn': 0xff56,
             'backspace': 0xff08, **{f'f{i}': 0xffbd+i for i in range(1, 11)}})


class Controller:
    def __init__(self, name):
        self.x = ctypes.CDLL('libX11.so.6')
        self.xt = ctypes.CDLL('libXtst.so.6')
        self.x.XOpenDisplay.restype = ctypes.c_void_p
        self.display = ctypes.c_void_p(self.x.XOpenDisplay(name.encode()))
        if not self.display:
            raise RuntimeError('Display connection failed')
        self.codes = {k: self.x.XKeysymToKeycode(self.display, v) for k, v in KEYS.items()}
        self.keys = set()
        self.buttons = set()

    def set_key(self, name, down):
        key = self.codes.get(name)
        if not key or down == (key in self.keys):
            return
        (self.keys.add if down else self.keys.discard)(key)
        self.xt.XTestFakeKeyEvent(self.display, key, int(down), 0)

    def button(self, button, down):
        if button not in (1, 2, 3, 4, 5) or down == (button in self.buttons):
            return
        (self.buttons.add if down else self.buttons.discard)(button)
        self.xt.XTestFakeButtonEvent(self.display, button, int(down), 0)

    def release(self):
        for code in self.keys:
            self.xt.XTestFakeKeyEvent(self.display, code, 0, 0)
        self.keys.clear()
        for button in list(self.buttons):
            self.button(button, False)
        self.x.XFlush(self.display)

    def apply(self, events):
        if not isinstance(events, list) or len(events) > 80:
            return
        for item in events:
            match item:
                case ['key', str(key), bool(down)]:
                    self.set_key(key, down)
                case ['move', int(x), int(y)]:
                    self.xt.XTestFakeMotionEvent(self.display, 0, min(1279, max(0, x)), min(719, max(0, y)), 0)
                case ['button', int(n), bool(down)] if 1 <= n <= 3:
                    self.button(n, down)
                case ['wheel', int(n)] if n in (-1, 1):
                    self.button(4 if n > 0 else 5, True)
                    self.button(4 if n > 0 else 5, False)
                case ['reset']:
                    self.release()
        self.x.XFlush(self.display)

    def close(self):
        self.release()
        self.x.XCloseDisplay(self.display)


async def stop(process):
    if process and process.returncode is None:
        with contextlib.suppress(ProcessLookupError):
            process.terminate()
            try:
                await asyncio.wait_for(process.wait(), 4)
            except asyncio.TimeoutError:
                process.kill()
                await process.wait()


class Game:
    def __init__(self, args):
        self.args = args
        self.temp = tempfile.TemporaryDirectory(prefix='hanul-phone-')
        self.private = Path(self.temp.name)
        self.process = self.video = self.display = self.reader = self.controls = None
        self.jpeg = None
        self.can_tile = jpeg_tiles.supported()
        self.tiled = False
        self.seq = 0
        self.ready = asyncio.Condition()
        self.lock = asyncio.Lock()
        self.suspended = False
        self.lease = ''
        self.seen = 0
        self.clock = None
        self.log = None
        self.env = {}

    async def start_display(self):
        # No connection to the host's display, Xauthority or desktop, even if we can't start Xvfb.
        auth = self.private / 'auth'
        auth.touch(mode=0o600)
        display = ':' + str(1000 + secrets.randbelow(50000))
        self.env = {'HOME': str(self.private), 'XDG_DATA_HOME': str(self.args.data),
                    'XDG_CACHE_HOME': str(self.private / 'cache'), 'XAUTHORITY': str(auth),
                    'DISPLAY': display, 'LIBGL_ALWAYS_SOFTWARE': '1', 'LP_NUM_THREADS': '4',
                    'PATH': '/usr/bin:/bin', 'LANG': 'C.UTF-8'}
        subprocess.run(['xauth', '-q', '-f', str(auth)], input=f'add {display} . {secrets.token_hex(16)}\n',
                       text=True, check=True, env=self.env)
        self.display = await asyncio.create_subprocess_exec(
            self.args.xvfb, display, '-nolisten', 'tcp', '-noreset', '-auth', str(auth),
            '-screen', '0', '1280x720x24', env=self.env, stdout=self.log, stderr=self.log)
        for _ in range(80):
            await asyncio.sleep(.05)
            if self.display.returncode is not None:
                raise RuntimeError('Could not allocate a private display')
            if Path('/tmp/.X11-unix/X' + display[1:]).exists():
                # Xlib reads this file on initial connection. This process has no other X clients.
                os.environ['XAUTHORITY'] = str(auth)
                self.controls = Controller(display)
                return
        raise RuntimeError('Display startup timed out')

    async def claim(self, tiles=False):
        async with self.lock:
            if not self.display:
                self.args.data.mkdir(mode=0o700, parents=True, exist_ok=True)
                self.log = open(self.args.data / 'session.log', 'wb')
                cfg = self.args.data / 'Heavenspire/settings.cfg'
                if not cfg.exists():
                    cfg.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                    cfg.write_text('[display]\nlow_graphics=false\nbalanced_spatial=false\nvsync=false\nframe_cap=1\nwindow_size=0\n')
                await self.start_display()
                self.clock = asyncio.create_task(self.idle())
            self.controls.release()
            if self.process is None or self.process.returncode is not None:
                self.jpeg = None
                game = self.args.game.resolve()
                self.process = await asyncio.create_subprocess_exec(
                    str(game), '--windowed', '--resolution', '1280x720', '--position', '0,0',
                    '--display-driver', 'x11', '--rendering-driver', 'opengl3', '--audio-driver', 'Dummy',
                    '--', '--lang=ko', env=self.env, cwd=game.parent, stdout=self.log, stderr=self.log)
            elif self.suspended:
                self.process.send_signal(signal.SIGCONT)
            self.suspended = False
            if self.reader is None or self.reader.done():
                self.tiled = self.can_tile and tiles
                self.reader = asyncio.create_task(self.frames())
            self.seen = time.monotonic()
            self.lease = secrets.token_urlsafe(24)
            return self.lease

    async def frames(self):
        video = await asyncio.create_subprocess_exec(
            'ffmpeg', '-nostdin', '-loglevel', 'error', '-f', 'x11grab', '-framerate', '18',
            '-draw_mouse', '0', '-video_size', '1280x720', '-i', self.env['DISPLAY'],
            *(jpeg_tiles.ARGS if self.tiled else []), *jpeg_tiles.ENCODER, env=self.env,
            stdout=asyncio.subprocess.PIPE, stderr=self.log, limit=3*1024*1024)
        self.video = video
        try:
            while self.process.returncode is None and not self.suspended:
                frame = await video.stdout.readuntil(b'\xff\xd9')
                if self.tiled:
                    frame = jpeg_tiles.landscape(frame)
                # Slice restart markers make a blank 720p X display about 28 KiB.
                if frame == self.jpeg or (self.jpeg is None and len(frame) < (35000 if self.tiled else 18000)):
                    continue
                async with self.ready:
                    self.seq += 1
                    self.jpeg = frame
                    self.ready.notify_all()
        except asyncio.IncompleteReadError:
            pass
        except ValueError as error:
            # An incompatible encoder should not keep breaking reconnects.
            self.can_tile = False
            logging.warning("Switching to full frames on reconnect: %s", error)
        finally:
            # A child with a full stdout pipe cannot complete wait() until drained.
            if video.returncode is None:
                with contextlib.suppress(ProcessLookupError):
                    video.terminate()
            await video.communicate()
            self.video = None
            async with self.ready:
                self.ready.notify_all()

    async def idle(self):
        while True:
            await asyncio.sleep(1)
            async with self.lock:
                age = time.monotonic() - self.seen
                if age > 4:
                    self.controls.release()
                if age > 12 and not self.suspended and self.process and self.process.returncode is None:
                    self.suspended = True
                    self.process.send_signal(signal.SIGSTOP)
                    if self.reader:
                        await self.reader
                    self.lease = ''

    def check(self, token):
        if not self.lease or not token or self.lease != token:
            raise web.HTTPConflict()
        if self.process.returncode is not None or self.reader.done():
            raise web.HTTPGone()
        self.seen = time.monotonic()

    async def get_frame(self, token, since):
        self.check(token)
        async with self.ready:
            if self.seq == since or self.jpeg is None:
                with contextlib.suppress(asyncio.TimeoutError):
                    await asyncio.wait_for(self.ready.wait(), 1)
            self.check(token)
            return (self.seq, self.jpeg if self.seq != since else None)

    async def shutdown(self, app):
        if self.clock:
            self.clock.cancel()
        if self.controls:
            self.controls.close()
        if self.process and self.process.returncode is None and self.suspended:
            self.process.send_signal(signal.SIGCONT)
        await stop(self.process)
        if self.reader:
            await self.reader
        await stop(self.display)
        if self.log:
            self.log.close()
        self.temp.cleanup()


def create_app(args):
    game = Game(args)

    @web.middleware
    async def local(request, handler):
        origin = request.headers.get('Origin')
        if origin and urlsplit(origin).netloc not in args.origins:
            raise web.HTTPForbidden()
        if request.method == 'POST' and (not origin or request.headers.get('X-Hanul') is None):
            raise web.HTTPForbidden()
        response = await handler(request)
        if not response.prepared:
            response.headers.update({'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff',
                'Content-Security-Policy': "default-src 'self'; img-src 'self' blob:; connect-src 'self'; object-src 'none'; base-uri 'none'",
                'Referrer-Policy': 'no-referrer'})
        return response

    async def static(req):
        return web.FileResponse(PUBLIC[req.path])

    async def start(req):
        return web.json_response({'lease': await game.claim(req.query.get('tiles') == '1')})

    async def input_batch(req):
        events = await req.json()
        # A new device can take over while the preceding request uploads.
        game.check(req.headers.get('X-Hanul'))
        game.controls.apply(events)
        return web.Response(status=204)

    async def frame(req):
        seq, image = await game.get_frame(req.headers.get('X-Hanul'), int(req.query.get('after','-1')))
        return web.Response(body=image, status=200 if image else 204, content_type='image/jpeg',
                            headers={'X-Frame':str(seq)})

    async def socket(req):
        ws = web.WebSocketResponse(max_msg_size=8192, heartbeat=12)
        await ws.prepare(req)
        token = await ws.receive_str(timeout=6)
        game.check(token)
        await ws.send_str('ready')
        slots = asyncio.BoundedSemaphore(2)
        async def paint():
            last = -1
            tiles = game.tiled and req.query.get('tiles') == '1'
            previous = []
            try:
                while not ws.closed:
                    await asyncio.wait_for(slots.acquire(), 5)
                    last, image = await game.get_frame(token, last)
                    if image:
                        if tiles:
                            image, previous = jpeg_tiles.packet(image, previous)
                        await ws.send_bytes(image)
                    else:
                        await ws.send_str('live')
                        slots.release()
            except (web.HTTPException, TimeoutError, ConnectionError):
                await ws.close()
        send = asyncio.create_task(paint())
        try:
            async for message in ws:
                if message.type != WSMsgType.TEXT:
                    break
                game.check(token)
                if message.data == 'ack':
                    with contextlib.suppress(ValueError):
                        slots.release()
                else:
                    game.controls.apply(json.loads(message.data))
        except (web.HTTPException, ValueError):
            await ws.close()
        finally:
            send.cancel()
            if token == game.lease:
                game.controls.release()
        return ws

    app = web.Application(middlewares=[local], client_max_size=8192)
    for resource in PUBLIC:
        app.router.add_get(resource, static)
    app.router.add_post('/start', start)
    app.router.add_get('/frame', frame)
    app.router.add_post('/input', input_batch)
    app.router.add_get('/live', socket)
    app.on_cleanup.append(game.shutdown)
    return app


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--game', type=Path, required=True)
    parser.add_argument('--data', type=Path, required=True)
    parser.add_argument('--port', type=int, default=3000)
    parser.add_argument('--xvfb', default=shutil.which('Xvfb'))
    args = parser.parse_args()
    if not args.xvfb or not os.access(args.game, os.X_OK):
        parser.error('Pass a Linux game executable and the Xvfb binary.')
    args.game = args.game.absolute()
    args.data = args.data.resolve()
    preview = os.environ.get('CODEX_PREVIEW_HOST')
    args.origins = {preview} if preview else {f'localhost:{args.port}', f'127.0.0.1:{args.port}'}
    logging.basicConfig(level=logging.WARNING)
    web.run_app(create_app(args), host='0.0.0.0' if preview else '127.0.0.1', port=args.port, access_log=None)
