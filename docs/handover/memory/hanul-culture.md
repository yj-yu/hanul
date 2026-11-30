---
name: hanul-culture
description: Culture layer (2026-11-30, CK3-style, PR #126): traditions, ages, acceptance of foreign cultures, CultureScreen Shift+T, chronicle folding; rules and pitfalls.
metadata:
  type: project
  modified: 2026-11-30T05:42:40.915Z
---

Shipped on branch claude/project-thread-c3t9d9 with the faith layer ([[hanul-faith]]) for Youngjae's "CK 시스템을 참조해 독창적으로 세계관 확대" ask ([[feedback-english-and-ck-reference]]).

**Content** `tools/culture/content.py` (edit it, not JSON; writes schemas too): 4 ages in `content/core/ages` (story eras already use `eras`): doctrines 0/3/7/11 -> slots 3/4/5/6. 39 traditions in `content/core/traditions` on 7 pillars (martial, land, court, sea, craft, spirit, roam), cost in renown, realm modifiers (terrain allowed), needsTerrain+needsCount or needsAge; START dict gives each of 21 cultures 3 traditions. New RealmStat `acceptance` added via NEW_STATS in tools/state/content.py.

**Sim** `CampaignWorld.Culture.cs`: traditions summed in FactionStat via CultureStat (terrain-aware like doctrines). AdoptTraditionCommand costs ruler Fame x (4+adopted beyond culture's own)/4; DropTraditionCommand free. Age recounted at day%30==29 (AgeReached event). Acceptance per court per culture, +2+min(3,held/3) per month x (100+Acceptance stat)%, -1/month when no land held; OrderBreakdown.Culture = own 10, else -10 -> +5 by acceptance. Hash/save/load after faith. AI `CampaignAi.Culture.cs` monthly, keeps 20 renown reserve. Test helpers ForceDoctrines (respects prerequisites, Known[], own-culture rule, else WorldInvariants fails) and ForceAcceptance.

**Pitfall:** tradition effects change pinned numbers (e.g. Hanmoe levy rate). Write tests against the rate, not literals.

**Client:** CultureScreen (Shift+T, map.culture, Realm menu; screenshot flag `--ways=0..2` because `--culture=` already picks the player's culture). The chronicle is main's ChronicleBook (topics and weights, folding by key); faith/culture kinds are classified in ChronicleRules (my own folding was dropped in favour of it). Merged in PR #126 on 2026-11-30.

**PR #168 (2026-11-30):** native governors (born to the region's culture) add +1/month acceptance each, cap 2 (`KinGovernorGain`, `GovernedByKin`); RealmPanel lands detail shows people/acceptance/faith. Tests touching Owner must re-set it after a Save/Load clone (ownership reverts).

**PR #190/#204 (2026-11-30):** AI picks native governors (+20 score, KinGovernorScore) for not-yet-accepted lands; on capture a native governor of a foreign court (loyalty<60, not ruler's house/spouse, not hero) bows to the conqueror and keeps the seat (SubmitsToConqueror, GovernorSubmitted event) — check placed after the 3-in-10 capture draw so the random sequence is unchanged.

**Next ideas:** link faiths to the story thread's myths (core:lore/god_*, myth_parting_*, breaking_*) once on main; culture hybridisation/divergence; realm screen showing culture and faith.
