"""Phone input and single-device session tests. No desktop, X display or saved game is used."""
import asyncio
import shutil
import signal
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import AsyncMock, Mock, patch

from aiohttp import web
from aiohttp.test_utils import TestClient, TestServer

if __package__:
    from . import play
else:
    import play


def input_stream():
    stream = Mock()
    stream.is_closing.return_value = False
    stream.transport.get_write_buffer_size.return_value = 0
    return stream


class PhoneInput(unittest.TestCase):
    def setUp(self):
        self.controller = play.Controller()
        self.stream = self.controller.pipe = input_stream()

    def test_fingers_and_keyboard(self):
        self.controller.prompt = 'edit:0'
        self.controller.apply([['size', 556], ['d', 0, 0, 0], ['m', 0, 44.1, 80],
                               ['d', 15, 360, 556], ['u', 15, 360, 556], ['c', 0, 0, 0],
                               ['name', ' 달빛 '], ['back'], ['reset']])
        self.stream.write.assert_called_once_with(
            'size 556\nd 0 0.00 0.00\nm 0 44.10 80.00\nd 15 360.00 556.00\n'
            'u 15 360.00 556.00\nc 0 0.00 0.00\nname 달빛\nback\nreset\n'.encode())
        self.assertEqual(self.controller.prompt, '')

    def test_command_input_uses_phone_keyboard_limit(self):
        self.controller.prompt = 'edit:3'
        self.controller.apply([['name', '남쪽 산길에서 은화를 벌 수 있는 일']])
        self.assertEqual(self.controller.prompt, '')
        for value in ('가' * 49, '🌙' * 25, '지도\nback'):
            with self.assertRaises(ValueError):
                play.phone_line(['name', value], 'edit:2')

    def test_invalid_event_drops_entire_batch(self):
        for invalid in (['size', 555], ['size', 801], ['size', 700.0], ['back', 'x'],
                        ['d', True, 1, 2], ['d', 16, 15, 4], ['m', 0, 361, 3], ['u', 0, 1, 801],
                        ['m', 9, float('nan'), 50], ['m', 0, 10, float('inf')], ['u', 0, -1, 0],
                        ['name', '가\nback'], ['name', ' '], ['name', '가' * 17], ['name', 3],
                        None, [], {}, 'reset', ['c', 0], ['tap', 0, 0, 0]):
            with self.subTest(event=invalid), self.assertRaises(ValueError):
                self.controller.apply([['d', 1, 15, 40], invalid])
        with self.assertRaises(ValueError):
            self.controller.apply([['reset']] * 65)
        self.stream.write.assert_not_called()

    def test_cancel_on_disconnect_or_backpressure(self):
        self.stream.transport.get_write_buffer_size.return_value = 65537
        with self.assertRaises(web.HTTPTooManyRequests):
            self.controller.apply([['d', 4, 1, 1]])
        self.stream.write.assert_called_once_with(b'reset\n')
        self.stream.is_closing.return_value = True
        with self.assertRaises(web.HTTPGone):
            self.controller.apply([['back']])


class ExportOutput(unittest.IsolatedAsyncioTestCase):
    @unittest.skipUnless(sys.platform == 'linux' and shutil.which('stdbuf'), 'Linux streaming host')
    async def test_release_sends_signals_before_exit(self):
        # Write through libc, like the export, then wait for the other end.
        # A fully buffered stdout pipe would deadlock at the first signal.
        command = play.game_command(sys.executable)
        stub = """
import ctypes, sys
for line in (b'Phone frame ready', b'Phone edit 0'):
    ctypes.CDLL(None).puts(line)
    sys.stdin.buffer.read(1)
"""
        child = await asyncio.create_subprocess_exec(
            *command[:command.index('--windowed')], '-c', stub,
            stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE)
        try:
            for expected in (b'Phone frame ready\n', b'Phone edit 0\n'):
                self.assertEqual(await asyncio.wait_for(child.stdout.readline(), 3), expected)
                child.stdin.write(b'\n')
                await child.stdin.drain()
            self.assertEqual(await asyncio.wait_for(child.wait(), 3), 0)
        finally:
            await play.stop(child)


class PhoneRoutes(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        args = SimpleNamespace(origins={'game.example'})
        with patch.object(play.jpeg_tiles, 'supported', return_value=False):
            self.game = play.Game(args)
        with patch.object(play, 'Game', return_value=self.game):
            app = play.create_app(args)
        self.client = TestClient(TestServer(app))
        await self.client.start_server()
        self.game.lease = 'new-tab'
        self.game.process = Mock(returncode=None)
        self.game.controls.pipe = input_stream()
        self.game.reader = asyncio.get_running_loop().create_future()
        self.headers = {'Origin': 'https://game.example', 'X-Hanul': self.game.lease}

    async def asyncTearDown(self):
        self.game.process = None
        self.game.reader = None
        await self.client.close()

    async def test_tab_switch_does_not_allow_stale_events(self):
        old = {**self.headers, 'X-Hanul': 'old-tab'}
        for endpoint in ('/input', '/pause'):
            response = await self.client.post(endpoint, json=[['back']], headers=old)
            self.assertEqual(response.status, 409)
        self.game.process.send_signal.assert_not_called()
        self.game.controls.pipe.write.assert_not_called()
        response = await self.client.post('/input', json=[['back']], headers=self.headers)
        self.assertEqual(response.status, 204)
        self.game.controls.pipe.write.assert_called_once_with(b'back\n')

    async def test_pause_releases_input_and_invalidates_lease(self):
        reader = self.game.reader
        def on_signal(_):
            reader.set_result(None)
        self.game.process.send_signal.side_effect = on_signal
        response = await self.client.post('/pause', headers=self.headers)
        self.assertEqual(response.status, 204)
        self.assertTrue(self.game.suspended)
        self.game.process.send_signal.assert_called_once_with(signal.SIGSTOP)
        self.game.controls.pipe.write.assert_called_once_with(b'reset\n')
        response = await self.client.get('/frame', headers=self.headers)
        self.assertEqual(response.status, 409)

    async def test_start_checks_origin_and_display_height(self):
        self.game.claim = AsyncMock(return_value='test-lease')
        for headers in ({}, {'Origin': 'https://game.example'}, {**self.headers, 'Origin': 'https://elsewhere.example'}):
            response = await self.client.post('/start', headers=headers)
            self.assertEqual(response.status, 403)
        for height in ('', '800.0', '5560', '801', '-2', '９００'):
            response = await self.client.post('/start', params={'height': height}, headers=self.headers)
            self.assertEqual(response.status, 400)
        self.game.claim.assert_not_awaited()
        response = await self.client.post('/start?tiles=1&height=800', headers=self.headers)
        self.assertEqual(await response.json(), {'lease': 'test-lease'})
        self.game.claim.assert_awaited_once_with(True, 800)
        self.assertEqual(response.headers['Cache-Control'], 'no-store')


if __name__ == '__main__':
    unittest.main()
