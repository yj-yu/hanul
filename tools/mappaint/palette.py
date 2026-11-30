"""The campaign map's fixed palette and the quantiser that snaps the painted relief onto it.

Modern pixel-art landscapes are painted from a small set of hand-tuned, hue-shifted ramps rather than free RGB: every
material (grass, woods, steppe, sand, rock, snow, sea, fields) has one ramp that turns toward blue-violet in shadow
and toward warm yellow in light, and gains a little saturation as it darkens. The painter works in continuous colour
(light, blending, depth), then `quantise` maps each texel to the two nearest palette entries in OKLab (a perceptual
colour space, so "nearest" means what the eye calls nearest) and picks between them with an ordered-dither threshold
placed by how far the texel lies along the segment between them. Flat ground becomes one clean colour, gradients become
short dithered steps between ramp neighbours, and the whole map shares one palette, like hand-made pixel art.
"""
from __future__ import annotations

import numpy as np

# dark -> light anchors per material; the shadows lean blue-violet, the lights lean warm
RAMPS: dict[str, list[tuple[int, int, int]]] = {
    "grass": [(38, 58, 54), (56, 86, 58), (82, 116, 62), (116, 144, 70), (152, 168, 88), (192, 192, 124)],
    "woods": [(22, 38, 44), (32, 56, 50), (46, 78, 54), (66, 100, 58), (96, 124, 66), (132, 148, 84)],
    "jungle": [(18, 40, 46), (26, 62, 52), (38, 86, 56), (56, 110, 60), (88, 136, 70)],
    "steppe": [(64, 62, 60), (98, 96, 70), (136, 130, 82), (170, 160, 100), (200, 188, 128), (226, 214, 164)],
    "desert": [(98, 66, 64), (146, 104, 80), (188, 148, 102), (214, 182, 128), (234, 208, 158), (246, 232, 196)],
    "rock": [(40, 36, 54), (66, 60, 72), (96, 88, 92), (128, 120, 114), (162, 154, 140), (198, 190, 172)],
    "snow": [(96, 108, 146), (140, 156, 190), (184, 198, 222), (220, 228, 240), (244, 244, 246)],
    "sea": [(14, 26, 58), (20, 40, 80), (28, 58, 102), (38, 80, 124), (50, 104, 146), (62, 126, 156), (82, 150, 162),
            (110, 172, 170), (146, 198, 190)],
    "foam": [(170, 208, 204), (204, 228, 222), (232, 242, 236)],
    "sand": [(138, 112, 88), (180, 156, 112), (214, 194, 146), (238, 224, 184)],
    "fields": [(96, 92, 52), (132, 134, 66), (164, 158, 82), (194, 180, 104), (120, 96, 66), (164, 132, 90)],
}

STEPS = {"grass": 9, "woods": 8, "jungle": 6, "steppe": 8, "desert": 8, "rock": 8, "snow": 6, "sea": 12,
         "sand": 5, "fields": 6, "foam": 3}

BAYER4 = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]], dtype=float) / 16.0 + 1.0 / 32.0


def srgb_to_oklab(rgb: np.ndarray) -> np.ndarray:
    """sRGB 0..255 (any shape ending in 3) to OKLab."""
    c = np.clip(np.asarray(rgb, dtype=np.float64) / 255.0, 0.0, 1.0)
    lin = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    m1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929],
                   [0.2119034982, 0.6806995451, 0.1073969566],
                   [0.0883024619, 0.2817188376, 0.6299787005]])
    m2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468],
                   [1.9779984951, -2.4285922050, 0.4505937099],
                   [0.0259040371, 0.7827717662, -0.8086757660]])
    lms = np.cbrt(lin @ m1.T)
    return lms @ m2.T


def oklab_to_srgb(lab: np.ndarray) -> np.ndarray:
    m2i = np.array([[1.0, 0.3963377774, 0.2158037573],
                    [1.0, -0.1055613458, -0.0638541728],
                    [1.0, -0.0894841775, -1.2914855480]])
    m1i = np.array([[4.0767416621, -3.3077115913, 0.2309699292],
                    [-1.2684380046, 2.6097574011, -0.3413193965],
                    [-0.0041960863, -0.7034186147, 1.7076147010]])
    lin = np.clip((np.asarray(lab) @ m2i.T) ** 3 @ m1i.T, 0.0, 1.0)
    c = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055)
    return np.round(c * 255.0)


def build() -> np.ndarray:
    """The whole palette, sRGB uint8 rows: each ramp resampled evenly in OKLab to its step count."""
    rows = []
    for name, anchors in RAMPS.items():
        lab = srgb_to_oklab(np.array(anchors, dtype=float))
        n = STEPS[name]
        pos = np.linspace(0, len(anchors) - 1, n)
        for p in pos:
            i = min(int(p), len(anchors) - 2)
            f = p - i
            rows.append(lab[i] * (1 - f) + lab[i + 1] * f)
    rgb = oklab_to_srgb(np.array(rows))
    return np.unique(rgb.astype(np.uint8), axis=0)


PALETTE = build()


def quantise(colour: np.ndarray, keep: np.ndarray | None = None, chunk: int = 200_000) -> np.ndarray:
    """Snaps an (h, w, 3) float sRGB picture onto PALETTE with pattern dithering between the two nearest entries.

    keep (optional bool mask) marks texels left as they are (rounded), such as hand-drawn marks.
    """
    h, w, _ = colour.shape
    pal = srgb_to_oklab(PALETTE.astype(float))
    flat = colour.reshape(-1, 3)
    yy, xx = np.indices((h, w))
    thresh = BAYER4[yy % 4, xx % 4].reshape(-1)
    out = np.empty((h * w, 3), dtype=np.uint8)
    for s in range(0, h * w, chunk):
        lab = srgb_to_oklab(flat[s:s + chunk])
        d = ((lab[:, None, :] - pal[None, :, :]) ** 2).sum(-1)
        two = np.argpartition(d, 1, axis=1)[:, :2]
        a, b = two[:, 0], two[:, 1]
        swap = d[np.arange(len(a)), a] > d[np.arange(len(b)), b]
        a, b = np.where(swap, b, a), np.where(swap, a, b)
        pa, pb = pal[a], pal[b]
        seg = pb - pa
        t = ((lab - pa) * seg).sum(-1) / np.maximum((seg * seg).sum(-1), 1e-9)
        # the texel takes the second colour as often as it lies toward it; entries far apart (two materials meeting)
        # are not dithered, so borders between woods and rock stay clean clusters
        # the dither only fills a narrow seam between two flat steps (t near one half), so broad gradients such as
        # the sea read as clean bands of colour with a stippled edge, not a checkerboard everywhere
        t = np.clip((np.clip(t, 0.0, 1.0) - 0.3) / 0.4, 0.0, 1.0) * 0.5
        far = (seg * seg).sum(-1) > 0.012
        pick = np.where((thresh[s:s + chunk] < t) & ~far, b, a)
        out[s:s + chunk] = PALETTE[pick]
    out = out.reshape(h, w, 3)
    if keep is not None:
        out[keep] = np.clip(np.round(colour[keep]), 0, 255).astype(np.uint8)
    return out
