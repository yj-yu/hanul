# Living journey, spatial art and modern UI — design reform

Status: proposed direction, 2026-11-30. Latest user direction: dynamic motion, non-flat presentation, CK3-style political depth plus Taiwu-style personal growth, walkable towns, travel, pilgrimage and achievements; modern online RPG UI rather than legacy window-adjacent explanations. Reference mechanics, never copy names, text or proprietary art.

## Core loop
Choose a personal purpose -> plan a journey -> physically travel through connected ways -> encounter people, dangers and opportunities -> arrive, work/train/worship/trade -> record consequences and relationships -> return or choose a new purpose. Realm and battle play remain equally valid; personal achievements must create strategic consequences without mandatory grinding.

## Reuse before adding
Explorer, FieldView, ExplorePanel, Wilds, Roads, Tides, DailyRecord, companions, Faith, Souls, skills, artifacts and saga already provide seams. Verify current merge state of Aspirations #200 and Annals #209 before touching those modules. Do not duplicate action registries or invent fictional game state.

## First playable journey
Hear about a holy site, choose a route and companions, buy food, encounter a merchant or danger, camp, reach the shrine, discover its local account of creation and return with a journal entry. Include optional escort or trade. Every stage uses real commands and existing state; no scripted teleport or fake achievements. Measure existing experience and add missing seams.
- Route planner: cost, season, hazards, supplies and optional stops.
- Chronicle of life: actual visited places, deeds, memories, mentors and promises.
- Pilgrimage: local rites, witnesses, competing accounts and real completion.
- Strategy: traffic feeds markets and logistics; relationships and veteran experience feed recruitment. Preserve battle balance.

## 2.5D presentation
Preserve the authoritative map and collision coordinates. Separate visual elevation from sim position, sort world objects by ground contact, use consistent directional contact shadows and occlusion, layer foreground/midground/background where appropriate. Start with one town and one field; compare native and enlarged screenshots before rollout. Do not imply a visual slope is traversable or blocks line of sight unless sim agrees. Keep low graphics fallback, avoid costly per-object lights and full-screen effects. Follow character-art-motion-v2.md for compact expressive heroes and equipment.

## Modern UI architecture
World first: minimal permanent HUD, semantic icons plus readable labels, compact top status and bottom action dock, latest two activity headlines with one-click full chronicle. Move long explanations to a contextual inspector, progressive disclosure and help on demand; keep action consequences visible before commitment. Prefer dedicated full-height character/journey/realm screens or a single context panel over stacked windows. Keep keyboard and mouse parity and existing ActionCatalog/HotkeyTable; do not add duplicate actions. Use UiTheme tokens, reusable components, Korean and natural English. Do not add a second UI framework.
- Next: audit actual 640x360 and 1280x720 screenshots in both languages; check overlap, overflow, contrast, input focus, scaling and click targets.
- Fixed contextual command/route preview rather than long cursor-following text; retain the target and outcome, and avoid covering primary actions.
- Journal and quest tracking with actual objectives, route progress, filters, jump-to, optional pinning. Existing journal and chronicle data are authoritative.
- Town interaction: nearby action prompts, contextual NPC dialogue, clear conversation history and equipment preview.
- Motion: short cancellable transitions, reduced-motion option, no animation that blocks commands.

## Parallel ownership and acceptance
Separate visual, UI, journey and sim workspaces. Integration owns common registry/schema/localization and resolves PRs before divergence. CI, content validation, actual screenshot review, input playtest, performance baseline and deterministic replay are required before declaring a feature shipped. Main direct commits only for isolated changes. Report actual build state and playable links; no unverified visual claims.
