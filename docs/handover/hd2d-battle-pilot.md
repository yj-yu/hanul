# HD-2D battle pilot

User approved the HD-2D direction subject to performance. Keep existing 2D renderer as fallback. Free/CC0-first; no paid generation without approval.

## Independent work packages
- Battle presentation: optional 3D viewport, orthographic camera, terrain mesh from existing battlefield ground data, shared world-to-render transform and inverse picking. No changes to authoritative coordinates, combat rules or save state.
- Crowd presentation: reuse existing sprite atlas and CrowdLayer batching concepts with spatially chunked MultiMeshInstance3D, camera-facing sprites, nearest filtering, cheap contact shadows. Bound particles and lights; no per-soldier Node3D or dynamic shadow light. Preserve facing, animation phase and unit selection.
- Environment: reuse CC0 intake and reproducible Blender conversion; verify licenses and avoid proprietary reference assets. Build one small field before expanding.
- Motion: peaceful and combat animations distinct; maintain gear anchors, distance-driven gait, attack state tied to actual battle events.
- UX: preserve command mode, selection, queued orders and tactical pause. Tactical overlay must remain legible at all zoom levels. Do not tie simulation fidelity to camera zoom.
- QA: compare identical seeds and command logs with 2D and HD-2D, check state hashes and save/load; run existing 48-game pairing balance gates if rules change. Profile 600, 3000 and 6080 soldiers, including magic, shadows, selection and camera movement. Record CPU/GPU frame times p50/p95, memory and hardware; no FPS claims without measurements. Target 60 FPS standard, 30 FPS low; retain fallback if budgets missed.

## Desktop performance and future portability

Treat modest hardware as a core design target while developing and measuring on Windows. Keep the renderer portable by using bounded working sets, instanced sprites, visibility culling and scalable effects. Keep later mobile porting in mind as the renderer grows. Record the hardware, preset, battle size, camera path and p95 frame time for reproducible comparisons.

Keep the highest preset art-led. Prioritize clear character silhouettes, authored animation, layered terrain and readable lighting. Reduce hidden work first, then limit peripheral effects and distant detail on Light. Keep simulated troop counts, combat rules and save state identical across graphics presets.

## Integration
Use separate workspaces/branches for environment, crowd, motion and QA. Agree coordinate and atlas contracts before integration; serialize shared scene, registry and localization changes. Inspect active PRs before starting; no unverified forced merges. First milestone: playable small battlefield with existing combat rules and optional 3D view. Second: grand battle performance comparison. Existing GrandBattleTests and historical ~5ms/tick at 6080 are baselines, not new measurements. No changes to default renderer until visual and performance gates pass.

## Tilted terrain and modeled scenery

The first `--hd2d-battle` terrain camera used a 52° pitch and kept ground coordinates projected to the same screen positions used by movement, selection and orders. Ground materials continue to sample the original battlefield coordinates. Trees, rocks and reeds use spatially batched meshes, with a tighter model budget for grand battles. Smaller details and scenery beyond the model budget use the existing sprite pass. Both renderers use the existing battle simulation.

Native Godot 4.7.2 Compatibility, GeForce RTX 4060 Laptop, clear weather. At tick 120, the 432-soldier forest battle matched hash `f04160b6948f91bb` in 2D and with the relief renderer. Maximum projection drift measured at terrain vertices was 0.00020 px at the tested 0.65× and 0.90× zooms.

Measured 780 frames after a warmup with the same scenario per pair. Times are p50/p95 in milliseconds. RSS is resident memory in MiB. The run measures autoplay, leaving player-issued orders, magic-heavy effects and camera stress for further profiling.

| Soldiers | Relief | Frame interval | Render CPU | Render GPU | RSS |
| ---: | :--- | ---: | ---: | ---: | ---: |
| 432 | Previous | 16.67 / 19.08 | 0.83 / 1.81 | 0.89 / 1.63 | 350 |
| 432 | Tilted | 16.66 / 19.19 | 0.92 / 1.43 | 1.07 / 1.38 | 363 |
| 3,024 | Previous | 6.26 / 45.59 | 1.01 / 1.67 | 1.16 / 4.31 | 381 |
| 3,024 | Tilted | 10.28 / 38.40 | 0.93 / 1.23 | 1.24 / 5.78 | 381 |
| 6,288 | Previous | 4.04 / 70.68 | 1.14 / 1.38 | 1.70 / 6.74 | 382 |
| 6,288 | Tilted | 3.77 / 67.96 | 1.19 / 1.39 | 1.66 / 6.20 | 397 |

This pilot kept 2D as the default while grand battle frame times were being measured. The current client opens battles in HD-2D with Balanced or High graphics, and in 2D with Light graphics. The graphics preset is read when the battle opens. Old battle-renderer choices are ignored. The `--hd2d-battle` and `--flat-battle` launch switches remain available for renderer comparisons.

## Grand battle target-query timing

A rainy river battle with 6,288 soldiers ran the same moving and zooming camera path with each build. Godot 4.7.2 Compatibility used an RTX 4060 Laptop GPU. Every build used optimized managed assemblies and a fixed simulation delta. Timings use actual wall-clock intervals and measure 540 rendered frames after warm-up. Each run reached tick 235 with hash `4287a86308e8e49e`.

| Run | Simulation update p95 (ms) | Time between frame callbacks p95 (ms) |
| --- | ---: | ---: |
| Baseline 1 | 7.169 | 10.078 |
| Filtered grid 1 | 5.830 | 9.386 |
| Baseline 2 | 6.987 | 9.765 |
| Filtered grid 2 | 4.530 | 7.309 |

The grid skips cells populated only by the querying side. It continues to visit mixed cells in the same order and resolves visibility, distance and ties with the existing rules. The wide camera samples cover the local fixture above. The benchmark complements the full simulation and save tests.

## Relief terrain mesh construction

The Windows Godot 4.7.2 Compatibility client built forest relief terrain with optimized managed assemblies. Four alternating launches measured the terrain mesh construction call at scene entry. Both methods produced exactly the same Godot positions, normals, UVs, indices and bounds at 200 and 400 cells per side. The 432-soldier simulation matched hash `a70a64ac1de40f7c` and the 6,288-soldier simulation matched `447bfaa6720085cd` at tick 105.

| Battlefield | Baseline 1 | Bulk upload 1 | Baseline 2 | Bulk upload 2 |
| --- | ---: | ---: | ---: | ---: |
| 200 × 200 | 39.254 ms | 30.040 ms | 36.476 ms | 19.722 ms |
| 400 × 400 | 165.975 ms | 74.896 ms | 124.265 ms | 49.214 ms |

The managed allocation counter for the 400 × 400 construction call rose from about 0.65 MB to 9.63 MB. The added position, normal, UV and index arrays are temporary upload buffers. These timings cover the terrain build at entry. They do not measure frame rate or the total loading time.

## Siege wall composition

The 3D siege view now uses a 38° pitch. Walls show more of their vertical faces, and sunlit masonry and faces in shadow use separate tints. The existing grid still controls movement, selection and orders. The siege equipment heading leaves room for the tactical pause text.

Native Windows OpenGL checks at tick 480 preserved `907cfd10a97b1bbc` for the clear mountain siege and `6728e88ae9536f16` for the clear forest siege. Both use seed 7, 16 siege days, zoom 0.85 and view point 140,100. A grid of 16 screen positions and the corresponding samples raised 10 world units projected within 0.001 px. The earlier timing table was collected with the 52° pilot. [Siege wall view](https://github.com/yj-yu/hanul/pull/460)

## Player commands in a grand battle

The Windows OpenGL client at `8ddaa5e` ran the 6,288-soldier rainy river setup with seed 42 in both 2D and 3D. A temporary local driver sent the normal keyboard events. At tick 20, Tab entered command mode, 1 selected eight squads, and P paused. H queued hold and X queued column. The tick stayed fixed for 19 rendered frames. P resumed, the eight squads held in column by tick 65, and F issued attack. At tick 88 all selected squads had the attack order. Both renderers reached tick 210 with hash `8197c32f416ca4da`. This is a control and determinism check. The timing tables above measure their own sessions.

## Depth and regional scenery

- Siege equipment, walls, and nearby troops share the relief viewport. The equipment selection ray uses the 3D model bounds. Fortification walkways lift the visible sprites, formation standards, and selection points together. Trees and hamlet roofs occlude troops at 100% zoom and above. Scenery coverage uses a field grid, and the distant army uses the existing sprite batches. [Siege equipment](https://github.com/yj-yu/hanul/pull/929) · [Siege troops](https://github.com/yj-yu/hanul/pull/940) · [Field scenery](https://github.com/yj-yu/hanul/pull/956)
- Willow sprays, conifer boughs, birch bark, and door planks reuse the repository's town textures and mesh helpers. River hamlets use curved tile eaves and shorter ridges. Hill hamlets use steeper profiles. The battlefield grid continues to define house footprints and movement. [Regional trees](https://github.com/yj-yu/hanul/pull/943)
- The move preview shows the clicked cliff and the walkable endpoint separately. A disconnected crossing shows the blocked target marker. The confirmed move goes through the usual squad order. [March preview](https://github.com/yj-yu/hanul/pull/945)

The Windows build at `e87da620` reached tick 140 with hash `77d8a2717acd4fb5` in both graphics modes. Use `--skirmish --autoplay --siege-days=16 --scale=8 --terrain=mountain --seed=7 --hour=8 --weather=clear --screenshot-tick=140 --screenshot=<path>`. Repeat with `--flat-battle` for the 2D comparison.

## Camera and commands in the combined build

Press M to open the tactical overview. Drag the map to move the battlefield camera and press Escape to close it. Hidden enemies stay outside the overview. Use Alt and the middle mouse button to orbit. Shift+F8 restores the terrain's default angle. The river, coast, mountain pass and forest start from different pitches and bearings.

The Windows client tested a 6,288-soldier battle at 37° yaw and 29° pitch. The normal pointer order handler picked the same squad and sent it to world point (154, 81) in both renderers. Both runs reached tick 140 with hash `30924043c6428e53`. Mouse orders round to a 1/16 world-pixel grid before conversion to fixed point, so tiny differences in the camera's inverse transform do not change the recorded order.

The forest scenario's scenery scan fell from 6,772 candidates to 783 in HD-2D and from 7,843 to 404 in 2D. The visible decoration indices and their order matched within each renderer. These counts measure candidate selection during the sampled camera frame.

## Battlefield geometry sampling

High renders HD-2D terrain and props at twice the logical viewport density for fields below grand-battle size with at most 4,000 soldiers. Balanced uses 2× geometry multisampling at logical resolution under the same budget. Large battlefields and armies use the existing density, and Light selects the 2D fallback. Soldier atlases, the command canvas, and pointer-to-ground mapping use the same logical coordinates across these options.
