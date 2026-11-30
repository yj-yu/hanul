---
name: hanul-fractal-continents
description: Fractal continent painter (PR #58, 2026-11-29) - tools/mappaint/terra.py land shaping, climate biomes, river network, verify() rules, worldgen DRIFT of continents, land share 26% -> 40%
metadata:
  type: project
  modified: 2026-11-29T16:25:49.003Z
---

# Fractal continents (PR #58, 2026-11-29)

Youngjae asked (2026-11-29 15:53Z): continents more varied and fractal, less sea.

**Painter:** `tools/mappaint/terra.py` (new) does the land shaping for `paint.py`. `LandShaper.shape()` grows land from region points with domain-warped fBm. The per-continent `CHARACTER` table (reach, amp, fjord, isles, lakes, gulf, temp, rain) sets each continent's look. Hard rules: a town core and a thin link corridor must be land. Sea-region discs (26 units) must be water, and so must a strait between continents (bisector plus noise). Soft rules: land gives way toward sea regions (`2.1*sea_d - best - 48`), each harbour lane opens into a widening bay (a neighbour's corridor may be cut there, which reads as a causeway), and the land fades out 30 units before the picture edge. Ghost regions are every sea plus other continents' land outside the scenario, so coasts match across scenarios. `Climate` picks biomes, and relief.py blends region terrain near towns with biome terrain in the open country (`wild`). `rivers()` uses a priority-flood drainage network on a coarse grid. Labelling uses a run-length union-find (no scipy).

**Checks:** `Painter.verify()` fails the run when a town is off its own land, a sea region is off open water, a land link crosses more than 16 units of water, or a harbour is more than 26 units from the open sea.

**Worldgen:** in `world.py`, `DRIFT` moves the generated continents toward Hanul after generation. Sea regions follow by IDW, keep `SEA_CLEARANCE` 46 from land and are clamped to land bbox ± `SEA_RIM` 85. Ids, links and lanes are unchanged, and Hanul never moves. `keep_hand_fields` preserves hand-added culture keys such as partsEn.

**Numbers:** five_continents is 2658x2155, scale 1/8, about 70 s, 40% land. world_war takes about 5 s and border_war about 17 s.

**Pass 2 (PR #60):** relief reads terrain looks through about 55 units of fractal jitter (regions fray). world.py `SHEAR` {baramseom: (0.4, 640)} swings the southern isles west into the Spice Sea. terra `GAP_GROWTH` 0.5 grows land toward other continents only. Lanes through open water (more than 60 units from towns) keep a strait of 5 units plus noise. Land share is about 37%.

**Ideas next (old):** region colour blobs in 볕땅 still look round; tune the biome tint; the central Spice Sea is still big.

Related: [[hanul-campaign-map-art]], [[hanul-five-continents]].
