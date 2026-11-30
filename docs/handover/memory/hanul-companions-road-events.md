---
name: hanul-companions-road-events
description: Companions (길벗) riding with a hero and road life events (2026-11-29): rules, numbers, keys, tests, and the walkover-battle fix; ideas not yet done.
metadata:
  type: project
---

Shipped 2026-11-29 (hero-mode cycle 4) in `sim/Hanul.Sim/Campaign/CampaignWorld.Companions.cs` + `CampaignWorld.Road.cs`.

**Companions:** `CharacterPost.Companion`, `Character.Follows` = hero id (hashed/saved in the People block). Faction -1, no army/fief;
`LocationOf` reads through to the leader. Hire only Drifters standing with the hero (`HireCompanionCommand`; spouse free & 100%),
fee `15 + AbilitySum/10 + Fame/2`, slots `min(6, 2 + Fame/40 + Rank/2 + 1 if Captain/Chief)`, wage 2 silver/day from the hero's purse
(unpaid: Loyalty -8/day -> leaves at 0), Wanderer 1/240/day restless, relation <= -40 leaves. Battle: `GeneralStatsFor` adds
hp% = min(40, sum valour/6), attack% = min(30, sum/8), defence = min(6, sum command/50). Victory: companions +3 fame, spoils/3, +1 valour
every 2nd win. Routed band: 10% fall, 15% captured (if a court won). Hero taken/dead -> companions dropped as Drifters (CompanionLeft LeaderLost).
Only a refusal sets LastApproach. Events CompanionJoined/Refused/Left (Value = CompanionParting), deeds JoinedCompany/PartedWays/TookCompanion.

**Road events:** `CourtEventSubject.Road` ("road" in schema), `content/core/events/road_*.json` (9). Fire 1/12 per day for heroes with
Faction < 0 and NPC captains/chiefs; `other` = companion (friend/rival) or a drifter at the same place; pending with Court = -1, hero
answers via ChooseCourtEventCommand (hero player id), expiry = NaturalChoice. `CourtEventsDaily` now uses `CourtOnlyEventDefs`.
Intrigue thread agreed (2026-11-29) and separately fixed ruler-hero answering (12391ee).

**Fixed pre-existing bug:** `DropLostBattles()` each tick drops pending battles whose army starved/deserted (FightHeadless used to throw
"An army needs at least one block"), freeing the other side.

**Client:** road list column 청혼/길벗, E hire, X dismiss, 1~4 answer pending road event (shown with ⚑ in the describe box), HUD "길벗 n/slots · ⚑ 사건 (C)",
flag `--hero-companions=N` for screenshots. Tests: `CampaignCompanionTests` (9).

**Done later (cycle 5, see [[hanul-quests-travel-roles]]):** companion roles, quests as data, lone-hero travel.
**Not done / ideas:** NPC captains hiring companions, companion portraits in the road list, more road events (bounty poster, old rival). See [[hanul-outlaw-chiefs-hero-marriage]].
