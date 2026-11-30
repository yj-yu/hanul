---
name: hanul-manors
description: Manor layer (장원, PR #32, 2026-11-29): placed estate buildings, commoners as workers/soldiers/officers, steward AI, walled rings into manor sieges, client P screen, art override folder.
metadata:
  type: project
  modified: 2026-11-29T11:47:59.580Z
---

# Manors (PR #32 merged 2026-11-29)

Youngjae asked for Stronghold-like estate building where commoners (백성) become economy, soldiers or generals.

- **Content:** `content/core/wares` (15) and `content/core/estates` (36, exactly one `hall`); schemas ware/estate; generator script was a scratchpad one-off (edit the JSON directly).
- **Sim:** `CampaignWorld.Manor.cs` + `CampaignWorld.Steward.cs`, types in `Campaign/Manor.cs`, commands in `ManorCommands.cs`. Own random stream (`Seed ^ 0x4D414E4F525F4C41`) so adding manor logic never shifts world random sequences. Seat/Crown manors pay from the treasury, Fief/Holding from the lord's purse; `ManorSilverOf(faction)` gives the day's treasury flow (tests summing treasury must add it).
- **Walls/siege:** closed ring (flood from hall) -> `ManorWalls(region)` adds to region walls; assault on it uses `BattleSetup.ManorSiege` + `SiegeWorks(Thickness, Towers, GatePercent, GateHalfWidth)` + `Battlefield.WithWorks`; besiegers always on the left (`CampaignBattles.AssaultFromB`); scaled headless fights fall back to full size for manor sieges. Battle thread was told to extend SiegeWorks rather than add a second siege type.
- **Client:** `ManorView` (P via HotkeyTable `map.manor`, Shift+P `map.found_manor`), `ManorField` (draw + villagers), `ManorText`, `CampaignRun.Manor.cs`. Screenshot flag `--manor=page[:estate[@x,y]]` (e.g. `0:granary@12,10` ghost, `1:grain_farm` selected). In border war seed 7, tick 23400 = daytime and faction 0 still owns its seat.
- **Art:** `client/assets/manor/hf/manor.json` (Higgsfield, art thread) wins by piece name over `tools/manorpaint/paint.py` output `client/assets/manor/manor.png`.
- **Ideas next:** steward builds rings late (only when nothing else wanted); soldiers rarely appear without barracks+arms; hero-mode founding UX; manor events/raids on the manor screen.

Related: [[hanul-realm-management]], [[hanul-hero-mode]], [[hanul-battle-tactics]], [[hanul-sim-test-pitfalls]].
