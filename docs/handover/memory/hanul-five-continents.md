---
name: hanul-five-continents
description: Five-continent world as shipped 2026-11-29 (PRs #2 #3 #6 #9) - worldgen tool, sea/ships/trade/fog sim rules, painted 300-region map, client zoom rules, known gaps
metadata:
  type: project
  modified: 2026-11-29T06:24:56.158Z
---

# Five continents and the sea (2026-11-29, PRs #2, #3, #6, #9)

**Content:** `python3 tools/worldgen/world.py --content content` regenerates continents, 14 new cultures + `untamed`
(no capital, unowned wilds), their units (`core:unit/<key>_<role>`), all 300 regions (Hanul 60 shifted +700/+400,
saebyeok 60, byeot 55, seori 40, baramseom 20, kkeut 20, 45 `core:region/sea_*`) and `scenarios/five_continents.json`.
Culture tables live in `tools/worldgen/cultures.py`. Never hand-edit the generated regions; re-run the script.
`world_war` lists `continents: [hanul]`; `ContentDatabase.RegionsOf` = listed regions, else continents, else all.

**Sim (CampaignWorld.Sea.cs):** sea regions are nobody's; land→sea needs a `port`, an open lane (`closed` seasons,
`opensDay` age gate: seori/byeot 12, saebyeok 30, kkeut 55) and ships (40 men a ship; ports build ships every 2 days,
cap 8 a port). Fleets fight NavalBattle on contact; storms (3%, 30% in a closed season). Fog: each court knows its
own continent; ExploreCommand (60 silver) charts one sea hop. Trade between courts at peace by land border or known
open sea, capped 12 a partner; holding goods pays value/3. The AI explores every third day when silver >= 310.
Perf: about 0.6-0.7 ms a map tick at 300 regions with AI; headless battles dominate wall-clock.

**Map:** `tools/mappaint/paint.py` paints five_continents (2859x2299, 4/3 texels/unit, scale 1/12, ~2 min). Id
picture is RGB: red low byte, green high byte of region index+1; sea regions own open water. Lanes dotted (darker
while shut), harbour anchors. Client: owner texture row 1 flags sea; MaxZoom grows by 2x until ~2.7-4 px/unit (32x
here); names/banners/army sprites only once unit scale >= 0.3, else army pins.

**240-day validation (seeds 1, 2; 2026-11-29):** ~700 battles, 230-243 captures, 180-200 embarkations and 220-250
landings, 30-37 storms, almost no naval battles (0-3), 1-3 courts wiped out; map tick ~1 ms by day 240 (88 armies).
Silver hoards reach 30-70k, but world_war shows the same (to 46k), so it is a general missing silver sink, not trade.
One outlaw band raided the same region 34 times (seed 1, Moonlane).

**Navies (PR #11, 2026-11-29):** hostile fleets in one sea meet hourly (35%, 60% if one keeps station); an army
idle on a sea is "on station" (blockades enemy sea trade, fed from an own port on that sea, never the capital guard);
RaiseFleetCommand = 360 silver + 2 ships -> 80 marines on station; AI Admiralty keeps 1 (2 with 4+ ports) at war.
120 days seed 1: sea fights 16 -> 102, 77 fleets raised, 113 storms, 166 armies alive, map tick 1.33 ms.
The 13 culture doctrine paths and wonders are generated (content/core/doctrines, buildings) from paths.py.

**Gaps:** 120-region Hanul step not done; free bands/heroes cannot sail; goods do not gate units; new cultures lack
portraits; storms grind down fleets on station (maybe too costly); many fleets raised and lost.

**Why:** the world-scale thread's foundation; later threads extend it. See [[hanul-world-scale-and-hero-mode]],
[[hanul-campaign-map-art]], [[hanul-campaign-layer]].
