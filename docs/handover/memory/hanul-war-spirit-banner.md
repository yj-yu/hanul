---
name: hanul-war-spirit-banner
description: War-fun cycles 5-7 (2026-11-30): campaign army spirit into battle morale, follow-the-banner order, general's front presence, balance result.
metadata:
  type: project
---
**Cycles 5-7 (2026-11-30, PRs #177/#189/#206 merged):** campaign army spirit -> squads' starting morale
(`ArmySetup.MoraleShift`, `CampaignWorld.SpiritOf` -> `WarSpirit` parts March/Leader(fame)/Faith(holy war)/Relic/Home/
Nerve(courage)/Grudge(nemesis), cap -12..+10; skirmishes 0 so the table is unaffected). #206: `SquadOrderKind.Follow`
(key L, offset <=30 from the player's general) and `General.FrontTicks` (front presence lifts own squads only; enemy
penalty pushed amanagi:eldmark to 32:13, removed). Sweep after #206: all 45-55%, all pairs in band (eldmark:mahadipa 18:30 edge).
Main itself drifted: amanagi ~54-57%, hanmoe:jargai 28:17. Next: stratagems (계책) from the rumours thread into battle; drum signals.

Related: [[hanul-war-fun-thread]], [[hanul-battle-balance-findings]].
