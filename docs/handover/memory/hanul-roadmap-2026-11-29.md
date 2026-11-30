---
name: hanul-roadmap-2026-11-29
description: Implementation order agreed on 2026-11-29 after the fantasy redesign (characters/life -> peoples+mercenaries -> unit rosters -> RPG -> client screens -> narrator -> world expansion -> hero mode) with the done-criterion of each slice and what has shipped so far
metadata:
  type: project
  modified: 2026-11-29T01:10:00.000Z
---

Written as "2026-11-29 구현 순서" in the game design roadmap (commit d5f7560). Each slice ends with determinism tests, screenshots, commit and push to main, and a short Korean report ([[feedback-autonomous-expansion]]).

1. Character/life system in the sim (`sim/Hanul.Sim/Campaign/People`): characters with 무/지/통/정/매, traits, origins, relations, wishes; commands RecruitCharacter, ProposeMarriage, EducateChild, AssignPost, HandlePrisoner; aging daily, adulthood at 16, decline after 50; 24-40 characters per faction plus ~60 drifters; names via culture nameRules. Done when a faction's people live through an era and save/load and hash match.
2. Peoples and mercenaries ([[hanul-races]]): content + schema, eight battle traits, standing, bands, village commands, AI. Done when bands stand on the field and standing changes hiring.
3. Unit roster redesign: 8+ units per culture with the bible's fantasy names (e.g. 천원 묵병/글창대/글자포 강노/운록 기병/옥면 금위/묵사; 자르가이 하늘활/설랑 기병/칸의 갑주기병/거짓후퇴 경기병/하늘무당/바르가 거인 용병), new sprite parts, rebalance to the 45-55% band ([[hanul-battle-balance-findings]]).
4. RPG: deeds (경험담) instead of XP, four equipment slots with unique legendary items, quests as data (`quest.schema.json`), old towers as mini battle chains, personal skills.
5. Client: court/character screen, hiring, quest log, people and character portraits, event window.
6. Narrator module: TemplateNarrator first, LocalModelNarrator (llama.cpp, Qwen3 1.7B/4B first choice) optional, `--narrator template|local|remote`.
7. World expansion ([[hanul-world-scale-and-hero-mode]]): 120 regions, sea regions, fleets, exploration, goods and trade.
8. Hero mode.

Slices 1-2 are independent and run together; 3 uses 2's trait code; 5 follows 1-4; 7-8 stand on 1-6.

**Status (refreshed 2026-11-30 04:00 UTC):** all eight slices have shipped in some form — people/life ([[hanul-blood]], [[hanul-temperament]]), peoples ([[hanul-races]]), rosters + balance ([[hanul-balance-tags-2026-11-29]]), RPG (items/sets/quests, [[hanul-fun-expansion]]), client screens ([[hanul-modern-ui]], [[hanul-action-menu]]), narrator = template only (local LLM deferred by Youngjae 2026-11-30), world ([[hanul-fractal-continents]], [[hanul-minor-lords]]), hero mode ([[hanul-hero-mode]], [[hanul-hero-month-flow]], [[hanul-hero-daily-life-2]]). Open gaps worth cycles: hero's family life at the house (spouse/children living there, visits), the hero's house drawn in TownView (town-plans thread), fun backlog ⏳ items 7 (old towers), 29-32, local-LLM narrator seam, more 내정 depth (Youngjae 2026-11-30).
