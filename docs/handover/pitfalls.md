# Known pitfalls

## CI

- Sim tests run in **4 timed shards** (PR #171), 25-min timeout each. `tools/ci/shard.py --shards 4 --index N` prints
  the filter; the last shard runs every class not listed, so a new test class lands there. Rebalance after big test
  additions: run with `--logger trx`, then `python3 tools/ci/shard.py --update <file.trx>`. If a shard nears 25 min,
  raise the shard count in `ci.yml`'s matrix and the `--shards` argument. (`memory/hanul-ci-sharding.md`)
- The full suite takes ~15 min; while fixing, re-run only failing tests. The repo is public, so Actions minutes are free
  (they ran out once while private: `memory/hanul-ci-minutes.md`). Main CI and export do not cancel in-progress runs.
- CI also checks: content schema (`node tools/content-check/check.mjs content`), i18n (`tools/i18n/extract.py --check`:
  every Korean string needs an `en`), regenerated sprites, a keep `.import` for every client PNG, hotkey table tests.

## Deterministic sim

- Read `memory/hanul-sim-test-pitfalls.md` before adding a system. Adding any random draw to the main stream shifts the
  whole sequence and flips unrelated campaign tests; new systems draw from their **own random streams** (faith, wilds,
  roads, plots all do). Loyalty walk-outs, day alignment and dead bands under contract also flip tests.
- New state must go through `WriteHash` and `Save`/`Load`, with a determinism test (CLAUDE.md hard rules).
- Enum tails: merge new enum members at the end (`memory/hanul-hero-daily-life-2.md`).

## Keys

- Every key is a row in `client/src/KeyMap/HotkeyTable.cs`; `HotkeyTableTests` fails on two commands sharing a key in one
  active set. Taken at the handover: treasury/workshop **Shift+B**, stratagems **Shift+R** (PR #217), council Shift+C,
  faith Shift+F, culture Shift+T, city Shift+N, manor Shift+P, goals Shift+G (PR #200), books Shift+U, command bar `, time Space
  and 1-4. Check the table before picking a key.
- New screens never pause by setting speed: add a `ClockHold` and set it in `HoldClock` (`memory/hanul-world-clock.md`).

## Sentence model

- Free talk and the command bar now run on the **e5-small-ko-v2 int8 ONNX transformer** (`shared/Hanul.Sense`,
  `tools/sense/transformer.py`, 36 MB pruned) behind `ISentenceEncoder`. The old `sense.bin` table is only the fallback
  and was not re-distilled for the newest actions (distill takes >20 min on 4 cores). ONNX never enters `sim/`.
- Running `tools/souls/content.py` deletes talks/aims: `git checkout -- content/core/talks content/core/aims` after.

## Generators

- Content and art are generated: edit the generator (`tools/...`), never the JSON or PNGs it writes. The full command list
  is in `CLAUDE.md`.
- Godot `.NET` export needs `client/Hanul.Client.sln`, else the build ships no data folder and crashes at start
  (`memory/hanul-playable-builds.md`).
- `static readonly` arrays of `Loc.T` freeze the language at first use; use `=>` properties (`memory/hanul-localization.md`).

## Merging between threads

- Many threads touch the same files (ui.csv, HotkeyTable, CampaignWorld partials). Merge `origin/main` before the PR's
  final CI run, re-run only the affected tests after the merge, and re-run extract.py if ui.csv conflicted.
- Taking main's side of a conflicted `PeopleText` drops the English josa guard.
