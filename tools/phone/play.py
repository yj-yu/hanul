#!/usr/bin/env python3
"""Personal phone controller for one Linux Hanul build and its own private X display."""
import argparse
import asyncio
import contextlib
import json
import logging
import os
from pathlib import Path
import secrets
import shutil
import signal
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
UI = ROOT / 'ui'
PUBLIC = {'/': UI / 'index.html', '/play.css': UI / 'play.css', '/play.js': UI / 'play.js',
          '/cover.png': ROOT.parents[1] / 'client/assets/keyart/phone_dawn.png',
          '/title.ttf': ROOT.parents[1] / 'client/assets/fonts/SongMyung-Regular.ttf',
          **{f'/icon-{n}.png': ROOT / f'icon-{n}.png' for n in (180, 192, 512)},
          '/mark.svg': ROOT / 'mark.svg', '/manifest.webmanifest': UI / 'manifest.webmanifest'}
RESOLUTION = f'{jpeg_tiles.WIDTH}x{jpeg_tiles.HEIGHT}'


def game_command(game):
    # In the Linux export, Godot buffers stdout when it isn't a terminal.
    # The first frame and text prompts must arrive while the game is running.
    return ('stdbuf', '-oL', str(game), '--windowed', '--resolution', RESOLUTION,
            '--position', '0,0', '--display-driver', 'x11', '--rendering-driver', 'opengl3',
            '--audio-driver', 'Dummy', '--', '--lang=ko', '--touch', '--phone-stream')


def phone_line(event, prompt=''):
    """Validate whole events, including width, before writing to the child."""
    if type(event) is not list or not event or type(event[0]) is not str:
        raise ValueError('Expected an input event')
    kind = event[0]
    if kind in ('d', 'm', 'u', 'c') and len(event) == 4:
        _, finger, x, y = event
        if (type(finger) is int and 0 <= finger < 16 and type(x) in (int, float) and 0 <= x <= 360
                and type(y) in (int, float) and 0 <= y <= 800):
            return f'{kind} {finger} {x:.2f} {y:.2f}'
    if kind == 'size' and len(event) == 2 and type(event[1]) is int and 556 <= event[1] <= 800:
        return f'size {event[1]}'
    if kind in ('back', 'reset', 'cancel-name') and len(event) == 1:
        return kind
    if kind == 'name' and len(event) == 2 and type(event[1]) is str:
        name = event[1]
        limit = 48 if prompt in ('edit:2', 'edit:3', 'edit:4') else 16
        if name.isprintable() and len(name.encode('utf-16-le')) <= limit*2 and name.strip():
            return 'name ' + name.strip()
    raise ValueError('Invalid touch, layout or name')


class Controller:
    """Write only to our own game's standard input, never to the desktop."""
    def __init__(self):
        self.pipe = None
        self.prompt = ''
        self.painted = False

    def release(self):
        if self.pipe and not self.pipe.is_closing():
            self.pipe.write(b'reset\n')

    def apply(self, events):
        if type(events) is not list or len(events) > 64:
            raise ValueError('Invalid event batch')
        if not self.pipe or self.pipe.is_closing():
            raise web.HTTPGone()
        lines = [phone_line(event, self.prompt) for event in events]
        if self.pipe.transport.get_write_buffer_size() > 65536:
            self.release()
            raise web.HTTPTooManyRequests()
        if any(line == 'cancel-name' or line.startswith('name ') for line in lines):
            self.prompt = ''
        if lines:
            self.pipe.write(('\n'.join(lines) + '\n').encode('utf-8'))

    async def read_log(self, process, output):
        while line := await process.stdout.readline():
            request = line.strip()
            if request == b'Phone frame ready' and self.pipe is process.stdin:
                self.painted = True
            if request in (b'Phone edit 0', b'Phone edit 1', b'Phone edit 2', b'Phone edit 3', b'Phone edit 4') and self.pipe is process.stdin:
                self.prompt = 'edit:' + chr(request[-1])
            output.write(line)
            output.flush()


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
        self.process = self.video = self.display = self.reader = self.console = None
        self.controls = Controller()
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
            '-screen', '0', RESOLUTION + 'x24', env=self.env, stdout=self.log, stderr=self.log)
        for _ in range(80):
            await asyncio.sleep(.05)
            if self.display.returncode is not None:
                raise RuntimeError('Could not allocate a private display')
            if Path('/tmp/.X11-unix/X' + display[1:]).exists():
                return
        raise RuntimeError('Display startup timed out')

    async def claim(self, tiles=False, height=720):
        async with self.lock:
            if not self.display:
                self.args.data.mkdir(mode=0o700, parents=True, exist_ok=True)
                self.log = open(self.args.data / 'session.log', 'wb', buffering=0)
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
                    *game_command(game), env=self.env, cwd=game.parent,
                    stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE, stderr=self.log, limit=1024*1024)
                self.controls.prompt = ''
                self.controls.painted = False
                self.controls.pipe = self.process.stdin
                self.console = asyncio.create_task(self.controls.read_log(self.process, self.log))
            elif self.suspended:
                self.process.send_signal(signal.SIGCONT)
            self.suspended = False
            self.controls.apply([['size', height]])
            if self.reader is None or self.reader.done():
                self.tiled = self.can_tile and tiles
                self.reader = asyncio.create_task(self.frames())
            self.seen = time.monotonic()
            self.lease = secrets.token_urlsafe(24)
            return self.lease

    async def frames(self):
        video = await asyncio.create_subprocess_exec(
            'ffmpeg', '-nostdin', '-loglevel', 'error', '-f', 'x11grab', '-framerate', '22',
            '-draw_mouse', '0', '-video_size', RESOLUTION, '-i', self.env['DISPLAY'],
            *(jpeg_tiles.ARGS if self.tiled else []), *jpeg_tiles.ENCODER, env=self.env,
            stdout=asyncio.subprocess.PIPE, stderr=self.log, limit=3*1024*1024)
        self.video = video
        try:
            while self.process.returncode is None and not self.suspended:
                frame = await video.stdout.readuntil(b'\xff\xd9')
                if self.tiled:
                    frame = jpeg_tiles.restore_frame(frame)
                # Slice restart markers make the initial blank private display about 35 KiB.
                if not self.controls.painted or frame == self.jpeg or (self.jpeg is None and len(frame) < (44000 if self.tiled else 21500)):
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
                if age > 4 and not self.suspended:
                    self.controls.release()
                if age > 12 and not self.suspended:
                    await self.suspend()

    async def suspend(self):
        """Called under lock. Stop simulation and capture together when the phone leaves."""
        self.lease = ''
        if not self.process or self.process.returncode is not None or self.suspended:
            return
        self.suspended = True
        self.controls.release()
        with contextlib.suppress(ProcessLookupError):
            self.process.send_signal(signal.SIGSTOP)
        if self.reader:
            await self.reader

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
        self.controls.release()
        if self.process and self.process.returncode is None and self.suspended:
            self.process.send_signal(signal.SIGCONT)
        await stop(self.process)
        if self.console:
            await self.console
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
            response.headers.update({'Cache-Control': 'private, no-cache' if request.path in PUBLIC else 'no-store',
                'X-Content-Type-Options': 'nosniff',
                'Content-Security-Policy': "default-src 'self'; img-src 'self' blob:; connect-src 'self'; object-src 'none'; base-uri 'none'",
                'Referrer-Policy': 'no-referrer'})
        return response

    async def static(req):
        return web.FileResponse(PUBLIC[req.path])

    async def start(req):
        height = req.query.get('height', '720')
        if not height.isascii() or not height.isdecimal() or len(height) != 3 or not 556 <= int(height) <= 800:
            raise web.HTTPBadRequest()
        return web.json_response({'lease': await game.claim(req.query.get('tiles') == '1', int(height))})

    async def pause(req):
        # Safari may deliver a keepalive POST after another tab has taken over.
        async with game.lock:
            game.check(req.headers.get('X-Hanul'))
            await game.suspend()
        return web.Response(status=204)

    async def input_batch(req):
        try:
            events = await req.json()
            # A new device can take over while the preceding request uploads.
            game.check(req.headers.get('X-Hanul'))
            game.controls.apply(events)
        except (ValueError, RecursionError):
            raise web.HTTPBadRequest()
        return web.Response(status=204)

    async def frame(req):
        try:
            since = int(req.query.get('after', '-1'))
        except ValueError:
            raise web.HTTPBadRequest()
        seq, image = await game.get_frame(req.headers.get('X-Hanul'), since)
        return web.Response(body=image, status=200 if image else 204, content_type='image/jpeg',
                            headers={'X-Frame':str(seq), 'X-Edit': game.controls.prompt})

    async def socket(req):
        ws = web.WebSocketResponse(max_msg_size=8192, heartbeat=12)
        await ws.prepare(req)
        try:
            token = await ws.receive_str(timeout=6)
            game.check(token)
        except (web.HTTPException, TypeError, TimeoutError, ConnectionError):
            await ws.close()
            return ws
        await ws.send_str('ready')
        slots = asyncio.BoundedSemaphore(2)
        async def paint():
            last = -1
            tiles = game.tiled and req.query.get('tiles') == '1'
            previous = []
            prompt = ''
            try:
                while not ws.closed:
                    await asyncio.wait_for(slots.acquire(), 5)
                    last, image = await game.get_frame(token, last)
                    if game.controls.prompt != prompt:
                        prompt = game.controls.prompt
                        if prompt:
                            await ws.send_str(prompt)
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
        except (web.HTTPException, ValueError, RecursionError):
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
    app.router.add_post('/pause', pause)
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
    if not shutil.which('stdbuf', path='/usr/bin:/bin'):
        parser.error('Install GNU coreutils for line-buffered game events.')
    args.game = args.game.absolute()
    args.data = args.data.resolve()
    preview = os.environ.get('CODEX_PREVIEW_HOST')
    args.origins = {preview} if preview else {f'localhost:{args.port}', f'127.0.0.1:{args.port}'}
    logging.basicConfig(level=logging.WARNING)
    web.run_app(create_app(args), host='0.0.0.0' if preview else '127.0.0.1', port=args.port, access_log=None)
