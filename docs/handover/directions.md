# Youngjae's standing directions

Youngjae (GitHub `yj-yu`) owns the project and directs; Claude builds. These directions hold until he says otherwise.
Dated quotes are his own words. Fuller context for each is in `memory/` (linked by file name).

## How to work

- **Never ask for permission.** "모든 권한 승인할게 묻지마", "모든 승인은 accept 하도록 해". Take reversible steps and
  report the result. Threads open PRs on `claude/...` branches and merge them to `main` themselves once CI is green
  (early on, commits went straight to `main`; PRs became the norm once several threads worked at once).
  (`memory/feedback-autonomous-expansion.md`)
- **Keep expanding, even unasked.** Raise quality and depth every cycle. An infinitely extensible, data-driven platform.
  When a thread finishes, give it the next expansion. Threads may tear down and rebuild a system when a better design
  exists (2026-11-30 09:19).
- **Guard balance always.** Every change that touches battle runs the 48-game culture sweep; each pairing must stay in
  the band 37.5-62.5% (current: every culture 45-55%, all 21 pairings in band after PR #206). Re-run seeds before
  trimming. Hero-only bonuses must be zero for identical armies.
  (`memory/hanul-battle-balance-findings.md`, `hanul-balance-21-cultures.md`, `hanul-hero-band-war.md`)
- **Save credits** (Higgsfield / Figma). Generators and open assets first, estimate cost, low-res drafts, pack many
  pieces into one sheet (8x8 = 64 per image). (`memory/hanul-art-tools.md`)
- Reports to him in Korean, short (under 80 words when he has been away), leading with the result.

## What the game must be

- **Battle fun is THE core.** Fantasy war must be fun; easier, unique battle controls; huge wars on low-spec PCs as the
  edge; many systems should feed into war. The lone general in a grand battle (one hero commanding a great war:
  follow-the-banner, front-line presence, next: drum signals for the whole army, stratagems on the battlefield).
  (`memory/hanul-war-fun-thread.md`, `hanul-war-spirit-banner.md`)
- Blend **Bannerlord + Crusader Kings + 영웅입지전** (genres and mechanics only). CK2/CK3 wikis are the mechanics
  reference; never copy names or text. Houses and dynasties as deep as CK. (`memory/feedback-directions-ck-bannerlord.md`,
  `feedback-english-and-ck-reference.md`)
- **Original names only.** Never real-world culture names; the seven original world names (천원, 한뫼, 아마나기, 카람사르,
  엘드마르크, 자르가이, 마하디파) stay. No recreation of any existing game. Invent original, never-seen mechanics for a
  living pixel world. (`memory/feedback-original-mechanics.md`)
- **AI runs local only.** Rule-based CK3-style AI first; any future LLM is an optional in-game download running locally
  (LoRA later). No Claude API or cloud AI in the game.
- **Living dialogue with a local sentence model.** Free talk matched by a local e5 sentence transformer
  (2026-11-30: "더 가볍게 하란게 아냐 좀더 좋은걸 써" - use a better free local model; size is fine), plus a
  meaning-driven command bar. (`memory/hanul-free-talk.md`, `hanul-dialogue.md`)
- **English must read natively**, not as a translation. Every string bilingual (Korean default). (`memory/hanul-localization.md`)
- **Chinese version later.** Not started. Notes for the sentence model are in `memory/hanul-free-talk.md`: keeping Han +
  kana pieces in `tools/sense/transformer.py` gives 20/28 Chinese phrasings at 43.5 MB (shipped model: 1/28 at 36 MB),
  English unchanged; also zero the vector when every token is `<unk>`.
- **Characters about 6 heads tall** (cool, normal proportions, not big-head chibi; PR #146). Portraits: many attractive
  painted busts matched to genes; only subtle live motion; age subtly. (`memory/hanul-figure-proportions.md`, `hanul-faces.md`)
- **Many goals beyond conquest** (life's works / 숙원: merchant, sword saint, sage, saint, walker, peace...).
  (`memory/hanul-aspirations.md`)
- **An open world of linked fields**: towns and fields connected, walkable; wild ways between towns.
  (`memory/hanul-wilds.md`, `hanul-exploration.md`)
- **Codex and riddle growth**: readable books and riddle sets that teach lore and wake skills (skill 개화).
  (`memory/hanul-books.md`, `hanul-saga-codex.md`)
- **천추사**: finished games become ages carried into new worlds. (`memory/hanul-annals.md`)
- **Rumours, 계책력 and 암계**: living rumours, cunning stat, stratagems. (`memory/hanul-rumours-stratagems.md`)
- **Generational handover**: hero line, heirs, disciples. (`memory/hanul-hero-line.md`, `hanul-generations.md`)
- **Time flows automatically with speed control** (one world clock, four speeds, auto-pause). (`memory/hanul-world-clock.md`)
- **Art sheets of 64+ items, pixelized**: Higgsfield packed sheets cut into pixel atlases. (`memory/hanul-artbook.md`)
- Presentation: current-indie look (shake, particles, lighting, weather, modern HUD), realistic "real-like 2D" maps with
  live animated pixel elements, beautiful towns and manors with distinct atmospheres, care about UI
  (`docs/ui-principles.md`). Low-spec friendly. Game starts windowed. (`memory/feedback-modern-presentation.md`)
- A vast original story borrowing beloved literary structures; East Asian folktales; CK-style artifacts and event pop-ups;
  deep 내정 (realm management); a dynamic, living world with fast tech and maximum freedom.
- Steam commercial release is the goal; a short demo build for outside feedback first. Title 천추 / HEAVENSPIRE.
  (`memory/project-game-vision.md`, `hanul-title-heavenspire.md`)

## Coordination habits (re-create if wanted)

- The coordinator ran an **hourly self-improve loop**: every hour it checked threads and gave any idle one a
  self-improve order, via a self-rescheduling one-shot `send_later` chain (each firing schedules the next). It is
  stopped for the handover; re-create it only if Youngjae wants it back.
- The pixel-art thread had an hourly cycle (stopped). Older scheduled triggers named in memory
  (`trig_018XHRLutwEMKGqJft81sjMK`, `trig_01PiyWfCdbDrVGJc5iJGnzcb`) belong to the previous account sessions; check
  with `list_triggers` before relying on them.
