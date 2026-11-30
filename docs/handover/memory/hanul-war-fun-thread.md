---
name: hanul-war-fun-thread
description: Thread "판타지 전쟁을 더 재밌게" (from 2026-11-30): owns war fun cycle after cycle; cycle 1 command mode, cycle 2 great battles (CrowdLayer), cycle 3 sorcery circles + monsters (spells, cleave, scale-2 beasts).
metadata:
  type: project
  modified: 2026-11-30T02:11:37.365Z
---

Youngjae (2026-11-30 01:55): "판타지에서 전쟁을 더욱 재밌게 하는 것이 우리 목표야" — this thread keeps improving war,
cycle after cycle, merging when tests pass. Same minute: battle controls feel hard -> try advanced, unique,
convenient control; and large-scale wars that run on low-spec PCs are our edge (2D pixel art).

**Cycle 1 (branch claude/project-thread-yq84ao): command mode.**
- Before: the mouse was tied to the general's sword (LMB swing, RMB block); squads only by number + letter keys.
- Tab toggles 지휘 모드: lieutenant (`Hanul.Shared.Command.BattleAide`, a filtered BattleAi for the player's side)
  drives the general; LMB click/box/double-click selects, RMB moves (group keeps shape) or attacks the enemy under the
  cursor, RMB-drag draws a line (`BattlePlanner.AlongLine`), Shift queues (`OrderQueue`, client-side, pumps one
  step per finished step, emits only SquadOrder/SquadFace commands so lockstep and replays stay exact).
- P tactical pause and O speed (0.5/1/2) for LocalBattleSession only (IBattleSession default members CanPause/Paused/Speed).
- K hands chosen squads to the lieutenant (jade diamond mark); any manual order takes them back.
- F1-F4 plans: 전군 돌격 / 방어선 (HoldLine: foot front, archers 5 behind, horse wings) / 양익 포위 (Envelop: horse
  round both ends then attack nearest) / 물러나 재정비 (HoldLine forward -12). No selection = whole army.
- `battle.all` moved from Tab to the backquote key. Wheel zooms 0.4-2 in both modes.
- Screenshot flags: --command --zoom= --look= --select= --drag=x1,y1,x2,y2 --plan=battle.plan.X --pause-at=T.
- Tests: sim/Hanul.Sim.Tests/BattleCommandTests.cs.

**Cycle 1 merged as PR #98 (2026-11-30).** CI never started on that PR while main kept moving; merged after the full
local suite plus a focused re-check on the merged head (the pattern other threads use).

**Cycle 2: great battles (PR #101, merged 2026-11-30).** Sim already keeps up: 6,080 men = ~5 ms/tick (11 ms at 7,600) vs 50 ms.
Drawing was the cost. `client/src/CrowdLayer.cs`: one MultiMesh per sprite sheet (16 floats/instance: 2D transform,
colour, custom = frame col/row/cols/rows, canvas shader picks the cell), behind the scene (ShowBehindParent) so
banners and orders stay on top; used when zoom < 0.75 or > 900 soldiers on screen (`--crowd=on/off` forces).
Banners scale 0.9/zoom; BattleHud groups cards by unit type above 9 squads (number keys pick kinds).
`BattleSetup.Grand` (400-tile field, 4 corps x 2 lines, squads x2, ~3,040/side, 64 squads); title entry 대군 전투,
flag `--grand`; `GrandBattleTests` asserts < 30 ms/tick. Software rendering here cannot measure real fps; the HUD
shows fps and the host count top right.

**Cycle 3 (round 3, 2026-11-30): sorcery and monsters.** UnitType.Spell (kinds fire/thunder/ward/mend/dread; range,
radius, power, cooldown s, windup ticks, duration s) cast by `BattleWorld.Spells.cs`: telegraphed `PendingSpell` list
(client rings), auto-target every 5 ticks or `SquadCastCommand` (client key J at the mouse). Monsters: tag `monster`
(half casualty shock, immune to friends' rout panic and dread), `stats.cleave`, `sprite.scale` 2 (client and CrowdLayer
draw bigger), riderless beasts = body/head/helmet/weapon "none" + beast mount part. Each old culture got role support
(circle, 20 men) + unique (6 beasts); `BattleSetup.Skirmish/Grand(wonders: true)`, server `--wonders`, client on by
default (`--no-wonders`). Campaign armies do not field them yet. Youngjae also asked (03:15): skill upgrade paths /
signature variations for generals (small effects), aging looks, an evolving rulers' politics system (other threads?).

**Balance of wonders (2026-11-30):** monster attack is the big lever (+-1 attack moves a culture ~7%); a monster
removed drops a culture to ~2%. Ward at half damage gave Karamsar 82%; now 2/3 damage, radius 3, cd 28, dur 5.
**Cycle 3 merged as PR #151; cycle 4 merged as PR #160 (2026-11-30).** **Cycle 4: war goals + war score** (`CampaignWorld.WarGoals.cs`): goal region per side, score -100..100 from battles
(+6), regions (+10, seat x2, goal +5), goal held +1/day; DemandTribute/DemandCession offers (CourtPanel R/L).
Youngjae 2026-11-30 05:02: after each thread finishes, keep adding improvements; always guard balance (sweep after
changes); battle fun first; link many systems into war (artifacts, renown, holy wars, supply, personalities, skills).

**Next cycles (ideas):** ask Youngjae for real fps of 대군 전투 on his RTX 4060 laptop;
then monsters/magic units, war goals + war score, sieges in stages, naval battles.
Balance method: [[hanul-battle-balance-findings]]. Related: [[hanul-battle-tactics]], [[hanul-general-skills]].
Later cycles (spirit, banner, front): [[hanul-war-spirit-banner]].
