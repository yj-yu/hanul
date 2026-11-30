# AI-native living world / 살아가는 세계

Status: proposed implementation roadmap, 2026-11-30. Extends CLAUDE.md and the handover memories; does not replace existing mechanics.

## Product promise
The player lives a life, not a checklist. Pixel art is a modern visual language. War remains the core strategic payoff, while travel, work, love, loss, family, culture and peaceful ambitions are valid lives. Steam release is the goal.

## Runtime architecture
- Preserve authoritative deterministic simulation, Fix64, sorted iteration, separate seeded streams, command validation, WriteHash and Save/Load.
- Keep all inference outside sim/. No cloud AI required. Existing ISentenceEncoder/e5, FreeTalk, ActionCatalog, OrderParser, Soul and AiPersonality are the first integration seams.
- Tier 0: deterministic needs, relationships, work, travel and goals for all people.
- Tier 1: existing semantic retrieval and authored replies for ordinary interactions.
- Tier 2: optional downloaded local LLM for salient conversations, grounded on a bounded snapshot of speaker, relationship, memories, place and known lore. Never pass hidden world truth or unrelated player information.
- Generated dialogue is presentation, not authoritative world state. Any proposed action is an existing typed command or a validated action registry entry; reject unknown ids, impossible actions and unauthorized orders. Explicit acceptance for player commitments. Persist accepted commands and canonical consequences, not inference randomness.
- Async cancellation, bounded queue/context/output, cache where safe, graceful fallback to authored replies when disabled or unavailable. No inference on render or simulation tick.
- Benchmark model candidates on Korean and English, memory, latency, license and distribution rights before choosing a model. Do not bundle model weights until approved and verified.

## First vertical slice
1. Conversation journal with several turns, speaker names and actual remembered events.
2. Context builder with knowledge filtering and tests (no future or secret leakage).
3. Optional local provider interface and fake-provider tests; no required dependency or cloud call.
4. One conversation that turns a desire into an existing legal action, with preview and acceptance.
5. A remembered promise, fulfilled or broken via a real game event, influences a later meeting; save/load and replay test.
6. NPC daily routine shown in town and reflected in dialogue; distant people use coarse deterministic schedules.
7. Playable demo: arrive in town, meet a person, earn a living, form a bond, travel and fight, return to a changed town.

## Parallel ownership
Dialogue team: client/shared presentation and local inference adapter. Sim team: deterministic memory/needs only. Content team: original bilingual voices and events via generators. Art team: modern pixel environments, UI team: journal and conversation UX. Integration owner coordinates shared contracts, schema, enum tails, HotkeyTable, ui.csv and CI. Separate workspaces for overlapping work; small disjoint changes can land on main with verification.

## Release gates
- Offline fallback playable; local model optional, no mandatory API key.
- Baseline and compare frame time, memory and simulation tick; report actual hardware and measurements.
- Determinism, save migration, multiplayer command validation and battle balance (48 games per pairing, 37.5–62.5%).
- Korean and natural English; clear AI availability settings and accessibility.
- Verify third-party asset/model commercial licenses, applicable Steam AI-content disclosures and current release policies before publishing.
- Never call an untested feature shipped. Record actual CI, screenshots and playtest evidence.
