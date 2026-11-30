---
name: hanul-localization
description: How Korean/English works in the Hanul client (PR #5, 2026-11-29) - Loc with Korean source strings as keys, ui.csv, NameRoman for generated names, settings/--lang, extract.py check in CI, gotchas
metadata:
  type: project
  modified: 2026-11-29T05:37:39.527Z
---

Merged into main as PR #5 (119d766, 2026-11-29 09:4x UTC; branch claude/project-thread-plxn4t) on Youngjae's ask "영어 버전도 옵션에서 설정".

- `client/src/Loc.cs`: Korean source text is the key. `Loc.T("…")`, `Loc.F("{0}에서 이겼다", …)` (invariant
  culture, composite format), `Loc.C("tab", "포로")` reads row `[tab] 포로` first (for words whose English depends
  on place). `Loc.Of(LocalizedText)` / `.Local()` for content; `person.Shown()`, `ShownGiven()`, `house.Shown()`.
- Table `client/assets/i18n/ui.csv` (columns `ko,en`, `\n` escaped). Has a `ui.csv.import` with importer="keep" so
  the Godot editor does not turn it into .translation files. Loc also registers an English and a Korean identity
  `Translation` with TranslationServer: without the Korean table Godot's fallback locale (en) auto-translated every
  Label to English in Korean play.
- `tools/i18n/extract.py` scans every Korean literal in client/src (including inside $"…" holes) and syncs the CSV;
  `--check` runs in CI (content job). Fragments like `" · 은 "` translate badly: write whole templates with Loc.F.
- Josa helpers in PeopleText return the bare word in English, so `Loc.F("{0} {1} 얻었다", Subject(a), Object(b))`
  serves both languages.
- Generated names: culture nameRules carry `partsEn`/`suffixesEn` (content check verifies lengths); `NameRoman`
  segments a name into known parts (fewest pieces) and falls back to Revised Romanization per syllable. English
  always splits house and given name with a space. Jargai place parts are translated (Skylake), others romanized.
- Language choice: title menu 설정/Settings (O), saved to `user://settings.cfg` [general] language; `--lang=en`
  and `--open-settings` for screenshots. Changing language reloads the title scene.
- Layout: English court column stops (CourtColumns), tabs sized by content, battle HUD skill slots 27 px names
  (first word only; wider would hit the balance bar).
- Converter used for the bulk pass lives only in a scratchpad; re-run by hand when merging files other threads
  changed: wrap new Korean literals, `.Names.Ko` -> `.Names.Local()`, `x.Name` on characters -> `x.Shown()`.

- Merge pitfalls seen: taking main's side of a conflicted file drops the josa `Loc.IsEnglish ? word :` guard in
  PeopleText (English then shows "Empire이(가)"); `static readonly` arrays of Loc.T freeze at first use, so column
  titles/page names must be `=>` properties; narrow column headers use `Loc.C("col", …)` short rows.
- All 21 cultures have partsEn (2026-11-29); new cultures must add them.

**Why:** every new screen must stay bilingual and CI now fails on a string with no English.
**How to apply:** follow the CLAUDE.md rule; run `python3 tools/i18n/extract.py` and fill the `en` column. Title: [[hanul-title-heavenspire]].
