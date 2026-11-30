---
name: hanul-campaign-layer
description: Campaign sim rules at commit 4317562 (2026-11-28): march and seasons, supply, recruits, militia, capture time, the army orders (move, halt, pursue, raid, merge), headless --scenario runs and known gaps
metadata:
  type: project
  modified: 2026-11-28T21:46:30.487Z
---

# Campaign sim rules (commit 4317562, 2026-11-28)

**Setup:** `CampaignSetup.FromScenario(content, id, seed, factions?)` (also `BorderWar`, `WorldWar`, `ScenarioId("border"|"world"|id)`);
the world keeps only the scenario's regions. `MarchTable(army, from)` = one Dijkstra per decision. The scenario names a
calendar and opening season (`CampaignSetup(..., calendar, startSeason)`; hand-built setups without one have no seasons).

**Constants:** 2 Hz, 3,600 ticks a day, 150 an hour; march 40 units/day x speed 1.5 x terrain (plain 1, river/coast 0.9,
hills 0.75, forest 0.7, mountain 0.5) x2 on roads x the season's march factor; a battle freezes both armies until
`BattleResultCommand`; the loser retreats 12 h at x1.5 untouchable, morale -20/+10; capture needs >= 20 men, uncontested,
4 h per wall level; food 10 days, eaten at the season's ration per day, starving = morale -10 and 5% per squad per day;
regions regrow max(1, food/10 x harvest) per day; recruits per day max(1, food/30), cap max(perDay, food/2), scenario
levy = starting recruits as % of cap; an idle army under 20 men at home disbands into recruits. Militia: a region with
>= 20 recruits and no owner army raises them (infantry 3/5 + spear 2/5) against an idle hostile army of >= 20, before
encounters; militia never marches, takes no reinforcement, disbands into recruits when beaten.

**Orders (`CampaignCommands.cs`):** Move (clears pursuit/raid), Halt (same), Pursue (`Army.Pursuing` = quarry id;
re-plans toward the region the quarry stands in or marches to, waits where it is bound, ends when the quarry is gone or
unreachable or the pursuer loses), Raid (`Army.Raiding`: 2 food/hour to the raider up to 10 then spoiled, recruits
-1/10 per hour, morale +1/hour, the raider never captures; ends with `RegionPlundered` at 0 food and 0 recruits, or on
move/halt/ownership change), Merge (same faction, same region, target not militia or in battle: blocks of the same unit
fill to establishment first, the rest join as new blocks, food/morale averaged by heads, source struck off,
`ArmyMerged`). All in hash and save/load.

**Headless:** `hanul-server --headless-days 30 --seed S --scenario world` prints a chronicle with `day 8 (spring 8) 07h`
stamps and `scenario= days= battles= captures= regions=... armies_alive=`. 131 sim tests.

**Known gaps:** no diplomacy (all fight all), no sieges or garrisons, no supply lines, events, fog or sea lanes (the
summer monsoon closing them is in the design); terrain factors and AI thresholds are constants.

**Why:** the rules every client and the server share. **How to apply:** keep every rule in sim/content. AI rules:
[[hanul-campaign-ai]]; map and calendar content: [[hanul-continent-content]]; scene: [[hanul-campaign-client-scene]].
