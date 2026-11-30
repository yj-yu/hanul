---
name: hanul-wilds
description: Wild ways between towns (PR #202 merged, PR #211 2026-11-30): ten way kinds, desire paths, spirit beasts, satchel, folk of the road, bandit camps, highways, tides; next ideas.
metadata:
  type: project
---

Youngjae (2026-11-30 10:03): open-world feel, towns linked through fields (swamp, hunting ground, road, desert...), many novel mechanics.

PR #202 (merged 10:49Z): one `Way` per land link (CampaignWorld.Wilds.cs, own `_wildRandom`). Kinds from `tools/wilds/content.py` -> content/core/wilds (edit generator). 발길 wear (trodden >=600, wild <300), game drifts to quietest neighbour, battle remains 30 days, 영물 spare/slay, 40-unit satchel, sell at market, halt mid-journey, hazards at set-out. `RideTicks(from,to)` for tests; hazards touch DailyRecord only via DailyOf.

PR #211 (merged 11:29Z): CampaignWorld.Roads.cs (own `_roadRandom`): passers (content/core/passers from tools/wilds/passers.py) spawn daily, merchants carry goods cheap->dear market; hero MeetPasserCommand (buy/sell/news/escort/alms). Bandit camps on busy wild ways in low-order land (Way.Camp), bar hero halfway (Wayfarer.Held, CampAt), FaceBanditsCommand pay/fight/sneak. Highways: Worn>=850 for 40 days -> Paved; 120 days wild -> OldRoad. CampaignWorld.Tides.cs: TideAt(tick) 12h25m, 15-day spring/neap; tidal ways (coast_path) ebb 0.7x / flood 1.35x; gather tide low/spring. Drowned Lands thread's seasonal causeways are a separate clock (CampaignWorld.Causeways.cs).
Client: FieldView.Way.cs + FieldView.Road.cs; screenshot flags --fields-way[=KIND], --fields-road, --fields-bandits, --fields-camp; --fast-forward is in TICKS (3600/day).
Next ideas: tolls by the holder on highways, map overlay of highways and camps, ActionCatalog entries for road actions, AI heroes hunting camps, worn ways feeding trade value.
Related: [[hanul-exploration]], [[hanul-hero-mode]], [[feedback-original-mechanics]].
