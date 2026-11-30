---
name: hanul-campaign-map-art
description: How the painted campaign map works (relief rework 2026-11-29) - paint.py + relief.py heightfield painter, data picture, terrain shader (water/seasons/snow/clouds), MapLife ambient life, sidecar contract, screenshot flags
metadata:
  type: project
---

# Painted campaign map (relief rework, 2026-11-29)

Youngjae asked (2026-11-29 09:36Z) for a realistic, alive 2D map ("실제같은 2d", dot live 2D), cute chibi characters on a realistic map.

**Painter:** `python3 tools/mappaint/paint.py --content content --out client/assets/maps` (~4 s small scenarios, ~3.5 min five_continents; numpy+PIL, no scipy; deterministic seed = crc32 of scenario id). `relief.py` (class Relief) is the terrain stage: per-terrain table (elevation, vegetation, colour) blurred across regions (3-pass box blur), ridged warped noise for mountains, dunes, coast falloff, rivers traced downhill to the coast and carved, tree-crown bumps, NW hillshade with warm light/cool shadow, beaches/cliffs, depth-ramp sea, farmland patchwork round lowland towns, Bayer 4x4 posterise (step 10). paint.py then adds borders, roads (solid + pale crown; control points saved), lanes, a few tree icons (forest/jungle/river/coast only), cities.

**Outputs:** `<name>.png`, `<name>_ids.png` (RGB, region index+1 in R low/G high), `<name>_data.png` (R elevation, G water: 0 land/4 river/8 lake/16..255 sea depth, B vegetation 0..199, 200..255 farmland crop) + `.import` keep file, `<name>.json` sidecar v3 with `roads: [{a,b,bend:[x,y] map units}]`.

**Client:** `CampaignMapArt.Terrain` shader on the picture (swell, glints, surf, river ripple, spring blossom, autumn woods/harvest, winter snow by latitude+height, sea/river ice, cloud shadows, cloud tops when unit < 0.45). Must multiply by vertex COLOR (modulate) or the night tint is lost. Dither on texels only when texel_px >= 1, else smooth; picture gets mipmaps + LinearWithMipmaps when zoomed out (else lanes alias into speckles). `MapLife` (caravans on road curves, ships on lanes, smoke, bird flocks, culled, capped 40/50). Armies walk (frames 1-4), dust, troop ship at sea. Screenshot flags `--map-season=spring|summer|autumn|winter`, `--map-hour=H`; use `--screenshot-frame=5` or modulate is not yet applied.

**Ideas next:** flowing river direction, coast cliffs from data, LOD for MapLife via MultiMesh if counts grow, minimap, the five_continents zoom-1 fit is small (scale snaps to 1/12).

Related: [[hanul-world-sim-performance]], [[hanul-campaign-client-scene]], [[hanul-continent-content]].


**Phase 2 (PR #28, 2026-11-29):** `MapMarks` (houses by Development, road wear from army traffic, battle scars 40 days, burning captured towns 3 days; marks are presentation-only, not saved) and `WeatherFronts` (4 storm cells -> `storms[4]` uniform in the terrain shader, rain/thunder or snow). Screenshot flags `--map-marks`, `--map-storm`. The map layer canvas is 640x360 scaled 2x, so mark pixel size = round(unit/1.4).

**Pixel-tech pass (PR #82, 2026-11-30):** `tools/mappaint/palette.py` snaps the relief onto hue-shifted material ramps (OKLab nearest two, dither only on seams), multi-directional hillshade, calmer lowlands; `detail.py` -> `client/assets/maps/detail.png` (6 grain tiles of 64, light only). Shader: `SetSun(hour, daylight)` relights from data elevation minus the baked NW light and marches cast shadows (heights above 0.14 only); grain when texel_px > 1.2 (texel_px is layer px per texel, fragments are screen px); snow line clumped by noise. No Claude skills/plugins exist for pixel art (searched 2026-11-30).
