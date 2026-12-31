"""Regression checks for the private phone player's full and differential frames."""
import subprocess
import unittest
from unittest.mock import patch

if __package__:
    from . import jpeg_tiles as fmt
else:
    import jpeg_tiles as fmt


def run_ffmpeg(args, data=None):
    return subprocess.run(['ffmpeg', '-nostdin', '-v', 'error', *args], input=data,
                          stdout=subprocess.PIPE, check=True).stdout


def decode(packet, tiles):
    if packet.startswith(b'\xff\xd8'):
        return packet, []
    count, *sizes = fmt.HEADER.unpack_from(packet)
    assert count == fmt.COUNT
    position = fmt.HEADER.size
    current = []
    for index, size in enumerate(sizes):
        current.append(packet[position:position+size] if size else tiles[index])
        position += size
    assert position == len(packet)
    return b''.join(current), current


class TileTests(unittest.TestCase):
    def test_no_slice_support(self):
        with patch.object(subprocess, 'run', side_effect=FileNotFoundError):
            self.assertFalse(fmt.supported())
        raw = b'\xff\xd8ordinary jpeg\xff\xd9'
        self.assertEqual(fmt.packet(raw, []), (raw, []))
        with self.assertRaises(ValueError):
            fmt.restore_frame(raw)

    def test_packet_boundaries_and_new_connection(self):
        def frame(value):
            return b'\xff\xd8' + b''.join(bytes([255, 208+i%8]) + (value if i == 6 else b'\xff\x00')
                                           for i in range(fmt.COUNT-1)) + b'\xff\xd9'
        sent = received = []
        for value in (b'small', b'more text', b'more text', b'\x00'):
            image = frame(value)
            data, sent = fmt.packet(image, sent)
            check, received = decode(data, received)
            self.assertEqual(image, check)
        data, _ = fmt.packet(image, [])
        self.assertEqual(image, decode(data, [])[0])

    def test_rgb_matches_complete_frames(self):
        if not fmt.supported():
            self.skipTest('Full-frame fallback in use')
        dims = f'{fmt.WIDTH}x{fmt.HEIGHT}'
        raw = run_ffmpeg(['-f', 'lavfi', '-i', f'testsrc2=size={dims}:rate=18',
                          '-frames:v', '4', '-pix_fmt', 'bgr0', '-f', 'rawvideo', '-'])
        def encode(extra):
            data = run_ffmpeg(['-f', 'rawvideo', '-pix_fmt', 'bgr0', '-video_size', dims, '-framerate', '18',
                               '-i', 'pipe:0', *extra, *fmt.ENCODER], raw)
            frames = [b + b'\xff\xd9' for b in data.split(b'\xff\xd9')[:-1]]
            self.assertEqual(len(frames), 4)
            return frames
        def pixels(image):
            return run_ffmpeg(['-f', 'mjpeg', '-i', 'pipe:0', '-pix_fmt', 'rgb24', '-f', 'rawvideo', '-'], image)
        baseline = encode([])
        tiled = [fmt.restore_frame(blob) for blob in encode(fmt.ARGS)]
        sent = received = []
        for index in (0, 2, 3):  # A slow phone can miss an intermediate frame.
            data, sent = fmt.packet(tiled[index], sent)
            image, received = decode(data, received)
            self.assertEqual(len(sent), fmt.COUNT)
            self.assertTrue(tiled[index] == image)
            self.assertTrue(pixels(baseline[index]) == pixels(image))
        self.assertLess(len(data), len(tiled[index]))


if __name__ == '__main__':
    unittest.main()
