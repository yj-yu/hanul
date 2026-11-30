---
name: hanul-balance-shock260-2026-11-28
description: Culture win table after the casualty morale shock doubled to 2.6 per 1% lost (commit ad15eba, 2026-11-28), the 200/230 tables, the regime shift it caused, and the rebalance candidates being measured
metadata:
  type: project
  modified: 2026-11-28T21:19:13.821Z
---

# Balance at CasualtyMoraleScale 260 (commit ad15eba), 48 games each, left:right

- hanmoe: cheonwon 18:30, amanagi 14:32, karamsar 13:35, eldmark 17:30, jargai 18:30, mahadipa 15:31
- cheonwon: amanagi 15:33, karamsar 21:27, eldmark 13:35, jargai 18:30, mahadipa 24:24
- amanagi: karamsar 30:18, eldmark 26:22, jargai 18:30, mahadipa 21:26
- karamsar: eldmark 18:30, jargai 16:32, mahadipa 39:9
- eldmark: jargai 15:33, mahadipa 13:35
- jargai: mahadipa 25:23

Per culture: hanmoe 34%, cheonwon 42%, amanagi 56%, karamsar 53%, eldmark 50%, jargai 62%, mahadipa 52%; 10 of 21
pairings outside 37.5-62.5%. The winner keeps ~50% of its men (was ~40% at 130), battles still end in 90-107 s with
6-7 rallies. Log: scratchpad `sweep/table48_scale260.log`.

**Regime shift:** 200 and 230 were measured too (`sweep/table48_scale{200,230}.log`) and are no better (12 pairings out
each; hanmoe:karamsar 6:42 at 200). With the shock doubled, the fixed morale terms (strain, pressure, rally recovery)
weigh half as much and a squad routs after half the losses, so burst cultures (jargai horse archers, amanagi attack
13-14) gain and grinding cultures (hanmoe, cheonwon: hp and defense) lose. Expect the 130-era levers to be about twice
as strong per point of morale.

**Rebalance candidates (started 2026-11-28 21:20 UTC):** A = hanmoe all four units morale +5, jargai archer 65->60 and
cavalry 70->65, cheonwon infantry 55->60, amanagi infantry 65->60; B = A without the hanmoe archer and jargai cavalry
changes. Driver: `HANUL_SERVER=$S/srv_main/hanul-server.dll python3 sweep/cand.py <name> <overrides.json>` (full table
~12 min alone, ~25 min for two in parallel); logs `sweep/cand{A,B}.log`. Results go here when they land.

**Why:** the 130 baseline table [[hanul-balance-table-2026-11-28]] no longer applies; this is the table to beat.
**How to apply:** method in [[hanul-battle-balance-findings]]; keep 260 (the campaign needs survivors) and move unit stats.
