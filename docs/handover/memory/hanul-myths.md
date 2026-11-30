---
name: hanul-myths
description: Myth layer of the world story (2026-11-30): pantheon, creation "the Parting", conflicting faith accounts with in-world sources, the no-fixed-count rule.
metadata:
  type: project
---

Youngjae (2026-11-30): world premises built on "why must it be seven" felt childish; wants depth like a many-god
setting with a creation myth (Elder Scrolls named as feel reference only; all names original).

- tools/story/myths.py -> LoreCategory.Myth (appended after Folktale), codex shelf 신화 (icon fire), second after World.
- Creation = 갈라짐/the Parting: sky 한울 and ground 누리 were one body 온 (On); something parted them; the Maek
  flows from the unhealed wound. 13 gods (god_*): 한울, 누리, 비롯 (First Fire), 그믐 (the Unlit, refused birth,
  black moon), 물마루, 바람지기, 뫼어미, 잎새, 수레, 벼리, 길손, 달그릇, 볕. No temple counts them alike.
- LoreDef.Source (in-world author + bias, shown "출처:") and LoreDef.AccountOf (event it tells; one level only,
  checked in sim + check.mjs). Codex lists sibling accounts, unheard ones as "? ? ?". Accounts known by the
  cultures of their faith family (myth_parting_sky/fire/spirit/wheel/roots/unlit, breaking_* for the night
  Heavenspire broke, account_of night_scattered).
- Rule: avoid world-framing numerology ("seven lands/cultures/claimants"); the counts that remain (nine stars,
  the shards) are disputed in-world (nine_stars is now Cheonwon's count; ninth_shard asks why that many).
- Merged in PR #133 (e1f8f53, 2026-11-30) together with spreading legends. The branch's own traditions were dropped for
  the culture layer's (main); legends gain +2 strength per kept tradition whose pillar fits the theme (CampaignWorld.LegendWays.cs),
  a won battle carries the victor's legend one town; legend AI waits out the first month (else errands test starves).
- Faith thread (faithfamilies skyvein/firstfire/spiritways/wheel/oldroots/unlit) was told the lore ids to link.
- Screenshot: title --open-codex=core:lore/<id> --screenshot-frame=40 opens an entry scrolled to its sources.
- PR #179 (401989d, 2026-11-30): LoreDef.FaithFamilies (`faithFamilies` in lore JSON, from L(faiths=)) - a court knows its
  family's tellings (gods, accounts) and hears those of faiths of regions it rules; a hero among believers where they stand.
  Faith thread's faithfamily.myth points to the same account (test checks they agree); faith screen key M opens it.
  New myths: star_iron_* (founding), myth_first_death, myth_seasons.
Related: [[hanul-saga-codex]], [[hanul-faith]].
