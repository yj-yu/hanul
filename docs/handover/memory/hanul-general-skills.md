---
name: hanul-general-skills
description: How Hanul's culture-specific general skills are built (2026-11-28): five sim kinds, per-culture data in the culture JSON, AI use thresholds, client keys
metadata:
  type: project
  modified: 2026-11-28T18:00:50.198Z
---

# General skills are data over a five-word sim vocabulary

- The sim implements five `GeneralSkillKind`s in `BattleWorld.CastSkill`: bind (friends in radius +morale and
  `Squad.BoundTicks` = no rout), fervour (friends +morale and every soldier's cooldown reset), terror (enemies -morale),
  sweep (hit everything around the general, generals included), fog (enemy ranged squads get `Squad.BlindTicks`:
  no shooting, no advancing). Cultures never add code: each `content/core/cultures/<c>.json` has a `general` block
  (hp/attack/defense/speed/reach/stamina + `skills[2]` with id, kind, names, cooldown s, stamina, radius, power, duration).
- Buttons: `GeneralButtons.Skill1 = 16`, `Skill2 = 32`; client keys E and R (retreat moved from R to B). HUD shows
  "E <name> 준비/Ns"; a ring in the kind's colour marks a cast. Result panel counts 문화 기술 casts.
- BattleAi casts when cooldown is 0, stamina >= cost + 10 and: bind -> a friendly fighting squad under morale 50 in
  radius; fervour -> 2 friendly fighting squads in radius and an enemy inside it; terror -> 2 enemy squads; fog -> 1
  enemy ranged squad; sweep -> 3 enemy soldiers within radius.
- Skill names follow the world bible's 술 갈래 table (진·맑음·거리·검), e.g. 천원 진법/천문관의 날읽기, 아마나기 검무/검가 맹서,
  마하디파 숨의 폭발/수레바퀴 진. The design doc's 장군 조작 section lists all fourteen.

**Why:** the design asks for four skills per general (two culture, two personal); the culture pair exists now, the
personal pair and mounted generals are still open.
**How to apply:** add a kind only when no existing one fits, give it a test in `GeneralSkillTests`, and re-run the
sweep in [[hanul-battle-balance-findings]] because AI generals use skills.
