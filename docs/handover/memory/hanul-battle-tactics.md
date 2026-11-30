---
name: hanul-battle-tactics
description: Battle tactics (PR #4 + PR #10, 2026-11-29): flank/rear blows, formations, weather, flanking riders, AI squares, forest ambush, general duels, sieges (wall/gate/garrison), client art and balance
metadata:
  type: project
  modified: 2026-11-29T05:24:50.793Z
---

# Flank, formation, weather (2026-11-29, branch claude/project-thread-88uzqj, PR #4)

**Rules (sim `Battle/Flanking.cs`, `Battle/Weather.cs`, applied in `BattleWorld.Strike/UpdateProjectiles/speeds`):**
- Aspect of a blow from the struck squad's facing: front within 60 deg, rear within 45 deg of the back, flank between;
  only while the struck squad IsFighting (routers get no aspect). Flank +2, rear +4, rear kills add to
  `Squad.ShockLosses` (renamed from TerrorLosses; counts double). `Squad.FlankHits/RearHits` cumulative, hashed+saved.
- Square: no flank/rear, charge /2 (stacks with pikes), shots x5/4, anchor speed x1/2. Loose: shots x2/3, +1 melee
  taken. Column: anchor speed x11/10, +1 melee taken. Line: baseline. The AI never changes formation (player tool, Z/X/C/V).
- Weather: Rain range 4/5, hit 3/4, riders 9/10, charge /2. Fog range 3/5. Snow range 9/10, hit 5/6, foot 5/6,
  riders 3/4, charge /2. Clear = all One (benchmark unchanged). `BattleSetup.Weather`, saved/hashed, snapshot refuses
  another sky. Campaign: `WeatherRules.Draw(seed, season.Weather)` with its own generator; calendar seasons carry
  `"weather": {clear, rain, fog, snow}` odds (schema updated). Server `--weather`, client `--weather=`; protocol 2.0.
- BattleAi `FlankOrder`: a mounted melee squad (not elephant/giant) with no enemy within 3 and no enemy horse within 15
  picks the nearest enemy squad with friendly foot within 7 of it, MoveTo a wing point (half width + 6 to its side,
  4 behind), then Attack it by id once behind its line.

**Client:** `BattleWeatherFx` (screen-space rain + splashes + lightning flash, snow, fog banks) on a CanvasLayer added
AFTER PostFx (PostFx copies the screen and would cover it); camera jumps > 40 px are not panned into the sky (that
bug pushed every drop off-screen). BattleFx shouts 측면 공격!/배후 공격! after 3 aspect blows in a 40-tick window.
Screenshots: /mnt/project-files/screenshots/battle-weather-{rain,snow,fog}-2026-11-29.png.

**Balance after the rules (48 games, sweep v1, before excluding elephants from flanking):** per culture hanmoe 53,
cheonwon 55, amanagi 44, karamsar 58, eldmark 47, jargai 48, mahadipa 44; out of band hanmoe:karamsar 11:37,
hanmoe:jargai 33:15, cheonwon:mahadipa 36:11, eldmark:jargai 16:32. Average 347 flank and 47 rear blows a battle.
Elephants flanking slowly hurt mahadipa, so elephants/giants no longer flank.
**Final (v5, merged with retune karamsar cavalry hp 195->190, amanagi infantry morale 60->65):** hanmoe 51, cheonwon 55,
amanagi 49, karamsar 52, eldmark 45, jargai 52, mahadipa 44. Out: hanmoe:karamsar 15:33, hanmoe:jargai 33:15,
cheonwon:mahadipa 31:16, karamsar:mahadipa 31:17, eldmark:jargai 16:32, eldmark:mahadipa 17:31.
Tried and rejected: elephant speed 2.35 (eldmark:mahadipa 11:37), karamsar cav hp 185 (karamsar:eldmark 15:33),
jargai cavalry morale 70 (jargai 57%). Only the 7 old cultures were swept; main grew to 21 cultures the same day.
Method: [[hanul-battle-balance-findings]]; earlier table [[hanul-balance-tags-2026-11-29]].

# Round 2 (PR #10): squares, ambush, duels, sieges
- AI square: foot melee -> Square when charging horse within 12 and no enemy foot within 5; back to Line when none within 18.
- Ambush: fighting/Hold squad anchored on Forest is `Squad.Hidden` until an enemy is within 3 (hides only if none within 10);
  hidden squads are skipped by targeting/AI. Springing gives 5 s of contact (counts down only with enemy within 6) where its
  blows are Rear. Client hides enemy hidden squads, draws own faint, shouts 기습!.
- Duels: `GeneralButtons.Duel` (client T), radius 10, yield at 25% hp, max 30 s, witnesses within 25 get +/-20 morale,
  cooldown loser 90 s / winner 30 s. AI challenges at hp>=60% and 1.1x its foe's hp*(atk-def/2). Client gold ring, 일기토!.
- Siege: `BattleSetup.Siege`, `Battlefield.WithWall` (wall x=136, 2 thick, gate 8 rows mid), Ground.Wall/Gate. Gate 12000 hp,
  riders can't batter, elephants/giants ram x4, a shut gate stops a squad anchor. Garrison (side 1) holds until enemy inside
  within 24 or gate down; besieger AI sends rams/strongest foot at the gate (RamOrder), the rest climb. Results: hanmoe
  storms eldmark 6/10, mahadipa:amanagi 5/10, horse cultures (jargai, karamsar) 0/10 - intended flavour. Not yet wired to
  campaign walled regions. Client `BattleWalls` (merlons, red-roof towers, oak gate cracks), --siege, 성문 함락!.
  Screenshots /mnt/project-files/screenshots/battle-siege-{wall,gate}-2026-11-29.png.
- Sweep script now takes CULTURES env (comma list); 21-culture sweep uses 12 seeds (24 games/pairing, ~1 h on 4 cores).

# Round 3 (PR #14): stratagems (Sim `Battle/Stratagems.cs`, `BattleFire.cs`, `BattleReport.cs`)
- Encirclement: each morale check counts 8 octants with >=3 enemy fighting soldiers within 6 of the anchor; >=5 closed =
  Encircled (-3 morale/check), 8 = Trapped (death ground: cannot rout, +1 melee). Radius 8 / 2 soldiers was too eager.
- Pursuit disorder: melee squad attacking a Routing or Retreat-ordered target gets DisorderTicks 4 s; blows on it +2
  (`DisorderedHits`). AI riders feign: locked with foot -> Retreat 3 s -> Attack, 25 s cooldown (BattleAi FeignOrder).
- Formations Crane (two ranks, wings forward by |y|/2, centre +1 taken, speed 0.9) and Wedge (row r has 2r+1, charge
  x1.5, +1 front, +1 taken on sides). AI: riders Wedge, foot (not pikes) Crane when outnumbering 5:4.
- Fire: SquadFireCommand (codec kind 5, protocol 4.0); 2 arrows/shot; lands on Forest -> 1/3 ignite; spreads 1/4 per
  neighbour per second, burns 15 s (rain/snow: no ignite, burns out 3x faster), 9 dmg/s terror to anyone inside; burnt
  forest reads as Open in GroundAt. AI lights arrows when its target anchor is in Forest.
- BattleReport.For(world, side): grade S-D from survivors/kills/+8 per stratagem; tallies thresholds flank 30, rear 10,
  feint 10. Client: keys Y/U/I, callouts, flames/ash, grade on the result card; strings via Loc (i18n csv filled).
- Merge lesson: main now requires Loc.T/F for every client string and `tools/i18n/extract.py` + en column.

Round 4 (siege engines, peoples' gifts, barga/dueok retune): see [[hanul-siege-engines]].
