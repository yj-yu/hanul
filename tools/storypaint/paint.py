#!/usr/bin/env python3
"""Paints the story panels of the prologues in the game's pixel style: one 320x150 picture per scene (the nine stars,
the old towers, Heavenspire, the black moon, the seven lands, each culture's land, the road), built from layered
silhouettes, dithered skies and glows. Deterministic: the same scene always paints the same pixels. Also writes a
contact sheet (story_sheet.png) for review.

Usage:  python3 tools/storypaint/paint.py --out client/assets/story
"""
from __future__ import annotations

import argparse
import math
import pathlib

import numpy as np
from PIL import Image

W, H = 320, 150

# 4x4 Bayer matrix for ordered dithering of gradients and glows
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]], dtype=np.float32) / 16.0 - 0.5


def hexc(s: str) -> np.ndarray:
    s = s.lstrip("#")
    return np.array([int(s[i:i + 2], 16) for i in (0, 2, 4)], dtype=np.float32)


class Canvas:
    def __init__(self, seed: int):
        self.px = np.zeros((H, W, 3), dtype=np.float32)
        self.rng = np.random.default_rng(seed)
        yy, xx = np.mgrid[0:H, 0:W]
        self.xx = xx.astype(np.float32)
        self.yy = yy.astype(np.float32)
        self.bayer = np.tile(BAYER, (H // 4 + 1, W // 4 + 1))[:H, :W]

    # ------------------------------------------------------------ fills

    def sky(self, stops: list[tuple[float, str]], steps: int = 9):
        """Vertical gradient through colour stops, banded into `steps` dithered steps like a pixel-art sky."""
        t = self.yy / (H - 1)
        t = np.clip(np.floor(t * steps + self.bayer * 1.0) / steps, 0, 1)
        pos = np.array([s[0] for s in stops], dtype=np.float32)
        cols = np.stack([hexc(s[1]) for s in stops])
        for ch in range(3):
            self.px[:, :, ch] = np.interp(t, pos, cols[:, ch])

    def glow(self, cx: float, cy: float, r: float, color: str, strength: float = 0.8, steps: int = 5):
        d = np.sqrt((self.xx - cx) ** 2 + ((self.yy - cy) * 1.15) ** 2) / r
        a = np.clip(1 - d, 0, 1) ** 1.6
        a = np.floor(a * steps + self.bayer * 0.9) / steps * strength
        a = np.clip(a, 0, 1)[:, :, None]
        self.px = self.px * (1 - a) + hexc(color) * a

    def stars(self, count: int, top: float, bottom: float, colors=("#fff6dc", "#b9c8ff", "#ffe0a0")):
        for _ in range(count):
            x = int(self.rng.integers(0, W))
            y = int(self.rng.integers(int(top), int(bottom)))
            c = hexc(colors[int(self.rng.integers(0, len(colors)))])
            b = float(self.rng.uniform(0.35, 1.0))
            self.px[y, x] = self.px[y, x] * (1 - b) + c * b
            if self.rng.random() < 0.08 and 1 <= x < W - 1 and 1 <= y < H - 1:
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    self.px[y + dy, x + dx] = self.px[y + dy, x + dx] * 0.55 + c * 0.45

    def rect(self, x0, y0, x1, y1, color: str, alpha: float = 1.0):
        x0, y0, x1, y1 = int(max(0, x0)), int(max(0, y0)), int(min(W, x1)), int(min(H, y1))
        if x1 > x0 and y1 > y0:
            self.px[y0:y1, x0:x1] = self.px[y0:y1, x0:x1] * (1 - alpha) + hexc(color) * alpha

    def mask(self, m: np.ndarray, color: str, alpha: float = 1.0):
        a = m.astype(np.float32)[:, :, None] * alpha
        self.px = self.px * (1 - a) + hexc(color) * a

    def disc(self, cx, cy, r, color: str, alpha: float = 1.0):
        self.mask((self.xx - cx) ** 2 + (self.yy - cy) ** 2 <= r * r, color, alpha)

    def poly(self, pts: list[tuple[float, float]], color: str, alpha: float = 1.0):
        """Fills a polygon by the even-odd rule."""
        inside = np.zeros((H, W), dtype=bool)
        n = len(pts)
        for i in range(n):
            x1, y1 = pts[i]
            x2, y2 = pts[(i + 1) % n]
            if y1 == y2:
                continue
            cond = ((self.yy + 0.5 >= min(y1, y2)) & (self.yy + 0.5 < max(y1, y2)))
            xi = x1 + (self.yy + 0.5 - y1) * (x2 - x1) / (y2 - y1)
            inside ^= cond & (self.xx + 0.5 < xi)
        self.mask(inside, color, alpha)

    def line(self, x0, y0, x1, y1, color: str, alpha: float = 1.0, width: int = 1):
        n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        c = hexc(color)
        for i in range(n + 1):
            t = i / max(1, n)
            x = int(round(x0 + (x1 - x0) * t))
            y = int(round(y0 + (y1 - y0) * t))
            for w in range(width):
                if 0 <= x + w < W and 0 <= y < H:
                    self.px[y, x + w] = self.px[y, x + w] * (1 - alpha) + c * alpha

    # ------------------------------------------------------------ landforms

    def ridge(self, base: float, amp: float, color: str, rough: float = 1.0, freq: float = 1.0, peaks: int = 4, snow: str | None = None):
        """A mountain ridge: sum of tent peaks plus jitter, filled to the bottom."""
        xs = np.arange(W, dtype=np.float32)
        h = np.zeros(W, dtype=np.float32)
        for _ in range(peaks):
            px = self.rng.uniform(-20, W + 20)
            pw = self.rng.uniform(40, 110) / freq
            ph = self.rng.uniform(0.5, 1.0) * amp
            h = np.maximum(h, ph * np.clip(1 - np.abs(xs - px) / pw, 0, 1))
        jitter = np.cumsum(self.rng.normal(0, 0.7 * rough, W)).astype(np.float32)
        jitter -= np.linspace(jitter[0], jitter[-1], W)
        top = base - h - jitter * 0.6
        top = np.round(top)
        m = self.yy >= top[None, :]
        self.mask(m, color)
        if snow:
            cap = (self.yy >= top[None, :]) & (self.yy < top[None, :] + np.maximum(0, (h[None, :] - amp * 0.55) * 0.35)) & (h[None, :] > amp * 0.6)
            self.mask(cap, snow)
        return top

    def hills(self, base: float, amp: float, color: str, waves: float = 3.0, phase: float = 0.0):
        xs = np.arange(W, dtype=np.float32)
        top = base - amp * (0.5 + 0.5 * np.sin(xs / W * math.pi * waves + phase)) - amp * 0.3 * np.sin(xs / W * math.pi * waves * 2.7 + phase * 2)
        top = np.round(top)
        self.mask(self.yy >= top[None, :], color)
        return top

    def water(self, y0: int, deep: str, light: str, glint: str | None = None, glint_x: float | None = None):
        self.rect(0, y0, W, H, deep)
        for y in range(y0 + 1, H, 3):
            for _ in range(10):
                x = int(self.rng.integers(0, W))
                ln = int(self.rng.integers(3, 12))
                self.line(x, y, x + ln, y, light, 0.6)
        if glint and glint_x is not None:
            for y in range(y0, H, 2):
                spread = 4 + (y - y0) * 0.5
                for _ in range(2):
                    x = glint_x + self.rng.uniform(-spread, spread)
                    self.line(x, y, x + self.rng.integers(2, 6), y, glint, 0.8)

    def dunes(self, base: float, color: str, shade: str, amp: float = 10, waves: float = 2.5, phase: float = 0.0):
        top = self.hills(base, amp, color, waves, phase)
        xs = np.arange(W)
        slope = np.gradient(top)
        sh = (self.yy >= top[None, :]) & (self.yy < top[None, :] + 6) & (slope[None, :] < -0.15)
        self.mask(sh, shade, 0.7)
        return top

    # ------------------------------------------------------------ things

    def pine(self, x, ground, h, color):
        for i in range(int(h)):
            w = int((i / h) * h * 0.32) + 1
            self.rect(x - w, ground - h + i, x + w + 1, ground - h + i + 1, color)
        self.rect(x, ground - 2, x + 1, ground + 1, color)

    def round_tree(self, x, ground, r, color, trunk):
        self.rect(x, ground - r, x + 2, ground + 1, trunk)
        self.disc(x + 1, ground - r - r * 0.6, r, color)

    def palm(self, x, ground, h, color):
        for i in range(int(h)):
            self.rect(x + int(math.sin(i / h * 1.6) * 3), ground - i, x + 2 + int(math.sin(i / h * 1.6) * 3), ground - i + 1, color)
        tx = x + int(math.sin(1.6) * 3)
        ty = ground - h
        for a in (-2.6, -2.0, -1.2, -0.5, 0.2):
            self.line(tx, ty, tx + math.cos(a) * 9, ty + math.sin(a) * 4 + 4, color, 1.0, 2)

    def monolith(self, x, ground, w, h, body, edge, glyph):
        self.rect(x, ground - h, x + w, ground, body)
        self.rect(x, ground - h, x + 1, ground, edge)
        self.poly([(x, ground - h), (x + w / 2, ground - h - w * 0.7), (x + w, ground - h)], body)
        for gy in range(int(ground - h + 6), int(ground - 4), 7):
            self.rect(x + w / 2 - 1, gy, x + w / 2 + 1, gy + 3, glyph, 0.9)

    def spire(self, cx, ground, h, body, core, beam: str | None = None):
        if beam:
            self.glow(cx, ground - h * 0.55, h * 0.9, beam, 0.35)
            self.rect(cx - 1, 0, cx + 2, ground - h, beam, 0.35)
        self.poly([(cx - 9, ground), (cx - 3, ground - h * 0.85), (cx, ground - h), (cx + 3, ground - h * 0.85), (cx + 9, ground)], body)
        for k in range(5):
            y = ground - h * (0.18 + k * 0.15)
            ww = 9 - k * 1.5
            self.rect(cx - ww - 2, y, cx + ww + 3, y + 2, body)
        self.rect(cx - 1, ground - h * 0.8, cx + 2, ground - h * 0.15, core)
        self.glow(cx, ground - h * 0.5, 14, core, 0.6)

    def roof_hall(self, x, ground, w, h, wall, roof, accent):
        """A hall with a curved roof (eaves lifting at the ends)."""
        self.rect(x + 3, ground - h, x + w - 3, ground, wall)
        for i in range(w + 10):
            t = i / (w + 10)
            lift = (abs(t - 0.5) * 2) ** 3 * 4
            self.rect(x - 5 + i, ground - h - 4 - lift, x - 4 + i, ground - h + 1 - lift * 0.3, roof)
        self.rect(x + 3, ground - h + 1, x + w - 3, ground - h + 2, accent)
        for k in range(x + 6, x + w - 4, 6):
            self.rect(k, ground - h + 4, k + 2, ground - 2, accent, 0.6)

    def pagoda(self, cx, ground, tiers, wall, roof, accent):
        y = ground
        w = 26
        for t in range(tiers):
            hh = 9 if t == 0 else 7
            self.roof_hall(int(cx - w / 2), int(y), int(w), hh, wall, roof, accent)
            y -= hh + 4
            w -= 5
        self.rect(cx, y - 8, cx + 1, y, roof)

    def dome(self, cx, ground, r, wall, dome, accent):
        self.rect(cx - r, ground - r, cx + r, ground, wall)
        self.mask(((self.xx - cx) ** 2 + ((self.yy - (ground - r)) * 1.1) ** 2 <= r * r) & (self.yy <= ground - r), dome)
        self.rect(cx, ground - r * 2 - 4, cx + 1, ground - r * 2 + 1, accent)
        for k in range(int(cx - r + 3), int(cx + r - 2), 5):
            self.rect(k, ground - r * 0.7, k + 2, ground - 3, accent, 0.5)

    def minaret(self, x, ground, h, wall, cap):
        self.rect(x, ground - h, x + 4, ground, wall)
        self.poly([(x - 1, ground - h), (x + 2, ground - h - 6), (x + 5, ground - h)], cap)
        self.rect(x - 1, ground - h * 0.6, x + 5, ground - h * 0.6 + 1, cap)

    def castle(self, x, ground, w, h, wall, roof, glass):
        self.rect(x, ground - h, x + w, ground, wall)
        for k in range(x, x + w, 4):
            self.rect(k, ground - h - 3, k + 2, ground - h, wall)
        for tx in (x - 4, x + w - 4):
            self.rect(tx, ground - h - 12, tx + 8, ground, wall)
            self.poly([(tx - 1, ground - h - 12), (tx + 4, ground - h - 22), (tx + 9, ground - h - 12)], roof)
        self.rect(x + w / 2 - 3, ground - h + 4, x + w / 2 + 3, ground - h + 12, glass)
        self.disc(x + w / 2, ground - h + 4, 3, glass)

    def yurt(self, cx, ground, r, felt, trim):
        self.rect(cx - r, ground - r * 0.6, cx + r, ground, felt)
        self.poly([(cx - r - 1, ground - r * 0.6), (cx, ground - r * 1.3), (cx + r + 1, ground - r * 0.6)], felt)
        self.rect(cx - r, ground - r * 0.6, cx + r, ground - r * 0.6 + 1, trim)
        self.rect(cx - 1, ground - r * 0.45, cx + 2, ground, trim)

    def stepped_temple(self, cx, ground, tiers, stone, light, gold):
        w = 70
        y = ground
        for t in range(tiers):
            self.rect(cx - w / 2, y - 7, cx + w / 2, y, stone if t % 2 == 0 else light)
            y -= 7
            w -= 9
        self.rect(cx - 4, y - 10, cx + 4, y, gold)
        self.disc(cx, y - 14, 6, gold)
        self.disc(cx, y - 14, 3, stone)

    def gate(self, x, ground, h, color):
        self.rect(x, ground - h, x + 2, ground, color)
        self.rect(x + 12, ground - h, x + 14, ground, color)
        self.rect(x - 3, ground - h - 2, x + 17, ground - h, color)
        self.rect(x - 1, ground - h + 3, x + 15, ground - h + 4, color)

    def banner(self, x, ground, h, pole, cloth):
        self.rect(x, ground - h, x + 1, ground, pole)
        self.rect(x + 1, ground - h, x + 8, ground - h + 10, cloth)
        self.poly([(x + 1, ground - h + 10), (x + 8, ground - h + 10), (x + 4.5, ground - h + 14)], cloth)

    def wanderer(self, x, ground, color, hat):
        self.rect(x, ground - 9, x + 4, ground, color)
        self.disc(x + 2, ground - 11, 2, color)
        self.rect(x - 3, ground - 14, x + 7, ground - 13, hat)
        self.poly([(x - 1, ground - 13), (x + 2, ground - 17), (x + 5, ground - 13)], hat)
        self.line(x + 6, ground - 14, x + 7, ground, color)
        self.rect(x - 1, ground - 1, x + 5, ground, color)

    def streak(self, x0, y0, x1, y1, color, head):
        n = int(max(abs(x1 - x0), abs(y1 - y0)))
        c = hexc(color)
        for i in range(n):
            t = i / max(1, n)
            x = int(x0 + (x1 - x0) * t)
            y = int(y0 + (y1 - y0) * t)
            if 0 <= x < W and 0 <= y < H:
                a = t ** 1.5
                self.px[y, x] = self.px[y, x] * (1 - a) + c * a
        self.glow(x1, y1, 6, head, 0.9)
        self.disc(x1, y1, 1.5, head)

    def vignette(self, strength=0.35):
        d = np.sqrt(((self.xx - W / 2) / (W / 2)) ** 2 + ((self.yy - H / 2) / (H / 2)) ** 2)
        a = np.clip(d - 0.55, 0, 1) * strength
        a = np.floor(a * 6 + self.bayer) / 6
        self.px *= (1 - np.clip(a, 0, 1))[:, :, None]

    def image(self) -> Image.Image:
        return Image.fromarray(np.clip(np.round(self.px), 0, 255).astype(np.uint8), "RGB")


# ================================================================ scenes

def nine_stars(c: Canvas):
    c.sky([(0, "#0b0820"), (0.55, "#1d1640"), (1, "#3a2a55")])
    c.stars(160, 0, 110)
    starts = [(30, -5), (70, -8), (110, -4), (150, -9), (190, -6), (230, -3), (265, -8), (290, -5), (310, -2)]
    ends = [(60, 104), (95, 98), (128, 110), (160, 92), (196, 106), (222, 100), (250, 112), (276, 96), (300, 108)]
    for (sx, sy), (ex, ey) in zip(starts, ends):
        c.streak(sx - 30, sy, ex, ey - 20, "#ffe7a6", "#fff8e0")
    c.ridge(132, 26, "#191433", peaks=5)
    c.hills(146, 8, "#0e0b1f", 3.5)
    for (ex, ey) in ends:
        c.glow(ex, 128, 10, "#6fd0ff", 0.45)
    c.vignette()


def old_towers(c: Canvas):
    c.sky([(0, "#2c3a4a"), (0.6, "#6c7f86"), (1, "#a9b5a8")])
    c.glow(240, 46, 50, "#e8e2c0", 0.5)
    c.ridge(110, 40, "#5d6e74", peaks=4, snow="#c8d2cc")
    c.rect(0, 92, W, 112, "#b8c2b4", 0.35)  # mist
    c.ridge(126, 22, "#3e4c50", peaks=5)
    for x, h in ((70, 70), (150, 92), (226, 64)):
        c.monolith(x, 130, 12, h, "#1c2124", "#3a4348", "#7fe6d8")
        c.glow(x + 6, 130 - h * 0.5, 16, "#7fe6d8", 0.22)
    c.rect(0, 118, W, 134, "#cdd6c8", 0.3)
    c.hills(150, 10, "#243034", 4.0, 1.2)
    c.vignette()


def heavenspire(c: Canvas):
    c.sky([(0, "#120b2a"), (0.5, "#2b2158"), (1, "#5a3e70")])
    c.stars(110, 0, 80)
    c.ridge(120, 18, "#2a2248", peaks=6)
    c.spire(160, 128, 108, "#1a1530", "#ffd97a", beam="#fff0b8")
    for x in range(20, 300, 22):
        if abs(x - 160) > 30:
            c.roof_hall(x, 136, 16, 7, "#3a2c3e", "#21182e", "#c25a3c")
    c.rect(0, 136, W, H, "#18122a")
    for k in range(0, W, 9):
        c.rect(k, 140, k + 5, 141, "#ffd97a", 0.35)
    c.vignette()


def black_moon(c: Canvas):
    c.sky([(0, "#05040b"), (0.6, "#140e24"), (1, "#2a1530")])
    c.stars(140, 0, 100)
    c.glow(160, 40, 34, "#3a2f66", 0.6)
    c.disc(160, 40, 18, "#000000")
    c.mask(((c.xx - 160) ** 2 + (c.yy - 40) ** 2 <= 19.5 ** 2) & ((c.xx - 160) ** 2 + (c.yy - 40) ** 2 > 17.5 ** 2), "#9c8cff", 0.8)
    ground = 128
    for i in range(7):
        a = math.pi * (1.05 + i * 0.15)
        x1 = 160 + math.cos(a) * 170
        y1 = ground - 18 + math.sin(a) * 120
        c.streak(160, ground - 22, x1, y1, "#ffe9a8", "#fffbe8")
    c.spire(160, ground, 60, "#120d1e", "#ffe9a8")
    c.poly([(150, ground - 40), (156, ground - 52), (162, ground - 44)], "#05040b")
    c.ridge(ground + 4, 14, "#100b1c", peaks=6)
    c.rect(0, ground + 4, W, H, "#0a0712")
    c.vignette(0.45)


def seven_lands(c: Canvas):
    c.sky([(0, "#1a2a4a"), (0.5, "#4a6a8a"), (1, "#c8a878")])
    c.glow(160, 150, 90, "#ffd08a", 0.6)
    colors = ["#c25a3c", "#4f8e6a", "#3e5f9e", "#d8a24a", "#7a4a8e", "#6aa8c8", "#d8783a"]
    for i, col in enumerate(colors):
        x = 22 + i * 46
        c.ridge(118 + (i % 2) * 6, 16, "#2a2a3a", peaks=1)
        c.banner(x, 128, 34, "#2a1d12", col)
        c.glow(x + 4, 86, 7, "#fff0c0", 0.7)
        c.disc(x + 4, 86, 1.5, "#fffbe8")
    c.hills(140, 10, "#3a3328", 2.5)
    c.rect(0, 140, W, H, "#2a241c")
    c.vignette()


def strife(c: Canvas):
    c.sky([(0, "#2a1620"), (0.55, "#7a3a2a"), (1, "#d8804a")])
    c.glow(250, 96, 40, "#ffb060", 0.7)
    c.ridge(110, 24, "#4a2a28", peaks=5)
    c.hills(124, 8, "#2e1c1e", 3.0)
    for i in range(14):
        x = 20 + i * 21 + int(c.rng.integers(-3, 3))
        c.banner(x, 136, int(c.rng.integers(22, 34)), "#1a1012", ["#c23a2a", "#e0b040", "#3a5a9a"][i % 3])
        for k in range(3):
            c.rect(x - 4 + k * 4, 128, x - 2 + k * 4, 137, "#1a1012")
            c.disc(x - 3 + k * 4, 127, 1.6, "#1a1012")
    c.rect(0, 136, W, H, "#1a1012")
    for _ in range(60):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(20, 120))
        c.rect(x, y, x + 1, y + 1, "#ffb060", 0.6)
    c.vignette()


def road(c: Canvas):
    c.sky([(0, "#3a5a8a"), (0.6, "#e8a070"), (1, "#f0c890")])
    c.glow(60, 100, 40, "#fff0c0", 0.8)
    c.ridge(108, 20, "#7a6a8a", peaks=4)
    c.hills(124, 10, "#5a6a4a", 2.0)
    c.poly([(150, 150), (190, 150), (168, 112), (160, 112)], "#c8a878")
    c.hills(150, 6, "#3a4a2e", 3.0, 2.0)
    c.poly([(150, 150), (190, 150), (168, 112), (160, 112)], "#c8a878", 0.6)
    c.wanderer(172, 140, "#1e1a24", "#3a2a1e")
    for x in (40, 70, 250, 280, 300):
        c.pine(x, 128, 18, "#2e3a26")
    c.vignette()


def road_inn(c: Canvas):
    c.sky([(0, "#141a34"), (0.7, "#2a2a4a"), (1, "#3a3048")])
    c.stars(80, 0, 70)
    c.disc(270, 30, 9, "#f6ecd6")
    c.ridge(110, 18, "#22203a", peaks=4)
    c.roof_hall(90, 136, 120, 30, "#4a3a32", "#2a1e1e", "#e0a050")
    for x in (104, 130, 170, 196):
        c.rect(x, 116, x + 10, 126, "#ffcf70")
        c.glow(x + 5, 121, 12, "#ffb050", 0.35)
    c.disc(150, 101, 4, "#e05a3a")
    c.glow(150, 101, 10, "#ff8050", 0.5)
    c.rect(0, 136, W, H, "#1a1626")
    c.wanderer(232, 144, "#0e0c16", "#2a2018")
    c.vignette()


def cheonwon_city(c: Canvas):
    c.sky([(0, "#1a2a4a"), (0.6, "#e0906a"), (1, "#f0c88a")])
    c.glow(160, 112, 60, "#ffe0a0", 0.6)
    c.water(132, "#3a5a7a", "#8ab0c8", "#ffe0a0", 160)
    for x in range(0, W, 40):
        c.roof_hall(x + 4, 128, 30, 12, "#c25a3c", "#1e3a3a", "#e8c060")
    c.pagoda(160, 128, 4, "#c25a3c", "#1a3434", "#f0c45a")
    for x in (46, 270):
        c.rect(x, 96, x + 4, 128, "#b88a4a")
        for k in range(100, 126, 6):
            c.rect(x + 1, k, x + 3, k + 3, "#fff0b0", 0.7)
    c.vignette()


def hanmoe_peaks(c: Canvas):
    c.sky([(0, "#2a3a5a"), (0.6, "#8aa0b4"), (1, "#d8e0e0")])
    c.ridge(90, 54, "#6a7a8a", peaks=4, snow="#eef2f2")
    c.rect(0, 76, W, 96, "#e8eeee", 0.45)
    c.ridge(110, 34, "#3a4a52", peaks=5)
    c.rect(0, 104, W, 118, "#e8eeee", 0.35)
    c.ridge(132, 20, "#26323a", peaks=6)
    c.roof_hall(200, 112, 40, 10, "#e8e0d0", "#1e2a30", "#c23a2a")
    for x in (40, 58, 76, 260, 280):
        c.pine(x, 140, 20, "#1a2a24")
    for x in (120, 128):
        c.rect(x, 104, x + 1, 140, "#3a2a1e")
        c.rect(x - 2, 102, x + 4, 104, "#c23a2a")
    c.vignette()


def amanagi_isles(c: Canvas):
    c.sky([(0, "#1a1a3a"), (0.55, "#c86a7a"), (1, "#f0b08a")])
    c.glow(230, 96, 40, "#ffd0a0", 0.7)
    c.disc(230, 96, 10, "#fff0d0")
    c.water(110, "#1a2a4a", "#6a8ab0", "#ffd0a0", 230)
    c.poly([(30, 112), (60, 70), (78, 62), (96, 74), (130, 112)], "#2a2034")
    c.poly([(150, 112), (176, 88), (196, 112)], "#3a2a44")
    for i in range(6):
        c.gate(14 + i * 26, 140, 24 - i * 2, "#c2302a")
    c.glow(78, 60, 8, "#ff8a5a", 0.6)
    c.vignette()


def karamsar_domes(c: Canvas):
    c.sky([(0, "#1a3a6a"), (0.6, "#6ab0d0"), (1, "#f0e0b0")])
    c.glow(60, 40, 22, "#fff8e0", 0.8)
    c.dunes(110, "#d8b878", "#b89058", 8, 2.0)
    for cx, r in ((100, 16), (160, 24), (220, 14)):
        c.dome(cx, 128, r, "#f2ead8", "#3a9aa8", "#e8c060")
    for x in (126, 190):
        c.minaret(x, 128, 50, "#f2ead8", "#3a9aa8")
    c.dunes(150, "#e0c088", "#b89058", 6, 3.0, 1.5)
    c.palm(40, 140, 22, "#3a5a2a")
    c.palm(272, 142, 26, "#3a5a2a")
    c.vignette()


def eldmark_rainwood(c: Canvas):
    c.sky([(0, "#2a3440"), (0.6, "#5a6a6a"), (1, "#8a9a8a")])
    c.ridge(104, 18, "#4a5a5a", peaks=4)
    c.castle(130, 120, 60, 30, "#6a6a6e", "#2a3a5a", "#e8c060")
    c.glow(160, 96, 10, "#ffd070", 0.5)
    for x in range(0, W, 16):
        c.round_tree(x + int(c.rng.integers(0, 6)), 146, int(c.rng.integers(8, 12)), "#2a4a32", "#2a2018")
    for _ in range(220):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(0, H - 6))
        c.line(x, y, x - 1, y + 4, "#b0c0c8", 0.35)
    c.vignette()


def jargai_steppe(c: Canvas):
    c.sky([(0, "#2a6ab0"), (0.6, "#7ab8e0"), (1, "#e0f0f0")])
    for _ in range(5):
        cx = c.rng.uniform(20, 300)
        cy = c.rng.uniform(16, 50)
        for k in range(4):
            c.disc(cx + k * 7, cy + (k % 2) * 2, 6, "#f4f8f8", 0.9)
    c.line(220, 30, 228, 26, "#2a2a2a")
    c.line(228, 26, 236, 30, "#2a2a2a")
    c.hills(110, 8, "#8aa858", 2.0)
    c.water(118, "#3a7ab0", "#9ad0f0")
    c.hills(136, 6, "#7a9a48", 3.0, 0.7)
    c.rect(0, 136, W, H, "#6a8a3a")
    for cx in (60, 92, 220, 250):
        c.yurt(cx, 136, 9, "#f2eee2", "#3a6ab0")
    c.rect(150, 126, 176, 134, "#7a4a2a")
    c.disc(155, 136, 3, "#3a2a1a")
    c.disc(171, 136, 3, "#3a2a1a")
    c.glow(163, 122, 8, "#9ad8ff", 0.8)
    c.vignette(0.25)


def mahadipa_temple(c: Canvas):
    c.sky([(0, "#3a2a4a"), (0.6, "#d07050"), (1, "#f0b060")])
    c.glow(160, 70, 60, "#ffd080", 0.5)
    c.stepped_temple(160, 132, 6, "#8a5a3a", "#a06a44", "#f0c45a")
    for x in range(0, W, 14):
        if abs(x - 160) > 46:
            c.round_tree(x, 150, int(c.rng.integers(9, 14)), "#1e4a2e", "#2a1a10")
            if c.rng.random() < 0.4:
                c.palm(x + 4, 140, 26, "#1e3a24")
    c.water(142, "#2a4a4a", "#6aa0a0", "#ffd080", 160)
    c.vignette()


def dolme_hall(c: Canvas):
    c.sky([(0, "#14100e"), (1, "#2a2018")])
    for x in range(20, W, 50):
        c.rect(x, 20, x + 14, 150, "#4a4038")
        c.rect(x - 3, 20, x + 17, 26, "#5a5048")
    c.glow(160, 120, 70, "#ff8a3a", 0.6)
    c.rect(130, 116, 190, 150, "#3a2a20")
    c.rect(150, 100, 170, 118, "#2a1e18")
    c.disc(160, 112, 6, "#ffb050")
    for k in range(8):
        x = 40 + k * 34
        c.rect(x, 138, x + 6, 146, "#5a4a3a")
        c.disc(x + 3, 134, 3, "#5a4a3a")
    c.vignette(0.5)


def solbaram_wood(c: Canvas):
    c.sky([(0, "#0a2a2a"), (1, "#2a5a4a")])
    for k in range(10):
        x = 10 + k * 34
        c.rect(x, 0, x + 10 + k % 3 * 3, H, "#1a3a2e")
    c.glow(160, 60, 60, "#a8f0c0", 0.5)
    for _ in range(40):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(10, 130))
        c.disc(x, y, 1, "#d8ffd0", 0.8)
    c.hills(150, 14, "#123024", 3.0)
    for x in (140, 176):
        c.rect(x, 116, x + 3, 138, "#e0f0d0")
        c.disc(x + 1, 113, 2, "#e0f0d0")
    c.vignette(0.45)


def dueok_isle(c: Canvas):
    c.sky([(0, "#2a0e10"), (0.6, "#8a2a1a"), (1, "#e06a2a")])
    c.poly([(80, 110), (150, 30), (172, 30), (240, 110)], "#2a1614")
    c.rect(150, 22, 172, 32, "#ff7a2a")
    c.glow(161, 26, 30, "#ffaa50", 0.6)
    c.water(110, "#1a1020", "#7a3a3a", "#ffaa50", 161)
    c.poly([(20, 150), (40, 124), (120, 124), (140, 150)], "#3a1e18")
    c.disc(80, 120, 16, "#c8a070", 0.25)
    for x in (66, 88):
        c.rect(x, 108, x + 8, 124, "#1a0a08")
        c.disc(x + 4, 105, 4, "#1a0a08")
        c.line(x + 1, 101, x - 1, 98, "#1a0a08")
        c.line(x + 7, 101, x + 9, 98, "#1a0a08")
    c.vignette()


def haein_reef(c: Canvas):
    c.sky([(0, "#04203a"), (1, "#0a4a6a")])
    for _ in range(30):
        x = int(c.rng.integers(0, W))
        c.line(x, 0, x + int(c.rng.integers(-20, 20)), 80, "#6ad0f0", 0.12)
    c.glow(160, 0, 80, "#8ae0ff", 0.4)
    for x in range(0, W, 24):
        h = int(c.rng.integers(20, 50))
        c.rect(x, 150 - h, x + 6, 150, "#d06a7a")
        c.rect(x + 6, 150 - h + 8, x + 12, 150, "#e08a5a")
    for _ in range(50):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(0, 120))
        c.disc(x, y, 1, "#c0f0ff", 0.6)
    c.disc(160, 80, 40, "#0a3a5a", 0.6)
    c.mask(((c.xx - 160) ** 2 + (c.yy - 80) ** 2 <= 41 ** 2) & ((c.xx - 160) ** 2 + (c.yy - 80) ** 2 > 38 ** 2), "#8ae0ff", 0.5)
    c.vignette(0.45)


def moraeiri_dunes(c: Canvas):
    c.sky([(0, "#0a0a2a"), (0.7, "#2a2a5a"), (1, "#6a4a6a")])
    c.stars(150, 0, 90)
    c.disc(60, 30, 7, "#f6ecd6")
    c.dunes(110, "#6a5a5a", "#4a3a44", 10, 2.0)
    c.dunes(140, "#8a6a5a", "#5a4a4a", 8, 2.6, 1.0)
    for k, x in enumerate((140, 160, 180)):
        c.rect(x, 116 + k, x + 4, 126 + k, "#2a1e1e")
        c.poly([(x, 116 + k), (x + 1, 110 + k), (x + 2, 116 + k)], "#2a1e1e")
        c.poly([(x + 2, 116 + k), (x + 3, 110 + k), (x + 4, 116 + k)], "#2a1e1e")
    c.vignette()


def yeoubi_market(c: Canvas):
    c.sky([(0, "#1a0e2a"), (1, "#3a1e3a")])
    for row in (30, 44):
        for x in range(0, W, 16):
            y = row + int(4 * math.sin(x / 30))
            c.line(x, y - 4, x + 16, y - 4 + int(4 * math.sin((x + 16) / 30)) - int(4 * math.sin(x / 30)), "#3a2a3a")
            c.rect(x + 6, y, x + 11, y + 7, "#ff9a3a")
            c.glow(x + 8, y + 3, 9, "#ffb050", 0.35)
    for x in range(10, W, 60):
        c.roof_hall(x, 140, 40, 18, "#5a3a3a", "#2a1a2a", "#ffb050")
    for _ in range(90):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(0, 140))
        c.line(x, y, x, y + 3, "#c8d8ff", 0.4)
    c.rect(150, 128, 156, 140, "#1a1020")
    c.poly([(150, 128), (151, 122), (153, 128)], "#1a1020")
    c.poly([(153, 128), (155, 122), (156, 128)], "#1a1020")
    c.line(156, 136, 164, 132, "#1a1020", 1.0, 2)
    c.vignette()


def barga_tundra(c: Canvas):
    c.sky([(0, "#2a3a4a"), (0.6, "#8a9aa8"), (1, "#e0e8f0")])
    c.ridge(110, 30, "#8a9aa8", peaks=3, snow="#f4f8fa")
    c.rect(0, 120, W, H, "#e8eef2")
    for x in (120, 168):
        c.rect(x, 96, x + 18, 132, "#5a4a3a")
        c.disc(x + 9, 92, 7, "#5a4a3a")
    for _ in range(260):
        x = int(c.rng.integers(0, W))
        y = int(c.rng.integers(0, H))
        c.line(x, y, x + 3, y + 1, "#ffffff", 0.55)
    c.vignette()


def garam_river(c: Canvas):
    c.sky([(0, "#1a3a2a"), (0.6, "#6a9a6a"), (1, "#c8d0a0")])
    c.glow(220, 80, 40, "#fff0b0", 0.5)
    for x in range(0, W, 18):
        c.round_tree(x, 106, int(c.rng.integers(10, 15)), "#1e4a2a", "#2a2010")
    c.water(106, "#2a5a4a", "#7ab09a", "#fff0b0", 220)
    for x in (80, 120, 160):
        c.poly([(x, 120), (x + 22, 120), (x + 18, 124), (x + 4, 124)], "#1a2a20")
    c.rect(200, 92, 240, 106, "#6a5a3a")
    c.poly([(196, 92), (220, 76), (244, 92)], "#3a4a2a")
    c.vignette()


def black_sails_sea(c: Canvas):
    c.sky([(0, "#0a0a14"), (0.7, "#1a2030"), (1, "#3a3a4a")])
    c.disc(250, 34, 9, "#d8d0c0")
    c.glow(250, 34, 24, "#a0a8c0", 0.4)
    c.water(112, "#0e1420", "#3a4a60", "#a0a8c0", 250)
    c.poly([(110, 118), (210, 118), (196, 132), (124, 132)], "#0a0a10")
    for x, h in ((140, 70), (172, 60)):
        c.rect(x, 118 - h, x + 2, 118, "#0a0a10")
        c.poly([(x + 2, 118 - h), (x + 26, 118 - h + 12), (x + 22, 118 - h * 0.35), (x + 2, 118 - h * 0.3)], "#050508")
    c.vignette(0.45)


def byeotnuri_savanna(c: Canvas):
    c.sky([(0, "#d0702a"), (0.6, "#f0a040"), (1, "#f8d890")])
    c.disc(160, 92, 24, "#fff0c0")
    c.glow(160, 92, 50, "#ffe0a0", 0.5)
    c.hills(120, 8, "#a07a3a", 2.0)
    c.rect(0, 120, W, H, "#b8904a")
    for x in (50, 240):
        c.rect(x, 96, x + 3, 120, "#2a1a10")
        c.rect(x - 16, 92, x + 19, 96, "#2a1a10")
        c.rect(x - 10, 88, x + 13, 92, "#2a1a10")
    c.vignette()


def hornwind_plain(c: Canvas):
    c.sky([(0, "#4a5a7a"), (0.6, "#a0a8b0"), (1, "#d8d0b0")])
    for _ in range(140):
        y = int(c.rng.integers(70, 140))
        x = int(c.rng.integers(0, W))
        c.line(x, y, x + 10, y - 1, "#ffffff", 0.18)
    c.hills(128, 10, "#8a8a5a", 2.0)
    c.rect(0, 128, W, H, "#7a7a48")
    for x in (80, 120, 210):
        c.line(x, 128, x, 104, "#3a2a1a", 1.0, 2)
        c.line(x, 104, x + 10, 98, "#e0d0b0", 1.0, 2)
    c.vignette()


def misttower_peaks(c: Canvas):
    c.sky([(0, "#3a4a5a"), (0.6, "#9aa8a8"), (1, "#dce0d8")])
    c.ridge(96, 50, "#6a7a7a", peaks=5)
    c.rect(0, 80, W, 100, "#eef0ea", 0.5)
    for x, h in ((60, 70), (130, 96), (210, 80), (270, 60)):
        c.monolith(x, 128, 10, h, "#2a3034", "#4a5458", "#9af0e0")
    c.rect(0, 110, W, 130, "#eef0ea", 0.45)
    c.ridge(148, 14, "#3a4448", peaks=6)
    c.vignette()


def seorihol_fjord(c: Canvas):
    c.sky([(0, "#0a1a2a"), (0.6, "#2a4a5a"), (1, "#6a8a8a")])
    for k in range(5):
        x = 40 + k * 60
        c.line(x, 10, x + 30, 30, "#6af0b0", 0.35, 3)
    c.ridge(110, 60, "#2a3a44", peaks=2, snow="#e8f0f0")
    c.water(110, "#0e2030", "#4a6a7a")
    c.poly([(130, 124), (190, 124), (182, 132), (138, 132)], "#3a2a1e")
    c.rect(158, 104, 160, 124, "#3a2a1e")
    c.rect(150, 106, 168, 118, "#c8b890")
    c.vignette()



# ---------------------------------------------------------------- story moments (the saga card's pictures)

def figure(c: Canvas, x, ground, color, h=12, blade=None, robe=None):
    """A standing person in silhouette, a little taller than the wanderer; an optional blade held out."""
    c.rect(x, ground - h, x + 5, ground, robe or color)
    c.poly([(x - 1, ground), (x + 6, ground), (x + 5, ground - h * 0.5), (x, ground - h * 0.5)], robe or color)
    c.disc(x + 2.5, ground - h - 2, 2.5, color)
    if blade:
        c.line(x + 5, ground - h * 0.6, x + 14, ground - h * 1.1, blade)


def inn_lamp(c: Canvas):
    c.sky([(0, "#120d14"), (1, "#24181a")])
    c.rect(0, 0, W, 18, "#2a1c16")
    for x in range(0, W, 36):
        c.rect(x, 0, x + 5, 150, "#2e2018")
    c.rect(0, 112, W, H, "#3a2618")
    c.rect(70, 98, 250, 104, "#6a4426")
    c.rect(80, 104, 86, 132, "#4a2e1a")
    c.rect(234, 104, 240, 132, "#4a2e1a")
    c.glow(160, 84, 70, "#ffb050", 0.75)
    c.rect(156, 84, 164, 98, "#c89048")
    c.disc(160, 82, 3, "#fff0b0")
    c.glow(160, 80, 12, "#ffe090", 0.9)
    for x, h in ((104, 20), (150, 0), (206, 20)):
        if h:
            figure(c, x, 112, "#160e0c", 22)
    for x in (120, 186, 198):
        c.rect(x, 94, x + 4, 98, "#d8c8a0")
    c.vignette(0.55)


def throne_hall(c: Canvas):
    c.sky([(0, "#1a0e18"), (1, "#3a2028")])
    for x in (30, 80, 240, 290):
        c.rect(x - 5, 0, x + 5, 150, "#5a1e1e")
        c.rect(x - 6, 0, x + 6, 6, "#c89838")
    c.rect(0, 120, W, H, "#2a1a1a")
    c.poly([(120, 150), (200, 150), (180, 120), (140, 120)], "#7a1e22")
    for k in range(4):
        c.rect(126 - k * 6, 120 - k * 5, 194 + k * 6, 124 - k * 5, "#8a6a4a")
    c.glow(160, 70, 50, "#ffd070", 0.45)
    c.rect(146, 66, 174, 100, "#c89838")
    c.rect(150, 72, 170, 100, "#7a1e22")
    figure(c, 157, 100, "#1a0e10", 18, robe="#2a1418")
    c.disc(160, 76, 2, "#ffe080")
    for x in (60, 92, 228, 260):
        figure(c, x, 140, "#120a0c", 14)
    c.vignette(0.5)


def duel_dusk(c: Canvas):
    c.sky([(0, "#2a1a3a"), (0.5, "#c0505a"), (0.85, "#f0a060"), (1, "#f8d090")])
    c.disc(160, 104, 22, "#ffd8a0")
    c.glow(160, 104, 60, "#ffb070", 0.6)
    c.hills(118, 8, "#5a2a3a", 2.0)
    c.rect(0, 122, W, H, "#2a1420")
    c.hills(128, 4, "#1a0c14", 4.0, 1.0)
    figure(c, 120, 130, "#0e0610", 16, blade="#f0e0d0")
    c.rect(200, 114, 205, 130, "#0e0610")
    c.poly([(199, 130), (206, 130), (205, 122), (200, 122)], "#0e0610")
    c.disc(202.5, 112, 2.5, "#0e0610")
    c.line(199, 120, 190, 112, "#f0e0d0")
    for i in range(14):
        x = float(c.rng.uniform(0, W))
        y = float(c.rng.uniform(60, 120))
        c.rect(x, y, x + 2, y + 1, "#f0a0b0", 0.7)
    c.vignette()


def gate_rain(c: Canvas):
    c.sky([(0, "#1a222e"), (1, "#3a4652")])
    c.rect(0, 40, W, 116, "#2a2a30")
    c.rect(110, 54, 210, 116, "#1a1a20")
    c.rect(120, 64, 200, 116, "#3a1a1a")
    c.roof_hall(96, 54, 128, 10, "#4a2a26", "#141820", "#a08040")
    c.rect(0, 116, W, H, "#252a30")
    for row in range(3):
        for k in range(14):
            x = 24 + k * 20 + (row % 2) * 10
            y = 126 + row * 8
            c.rect(x, y, x + 10, y + 3, "#e8e0d0")
            c.disc(x + 5, y - 2, 2, "#1a1a1a")
    for i in range(240):
        x = float(c.rng.uniform(0, W))
        y = float(c.rng.uniform(0, H))
        c.line(x, y, x - 2, y + 6, "#9aaabb", 0.35)
    c.vignette(0.45)


def moon_pass(c: Canvas):
    c.sky([(0, "#0a0e1e"), (0.7, "#1a2a3e"), (1, "#2a3a44")])
    c.stars(70, 0, 80)
    c.disc(250, 34, 14, "#e8ecf0")
    c.disc(255, 31, 13, "#1a2034")
    c.ridge(104, 28, "#1a2232", peaks=4)
    c.poly([(0, 150), (0, 120), (120, 110), (200, 112), (320, 126), (320, 150)], "#141a22")
    for x in (24, 40, 280, 300):
        c.pine(x, 124, 22, "#0c1016")
    c.wanderer(130, 118, "#06080c", "#1a1410")
    c.rect(168, 72, 175, 116, "#04060a")
    c.disc(171.5, 68, 4, "#04060a")
    c.line(167, 84, 158, 96, "#04060a", width=2)
    c.line(176, 84, 186, 94, "#04060a", width=2)
    c.disc(170, 67, 0.8, "#ffd060")
    c.disc(173, 67, 0.8, "#ffd060")
    c.glow(171, 92, 28, "#3a6080", 0.25)
    c.vignette()


def gathering_fire(c: Canvas):
    c.sky([(0, "#080a1a"), (0.7, "#1a1a34"), (1, "#3a2a2a")])
    c.stars(110, 0, 90)
    c.hills(112, 6, "#1a1a24", 1.5)
    c.rect(0, 116, W, H, "#16121a")
    c.glow(160, 112, 70, "#ff8030", 0.55)
    c.poly([(150, 120), (170, 120), (164, 90), (160, 80), (156, 92)], "#ffb040")
    c.poly([(154, 120), (166, 120), (162, 98), (159, 92)], "#fff0a0")
    for i, x in enumerate((70, 96, 124, 196, 224, 250)):
        figure(c, x, 126 + (i % 2) * 4, "#0a0608", 14)
    for x in (30, 290):
        c.yurt(x, 120, 14, "#2a2026", "#6a3a2a")
    for i in range(20):
        x = 160 + float(c.rng.normal(0, 8))
        y = float(c.rng.uniform(40, 80))
        c.rect(x, y, x + 1, y + 1, "#ffc060", 0.8)
    c.vignette()


def snow_hut(c: Canvas):
    c.sky([(0, "#1a2232"), (1, "#5a6a7a")])
    c.ridge(96, 30, "#4a5664", peaks=4, snow="#d8e2ea")
    c.rect(0, 112, W, H, "#c8d4dc")
    c.hills(116, 4, "#dfe8ee", 3.0)
    c.rect(132, 92, 188, 120, "#3a2a22")
    c.poly([(124, 94), (160, 72), (196, 94)], "#e8eef2")
    c.rect(150, 102, 160, 112, "#ffc870")
    c.glow(155, 107, 18, "#ffb050", 0.5)
    for x in (40, 70, 250, 286):
        c.pine(x, 118, 26, "#1a2a2a")
        c.poly([(x - 4, 104), (x + 2, 96), (x + 8, 104)], "#e8eef2", 0.8)
    figure(c, 214, 120, "#e8f0f6", 18, robe="#f4f8fa")
    c.glow(217, 106, 14, "#c0e0ff", 0.4)
    for i in range(160):
        x = float(c.rng.uniform(0, W))
        y = float(c.rng.uniform(0, H))
        c.rect(x, y, x + 1, y + 1, "#ffffff", 0.8)
    c.vignette(0.4)


def lantern_market(c: Canvas):
    c.sky([(0, "#100a20"), (1, "#2a1a30")])
    c.stars(40, 0, 40)
    for x in range(-10, W, 64):
        c.roof_hall(x, 112, 54, 22, "#3a2228", "#160e18", "#c86040")
    c.rect(0, 112, W, H, "#1e1418")
    for k in range(16):
        x = 10 + k * 20
        y = 60 + (k % 3) * 6
        c.line(x, y - 6, x + 20, y - 4, "#3a2a2a")
        c.disc(x + 10, y, 4, "#ff6a3a" if k % 2 else "#ffb040")
        c.glow(x + 10, y, 12, "#ff9040", 0.35)
    for x in (60, 100, 170, 230):
        figure(c, x, 136, "#0a060a", 14)
    c.poly([(200, 136), (210, 136), (214, 128), (196, 128)], "#0a060a")
    c.poly([(206, 128), (222, 112), (218, 128)], "#c86a3a", 0.9)
    c.vignette()


def sea_shrine(c: Canvas):
    c.sky([(0, "#0a1a2a"), (0.6, "#2a4a5a"), (1, "#6a8a8a")])
    c.disc(80, 40, 10, "#e8f0e0")
    c.glow(80, 40, 30, "#c0e0e0", 0.4)
    c.water(108, "#0e2a3a", "#4a7a8a", "#e8f0e0", 80)
    c.poly([(180, 108), (210, 60), (260, 52), (300, 70), (320, 108)], "#1a2228")
    c.poly([(222, 108), (236, 84), (252, 84), (262, 108)], "#05080a")
    c.glow(244, 98, 14, "#7fe6d8", 0.5)
    c.gate(120, 128, 30, "#c2302a")
    c.rect(0, 128, W, H, "#0e1a22", 0.6)
    c.vignette()


SCENES_STORY = {
    "inn_lamp": inn_lamp, "throne_hall": throne_hall, "duel_dusk": duel_dusk, "gate_rain": gate_rain,
    "moon_pass": moon_pass, "gathering_fire": gathering_fire, "snow_hut": snow_hut, "lantern_market": lantern_market,
    "sea_shrine": sea_shrine,
}

SCENES = {
    "nine_stars": nine_stars, "old_towers": old_towers, "heavenspire": heavenspire, "black_moon": black_moon,
    "seven_lands": seven_lands, "strife": strife, "road": road, "road_inn": road_inn,
    "cheonwon_city": cheonwon_city, "hanmoe_peaks": hanmoe_peaks, "amanagi_isles": amanagi_isles,
    "karamsar_domes": karamsar_domes, "eldmark_rainwood": eldmark_rainwood, "jargai_steppe": jargai_steppe,
    "mahadipa_temple": mahadipa_temple, "dolme_hall": dolme_hall, "solbaram_wood": solbaram_wood, "dueok_isle": dueok_isle,
    "haein_reef": haein_reef, "moraeiri_dunes": moraeiri_dunes, "yeoubi_market": yeoubi_market, "barga_tundra": barga_tundra,
    "garam_river": garam_river, "black_sails_sea": black_sails_sea, "byeotnuri_savanna": byeotnuri_savanna,
    "hornwind_plain": hornwind_plain, "misttower_peaks": misttower_peaks, "seorihol_fjord": seorihol_fjord, **SCENES_STORY,
}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--out", default="client/assets/story")
    parser.add_argument("--sheet", default=None, help="also write a contact sheet of every scene here")
    args = parser.parse_args()
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    images = []
    for i, (name, paint) in enumerate(sorted(SCENES.items())):
        seed = sum(ord(ch) * (k + 1) for k, ch in enumerate(name))
        canvas = Canvas(seed)
        paint(canvas)
        img = canvas.image()
        img.save(out / f"{name}.png", optimize=True)
        # The client reads the raw PNG bytes, so Godot must export the file as it is.
        (out / f"{name}.png.import").write_text('[remap]\n\nimporter="keep"\n')
        images.append((name, img))
    if args.sheet:
        cols = 4
        rows = (len(images) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * (W + 4) + 4, rows * (H + 4) + 4), (13, 11, 20))
        for i, (_, img) in enumerate(images):
            sheet.paste(img, (4 + (i % cols) * (W + 4), 4 + (i // cols) * (H + 4)))
        sheet = sheet.resize((sheet.width * 2, sheet.height * 2), Image.NEAREST)
        sheet.save(args.sheet)
    print(f"storypaint: {len(images)} scenes -> {out}")


if __name__ == "__main__":
    main()
