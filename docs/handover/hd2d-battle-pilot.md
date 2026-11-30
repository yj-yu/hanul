# HD-2D battle pilot

User approved the HD-2D direction subject to performance. Keep existing 2D renderer as fallback. Free/CC0-first; no paid generation without approval.

## Independent work packages
- Battle presentation: optional 3D viewport, orthographic camera, terrain mesh from existing battlefield ground data, shared world-to-render transform and inverse picking. No changes to authoritative coordinates, combat rules or save state.
- Crowd presentation: reuse existing sprite atlas and CrowdLayer batching concepts with spatially chunked MultiMeshInstance3D, camera-facing sprites, nearest filtering, cheap contact shadows. Bound particles and lights; no per-soldier Node3D or dynamic shadow light. Preserve facing, animation phase and unit selection.
- Environment: reuse CC0 intake and reproducible Blender conversion; verify licenses and avoid proprietary reference assets. Build one small field before expanding.
- Motion: peaceful and combat animations distinct; maintain gear anchors, distance-driven gait, attack state tied to actual battle events.
- UX: preserve command mode, selection, queued orders and tactical pause. Tactical overlay must remain legible at all zoom levels. Do not tie simulation fidelity to camera zoom.
- QA: compare identical seeds and command logs with 2D and HD-2D, check state hashes and save/load; run existing 48-game pairing balance gates if rules change. Profile 600, 3000 and 6080 soldiers, including magic, shadows, selection and camera movement. Record CPU/GPU frame times p50/p95, memory and hardware; no FPS claims without measurements. Target 60 FPS standard, 30 FPS low; retain fallback if budgets missed.

## Integration
Use separate workspaces/branches for environment, crowd, motion and QA. Agree coordinate and atlas contracts before integration; serialize shared scene, registry and localization changes. Inspect active PRs before starting; no unverified forced merges. First milestone: playable small battlefield with existing combat rules and optional 3D view. Second: grand battle performance comparison. Existing GrandBattleTests and historical ~5ms/tick at 6080 are baselines, not new measurements. No changes to default renderer until visual and performance gates pass.
