---
name: hanul-balance-tags-2026-11-29
description: Current culture win table (2026-11-29, tag rules + retune commit) with every culture at 45-55% and 19 of 21 pairings in band, the levers learned, and the two pairings still out (hanmoe:karamsar, jargai:mahadipa)
metadata:
  type: project
  modified: 2026-11-28T23:00:58.779Z
---

# Balance with tag rules (2026-11-29), casualty shock 260

**Rules (sim `BattleWorld.MeleeDamage/ShotDamage`, `UnitTraits` parsed from unit tags):** anti_cavalry soldiers
deal +4 to mounted ones and a charge into them keeps half its bonus; armor_piercing shots (eldmark and cheonwon
archers) skip the target's defence/2. Tags are a closed vocabulary in `UnitTraitNames.Parse`; unknown tags stay
descriptive. Generals are untouched by both rules.

**Table (48 games, left:right, commit "Give pikes and armour-piercing shots their rules and retune the units"):**
hanmoe: cheonwon 19:28, amanagi 23:24, karamsar 14:34, eldmark 21:25, jargai 25:23, mahadipa 26:22;
cheonwon: amanagi 21:26, karamsar 23:25, eldmark 19:29, jargai 28:20, mahadipa 24:24;
amanagi: karamsar 21:27, eldmark 19:29, jargai 24:24, mahadipa 22:26;
karamsar: eldmark 19:29, jargai 22:26, mahadipa 30:18; eldmark: jargai 18:30, mahadipa 18:29; jargai: mahadipa 15:31.
Per culture: hanmoe 45%, cheonwon 50%, amanagi 48%, karamsar 55%, eldmark 52%, jargai 48%, mahadipa 53%.
Out of band: hanmoe:karamsar 14:34 and jargai:mahadipa 15:31 (was 10 of 21 out). Log: scratchpad `sweep/final.log`.

**Stats changed:** hanmoe all units morale +5 (60/65/70/75); jargai archer morale 65->55, cavalry 70->65; cheonwon
infantry morale 55->60 and attack 11->12; amanagi infantry morale 65->60; mahadipa infantry morale 70->65, elephants
speed 2.0->2.3; karamsar infantry morale 65->70, cavalry hp 180->195 and morale 70->75.

**Levers learned (single pairings, SD ~3.4 of 48):**
- Elephant speed is the karamsar:mahadipa lever: 2.0 -> 41:7, 2.2 -> 30:18, 2.4 -> 15:32, 2.5 -> 12:36. Not only
  the 1.25x kiting cliff: faster elephants run down routers and reach archers. It moves eldmark/jargai:mahadipa too.
- Mahadipa archer morale/hp, spear morale, elephant morale/trample/charge: no effect vs karamsar.
- Karamsar HA attack -1 or spear attack -1: ~-7 wins vs mahadipa. Karamsar infantry morale: nothing vs eldmark.
- Karamsar cavalry hp 195 / morale 75 fixed karamsar:eldmark (14:34 -> 19:29) but tipped hanmoe:karamsar to 14:34.
- Mahadipa infantry morale 70->65 is neutral vs karamsar but helps eldmark.
- Hanmoe hp boosts (+10) were too much once pikes got their bonus; morale +5 alone lands hanmoe at ~45-47%.
- Eldmark infantry hp, archer attack, knight charge: no effect on eldmark:mahadipa.

**Next if revisited:** hanmoe vs karamsar (karamsar riders now heavy; try hanmoe archer attack 15 or karamsar cavalry
hp 190) and jargai vs mahadipa (jargai horse archers vs elephants at 2.3; try elephants 2.2 again with a 72-game run).

**Why:** the design promised pikes vs mounts and piercing bolts; numbers had to move with the rules.
**How to apply:** method in [[hanul-battle-balance-findings]]; previous table [[hanul-balance-shock260-2026-11-28]].
