---
name: hanul-world-sim-performance
description: Campaign sim speed work (2026-11-29) - profile of a five_continents map tick, the three fixes (lazy hash, AI threat table, parallel battles) with numbers, how to profile with dotnet-trace, what is left
metadata:
  type: project
---

Youngjae approved (2026-11-29 09:40Z) doing the multi-core / data-oriented sim work early, keeping determinism.

**Profile (five_continents, seed 1, before):** map tick ~954 us: WriteHash every tick 21%, CampaignAi.NearestThreatenedOwnRegion 20% (MarchTable Dijkstra per army + Threat O(regions x armies)), headless battles 35% (~240 ms each).

**Fixes:** `Simulation.Advance()` runs a tick without hashing; `LastHash` computes lazily (same value). Used by CampaignRun, HeadlessCampaign, headless battle fields. CampaignAi builds a per-Think threat table in one pass over armies and only builds a march table when something is threatened (cache reset at each Think: tests mutate the world between Thinks). `CampaignBattles.FightAllHeadless` fights a tick's battles with Parallel.For (setups built on the caller thread; `UnitType.Traits` made thread-safe). Result: 20 days 121 s -> 73 s, map tick 954 -> 350 us, hash b71af5844d82c2eb unchanged. Server `--serial-battles` for comparison. Tests: ParallelSimTests.

**Profiling recipe:** `dotnet tool install -g dotnet-trace`; `dotnet-trace collect --format speedscope -- dotnet $PWD/server/Hanul.Server/bin/Release/net8.0/hanul-server.dll --headless-days 4 --scenario core:scenario/five_continents` (dll is hanul-server.dll; absolute path); speedscope is "evented" (O/C events), aggregate in Python.

**Done 2026-11-29 (PR #28):** AI battles run off the frame loop via main's `HeadlessBatch` (another thread built it in parallel; my own Task.Run version was dropped in the merge). Battles not involving the player/viewed court are fought at 1/4 size (`HeadlessBatch.Prepare(..., divisorOf)`, `CampaignRun.QuickDistantBattles`), 45/48 same winner, 6% loss error (ScaledBattleTests).

**Left:** parallel AI Think per faction (needs a read-only audit), SoA army storage.

Related: [[hanul-campaign-map-art]], [[hanul-five-continents]].
