---
name: hanul-pixelart-thread
description: In-game pixel art thread (2026-11-29): folk sprites via SpriteGen folk.json, tools/fxpaint effects sheet + client FxArt, backlog file, hourly scheduled task trig_01Mujf5fRfzGVocmy8yW4wjR at :51 UTC.
metadata:
  type: project
---

Thread "도트 스프라이트와 타일 아트 채우기" owns in-game pixel art from in-repo generators and CC0/OFL assets (Higgsfield thread owns portraits/keyart/tools/higgsfield).

- PR #33 (2026-11-29): `content/core/sprites/folk.json` (10 looks; hats named `hair_*` swap to the general's `*_ears` helmet on fox/jackal cultures), new palette roles u/U linen, n/N hair, g grey, y/Y straw; SpriteGen writes `units/folk_<culture>.png` (row per look) and atlas `folk {looks, sheets}`; client `UnitSprites.ForFolk/FolkLookFor/FolkRect`; TownView street crowd (Npc Id -1, not talkable), lords/captains keep general sheet.
- `tools/fxpaint/paint.py` -> `client/assets/fx/fx.png+fx.json` (flame, smoke, dust, spark, ember, arrow, fire_arrow, bolt, stone); `client/src/FxArt.cs` (DrawStanding/DrawTurned); BattleFx.Play one-shot effects; BattleScene fires + arrow sprites along the arc.
- Backlog: /mnt/project-files/pixelart-backlog.md. Hourly task `trig_01Mujf5fRfzGVocmy8yW4wjR` (cron :51 UTC) fires into this thread's session, takes next item, PR, merges when green.
- Container: apt-get update then apt-get install dotnet-sdk-8.0 worked; Godot 4.7.2 mono zip from GitHub; screenshots: battle `-- --autoplay --seed=7 --siege --screenshot=P --screenshot-tick=900`; town `-- --campaign --scenario=border --seed=3 --hero --fast-forward=24 --walk --map-screenshot=P --screenshot-frame=30`.

**Why:** later runs/threads continue from here without re-auditing.
**How to apply:** read the backlog first; see [[hanul-art-tools]], [[hanul-hero-setup-town-daily]].

Reference: per-culture city concept art (PR #45) at tools/higgsfield/library/cities/city_<culture>.webp with a Korean style guide README.md there; follow it when painting town buildings and folk (16px grid, silhouette first, 2-3 shades per material).

Quality bar (Youngjae 2026-11-29 15:58, via coordinator): pixel art must be excellent. Every round: clean outlines, deliberate palettes, readable silhouettes, proper shading and animation timing; redo weak older sprites; match the city guide (PR #45) and Higgsfield town building atlases (PR #49, client/assets/town/hf).
Style rules (Youngjae 16:00, "apply famous pixel techniques"): /mnt/project-files/pixelart-style.md — hue-shifted ramps, sel-out, no pillow shading/banding, clusters, 1x silhouettes, anticipation/squash; enforce in generator code.
- 2026-11-29 ~16:45: GitHub Actions jobs failing in 2s with no logs (likely minutes/billing); sim tests alone take ~16-19 min on CI vs 20 min job timeout. While CI is down, merge on a full local `dotnet test` (coordinator relayed Youngjae's no-approvals rule).
- Shipped PR log: [[hanul-pixelart-prs]].
- Ownership (2026-11-30): portrait thread owns commanders_* sheets, client CommanderArt and beard_* parts (PR #83, #91 merged); all free again for this thread as of 01:56Z.

- Youngjae 2026-11-30 04:05: "도트 그래픽으로 아름다움을 느껴야돼 아트웍이 필요하면 mcp 적극 활용해" — use Higgsfield/Figma image MCPs for reference art (terrain, ground, map decor), then refine into palette-snapped pixel art; spend credits sensibly; portraits/keyart stay with the Higgsfield thread.
