---
name: hanul-hero-setup-town-daily
description: 입지전 setup shipped 2026-11-29 — hero creation/selection screen (HeroSetupScene), walkable town (TownView + tools/townpaint), daily needs (hunger/fatigue/sleep/meals/lodging) gated by ClaimHeroCommand.Needs; flags, hand-off, pitfalls.
metadata:
  type: project
  modified: 2026-11-29T10:19:49.673Z
---

Shipped 2026-11-29 by the hero-mode thread (입지전-style setup: make/pick a general, enter towns, daily life).

**Sim**
- `HeroSetup` record: name, family, culture, sex, age 16-60, 5 abilities 10-85 summing ≤250, two traits, origin, silver 120; `Validate(content)` returns the failing field name or null. `CampaignSetup.WithHero(setup)`; `CampaignWorld.Create` makes the person after `CreatePeople`, exposed as `world.CreatedHero`.
- Birthday is offset by half a year so day 0 is not a birthday (the mortality roll killed the hero on day 1 otherwise).
- Daily life (`CampaignWorld.Hero.cs`): hunger +3/h, fatigue +2/h awake; auto meal at hunger 60 (1 silver, in a town, not busy/travelling); bed at 22h if fatigue ≥30, collapse at 100; sleep 8 h under a roof (inn price 1+dev-1 per night, or a paid room/home) else rough (15% robbery, stress). Commands `SleepCommand/LodgeCommand/DineCommand` (People/DailyCommands.cs) with obstacle strings from `DailyObstacle/LodgeObstacle/DineObstacle`. Daily: fatigue/hunger ≥70 add stress; starving ≥2 days costs fame.
- Stress from needs goes through `AddStress` (raw `+=` broke the invariants cap). A made hero's `Home` = origin region (free bed); rough-sleep tests set `Home = -1` first.
- A played hero who rules a court speaks for it: `CampaignRun.RulesCourt`/`PlayerId` (hero.Faction once Ruler) and the court's `CampaignAi` is skipped (town-hub thread). `PlayerFaction` stays -1 in hero mode.
- Runs only for heroes claimed with `ClaimHeroCommand { Needs = true }` (the client always sets it); old hero tests count exact silver, keep `Needs=false` there.
- Hash/Save/Load order: ...Life, Nemesis, Daily. Tests: `CampaignDailyTests`. Road food, houses and the hero line: [[hanul-hero-daily-life-2]].

**Client**
- `HeroSetupScene` (`res://scenes/HeroSetup.tscn`, flag `--hero-setup [--scenario= --seed= --setup-pick --setup-screenshot=path]`): tab 0 makes a person (↑↓ rows, ←→ change, type on name rows, F2 randomize), tab 1 lists the world's adults from a preview `CampaignWorld.Create` sorted by ability+fame (drifters +60; rulers no longer demoted since a played ruler runs their court). It fills `CampaignHandoff.Scenario/Seed/HeroSetup/HeroPick` and changes to the campaign scene; `CampaignScene._Ready` applies `setup.WithHero` or `heroId` and calls `CampaignHandoff.ClearHeroChoice()`. Quality thread's `GameStart.Kind.Hero` should route here (set `CampaignHandoff.Scenario/Seed/HeroCulture` first).
- The preview world is built on a `Task.Run` started in `_Ready` (aa16c33); `EnsurePreview` takes the result when done, `RefreshPick` shows "세상을 짓는 중…" until then, `_Process` refreshes when it lands. Do not call `CampaignWorld.Create` on the frame again.
- `TownView`: now drawn from town plans (town-plans thread); WASD/click walk, E at doors opens `TownPanel`, tavern door opens the inn card (1 meal, 2 lodge, 3 sleep, 4 pack). Flags `--walk` (enter town after fast-forward), `--inn`.

Related: [[hanul-hero-mode]], [[hanul-town-life]], [[hanul-sim-test-pitfalls]].
