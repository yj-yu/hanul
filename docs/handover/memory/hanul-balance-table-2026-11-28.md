---
name: hanul-balance-table-2026-11-28
description: Hanul culture-vs-culture win table for commit 38191e3 (general skills, elephants 255 hp, Jargai horse archers morale 65), full 21 pairings at 48 games, plus the levers that did and did not work
metadata:
  type: project
  modified: 2026-11-28T18:55:26.107Z
---

# Culture balance table, content of commit 38191e3 (2026-11-28), 48 games each (left wins : right wins)

- hanmoe: cheonwon 25:23, amanagi 18:30, karamsar 19:29, eldmark 23:25, jargai 21:27, mahadipa 23:25
- cheonwon: amanagi 22:26, karamsar 21:26 (1 draw), **eldmark 31:17 (65%, open)**, jargai 24:24, mahadipa 19:29
- amanagi: karamsar 25:23, eldmark 22:26, jargai 28:20, mahadipa 21:27
- karamsar: eldmark 19:29, jargai 28:20, **mahadipa 32:16 (67%, open)**
- eldmark: jargai 26:22, mahadipa 25:23
- jargai: mahadipa 22:26
- Per culture (wins of 288): hanmoe 45%, cheonwon 49%, amanagi 53%, karamsar 55%, eldmark 51%, jargai 47%, mahadipa 51%.
  Band 37.5~62.5%; hanmoe:amanagi sits exactly on the low edge. Log: scratchpad `sweep/table48.log`; rerun with
  `python3 sweep/run_table48.py <name>` (about 50 min on 4 cores).

**What moved what (48 games each):**
- Elephant hp is a see-saw: 270 -> cheonwon:mahadipa 33%, karamsar:mahadipa 54%; 255 -> cheonwon 40%, karamsar 67%.
  Elephant charge 11 -> 8 and royal guard hp -10 or morale -5 did NOT move the cheonwon pairing (still 67-73% Mahadipa).
- Eldmark pikes +10 hp or knights morale +5 fixed cheonwon:eldmark (52-56%) but sent Eldmark to 65-75% against Jargai,
  Amanagi and Karamsar, so Eldmark stayed as it was.
- Jargai horse archers morale 60 -> 65 lifted Jargai about +6% everywhere (it was the weakest culture at ~43%).
- Earlier landings: Eldmark's first draft went 24:0 and -10 hp / -5 morale / -1 attack on the standouts fixed it; Jargai's
  first draft landed untouched; Mahadipa hinges on the elephants (hp 240 -> 8~10 of 24, 280 -> 15~18), trample costs ~1 win.

**Sensitivity warning:** a 10 hp or 5 morale change swung some 48-game pairings by 15-25% (noise SD is 7%), e.g.
Mahadipa royal guard -10 hp moved hanmoe:mahadipa from 32% to 56% and karamsar:mahadipa from 46% to 29% at once.
Morale cascades make outcomes knife-edge; a robustness pass on the morale rule (softer shock, or rout checks spread over
more ticks) is the likely fix before chasing the two open pairings with single-stat trims.

**Why:** the table is the baseline every later stat or mechanic change is compared against.
**How to apply:** after touching combat or unit stats, re-run the affected pairings at 48 games (method in
[[hanul-battle-balance-findings]]) and update this file; the general skills are in [[hanul-general-skills]].
