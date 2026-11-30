---
name: hanul-hero-daily-life-2
description: Hero daily-life additions 2026-11-29/30 — road food and camping, buying a house (home comfort), condition→battle, campfire; where the code and tests live (hero line: [[hanul-hero-line]]).
metadata:
  type: project
---

Follows [[hanul-hero-setup-town-daily]] (hero-mode thread, commits b95a82f, 4dd39eb, ddbe61e, 91ab00c, hero line 2026-11-30).

- Road food (b95a82f): `TravelCommand` from a town packs `DailyRecord.Rations` (1 per `HoursPerRation`=20 h +1, max 6, `MealPrice` each); on the road the bag feeds at `AutoMealHunger`; at `BedHour` with >4 h of road left `MakeCamp` (fair night with food, rough without). `PackCommand{Meals}` buys by hand (inn key 4, action verb "pack", obstacle "full"); events `Packed`(Value -1 by hand)/`Camped` at the enum end. `BuyHomeCommand` (inn key 5, verb "buy_home", `HomePrice` 60+40/dev step, obstacle "home") moves `Daily.Home`; event `HomeBought`; a night at home takes `HomeComfort`=2 stress off. `--inn` opens the card via `TownView.ShowInn()`.
- Inn card keys: 1 dine, 2 lodge, 3 sleep, 4 pack, 5 buy house; card is 240x170 at y=24. Action verbs "pack"/"buy_home" are in content/schema/action.schema.json, tools/sense/content.py ACTIONS (regenerate with `python3 tools/sense/content.py --content content`) and the verb list in `ActionMenuTests`.
- `CampaignEventKind` tail keeps growing from several threads: append at the very end and resolve the enum conflict by keeping theirs then ours.
- A night at home takes `HomeComfort`=2 stress off (via `AddStress`).

Related: [[hanul-hero-mode]], [[hanul-sim-test-pitfalls]].

- Campfire (a475dfa): `MakeCamp` gives hero↔each following companion `CampfireWarmth` (1) regard per camp night, `Camped.Amount` = companions present (was NightHours); a camp with empty bag AND no companions rolls `RoughRobberyOdds`. Tests that count camps must check `Camped` events inside the step loop (events live one tick).
- Condition → war: `ConditionPercent(person)` (100 for non-heroes; −`ConditionPenalty`=10 at HungryHunger/WearyFatigue, −20 each at MaxNeed/CollapseFatigue) multiplies hp and attack in `GeneralStatsFor` (People.cs). `FeelsNeeds` is false while `Army >= 0`, so needs freeze on the march: the state at ride-out counts.
- The hero line (succession, named successor, household at the house) moved to [[hanul-hero-line]].
- Regard → war (Companions.cs `CompanionBonus`): companion regard for the hero < `ColdRelation` 20 halves their valour/command; ≥ `DevotedRelation` 80 adds `DevotedAttack` 1 (stacks with SwornAttack). Companion tests set regard 60 via `Willing`, so thresholds must stay outside 60.
- The band-and-war links (veterancy, drill, seasoned event, volunteers) are in [[hanul-hero-band-war]].
