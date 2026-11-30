---
name: hanul-balance-21-cultures
description: First 21-culture battle sweeps (2026-11-29): the missing-ammo bug in the generated cultures, the per-culture table after fixing it, the BALANCE retune table in tools/worldgen and what to sweep next
metadata:
  type: project
---

# 21-culture balance (2026-11-29, thread "전투를 더 전술적이고 화려하게")

**Missing ammo bug (fixed in PR #10):** the 14 generated cultures' archers had no `ammo`, so `IsRanged` was false and
they fought in melee at a 4-8 tile reach; they won ~80% against the old 7. Fixed by `ammo: 26` in JSON and
`ROLE_BASE` of tools/worldgen/cultures.py; content-check now rejects a `ranged` unit without ammo (and ammo without the tag).

**Sweep v2 (arrows fixed, before stratagem rules; 24 games/pairing, sweep.py 12 with CULTURES env, ~75 min):**
amanagi 46, barga 86, black_sails 40, byeotnuri 47, cheonwon 44, dolme 76, dueok 98, eldmark 47, garam 65, haein 31,
hanmoe 47, hornwind 56, jargai 34, karamsar 38, mahadipa 50, misttower 46, moraeiri 62, seorihol 61, solbaram 42,
untamed 0, yeoubi 24; 141/210 out of band. Untamed is the unclaimed-land militia (3 unit types, no cavalry, 350 men):
weak by design, ignore it in band counts.

**Retune (PR #14):** a `BALANCE` dict at the end of tools/worldgen/cultures.py, applied after each unit's flavour `adj`
in world.py, mirrors the JSON edits: dueok all hp -25..-30; barga cavalry hp -70 attack -2, infantry hp -10; dolme
def -1 (inf/spear/cav), infantry morale -4; garam cav hp -15; moraeiri inf hp -10; seorihol inf morale -4 cav hp -10;
yeoubi inf +15 spear +10 cav +15/def +1; haein inf/spear hp +10 morale +4; black_sails cav hp +10.
**v3-v5 (with the PR #14 stratagem rules):** two more passes (cumulative BALANCE: dueok inf hp -50 atk -2, spear -50,
archer -45, cav -65; barga inf -15, cav hp -135 atk -2 morale -7; garam cav -25 inf -5) plus old cultures jargai all
units hp +10 and mahadipa elephants hp -10. v5 table: amanagi 45, barga 67, black_sails 42, byeotnuri 45, cheonwon 46,
dolme 53, dueok 64, eldmark 48, garam 57, haein 45, hanmoe 49, hornwind 51, jargai 41, karamsar 54, mahadipa 57,
misttower 57, moraeiri 59, seorihol 51, solbaram 50, untamed 1, yeoubi 56. 55 of 190 non-untamed pairings out of band
(24-game noise is ~10 points per pairing, so judge by per-culture averages). Still high: barga (giant riders) and dueok
(all units terrifying) - next levers: barga cavalry count or giant trait, dueok morale.
See [[hanul-battle-tactics]], method [[hanul-battle-balance-findings]].
