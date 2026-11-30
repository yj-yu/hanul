---
name: hanul-saga-codex
description: World saga (PR #26 + the 2026-11-30 expansion): codex shelves, branching story chains, eras/world setting, title world section, generator in tools/story, flags and gotchas.
metadata:
  type: project
  modified: 2026-11-30T01:29:41.568Z
---

World story of 천추. PR #26 merged 2026-11-30 (ce74904); the expansion follows on branch claude/project-thread-epozi4.

- Data is GENERATED: tools/story/*.py (common.py helpers L/B/C/E/Q/P; modules lore1-3, eras, dynasties, legends, figures2, saga, chains, prologues). Edit the .py and run `python3 gen.py /home/user/hanul/content/core` from tools/story, then content-check. 155 lore, 91 beats, 22 prologues, 9 story quests, 15 chains, 3 eras.
- Lore categories: world/history/realm/people/figure/place/mystery/prophecy + era (timeline), dynasty, legend (archetype tales: oaths, lost heir, rivals, loyal minister, twisted prophecy; original names only).
- Branching: a court/hero beat may carry `options` (fame/silver/stress/lore), `ai` default, `wait` days; later beats follow with `when.chose [{beat, option}]`. ChooseSagaCommand (Entry=log index, PlayerId = court index or HeroPlayerId). Unanswered -> ai option after wait. Chains (`core:chain/*`, kind tale/realm) group beats; eras (`core:era/strife_3|24|40`) set StrifeBase year, known lore, quiet chains. CampaignSetup.WithSaga(era, off, on).
- Client: SagaCard shows answer buttons (keys 1-4) when run.CanAnswer; CodexPanel = vertical shelves + list + reading pane + filter (Ctrl+F) + 이야기 사슬 shelf; Browse(content) mode from the title's 세계관 entry (CodexMemory keeps lore found in any game in user://codex.cfg). New-game card row 5 / key E opens WorldSettingCard; CampaignHandoff.Saga carries it to the map.
- Screenshot flags: map --codex=, --saga-card, --saga-card=last (opens latest beat; with --autoplay sets run.AnswersSaga so questions show), --era=strife_3; title --open-codex[=legend|era|tales], --new-game=0 --world-setting. --fast-forward counts ticks (3600 per day).
- Gotchas: hero-beat fame can break tests asserting fame; keep AI defaults low-fame. Kit buttons render ~28px tall, space rows >= 32.
- Folktales (PR #94, 2026-11-30): tools/story/folktales.py, 27 East Asian folktales as LoreCategory.Folktale (appended after Legend), found by region or by the new LifeEffectKind.Lore (encounter effect {kind: lore, lore: id}). 18 generated encounters (4 storytellers folk_teller_tavern/market/harbour/temple + 14 tale scenes); common.ENC writes encounters. The towns thread's street talk (TownView.Talk.cs IsTale) should include Folktale, weighted up. Codex hints name the teller encounter.
- Cycle 2 (PR #99, 2026-11-30): tools/story/arcs.py. Chain rise (hero climb gated by when.posts/fame; rs3_kneel answer picks branch and crown), nemesis (when.nemesis + {rival} token, client fills from Character.Nemesis), six dynasty realm chains (court, cultures filter), eight peoples' hero tales gated by when.reach of their regions.
- Scenes (PR #105): chains/beats take `scene` (storypaint name); tools/story/scenes.py assigns them; SagaCard shows a strip via StoryScenes.Of (beat -> chain -> court culture land -> road/strife). Screenshot: --campaign --scenario=border_war --culture=core:culture/cheonwon --autoplay --fast-forward=151200 --saga-card=last --map-screenshot=PATH.
- Ideas next: more realm chains per minor lord, hero chains tied to companions, scene pictures per chain.
- Companion stories in chapters (PR #127, 2026-11-30): StoryDef.follows/scene; next chapter told >= StoryChapterGap (24) days after a Kept one, never after Spurned/Failed; tools/story/companions.py generates chapters 2-3 + a second past per background (52 stories; the 12 first chapters stay hand-written JSON). CompanionStoryCard pops on StoryTold (story text was never shown before); flag --story-card=<id>.
- Spreading legends (PR #133, CK-style, 2026-11-30): CampaignWorld.Spread.cs (SpreadLegend, TellLegendCommand hero or court PlayerId, town contest by Strength+LegendHold 8, monthly pay at Day%30), content/core/legends from tools/story/legendkinds.py, CampaignAi.Legends.cs, client LegendPanel (--legends flag) + map dots. Next CK ideas: cultural traditions, eras tied to lore.
