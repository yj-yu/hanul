---
name: hanul-town-manor-beauty
description: Town/manor beauty pass (2026-11-30): harmony (어울림) for towns and manors, ManorGround, Higgsfield props + street props, per-culture town ambience; how to shoot it.
metadata:
  type: project
  modified: 2026-11-30T04:19:35.735Z
---
Youngjae 2026-11-30: towns AND manors must be very beautiful in pixel art and fun to arrange; each town needs its own atmosphere; terrain art too; use art MCPs (Higgsfield) actively.

- Town harmony (PR #123): structures carry `harmony` rules (tools/townpaint/content.py DISTRICT_HARMONY/STRUCTURE_HARMONY); only kept (arranged) plans give order `clamp((avg-30)/3,-6,8)` and growth +1 at avg>=40; builder shows links, badges, F snaps. See [[hanul-town-plans]].
- Manor harmony: estates rules from tools/manorpaint/harmony.py; ManorMood.Harmony `clamp((avg-10)/6,-5,6)`; steward picks best spot.
- ManorGround.cs composes the manor ground (terrain tile, paths BFS door->lane, flowers, wild wood) and Furnish() props by EstateCategory; lantern posts glow at night.
- Higgsfield sheets (1 credit each, gpt_image_2_6 medium 1k 5:4 transparent): manor_props (prop_* in manor atlas), street_props_1/2 (st_* in `--atlas streets` -> client/assets/town/hf/streets.png).
- Town ambience: townstyle `ambience {grade,strength,drift,props}` from AMBIENCE in tools/townpaint/content.py; TownView.Ambience.cs grades, drifts, FurnishCulture places st_* props.
- Screenshots: `--campaign --scenario=five_continents --hero --seed=2 --walk=<culture>:square --fast-forward=1950`; manor `--seed=7 --fast-forward=1950 --manor=0`.
- 2026-11-30 05:40: Youngjae wants towns expansive, organised, distinct per culture + more art. TownSizes now 56x38..100x64, homes 16..72; TownView.Dressing.cs lays outskirts crop blocks (townstyle ambience.fields, ok_* pieces), square centrepiece + stalls (sq_*), avenue lamps/trees, yards; wheel zoom 0.5-2 (--town-zoom). Townsfolk schedules (TownView.Schedule.cs) and room fixtures -> activities (TownView.Fixtures.cs). Character proportions (less chibi) moved to its own thread.
- 2026-11-30 06:30 (PR #156): culture square monuments mn_<townstyle key> (Higgsfield town_monuments, streets atlas; misttower has none -> old centrepiece); TownHomes 24/42/64/92; yards inside walls are gardens, not crops.
- PR #165: townstyle wallShape (square/round/star/octagon/irregular, WALL_SHAPES in tools/townpaint/content.py); TownView.Growth.cs marks lots new since the last visit (session memory) with bs_* scaffolds from Higgsfield town_building.
- PR #176: room adornments TownView.Rooms.cs (ir_* from Higgsfield town_rooms; Adorn(venue), rugs flat). GitHub MCP retired 2026-11-30: use `gh api` REST for PRs/merge.
- Ideas left: terrain art via Higgsfield, culture skylines, visible growth, interiors + NPC schedules.
