---
name: hanul-battlefield-ground
description: How the textured battlefield ground works (commit 6940282, 2026-11-29) - tools/mappaint/ground.py paints nine terrain tiles and a decoration sheet, GroundArt.cs scatters them by seed, the terrain comes from the campaign region, and what to polish next
metadata:
  type: project
  modified: 2026-11-28T23:04:13.417Z
---

# Battlefield ground (commit 6940282, 2026-11-29)

Part of the "better graphics" push ([[feedback-autonomous-expansion]]). The flat olive field with a grid became a
textured ground with trees and rocks that soldiers walk behind.

**Painter:** `python3 tools/mappaint/ground.py --out client/assets/ground` (numpy + PIL, < 1 s, deterministic). Writes
one seamless 128x128 `<terrain>.png` for plain/river/coast/steppe/desert/forest/jungle/hills/mountain (two-shade
dithered fbm, specks, tufts, flowers; desert ripples, hills diagonals, mountain pebbles), `decor.png` (text-grid
pieces drawn at 2x: oak, pine, bush, rock, boulder, flowers, stump, palm, cactus, reeds, scree) and `ground.json`
(`{version, tile, terrains, decor{name:{x,y,w,h,feet}}, scatter{terrain:{pieces, perThousandTiles}}}`). Palettes,
patterns and the scatter table are dicts at the top of the script; add a terrain or piece there and rerun.
CLAUDE.md lists the command; the PNGs are committed, never hand-edited.

**Client:** `GroundArt.Load()` reads the manifest; `Tile(terrain)` gives the texture (falls back to plain);
`Scatter(terrain, seed, fieldTiles, pixelsPerTile)` uses System.Random seeded from the battle seed xor a terrain
salt, count = perThousandTiles * tiles^2 / 1000, sorted by foot Y. `BattleScene` tiles the ground with
`DrawTextureRect(..., tile: true)` (TextureRepeat enabled on the scene) and merges decorations into the soldier
draw list as kind 2 so they y-sort with troops. Presentation only: the sim hash is unchanged (checked f321f026e06ebde2).

**Terrain source:** `CampaignHandoff.Terrain` is set in `Open` from the battle region's terrain (lowercase enum name)
and cleared in `Finish`; skirmishes default to plain; `--terrain=<name>` on the command line picks one for
screenshots (`--autoplay --seed=42 --left=... --right=... --terrain=forest --screenshot=x.png --screenshot-tick=700`).

**Next polish ideas:** terrain edges (river bands, coast water strip, roads) painted into the field, decorations that
block or slow movement in the sim (needs a sim feature, not just art), shadows under trees, seasonal tints matching
the campaign season, battlefield minimap.

**Why:** the battlefield is where the player spends the fight; it must read as a place. Campaign map art:
[[hanul-campaign-map-art]]; battle scene details: [[hanul-campaign-client-scene]].
