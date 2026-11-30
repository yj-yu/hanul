---
name: hanul-battle-balance-findings
description: How Hanul battle balance is measured (sweep method, 48-game standard since 2026-11-28, noise of 24-game runs), which stat levers move a matchup, and where the current (shock 260) table lives
metadata:
  type: project
  modified: 2026-11-28T18:28:17.741Z
---

# Hanul battle balance: method and levers

**Sweep method** (scratchpad `sweep/sweep3.py`, `sweep4.py`): copy `content/`, patch unit stats (`evaluate(name,
{'unit': {'hp': 255}}, seeds, pairs)`) or culture JSON (`evaluate_patched` with `no_skills` / `no_general` /
`skill_numbers`), run `hanul-server.dll --role battle --headless-ticks 12000 --seed S --left X --right Y --content DIR`
for both orientations (seed S with X left, S+1000 with Y left), 4 workers. `HANUL_SERVER=<dll>` points it at a side
build (`dotnet build server/Hanul.Server -c Release -o DIR`) so experiments never touch the repo build; never rebuild the
solution while a sweep runs. `--trace-seconds N [--trace-soldiers NAME]` prints per-squad, per-soldier and per-general
(`casts=`) state for diagnosis. Band: 37.5~62.5% (9~15 of 24, 18~30 of 48).

**Noise (learned 2026-11-28):** 24 games have SD ~2.5 wins. The same code and content gave cheonwon:eldmark 17:7 with
cheonwon-left on seeds 1-12 and 12:12 with the seed sets swapped. So: never trim on a 24-game result; the standard is 48
games (seeds 1-24), confirm an outlier with 72, and `name vs name` order in the pair list changes which seeds each side
gets, so keep pairings in a fixed order (hanmoe, cheonwon, amanagi, karamsar, eldmark, jargai, mahadipa) when comparing.

**Why the 2026-11-28 rework happened:** mirrors were biased 48:80 (squads read other squads' anchors mid-tick; anchors are
now snapshotted at tick start). The old morale rule (loss x 100 / survivors) let the first fallen front rank dissolve a squad,
so the opening cavalry duel decided everything and +1 attack flipped matchups 16:0. New rule: shock = loss x 130 / original
size; strain -2 below 50%, pressure -4 below 25%; routs apply after the morale pass; thinned squads close ranks. Ranged squads
at >= 1.25x the nearest enemy's speed shoot-and-fall-back (Karamsar 3.0 and Jargai 3.2 horse archers; no foot archers).
BattleAi staggers first attack orders 0~6 s so sweeps measure a distribution; battles end in ~95-110 s with 4-5 rallies.

**Levers:** cavalry morale 70-75 keeps a lost front rank from routing the squad (biggest single effect); infantry morale +-5
and hp +-10 move a pairing by ~4 of 24; defense only matters at even values (damage uses def/2); archer ammo and horse-archer
attack barely matter. Reach decides how many ranks fight: 1.2 -> 2 ranks, 1.5-1.6 -> 3 ranks. Matchups against Karamsar are
the most sensitive: a -5 morale or -10 hp trim on a horse-archer culture drops it to 7~8:16 there. Culture general skills
([[hanul-general-skills]]) move a pairing by only +-2~3 of 24; removing all generals barely changes the table, so fix a
lopsided pairing at unit level, not by nerfing skills.

**2026-11-28 evening (commit ad15eba):** CasualtyMoraleScale is 260 (shock 2.6 per 1% lost; winner keeps ~50% of its
men) and a battle with no hit for 60 s ends as a draw. The table under that rule, the regime shift it caused and the
rebalance candidates are in [[hanul-balance-shock260-2026-11-28]]; the 130-era table is [[hanul-balance-table-2026-11-28]].
See also [[project-game-vision]], [[env-cloud-container]].
