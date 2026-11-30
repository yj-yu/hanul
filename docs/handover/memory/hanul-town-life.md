---
name: hanul-town-life
description: Town life sandbox (2026-11-29/30): skills, activities, encounters, callings, repute, ventures and their happenings, townsfolk lives, chained hardships; sim files, client T screen, rules to keep.
metadata:
  type: project
  modified: 2026-11-30T05:17:52.128Z
---

Youngjae (2026-11-29): "자유도를 최대한으로… 컨텐츠 가득한 게임"; (2026-11-30) living, dynamic, local-only world.

**Content (ko/en, schemas):** `content/core/{skills,activities,encounters,interactions,ventures,callings,hardships}`.
Skills `gambling`/`arms`/`trade` are looked up by role. Encounter venue `road` fires on arrival, `venture` for business
happenings. Generators (repute.py, business.py, hardship.py in scratchpad `lifegen/`) are not committed; edit the JSON.
Checker: scene reachability, refs, `{other}` only where someone exists, hardship follows/days.

**Sim:** `CampaignWorld.Life.cs` (state, effects `LifeEffectKind` with optional `max`, heat/arrest, LifeDaily order:
Callings, Repute, Ventures, VentureHappenings, TownFolk, Hardships), `.Encounters.cs`, `.Dealings.cs`, `.Callings.cs`
(5 ranks, wage daily, failed test waits 10 days), `.Repute.cs` (region -100..100, check +repute/10, >=40 halves arrest,
heat costs half as repute), `.VentureLife.cs` (every 8 days per hero venture), `.TownFolk.cs` (every 12 days a drifter
takes a calling, tests, founds a business; non-hero notes go to `TownNewsOf`, presentation only).
New enum values go at the tail. Obstacle codes: "business" (venture), "hardship", "repute", "calling".

**Hardships (cycle 6, 2026-11-30):** `CampaignWorld.Hardships.cs`, own random stream (`Seed ^ HardshipStream`, saved),
so it does not shift world draws. 7 kinds: drought/flood/locusts by season, famine/plague/unrest via `follows` chains
and `spread` from linked regions, war_refugees by `war`. Effects: food regrowth % and recruits % in DailyUpkeep,
`OrderBreakdown.Hardship`, prices % (city PriceOf, InnPrice), outlaws (respect RegionsPerOutlawBand cap), drifter
flight, army morale loss. Effect `relief` shortens; requirement `hardship`. 9 deeds + 6 scenes. TownPanel header shows
"재해: 기근 12일".
Courts respond (PR #170): `ReliefCommand` (price 40+4/day left, -10 days, +4 order), AI relieves lowest-order stricken
land above a 250 reserve, realm panel J key; `RumorKind.Hardship` in tavern rumours. CI full suite now ~23 min locally
and CI jobs hit the 30-min limit: threads merge after a local full run plus post-merge quick checks.

Boons (PR #191/#207): bumper_harvest/great_fair/peace_settles have `boon` (Relieve skips them, CountOmens too) and `draw`
(daily chance a neighbour's drifter moves in); harvest morale -1 cheers camps. Defs sorted by id: tests look up by id.

**Client:** T = `TownPanel` (pages incl. 소식 news), `EncounterDialog` auto-opens, `--town=<page>` screenshot flag.

**Ideas next:** armies avoiding plague, refugees raising the neighbour's crowding,
hardship rumours on the map, goods as crafting inputs, guild ventures with members as characters.

Branch restart after a squash merge: force-push is blocked, use `git merge -s ours origin/<branch>` then push.
Related: [[hanul-hero-mode]], [[hanul-quests-travel-roles]], [[hanul-sim-test-pitfalls]].
