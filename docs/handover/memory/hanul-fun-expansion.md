---
name: hanul-fun-expansion
description: Fun-mechanics expansion thread (2026-11-29): ranked backlog docs/fun-backlog.md, shipped scars/battle marks/tournaments, hourly scheduled task trig_01PiyWfCdbDrVGJc5iJGnzcb (:16 UTC) on branch claude/project-thread-lo38vi.
metadata:
  type: project
  modified: 2026-11-29T06:16:52.230Z
---

Youngjae (2026-11-29): "재미있는 게임 요소를 유명 게임들에서 잘 녹여서 확장해. 주기적으로 컨텐츠를 확장하자." Genre mechanics only; never recreate names/art/levels of a specific game.

- Backlog: `docs/fun-backlog.md` (Korean), ranked rows with owner area (`fun` / hero / house / battle / world / realm / l10n) and status. Only `fun` rows are taken here.
- Shipped: scars/marks/tournaments, storyteller #12, event chains #15, nemesis #20, item sets #25, companion backgrounds #30, legendary quests #34, oaths #37 (keys Y), achievements #42, festivals #46 (`Festivals.cs`, no state, luck from id/day; client `CampaignRun.Fun.cs` DescribeFun holds the fun chronicle lines).
- Achievements: content `achievements` (event name + subject hero/hero_second/court + count, silver boon), `sim/.../AchievementLedger.cs` is meta (not world state, no hash), client `Achievements.cs` keeps user://achievements.cfg (one "rows" string). check.mjs reads CampaignEventKind names from Army.cs.
- Cycles 11-15 (PRs #59 monsters, #61 feasts/incidents, #63 stories, #65 cards, #69 wanted): one partial `CampaignWorld.X.cs` each, picks by day/id, state hashed in order monsters → stories → cards → wanted. Wanted (#22, 20:16Z): content `wanted` ({name} in text, rewardPercent, days), courts post every 15 days, ClaimWanted in ScatterOutlaws, War-menu '수배 방'. Storyteller.cs owns WriteStoryHash (mine *CompanionStory*); new court events shift early treasuries (CampaignScarTests tops up silver). New verbs: _hudView.AddAction(label, icon, tooltip, onPress, MenuGroup.X). Horses (#23, 21:16Z, PR #72): content `breeds` (core:breed/..), `CampaignWorld.Horses.cs` (stable state hashed after wanted; foal stats the only Random draw), MountedTicks wraps lone TravelCommand ticks, court races every 30 days at seats, Travel-menu 마구간/말 사기/말 짝짓기. Backlog rows #24-#28 added 22:16Z; #24 fortunes (PR #74): content `omens` (core:omen/..), `CampaignWorld.Omens.cs`, AskFortuneCommand, bends CardEdgeOf/StoryScore/race score, Life-menu 점괘. #25 race bets (PR #78, `CampaignWorld.RaceBets.cs`, BetOnRaceCommand, settled in RunRaces). #26-#30 hunts, dojos, treasure maps, hall challenges, card stakes (PRs #81-#125). #31 cockpits (PR #131, `Cockfights.cs`). #35 camp games (PR #139, war-linked). #32 poetry (PR #149, war poems lift morale). #33 cock breeding (PR #158). #34 wrestling (PR #167). #36 war proclamations (PR #182). #37 spoils + #41 volunteers (PR #192). Next: #42 원혼 (original, Youngjae liked), then #38-#40; #7 = exploration.
- CI works again (2026-11-30, ~17 min). Main moves faster than CI: if a green PR then conflicts, merge main, verify locally (builds, content, i18n, targeted tests), merge at once and say so in the commit message.
- Merge: keep theirs then ours (hash/save lines, enum tail, check.mjs summary). Never merge main mid-suite.
- Hourly task `trig_01PiyWfCdbDrVGJc5iJGnzcb` fires into this thread's session; each run restarts the branch from origin/main, takes the next ⏳ `fun` row or a content batch, tests, opens a PR, merges it once CI is green (Youngjae approved all), posts one Korean line.
- Youngjae (2026-11-29 10:37Z): "세계를 여행하는 느낌이 들도록, 그리고 방대한 세상을 탐험하도록 해. 컨텐츠를 모든 방면에서 확장해". The exploration thread (방대한 세계 여행과 탐험 만들기) owns landmarks/ruins/fog/travel events; the hourly prompt keeps runs broad in other areas and every run also ships a content batch of at least ~10 ko+en entries across categories.

Related: [[feedback-autonomous-expansion]], [[hanul-hero-mode]].
