"""Turns a painted ground texture (a 1024 px generation kept under tools/mappaint/painted/) into a 256 px battlefield tile.

The paintings were made with an image model as seamless top-down pixel-art textures with ~8 px pixels. This stage makes
them game-ready and keeps them consistent with the rest of the ground:

- box-downscale to 256, so each painted pixel (about 8 px) becomes two texels;
- calm them for the battlefield: a little less saturation and contrast, so soldiers and their rings stay the brightest
  thing on screen (busier textures such as forest and jungle are calmed more);
- make them wrap without a seam by cross-fading the border with the half-offset copy;
- snap to a small palette (no dithering) so the result is crisp pixel art again after the resampling.
"""
from __future__ import annotations

import pathlib

import numpy as np
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent / "painted"

# How much each terrain is calmed: (saturation, contrast, brightness, colours).
CALM = {
    "plain": (0.66, 0.8, 0.88, 24),
    "river": (0.62, 0.8, 0.86, 24),
    "steppe": (0.82, 0.8, 0.97, 22),
    "hills": (0.8, 0.8, 0.96, 22),
    "desert": (0.38, 0.78, 0.9, 20),
    "forest": (0.72, 0.58, 0.92, 24),
    "jungle": (0.68, 0.58, 0.92, 24),
    "mountain": (0.85, 0.78, 0.96, 22),
    "road": (0.55, 0.8, 0.92, 20),
    "coast": (0.82, 0.8, 0.95, 22),
    "marsh": (0.82, 0.78, 1.02, 22),
}

# Terrains that reuse another's painting.
SOURCE = {"river": "plain"}


def source_of(name: str) -> pathlib.Path:
    return HERE / f"{SOURCE.get(name, name)}.webp"


def has_painting(name: str) -> bool:
    return name in CALM and source_of(name).exists()


def _seamless(a: np.ndarray, band: int = 40) -> np.ndarray:
    size = a.shape[0]
    shifted = np.roll(a, (size // 2, size // 2), axis=(0, 1))
    d = np.arange(size, dtype=np.float32)
    edge = np.minimum(d, size - 1 - d)
    w1 = np.clip(edge / band, 0, 1)
    w1 = w1 * w1 * (3 - 2 * w1)
    w = np.minimum(w1[:, None], w1[None, :])[..., None]
    return a * w + shifted * (1 - w)


def tile(name: str, size: int = 256) -> Image.Image:
    sat, con, bri, colours = CALM[name]
    img = Image.open(source_of(name)).convert("RGB").resize((size, size), Image.BOX)
    a = np.asarray(img, dtype=np.float32)
    grey = a @ np.array([0.3, 0.55, 0.15], dtype=np.float32)
    a = grey[..., None] + (a - grey[..., None]) * sat
    mean = a.reshape(-1, 3).mean(axis=0)
    a = (mean + (a - mean) * con) * bri
    if name == "desert":
        # The painting came out peachy; pull it towards the gold of the other sand.
        a = a * np.array([0.97, 1.0, 0.96], dtype=np.float32) + np.array([0.0, 4.0, 0.0], dtype=np.float32)
    if name in ("plain", "river"):
        # The meadow came out a little acid; warm and deepen it so it sits with the hills and forest.
        a = a * np.array([0.96, 0.9, 0.86], dtype=np.float32)
    if name == "river":
        # The river banks: a cooler, damper green than the open plain.
        a = a * np.array([0.94, 1.0, 1.04], dtype=np.float32)
    a = _seamless(a)
    out = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB")
    return out.quantize(colours, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
