"""Send only changed JPEG restart intervals over an ordered WebSocket.

One 80 x 16 tile is a row of ten 8 x 16 MCUs in FFmpeg's 4:4:4 MJPEG.
Stacking the tiles before encoding puts a restart marker after each one.
The MCU order stays the same in the normal 720 x 1600 frame. Only the
dimensions in the baseline JPEG header need restoring. No second encode.
"""
import re
import struct
import subprocess

WIDTH, HEIGHT = 720, 1600
COLUMNS = 9
ROWS = HEIGHT // 16
COUNT = COLUMNS * ROWS
TILE_WIDTH = WIDTH // COLUMNS
ARGS = ['-vf', f'format=yuvj444p,untile={COLUMNS}x{ROWS},tile=1x{COUNT}', '-thread_type', 'slice']
ENCODER = ['-an', '-filter_threads', '1', '-threads', '2', '-c:v', 'mjpeg', '-q:v', '3',
           '-pix_fmt', 'yuvj444p', '-f', 'image2pipe', 'pipe:1']
SOF = b'\xff\xc0\x00\x11\x08'
STACK = struct.pack('>HH', HEIGHT * COLUMNS, TILE_WIDTH)
NORMAL = struct.pack('>HH', HEIGHT, WIDTH)
DRI = b'\xff\xdd\x00\x04' + struct.pack('>H', TILE_WIDTH // 8)
RESTART = re.compile(rb'\xff[\xd0-\xd7]')
HEADER = struct.Struct(f'>{COUNT + 1}H')


def restore_frame(frame):
    """Only accept the layout we tested. Never expose a tall filmstrip to the player."""
    at = frame.find(SOF + STACK, 0, 2048)
    if at < 0 or DRI not in frame[:2048]:
        raise ValueError('Unexpected MJPEG layout')
    at += len(SOF)
    return frame[:at] + NORMAL + frame[at+4:]


def packet(frame, previous):
    # Keep each restart marker attached. Recombining these chunks is byte-exact.
    parts = []
    start = 0
    for match in RESTART.finditer(frame):
        parts.append(frame[start:match.end()])
        start = match.end()
    parts.append(frame[start:])
    if len(parts) != COUNT or any(len(p) > 65535 for p in parts):
        return frame, []
    changed = [a if a != b else b'' for a, b in zip(parts, previous)] if previous else parts
    # Big-endian uint16 count, then one uint16 length per part. Zero reuses a
    # part of the previous *sent* frame, even if the encoder skipped frames.
    return HEADER.pack(COUNT, *map(len, changed)) + b''.join(changed), parts


def supported():
    # Older FFmpeg builds can omit slice markers or choose different MCU sizes.
    # In that case keep full-frame MJPEG for both transports.
    try:
        sample = subprocess.run(
            ['ffmpeg', '-nostdin', '-loglevel', 'error', '-f', 'rawvideo', '-pix_fmt', 'bgr0',
             '-video_size', f'{WIDTH}x{HEIGHT}', '-i', 'pipe:0', *ARGS, *ENCODER],
            input=bytes(WIDTH * HEIGHT * 4), stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            check=True, timeout=5).stdout
        _, parts = packet(restore_frame(sample), [])
        return len(parts) == COUNT and sample.count(b'\xff\xd9') == 1
    except (OSError, subprocess.SubprocessError, ValueError):
        return False
