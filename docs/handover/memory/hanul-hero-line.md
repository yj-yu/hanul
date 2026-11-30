---
name: hanul-hero-line
description: The played hero's line (2026-11-30) — heir order, named successor, companions following the heir, household moving into the bought house, the NameHeir/NameSuccessor naming clash, and test pitfalls.
metadata:
  type: project
---

Hero-mode thread, commits 51c522c, 4a10800, 23755a1, 27fa04e, 5ae0eba. Daily life itself: [[hanul-hero-daily-life-2]].

- Hero line (`CampaignWorld.HeroLine.cs`, 2026-11-30): `Die` computes `HeirOf` (named successor `DailyRecord.Heir` via `NameSuccessorCommand`/verb `name_successor`, obstacle `SuccessorObstacle` kin-or-companion → house heir if the hero heads a house → eldest grown child → spouse → eldest grown sibling → lowest-id sworn kin, never a played hero) before clearing spouse, then `HeroLineOnDeath` swaps `_heroes`, moves silver/home/rations, passes companions to the heir up to `CompanionSlots` (`PassCompanions`, before `ReleaseCompanions`), emits `HeirSucceeded` (A heir, B late, Amount companions followed) or `HeroLineEnded`. Client `CampaignRun.FollowTheLine` sets `HeroId` (private set) + new `BandsAi`, `LineEnded` shows in the winner chip; scene re-shows the portrait when `HeroId` changes.
- Naming clash to remember: `NameHeirCommand`/`HeirNamed`/`CampaignWorld.NameHeir` are the RULER's seat heir (Houses.cs, `house.Heir`). The hero's story successor is `NameSuccessorCommand`/`SuccessorNamed`/`NameSuccessor` (HeroLine.cs). border_war worlds have few kin links (2 parents with grown children at seed 52/53, no sibling links), so hero-line tests wed the hero to a stranger in the test to get an eligible spouse. Client reach (27fa04e): CourtPanel road page key N (`NameSuccessorAsHero`, panel keys E/X/S/N/W are not in HotkeyTable), standing column shows 뒤를 이을 이, HeroScreen Ties lists the heir as 지명/관습.
- Household (5ae0eba): `BuyHome` → `SettleHousehold` moves a Drifter/Courtier spouse (no army/travel, not a hero) to the house, event `FamilyMovedIn` (A hero, B spouse); `BedDown` at home → `FamilyEvening` (spouse/children located there, not in an army): +CampfireWarmth regard each way, `AddStress(-FamilyComfort=2)`, event `FamilyEvening` Amount=present. Children's location is never moved.
