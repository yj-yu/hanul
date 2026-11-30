---
name: hanul-city-economy
description: Town economy layer 고을 살림 (2026-11-29, branch claude/project-thread-ez4gi7): content generator, sim rules (stock/prices/classes/tiers/trade/LOD), Shift+N CityPanel, merchant houses, specialties, harvests, tuning facts and next rounds.
metadata:
  type: project
  modified: 2026-11-29T16:04:31.530Z
---

# Town economy (고을 살림), 2026-11-29

Youngjae: directly managed, endlessly scalable town economy; keep deepening goods, markets, trade, building.

**Content** is generated: `python3 tools/city/content.py --content content` rewrites content/core/{commodities,classes,districts,workshops,offices,policies,guilds,taxes,tiers}; `tools/city/schemas.py` writes the schemas; content-check validates. Edit the generator, not the JSON.

**Sim** (`sim/Hanul.Sim/Campaign/City*.cs`, `CampaignWorld.City*.cs`): every land region founds a `City`. Stock/flows in thousandths, money in 푼 (100 = 1 silver), workshop amounts are whole units per level per day, salaries/upkeep in 푼, build costs in silver. Price index = clamp(100*desired/max(stock,desired/8),25,400), moves 1/4 a day. Watched towns step daily, others every 4th day (Parallel.For). Hash is a cached digest (`_cityDirty`). Tiers past the list: x1.6 people and x1.6 district room per step. Remit (default 40%) goes to the treasury (`CitySilverOf(f)` counts it for tests). `MayGovern`: hero governs the town or rules the court; a court runs its towns unless a hero governs there. Clerks (`CityStewardship`) run it when steward is on.

**Client**: `CityPanel` (Shift+N, also the town hub's 관아 door), `--city=N` screenshot flag.

**Round 2**: specialties, yearly `Harvest`, `MerchantHouse` (carts, grain hoarding, Seize/Levy), stat `speculation`.

**Round 3** (PR #96): commodity `army` wants of garrisons paid by the court (`ArmyBought`), `wares` link manors to town markets.

**Round 4** (PR #116): works have `materials`/`labour` (generator rule from cost), draw from stock by pace (floor `MinimumPace` 250, `Lacking` -2 hands / commodity), class `builds`; sea piracy `PiracyOf(route)` 6‰+3‰/sea × stat `piracy` (sea_patrol/letters_of_marque/closed_ports), raids lose cargo + a boat per house; `content/core/shocks` (ShockOdds 150, `City.Shock/ShockUntil`); RealmStat `Commerce`/`Hoarding` from trade laws into CityStat Trade/Speculation.

**Round 5** (PR #128): commodity `seasons` {season id: %} and `war` % (generator SEASONS/WAR); `City.Peril` 1 enemy next door / 2 in its lands (CountGarrisons), 2 closes `RouteOpen`; sack on forced capture (30% stock, 40% coffer to captor, `CitySacked`, not on defection); shock news echoes down open roads (`ShockEcho`, half pull, half days).

**Round 6** (PR #137): camped court armies next to own land buy grain from the nearest own town (`SupplyFromTown`, onto `ArmyBought`); `ContractPayFor` scales band pay by arms price at the seat (100-200%); raiders `PlunderMarket` 5‰/hour, half worth in silver. CI is sharded, ~20 min; GitHub MCP retired, use `gh api`.

**Rounds 7-8** (PR #155): war loans (`WarLoans`, houses lend 30% capital when a warring court < `BorrowBelow`, 20% interest, 120-day term, `DebtOf`); `RaisePrice` × arms price, recruits take arms off stalls; bloc `bread`/`debt` weights → `BlocBreakdown.Market` (±15). Enum tip: new `CampaignEventKind`s go after `CitySacked`, not the tail (tail conflicts every merge).

**Round 9** (PR #188): commodity `hard`/`holy` wants (`City.Hard`/`Holy` set in `CountOmens`); relief spends half at the town market (`ReliefFromMarket`), +5 days when stocked. Schema: `python3 tools/city/schemas.py content`.

**Round 10** (PR #216): land route capacity × `WayTradePercent` (beaten 120, wild 75), wild +30‰ cost; `WearByTrade` adds way traffic (1/20 silver, cap 15/day).

**Next rounds**: town layout thread adds optional workshop/district on structures.

Related: [[hanul-realm-management]], [[hanul-manors]], [[hanul-sim-test-pitfalls]].
