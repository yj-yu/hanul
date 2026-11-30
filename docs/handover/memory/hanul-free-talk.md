---
name: hanul-free-talk
description: Free talk + sentence transformer + command bar (2026-11-30): typed words to a person match 37 topics; e5 ONNX encoder warms in background over the sense.bin table; ` key command bar searches screens/codex/places/people/deeds by meaning.
metadata:
  type: project
---

Youngjae 2026-11-30: 10:01Z similarity model so talk feels like a living person; 10:58Z "더 가볍게 하란게 아냐 좀더 좋은걸 써"
(use a BETTER free local model, size fine); 10:59Z use it to build a great interface. Local only (no cloud AI).

- Content: tools/talk/topics.py (TOPICS, MORE, MORE_OLD, KEYS, PERSONAL, COLD_SHOULDER) -> content/core/topics + replies
  t_<topic>_<n>; topic names must not equal interaction names (check.mjs).
- FreeTalk: score = Nearest(0.75,0.25,0) of facet scores (0.85*Calibrate(cos)+0.3*letters) + KeyWeight*key lift.
  FreeTalk.For(topics, enc): table -> KeyWeight 1, Floor 0.42; transformer (Baseline>0) -> KeyWeight 0.5, Floor 0.46.
- Encoders behind ISentenceEncoder: SenseModel (sense.bin table, fallback) and shared/Hanul.Sense/SenseTransformer
  (e5-small-ko-v2 int8 ONNX, pruned to 35,418 pieces = 36 MB, tools/sense/transformer.py; Baseline 0.35; ~5 ms/sentence).
  ONNX only in Hanul.Sense, never sim/. CachedEncoder caches vectors in user://sense_cache.bin.
- Client: CampaignRun.Sense.cs WarmSense (scene start + menus) builds deep ActionSearch/FreeTalk/MeaningIndex off-thread.
- Honest scores (untuned 40 phrasings): table 32/40, transformer 38/40. Intent top-1 70->76%, top-3 90->94%.
- Command bar: CommandBar.cs (` key, row map.command), MeaningIndex (Hanul.Shared/Sense), CampaignRun.Meaning.cs Find;
  HotkeyMeanings.cs gives each map command ko/en purpose sentences (test enforces; i18n extract skips that file).
- ActionMenu shows clickable talk suggestion chips when a person is in view.
- Next ideas: chat log of several lines, follow-up questions asked back, optional local LLM for free replies.

Related: [[hanul-action-menu]], [[hanul-dialogue]].

Chinese (measured 2026-11-30, not shipped; Youngjae may do a Chinese version later): the shipped pruned model drops Han
characters, so 28 Chinese talk phrasings scored 1/28 and all-unknown input wrongly matched "joke" at 0.6+ (should go
unclear: zero the vector when every token is <unk>). Keeping Han + kana pieces in transformer.py (is_cjk filter, +20,557
pieces, 43.5 MB) gave 20/28 with English unchanged (7/8).
