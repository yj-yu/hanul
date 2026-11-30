# Codex continuation — 2026-11-30

Read CLAUDE.md and docs/handover/README.md first. This is a continuation index, not a replacement for existing rules. Latest user priorities supersede old six-head figure targets and flat graphics direction.

## Existing ChatGPT contributions on main
- 113f8fe branching wartime letter story (not a complete delivery mechanic).
- e5e9aa6 AI-native living world roadmap.
- 805c5eb character-art-motion-v2.md: compact 4–4.5 head fantasy figures, equipment and motion.
- 546edcf campaign caravan graphics.
- 3444598 compact HUD chronicle and living-journey-modern-ui.md.
- 167f21f quieter UI sounds and fewer recommendations.
- 07e308f hd2d-art-pipeline.md.
- 3cf5a6c tools/hd2d asset manifest and integrity checker; candidates only, no verified imported assets.
- 2580824 hd2d-battle-pilot.md.
- patches/hanul-town-walk.patch: archived candidate patch, NOT applied or build-tested. Rebase/check against current TownView before use; review stuck handling, footstep names and actual gait. Do not blindly apply.

## Next work in separate worktrees
1. HD-2D town/field pilot (Octopath and Ragnarok-inspired original art, orthographic 3D environment + 2D sprites, fallback 2D). CC0 intake and Blender conversion first.
2. Compact stylish characters, peaceful walking without swinging swords, equipment appearance, direction-aware motion. Preserve atlas anchors and validate animation sheets.
3. HD-2D battle renderer using existing CrowdLayer principles; same sim regardless of camera; profile small and 6080-soldier grand battles. Do not change default renderer until measured.
4. UI simplicity: context actions, personality/goal-aware recommendation using existing Soul/ActionAdvisor, remove redundant menu paths without losing access, restrained audio. 
5. Journey: real routes, pilgrimage, discoveries and consequences, living towns, intergenerational history; reuse existing systems. 
6. Local AI and story: optional local models, validated commands, no inference inside deterministic tick, personal memories and original moving narratives.
7. Integration: open PRs #212, #209, #200 at last check; verify latest CI/mergeability and avoid conflicts. Actual CI/export and playable Windows asset required for release notification.

## Local reference / tools
User supplied Windows demo path: J:\SteamLibrary\steamapps\common\Octopath_Traveler2_DEMO. Read-only observation of game, accessible settings and performance only; no proprietary code/assets copied, no DRM bypass. Also reference Wandering Sword, Sands of Salzaar, Ragnarok, CK3, Taiwu, Songs of Conquest and Bannerlord for design principles. User reports uv installed and local setup commands proceeding; Blender MCP connection not independently verified. Codex local must verify. No paid generation without explicit cost approval. Scenario under consideration, Meshy optional, free/CC0 first.

## Completion gates
Implement and run tests rather than repeatedly writing design documents. Keep deterministic sim, hash/save/load, stable IDs, bilingual content, existing 48-game balance rules, low graphics fallback and license provenance. Actual screenshots/playtest and performance measurements required for visual claims. Commit work to GitHub with clear status (draft/verified), prefer independent branches for risky changes, do not force merge. Record blockers and next steps in handover. Never claim background agents are running unless verified. GitHub is source of truth for cross-environment work.
