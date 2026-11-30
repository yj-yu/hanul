---
name: hanul-world-scale-and-hero-mode
description: The 2026-11-29 design for the multi-continent world (한울 대륙, 서리땅, 볕땅, 새벽땅, 끝땅, 바람섬; 60->120->300 regions, sea lanes, fleets, goods and trade) and the hero's-rise personal mode (drifter -> retainer -> governor -> ruler, daily actions, companions, events, succession)
metadata:
  type: project
  modified: 2026-11-29T01:10:00.000Z
---

Written into the bible ("바다 너머의 대륙들") and the game design ("세계의 크기: 대륙과 바다", "영웅입지전 모드: 한 사람의 일생") on 2026-11-29 (commit d5f7560), answering [[feedback-directions-2026-11-29]].

**Continents:** 한울 대륙 (centre, all seven cultures, ship map 60 regions, later 120); 서리땅 (north-west: fjords, taiga, ice; 돌메 holds, 바르가 tundra tribes, a future culture pack); 볕땅 (south-west: desert, savanna, great rivers, jungle; 모래이리 packs, 가람 river kingdoms, savanna kingdoms pack); 새벽땅 (east, two long lands: mist mountains, great forest, highland lakes; 솔바람, most old towers, opens late in an era); 끝땅 (far south: ice and volcanoes; 바르가, vein beasts, the rumoured ninth star shard); 바람섬 열도 (volcanic island arc between 한울 and 새벽땅; 해인, pirates). Scale steps 60/120/300 regions with 7/12/20 factions and multiplayer seats. Era arc: weeks 1-2 Hanul only, 3-4 서리/향료 sea lanes open, week 6 새벽땅 towers, 끝땅 is the endgame.

**Sea rules:** sea regions are pass-through; fleets at port regions carry armies; lanes open/close by season (winter ice, summer storms); naval battles auto-resolved in step 1 (fleet size + general 지 + deterministic random), battlefields later; fog of unexplored land lifted by an Explore command; region goods (iron, horses, salt, timber, silk, spice, gems, books, ivory) gate buildings and units; trade routes carry goods and can be raided. Implementation notes: Region.kind land/sea/coast and goods, link kind road/river/sea_lane with seasons, Fleet, commands Embark/Sail/Disembark/Explore, per-faction visibility bitset in the hash, world files world_hanul.json (120) and world_five.json (300), target campaign tick < 1 ms at 300 regions and 20 factions.

**Hero mode:** ladder 유랑객 -> 가신(부관·장수) -> 태수 -> 군주 or 독립; promotion thresholds (fame 100 or an offer, merit/loyalty/trust, fiefs); 2-3 daily actions (move, visit, train, contract, talk, duel, trade, rest) on the real-time campaign; up to five companions who are full characters; events (personal, world, people, quest chains 3-7 steps) as data narrated by the narrator module; death -> play on as heir/sworn sibling/pupil; in public worlds it is the 유랑객 role with other players as rulers. All on the same sim rules and data as the faction game.
