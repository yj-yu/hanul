---
name: hanul-battlefield-terrain
description: How the simulated battlefield terrain works (2026-11-29) - Battlefield grid from seed + region terrain, ground rules (speed, charge, cover, uphill), A* routes through fords (FieldPaths), flat benchmark vs drawn fields, headless --terrain, client shader, next steps
metadata:
  type: project
---

# Battlefield terrain in the sim (2026-11-29)

**Sim (`sim/Hanul.Sim/Battle/Battlefield.cs`):** `Ground` per tile: Open, Forest, Hill, Road, Ford, Water, Marsh.
`Battlefield.Generate(seed, Terrain, size=200)` is integer-only with its own `DeterministicRandom(seed ^ "LandLore")`
in a fixed order: hills (a plain/steppe/desert/hills gets a contested rise in the middle, capped out of the deployment
zones), forest clumps (unions of 3-5 discs), marshes, ponds (desert pond = oasis with a palm ring), coast strip along
the top or bottom edge, river down the middle band (x 42-58%) with 2-3 ford bands of 7 rows, then a 2-tile road left
to right that crosses at the first ford. Deployment cores x 28-42% / 58-72%, y 30-70% are kept free of water, woods
and marsh (test `DeploymentZonesStayClearOfWaterAndTrees`, 9 terrains x 6 seeds). Per-terrain counts in `ProfileOf`.
`Battlefield.Flat(size)` is all Open; `BattleSetup.Skirmish/FromArmies` take `Terrain? terrain` (null = flat), so the
balance benchmark and the sweep tooling stay on the flat field. Campaign battles pass the region terrain
(`CampaignBattles.Setup`). `BattleDescriptor` carries `Terrain?` (protocol bumped to 1.0); server `--terrain NAME`.

**Rules (all in `Battlefield` statics, applied in `BattleWorld`):** speed factor by ground under the squad anchor /
soldier / general: forest 4/5 foot, 3/5 mounted; hill 9/10; road 6/5; ford 3/4; water 2/5; marsh 3/5 foot, 1/2
mounted. Charge bonus only on Open/Hill/Road. Shooter on a hill: range x6/5. Hit chance x2/3 on a target in woods,
x5/6 shooting uphill. Melee footing bonus: downhill +1, uphill -1, striking from water -2, from marsh -1
(`MeleeDamage(..., footing)`). On the flat field every factor is exactly One, so old hashes are unchanged
(`TheFlatFieldLeavesTheBenchmarkUnchanged`). Field checksum is in the world hash and the cells are in Save/Load; a
snapshot from another field is refused.

**Routes (`FieldPaths.cs`, commit "Route squads through fords..."):** A* on 2x2-tile cells, costs open 10 / road 8 /
hill 11 / forest 13 (mounted 25) / ford 14 / marsh 25 (35) / water 200 (250); diagonal steps may not cut a blocked
corner; the raw path is smoothed with an exact tile traversal (Amanatides-Woo) `LineIsClear`. `BattleWorld.Steer`
plans on first use, every 60 ticks or when the goal drifts > 6 tiles, and only when the straight line is not clear,
so flat-field behaviour is untouched. Waypoints live on `Squad.Path` (hashed, saved); the anchor lands exactly on each
waypoint. Only the squad anchor is routed; soldiers in a wide formation still wade at the ford's edges. The AI gets
routing for free through its attack orders. Next: squads narrow their formation at a ford; generals are not routed.

**Client:** `GroundArt.FieldMaterial` shades the field with a canvas shader from two 200x200 mask textures
(cells: forest/water(ford=.5)/hill, cells2: marsh/road) sampled linear + Bayer dither at 2 px: hill plateau lit with
a dark rim, forest floor tile, marsh tile, road tile, sand line then shallow then deep water with a slow drift.
`GroundArt.Scatter(terrain, World.Seed, field, 16)` grows trees on woods (piece list by region terrain from
`ground.json` "features"), reeds/lilies on marsh, reeds/rocks beside water, rocks on hills. `BattleGround` node
draws it behind the scene. Screenshot: `--terrain=river --look=100,100 --screenshot=... --screenshot-tick=700`.

**Why:** the design promised terrain that shapes the fight; it also makes each region's battles look different.
**How to apply:** balance on the flat field first (see [[hanul-balance-tags-2026-11-29]]), then check a terrain
sweep; art details in [[hanul-battlefield-ground]].
