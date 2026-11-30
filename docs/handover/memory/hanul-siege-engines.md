---
name: hanul-siege-engines
description: Battle round 4 (PR #35, 2026-11-29): siege engines (SiegeKit), siege balance numbers, peoples' battle gifts, barga/dueok retune, and the pending campaign wiring with the manor thread's SiegeWorks
metadata:
  type: project
---

# Siege engines and peoples' gifts (PR #35, thread "전투를 더 전술적이고 화려하게")

**Engines** (`sim/Hanul.Sim/Battle/SiegeEngines.cs`, `BattleWorld.Engines.cs`, BattleWorld is partial):
- `BattleSetup.Kit` (init) / `BattleSetup.Siege(..., kit)` takes `SiegeKit(Rams, Towers, Ladders)`.
  `ForDays(d)` gives ladders 2+d (max 8), a ram from day 2, towers from days 4 and 8.
- Engines roll at 1.5 tiles/s with their own crews (no escort needed). An escort requirement made assaults worse.
  A defender blade within 2 tiles stops an engine. Engine rolling counts as activity for the 60 s stalemate.
- Damage per second: blade 6, arrow 1, fire arrow 3 (rams and towers only).
- Hp: ram 600, tower 1500, ladder 150.
- Ram: 600 gate dmg/s when docked.
- Climbing: tower x6 (±2 rows), ladder x3 (±1 row) over bare wall 1/8. Steer goes straight over an engine row.
- Gate 30000. Gate falling: town -30 morale, besiegers +30. This shock is what made rams worth having; without it a ram lowered win rate.
- AI:
  - RamTarget/EscortTarget/MoveOrder: a "keep marching" result no longer falls through to Attack (old flip-flop bug).
  - RamSquad uses SoldierCount (stable).
  - Tower squads cross at their docked tower.
  - Garrison engages enemies on wall tiles.
  - Archers light fire arrows when an engine is in reach.
- Same-strength 48-game assaults: none 65%, ram 83%, full 88% besieger wins.
- Flags:
  - Headless: `--siege-days N` and `--siege-kit r,t,l`.
  - Client: `--siege-days=N`.
  - BattleDescriptor.SiegeDays is in protocol 5.

**Peoples' gifts:**
- Stone-footed sap the gate x3.
- Giants climb walls at 1/2 with no wall malus.
- Forest-born hide while on MoveTo in woods.
- Marsh-born hide in marsh.
- Swift never disordered.
- Elusive count double in rings.
- Terrifying within 12 turns Trapped into Encircled.
- Amphibious immune to burns.

**Retune:** barga 67->44%, dueok 64->48% vs the other 19 (focus.py, 16 games each; dueok archers lost terrifying).

**Campaign wiring (PR #38):** `CampaignBattles.AssaultOf` returns an `Assault(Attacker, Defender, Works, Kit, Manor?)`.
- A manor siege comes first, with works from ManorDefense.
- Otherwise a town assault, when WallsOf >= `TownSiegeWalls` (2) and the owner's army is in the region. Works come from `TownWorks(walls)`.
- Outlaws and free bands are never assaults.
- Kit = `KitFor`: SiegeKit.ForDays(CaptureTicks/TicksPerDay + 1) when the attacker's faction is capturing.
- The headless, scaled and batch fights all put the besiegers on the left (AssaultFromB). A manor siege is never scaled.
See [[hanul-battle-tactics]], [[hanul-manors]].
