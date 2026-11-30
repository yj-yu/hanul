---
name: hanul-world-widening
description: "Widen the world" thread (2026-11-30): the Drowned Lands (잠긴땅, core:continent/jamgin) + Veiled Sea added late in worldgen with their own RNG; how to extend further without shifting older regions.
metadata:
  type: project
  modified: 2026-11-30T09:44:33.910Z
---

Youngjae (2026-11-30 09:19Z): "세계를 넓히고, 여러가지 컨텐츠를 추가... 더 좋은게 있으면 뜯어고쳐도 좋아". Thread "Widen the world with more content" works in hourly rounds (PR, merge on green).

**Round 1 (branch claude/project-thread-9e6j5v):** sixth landmass 잠긴땅 / Jamginttang, the Drowned Lands: 14 untamed isles of sunken Yunhae (old kingdom drowned in the Long Silence) in the open middle of the Spice Sea, ringed by 4 `veil_sea` regions (물안개바다 / Veiled Sea, opensDay 20). five_continents now 318 regions.
- `tools/worldgen/world.py`: `LATE_SHAPES`/`LATE_SEATS`/`VEIL_SEAS` + `add_late_lands()` runs AFTER drift with `random.Random(LATE_SEED)`, so every older region/sea/lane is byte-identical. Add future lands the same way (append to LATE_SHAPES). Harbours: each veil sea takes the 2 nearest towns (a port's lane cuts a bay on the painted map; ports in the middle split the island into strips).
- Generator drift fixed: helmets in cultures.py matched hand edits, `shard` kept on Hanul regions, culture `generalSprite` preserved from the file. Re-running world.py is now clean.
- `tools/mappaint/terra.py` CHARACTER["jamgin"] (reach 58, ragged). Paint only five_continents: `--scenario core:scenario/five_continents` (~100 s).
- Explore content: 7 jamgin-only site kinds (drowned_palace, ebb_causeway, coral_shrine, dark_lighthouse, tide_tomb, pearl_bed, tide_serpent_hole), 4 landmarks (throne_of_yunhae + yunhae_tide_seal legend, bell_under_the_tide, road_of_kings, last_light), chart_jamgin; feat all_lands now 7 lands.
- Test: CampaignDrownedLandsTests.

**Round 2 (same branch, after #195):** tide causeways. `RegionLink.Tide` = season id (content `"tide": "autumn"`, both sides equal, land-land, no road; checked in ContentDatabase + check.mjs + schema). `CampaignWorld.Causeways.cs`: `EbbDays` 6 (first 6 days of the season), `TideOpen`/`EbbOnDay`/`DaysToEbb`, CanEnter and March refuse a shut causeway, sand walked at plain pace, `TidesDaily` emits EbbBegan/EbbEnded and the flood `Sink`s 15% of an army caught on the stones (no Random draws, no new saved state). Worldgen `TIDE_CAUSEWAYS` = jamgin->hanul (autumn, coralneck-shakadvipa) and ->byeot (winter, coralisle-sarothrone). Painter: `links()` skips tide links (they shape no land), `paint_causeways` draws shallows + pale stones. A Hanul court sees the causeway's far isle from the start.

**Ideas next:** Yunhae lore chain/quests, world events (rising isles, sea monsters), more lands at the map rim, AI settling drive for unclaimed isles.

Related: [[hanul-five-continents]], [[hanul-fractal-continents]], [[hanul-exploration]].
