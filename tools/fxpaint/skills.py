"""Generals' skill effects, one animation per sim skill kind, each in two layers:

- `<kind>` is painted in the kind's own deliberate palette (gold seal, red-orange war fire, violet dread, white-hot
  steel, grey-blue mist), stepped along hue-shifted ramps and faded out with ordered dithering, never alpha gradients.
- `<kind>_glow` is painted pale, and the client tints it with the culture's accent colour, so the same kind reads
  differently for each culture that names it (a gold seal with jade pillars for one, crimson pillars for another).

Ground effects (seal, fog, shockwave) are drawn in perspective as flat ellipses centred on the general's feet; the frame's
bottom edge sits a few pixels below the feet so the client anchors them at feet + (0, h/2).
"""
from __future__ import annotations

import math
import random

from PIL import Image

from pixel import ramp

BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
PALE = (246, 244, 236)


def new(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), (0, 0, 0, 0))


def put(img: Image.Image, x: int, y: int, c, keep: float = 1.0, a: int = 255) -> None:
    """Puts a pixel where the ordered dither keeps it: `keep` 1 is solid, 0.5 a checker, 0 nothing."""
    x, y = int(x), int(y)
    if not (0 <= x < img.width and 0 <= y < img.height):
        return
    if BAYER[y % 4][x % 4] >= keep * 16:
        return
    img.putpixel((x, y), (*c, a))


def ellipse(img: Image.Image, cx: float, cy: float, rx: float, ry: float, c, keep: float = 1.0, width: float = 1.0,
            arc: tuple[float, float] = (0.0, 360.0)) -> None:
    """A one-or-more pixel ring in perspective (ry about rx/2), optionally only an arc of it, in degrees."""
    steps = max(24, int(rx * 8))
    for i in range(steps):
        a = arc[0] + (arc[1] - arc[0]) * i / steps
        t = math.radians(a)
        for w in range(max(1, round(width))):
            put(img, round(cx + (rx - w) * math.cos(t)), round(cy + (ry - w * ry / rx) * math.sin(t)), c, keep)


# ------------------------------------------------------------------ bind: a seal of the formation drawn on the ground

GOLD = (236, 190, 84)


def bind(frame: int) -> tuple[Image.Image, Image.Image]:
    w, h = 76, 40
    base, glow = new(w, h), new(w, h)
    cx, cy = w / 2, h / 2 + 2
    fade = [1.0, 1.0, 1.0, 1.0, 0.6, 0.3][frame]
    grow = [0.45, 0.8, 1.0, 1.0, 1.0, 1.0][frame]
    rx = 34 * grow
    # Outer ring draws itself round in the first frames, then holds; the inner ring turns the other way.
    sweep = [140, 300, 360, 360, 360, 360][frame]
    ellipse(base, cx, cy, rx, rx * 0.45, ramp(GOLD, -0.3), fade, width=2, arc=(-90, -90 + sweep))
    ellipse(base, cx, cy - 1, rx - 1, rx * 0.45 - 1, ramp(GOLD, 0.2), fade, arc=(-90, -90 + sweep))
    if frame >= 1:
        ellipse(base, cx, cy, rx * 0.62, rx * 0.28, GOLD, fade, arc=(90, 90 + sweep))
    # Eight rune ticks between the rings, lit one after another.
    for k in range(8):
        if k > frame * 3:
            continue
        t = math.radians(k * 45 + 22.5)
        x = cx + rx * 0.81 * math.cos(t)
        y = cy + rx * 0.36 * math.sin(t)
        for dx, dy in ((0, 0), (0, -1), (1, 0), (-1, -1)):
            put(base, x + dx, y + dy, ramp(GOLD, 0.45) if frame == 3 else GOLD, fade)
    # Glow: four pillars of light rising at the cardinal points, tallest at the flash, then thinning.
    if frame >= 2:
        tall = [0, 0, 10, 18, 14, 8][frame]
        for k in range(4):
            t = math.radians(k * 90 + 45)
            px = round(cx + rx * 0.81 * math.cos(t))
            py = round(cy + rx * 0.36 * math.sin(t))
            for y in range(tall):
                keep = fade * (1 - y / max(1, tall)) + 0.15
                put(glow, px, py - y, PALE, keep)
                put(glow, px + 1, py - y, ramp(PALE, -0.15), keep * 0.7)
        ellipse(glow, cx, cy, rx * 0.62, rx * 0.28, PALE, 0.5 * fade, arc=(0, 360))
    return base, glow


# ------------------------------------------------------------------ fervour: war fire rising round the general

FIRE = [(255, 240, 170), (252, 196, 84), (234, 112, 46), (176, 52, 44)]


def fervour(frame: int) -> tuple[Image.Image, Image.Image]:
    w, h = 44, 60
    base, glow = new(w, h), new(w, h)
    rng = random.Random(40 + frame)
    cx, foot = w / 2, h - 6
    rise = [10, 26, 40, 50, 52, 46][frame]
    fade = [1.0, 1.0, 1.0, 0.85, 0.55, 0.3][frame]
    # Tongues of flame on a ring round the feet, the back ones shorter; each tongue shades from a white-hot root to a
    # dark red tip, and leans with the frame so the fire licks upward.
    for k in range(8):
        t = math.radians(k * 45 + frame * 9)
        bx = cx + 13 * math.cos(t)
        by = foot + 5 * math.sin(t)
        tall = rise * (0.6 + 0.4 * (math.sin(t) + 1) / 2) * (0.85 + 0.3 * rng.random())
        lean = math.sin(frame * 1.3 + k) * 3
        for y in range(int(tall)):
            u = y / max(1, tall)
            # A teardrop: widest a third of the way up, licking to a point; solid, with only the tip dithered away.
            half = 3.2 * math.sin(math.pi * min(1.0, 0.25 + u * 0.9)) * (1 - u * 0.5)
            colour = FIRE[min(3, int(u * 3.6))]
            keep = fade if u < 0.7 else fade * (1.6 - u * 1.2)
            x0 = bx + lean * u * u
            for dx in range(-round(half), round(half) + 1):
                c = colour if abs(dx) < half - 0.8 else FIRE[min(3, int(u * 3.6) + 1)]
                put(base, x0 + dx, by - y, c, keep)
    # A ground ring of embers.
    ellipse(base, cx, foot, 16, 6, FIRE[2], fade * 0.8, arc=(0, 360))
    # Glow: sparks flying up, and a pale column at the heart.
    for s in range(26):
        sx = cx + rng.uniform(-16, 16)
        sy = foot - rng.uniform(0.2, 1.0) * rise
        put(glow, sx, sy, PALE, fade)
        if rng.random() < 0.4:
            put(glow, sx, sy + 1, ramp(PALE, -0.2), fade * 0.6)
    for y in range(int(rise * 0.7)):
        put(glow, cx, foot - y, PALE, fade * (1 - y / rise) * 0.8)
    return base, glow


# ------------------------------------------------------------------ terror: a wave of dread rolling outward

DREAD = (96, 46, 120)


def terror(frame: int) -> tuple[Image.Image, Image.Image]:
    w, h = 80, 48
    base, glow = new(w, h), new(w, h)
    rng = random.Random(70 + frame)
    cx, cy = w / 2, h / 2 + 6
    r = [8, 16, 24, 31, 36, 38][frame]
    fade = [1.0, 1.0, 0.95, 0.75, 0.5, 0.25][frame]
    # Puffs of dark smoke ride the ring, each a lit top and a deep violet underside.
    for k in range(18):
        t = math.radians(k * 20 + rng.uniform(-6, 6))
        px = cx + r * math.cos(t)
        py = cy + r * 0.42 * math.sin(t)
        size = 2 + (k % 3)
        for dy in range(-size, size + 1):
            for dx in range(-size - 1, size + 2):
                if dx * dx + dy * dy * 1.6 > size * size + 1:
                    continue
                c = ramp(DREAD, 0.25) if dy < -size / 2 else ramp(DREAD, -0.35) if dy > size / 3 else DREAD
                put(base, px + dx, py + dy - size / 2, c, fade)
    # Spikes of shadow thrown out from the general in the first frames.
    if frame <= 2:
        for k in range(10):
            t = math.radians(k * 36 + 18)
            for s in range(r // 2):
                put(base, cx + s * 2 * math.cos(t), cy + s * 0.84 * math.sin(t) - 2, ramp(DREAD, -0.5), 1 - s / r)
    # Glow: a few pale wisps that twist upward off the ring, like faces in smoke.
    for k in range(6):
        t = math.radians(k * 60 + frame * 14)
        px = cx + r * math.cos(t)
        py = cy + r * 0.42 * math.sin(t) - 3
        for s in range(6):
            put(glow, px + math.sin(s * 0.9 + k) * 1.5, py - s * 2, PALE, fade * (1 - s / 7))
    return base, glow


# ------------------------------------------------------------------ sweep: a whirlwind of steel round the general

STEEL = (250, 246, 232)
HOT = (244, 120, 70)


def sweep(frame: int) -> tuple[Image.Image, Image.Image]:
    w, h = 76, 44
    base, glow = new(w, h), new(w, h)
    cx, cy = w / 2, h / 2 + 2
    rx, ry = 32, 15
    head = -90 + frame * 90
    fade = [1.0, 1.0, 1.0, 0.8, 0.45][frame]
    # The blade's leading edge is a thick white crescent; behind it the trail cools to orange and breaks into dither.
    for i in range(320):
        back = i / 320 * 200
        a = math.radians(head - back)
        u = back / 200
        keep = fade if u < 0.45 else fade * (1.5 - u * 1.2)
        thick = max(1, round(6 * (1 - u) ** 1.3))
        for wdt in range(thick):
            x = cx + (rx - wdt) * math.cos(a)
            y = cy + (ry - wdt * 0.5) * math.sin(a)
            c = STEEL if u < 0.15 else ramp(STEEL, -0.2) if u < 0.35 else HOT if u < 0.7 else ramp(HOT, -0.3)
            put(base, x, y, c, keep)
    # Dust kicked up along the ground ring.
    for k in range(10):
        t = math.radians(head - k * 24)
        put(base, cx + (rx + 2) * math.cos(t), cy + (ry + 2) * math.sin(t) + 2, (186, 164, 130), fade * (1 - k / 10))
    # Glow: an inner speed ring and the flash where the edge is.
    ellipse(glow, cx, cy, rx - 6, ry - 3, PALE, 0.45 * fade, arc=(head - 160, head))
    t = math.radians(head)
    hx, hy = cx + rx * math.cos(t), cy + ry * math.sin(t)
    for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (2, 0), (-2, 0)):
        put(glow, hx + dx, hy + dy, PALE, fade)
    return base, glow


# ------------------------------------------------------------------ fog: mist that boils out and hangs

MIST = (198, 208, 222)


def fog(frame: int) -> tuple[Image.Image, Image.Image]:
    w, h = 88, 44
    base, glow = new(w, h), new(w, h)
    rng = random.Random(90)
    cx, cy = w / 2, h / 2 + 4
    spread = [0.35, 0.6, 0.8, 0.92, 1.0, 1.0][frame]
    fade = [0.85, 0.9, 0.85, 0.7, 0.5, 0.3][frame]
    # A ring of soft billows, each top-lit, thinning by dither toward its edge so the field shows through.
    puffs = [(rng.uniform(0, 360), rng.uniform(0.35, 1.0), rng.uniform(5, 9)) for _ in range(22)]
    for ang, dist, size in puffs:
        t = math.radians(ang)
        px = cx + 38 * dist * spread * math.cos(t)
        py = cy + 16 * dist * spread * math.sin(t)
        s = size * (0.6 + 0.4 * spread)
        for dy in range(-int(s), int(s) + 1):
            for dx in range(-int(s * 1.4), int(s * 1.4) + 1):
                d = (dx / (s * 1.4)) ** 2 + (dy / s) ** 2
                if d > 1:
                    continue
                c = ramp(MIST, 0.3) if dy < -s / 2 else ramp(MIST, -0.18) if dy > s / 2 else MIST
                put(base, px + dx, py + dy * 0.6, c, fade if d < 0.55 else fade * (1.6 - d * 1.2))
    # Glow: a swirl of pale wind lines through the mist.
    for k in range(3):
        start = k * 120 + frame * 25
        ellipse(glow, cx, cy - 2, 14 + 22 * spread - k * 3, (14 + 22 * spread - k * 3) * 0.4, PALE, 0.55 * fade,
                arc=(start, start + 70))
    return base, glow


KINDS = {"bind": (bind, 6), "fervour": (fervour, 6), "terror": (terror, 6), "sweep": (sweep, 5), "fog": (fog, 6)}


def build() -> dict[str, tuple[list[Image.Image], int]]:
    """Each skill kind as its base animation and its glow layer, 12 frames a second."""
    anims: dict[str, tuple[list[Image.Image], int]] = {}
    for name, (paint, frames) in KINDS.items():
        pairs = [paint(f) for f in range(frames)]
        anims[f"skill_{name}"] = ([b for b, _ in pairs], 12)
        anims[f"skill_{name}_glow"] = ([g for _, g in pairs], 12)
    return anims


def preview(path: str, scale: int = 4) -> None:
    """Contact sheet: each kind's frames with a sample culture tint on the glow, over a field green."""
    tints = {"bind": (90, 200, 160), "fervour": (240, 220, 120), "terror": (220, 70, 80), "sweep": (120, 180, 255),
             "fog": (170, 230, 255)}
    anims = build()
    rows = []
    for name, (_, _) in KINDS.items():
        frames = anims[f"skill_{name}"][0]
        glows = anims[f"skill_{name}_glow"][0]
        row = []
        for b, g in zip(frames, glows):
            tinted = Image.new("RGBA", g.size)
            tp, gp = tinted.load(), g.load()
            for y in range(g.height):
                for x in range(g.width):
                    r, gg, bb, a = gp[x, y]
                    if a:
                        tc = tints[name]
                        tp[x, y] = (r * tc[0] // 255, gg * tc[1] // 255, bb * tc[2] // 255, a)
            c = b.copy()
            c.alpha_composite(tinted)
            row.append(c)
        rows.append(row)
    w = max(sum(f.width + 4 for f in r) for r in rows)
    h = sum(max(f.height for f in r) + 4 for r in rows)
    sheet = Image.new("RGBA", (w, h), (96, 122, 76, 255))
    y = 0
    for r in rows:
        x = 0
        for f in r:
            sheet.alpha_composite(f, (x, y))
            x += f.width + 4
        y += max(f.height for f in r) + 4
    sheet.resize((w * scale, h * scale), Image.NEAREST).save(path)


if __name__ == "__main__":
    import sys

    preview(sys.argv[1] if len(sys.argv) > 1 else "/tmp/skills.png")
