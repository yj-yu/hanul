---
name: hanul-figure-proportions
description: Grown-up sprite figures (PR #146, 2026-11-30): 40px canvas, ~6 heads, tools/spritepaint/figures.py draws bodies/heads/hair/helmets/mounts, layout rows, gotchas, next polish.
metadata:
  type: project
---

Youngjae 2026-11-30 asked to drop the big-headed chibi look for normal-person proportions (cool, not cute). PR #146 merged 2026-11-30 06:39Z (88fa359).

- Canvas 40x40 (atlas frameSize 40). Design grid 32 moved by (4,8): head rows 11-15, eye col 20 row 13, torso 17-24,
  hands row 25 at cols 15/24, legs 26-37, boots 38. Weapon grip/pivot at canvas (23.5,25.5).
- `tools/spritepaint/figures.py --content content` writes all figure parts (bodies, heads, hair, beards, hats, helmets,
  capes, mounts); weapons/shields/tools are hand grids (one-time shifted +7,+7; shields +7,+4; polearms lengthened).
- SpriteGen: roles f/F boots; graded leg swing (LegSwing 2); `@hide-legs` cuts the rider below canvas row 25 (HipRow) and
  the mount draws the rider's leg; `@lift 7` on giant_head, `@hand 4,0` on giant_hide; Program `Giant(head)` gives
  giant-head cultures (barga) the giant body for folk and commanders.
- Client: TownView/FieldView/ManorField/CourtPanel SpriteSize 40; BattleHud squad icon uses `UnitSprites.Bust`.
- Reference sheets: tools/higgsfield/library/figures/*.webp (5 credits); screenshots /mnt/project-files/screenshots/figures/.
- Horses (HORSE template), camel (CAMEL) and +3 sword blades redone in the same PR. Polish left: unique per-general looks beyond hair,
  manor view scale unchecked, Higgsfield-based shading detail.
