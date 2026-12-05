# 인수인계 / Handover (2026-11-30)

천추 / HEAVENSPIRE (code name Hanul) is handed to a new Claude session because the previous account's quota ran out.
Youngjae (`yj-yu`) directs; Claude builds. 이 폴더 하나와 저장소의 `CLAUDE.md`만 읽으면 이어서 개발할 수 있도록
모든 맥락을 모아 두었다.

## Read in this order

1. **`../../CLAUDE.md`** - commands, the deterministic-sim hard rules, content/UI/i18n rules, code style. Always in force.
2. **[directions.md](directions.md)** - Youngjae's standing directions: never ask permission, keep expanding, guard
   balance, battle fun is the core, local-only AI, native English, original names, save credits, 6-head characters,
   Chinese later, and the rest.
3. **[status-2026-11-30.md](status-2026-11-30.md)** - the last day's PRs and where every work thread stood (what was
   still open, and each thread's named next steps).
4. **[pitfalls.md](pitfalls.md)** - CI shards, sim test pitfalls, hotkey conflicts, the sentence model, generators.
5. **[pipelines.md](pipelines.md)** - build/test, playable builds and the `latest` release, the Higgsfield -> pixel
   atlas art pipeline, the balance sweep.
6. **[memory/](memory/)** - the complete project memory, copied verbatim (95 files). Start at
   [memory/MEMORY.md](memory/MEMORY.md), the index; `[[name]]` links mean `memory/<name>.md`. Every system has a file
   (rules, constants, screens, keys, what was left undone).

## Also here

- [pixelart-backlog.md](pixelart-backlog.md) - pixel-art backlog with its 인수인계 section (what to do next).
- [pixelart-style.md](pixelart-style.md) - the pixel-art style guide.
- [art/places_sheet_70da7523.png](art/places_sheet_70da7523.png) - a generated 64-place Higgsfield sheet, not yet cut
  or wired into the game.
- Design documents (Korean): [`../hanul-game-design.md`](../hanul-game-design.md),
  [`../hanul-tech-design.md`](../hanul-tech-design.md), [`../hanul-world-bible.md`](../hanul-world-bible.md)
  (synced with the latest export at handover), plus [`../ui-principles.md`](../ui-principles.md),
  [`../fun-backlog.md`](../fun-backlog.md), [`../open-source-references.md`](../open-source-references.md).

## Resuming in a new session

- To start a fresh Codex session after each task and carry progress through files, see [the session loop](codex-session-loop.md).

- Copy `memory/` into the new session's memory store if it has one, so later threads recall it.
- Check open PRs first (`gh api repos/yj-yu/hanul/pulls?state=open`) and finish them: merge `origin/main`, run the
  failing tests, merge when CI is green.
- Then pick up the threads' next steps in `status-2026-11-30.md`, or Youngjae's newest ask. Work on `claude/...`
  branches, open a PR, merge it yourself when CI is green, report to Youngjae in short Korean.
- If Youngjae wants the hourly self-improve loop back (check every thread hourly, give idle ones the next expansion),
  re-create it; see the end of `directions.md`.
