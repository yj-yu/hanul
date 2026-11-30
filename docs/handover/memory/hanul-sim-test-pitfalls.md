---
name: hanul-sim-test-pitfalls
description: Why Hanul campaign tests flip when someone adds a system (random-sequence shift, loyalty walk-outs, day alignment, dead bands under contract) and how to write them so they do not.
metadata:
  type: project
  modified: 2026-11-29T07:45:31.745Z
---

Learned 2026-11-29 while landing hero-mode cycle 5 on top of the realm/intrigue merges.

- **Any new daily `Random` draw shifts the sequence for every later system.** DailyUpkeep order: PeopleDaily, DiplomacyDaily,
  BandsDaily, ServiceDaily, CompanionsDaily, IntrigueDaily, TournamentDaily, RoadEventsDaily. Tests that pass "for seed N" can flip
  for everyone else's commit. Fix the test by its meaning, never by hunting a new seed: wait for the announced event (scar run keeps
  stepping while `TournamentHost >= 0`), measure a delta on the one day it happens (lapse test), or loop a few days re-applying the
  setup (faction pressing loop). Upstream did the same to our companion tests in PR #8.
- **Never set `Loyalty` below `CampaignWorld.LeavingLoyalty` (25) on a person the test needs in court**: they walk out with
  (25 - loyalty)% per day (`Leave`). Use `LeavingLoyalty + 5`; discontent for factions comes from relation <= -30 anyway.
- **Daily upkeep at the last tick of day D runs with `Day == D`**; after `StepDays` the world is on D+1 while `ClosedDay`/`IssuedDay`
  say D. Align on `Day % n == 0` then step a day when a rule fires every n days.
- **A destroyed/disbanded band must not keep an Employer**: `Destroy`/`Disband` call `ReleaseContract` (ContractEnd.Lost). The
  invariant `ContractUntil >= day - 1` runs over dead armies too.
- **Road events hit heroes after day 6** (stress/fame/silver): exact-delta hero tests loop seeds until no `CourtEventFired` touched
  the hero (`Quiet` helper in CampaignQuestTests).
- **Souls (2026-11-29) use their own stream `_soulRandom`, but NewWanderers spawns through NewPerson (world Random)**, so world
  paths still shift: treasuries at day 40 changed enough that no court could afford a tournament purse (scar test now runs until
  a tournament is held, up to 100 days), and a gang fought two battles instead of one (companion test counts BattleResolved).
- **`Day - Soul.LastWith(...)` overflows** when LastWith returns int.MinValue; use the `DaysSince` helper.
- **Stale test build**: if a test's stack line points at code you already changed, delete sim/Hanul.Sim.Tests/obj/Release and bin/Release.
- Full suite is ~5 min (300 tests); run the affected class with `--filter` first, the suite once before pushing.

**Why:** three upstream tests and one of ours failed after the rebase for these reasons, none of them real sim bugs except the contract.
**How to apply:** when a test fails after a rebase, run it on a clean `origin/main` worktree first to split upstream breakage from the
sequence shift, then restate the test by what it means.

- Pick content by id in tests, never by index: PR #191 put boons (bumper_harvest) first in the hardship list and broke tests using `BreakOut(r, 0)` (fixed in #199, 2026-11-30).
