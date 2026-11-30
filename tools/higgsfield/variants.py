"""Grow the portrait bank without new generations: recolour each painted bust's hair, skin and clothes.

A bank bust (sheet.py, format "bank") is a small palette picture, so a look can be swapped by moving colours: hair
pixels are found from the crown of the head (the top rows are hair on everyone but the bald), skin from the colour the
bust was ordered with, and clothes are the saturated colours of the lower half that are neither. Each swap keeps the
painted shading by scaling the new colour with every pixel's brightness relative to its group's average, so a dyed
robe keeps its folds and recoloured hair its highlights. The variant's tags are rewritten (hair colour, skin) so the
gene matching (FaceBank) picks it for the people it now looks like.
"""

from __future__ import annotations

import colorsys
import hashlib

import numpy as np
from PIL import Image


def _hex(colour: str) -> np.ndarray:
    return np.array([int(colour[i:i + 2], 16) for i in (1, 3, 5)], dtype=float)


def _lum(rgb: np.ndarray) -> np.ndarray:
    return rgb[..., 0] * 0.3 + rgb[..., 1] * 0.59 + rgb[..., 2] * 0.11


def _pick(pool: list, seed: int, avoid) -> object | None:
    choices = [c for c in dict.fromkeys(pool) if c != avoid]
    return choices[seed % len(choices)] if choices else None


def _seed(text: str) -> int:
    return int.from_bytes(hashlib.sha256(text.encode("utf-8")).digest()[:4], "big")


def _chroma(rgb: np.ndarray) -> np.ndarray:
    """Colour with the brightness taken out, so a shadow and a highlight of one paint compare as equal."""
    return rgb / np.maximum(rgb.sum(-1, keepdims=True), 1.0)


def _grow(seed: np.ndarray, allowed: np.ndarray) -> np.ndarray:
    """The allowed pixels joined (8-neighbour) to the seed pixels."""
    region = seed & allowed
    while True:
        grown = region.copy()
        grown[1:] |= region[:-1]
        grown[:-1] |= region[1:]
        grown[:, 1:] |= grown[:, :-1].copy()
        grown[:, :-1] |= grown[:, 1:].copy()
        grown &= allowed
        if (grown == region).all():
            return region
        region = grown


def masks(sprite: Image.Image, tags: dict) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Hair, skin and cloth masks of a bank bust (boolean arrays over its pixels)."""
    a = np.asarray(sprite.convert("RGBA")).astype(float)
    rgb, opaque = a[..., :3], a[..., 3] > 0
    h, w = opaque.shape
    ys = np.arange(h)[:, None].repeat(w, 1)
    lum = _lum(rgb)
    ink = lum < 30  # outlines and the darkest lines stay as they are
    chroma = _chroma(rgb)
    rows = np.where(opaque.any(1))[0]
    top = rows[0] if len(rows) else 0
    tall = h - top

    # skin: seeded by pixels near the ordered tone in the face band, then every shade of the face's own paint
    skin_ref = _hex(tags.get("skin", "#E8BC90"))
    face_band = (ys > top + tall * 0.18) & (ys < top + tall * 0.55)
    near = opaque & ~ink & (np.abs(rgb - skin_ref).sum(-1) < 90) & face_band
    skin = np.zeros_like(opaque)
    if near.sum() > 12:
        face = np.median(chroma[near], axis=0)
        face_l = float(np.median(lum[near]))
        like = opaque & (np.abs(chroma - face).sum(-1) < 0.06) & (lum > face_l * 0.5)
        skin = _grow(near, like)

    hair = np.zeros_like(opaque)
    hair_like = np.zeros_like(opaque)
    hair_ref = None
    crown_rows = opaque & ~ink & (ys < top + max(4, tall * 0.12))
    if tags.get("hair") != "bald" and skin.any() and (skin & crown_rows).sum() > 0.4 * max(1, crown_rows.sum()):
        # fair hair the colour of the face: the two cannot be told apart, so neither is recoloured
        hair_like = np.abs(chroma - np.median(chroma[skin], axis=0)).sum(-1) < 0.08
        skin = np.zeros_like(opaque)
    elif tags.get("hair") != "bald":
        crown = crown_rows & ~skin
        if crown.sum() > 8:
            ref = np.median(chroma[crown], axis=0)
            hair_ref = ref
            hair_like = opaque & ~skin & (np.abs(chroma - ref).sum(-1) < 0.09) & (lum > 22)
            hair = _grow(crown, hair_like & (ys < top + tall * 0.9))
            if skin.any() and np.abs(ref - np.median(chroma[skin], axis=0)).sum() < 0.06:
                # fair hair the colour of the face: the two cannot be told apart, so neither is recoloured
                face_like = np.abs(chroma - np.median(chroma[skin], axis=0)).sum(-1) < 0.08
                hair = np.zeros_like(opaque)
                skin = np.zeros_like(opaque)
                hair_like |= face_like

    if not skin.any():
        # without a face to fence it in, a hair fill would run over the face
        hair = np.zeros_like(opaque)
    sat = (rgb.max(-1) - rgb.min(-1)) / np.maximum(rgb.max(-1), 1)
    # paint that could be either hair or robe is left alone rather than dyed half one way
    cloth = opaque & ~ink & ~skin & ~hair & ~hair_like & (ys > top + tall * 0.5) & (sat > 0.22)
    if hair_ref is not None:
        cloth &= np.abs(chroma - hair_ref).sum(-1) > 0.15
    if skin.any():
        # the neck and chest are often a shade the face seed did not reach: keep anything near the skin's colour
        cloth &= np.abs(chroma - np.median(chroma[skin], axis=0)).sum(-1) > 0.13
    return hair, skin, cloth


def _shift(rgb: np.ndarray, mask: np.ndarray, target: np.ndarray) -> None:
    if not mask.any():
        return
    lum = _lum(rgb)
    base = max(1.0, float(np.mean(lum[mask])))
    t_l = max(1.0, float(_lum(target)))
    ratio = lum[mask] / base
    # bright targets compress highlights instead of clipping them flat
    out = target[None, :] * ratio[:, None]
    over = np.clip(out.max(-1, keepdims=True) - 255, 0, None)
    out = out - over * (t_l / 255.0)
    rgb[mask] = np.clip(out, 0, 255)


def _dye(rgb: np.ndarray, mask: np.ndarray, turn: float) -> None:
    if not mask.any():
        return
    px = rgb[mask] / 255.0
    out = np.empty_like(px)
    for i, (r, g, b) in enumerate(px):
        hh, ll, ss = colorsys.rgb_to_hls(r, g, b)
        out[i] = colorsys.hls_to_rgb((hh + turn) % 1.0, ll, ss * 0.85)
    rgb[mask] = np.clip(out * 255, 0, 255)


def make(sprite: Image.Image, name: str, tags: dict, style: dict, hair_hex: dict, count: int) -> list[tuple[str, Image.Image, dict]]:
    """Up to `count` recoloured variants of one bust: (piece name, picture, tags)."""
    hair, skin, cloth = masks(sprite, tags)
    a = np.asarray(sprite.convert("RGBA")).astype(float)
    elder = tags.get("age") == "elder"
    hair_pool = [c for c in style.get("hairColours", []) if c in hair_hex and (elder or c not in ("white", "grey", "silver"))]
    if elder:
        hair_pool = [c for c in ("white", "grey", "silver") if c in hair_hex]
    else:
        # a recolour holds up while the new hair is near the old one's brightness; far jumps turn the shading to noise
        old = float(_lum(_hex(hair_hex.get(tags.get("hairColour"), "#4A3428"))))
        hair_pool = [c for c in hair_pool if abs(float(_lum(_hex(hair_hex[c]))) - old) < 60]
    skins = style.get("skins", [])
    turns = (0.08, 0.92, 0.6, 0.4, 0.15)
    out = []
    seed = _seed(name)
    for k in range(count):
        rgb = a[..., :3].copy()
        t = dict(tags)
        new_hair = _pick(hair_pool, seed + k * 7, tags.get("hairColour")) if hair.sum() > 20 else None
        if new_hair:
            _shift(rgb, hair, _hex(hair_hex[new_hair]))
            t["hairColour"] = new_hair
        if k % 2 == 1 and skin.sum() > 20:
            old_l = float(_lum(_hex(tags.get("skin", "#E8BC90"))))
            near = [c for c in skins if abs(float(_lum(_hex(c))) - old_l) < 55]
            new_skin = _pick(near, seed + k * 13, tags.get("skin"))
            if new_skin:
                _shift(rgb, skin, _hex(new_skin))
                t["skin"] = new_skin
        _dye(rgb, cloth, turns[(seed + k) % len(turns)])
        picture = Image.fromarray(np.dstack([rgb, a[..., 3]]).round().astype(np.uint8), "RGBA")
        out.append((f"{name}v{k + 1}", picture, t))
    return out
