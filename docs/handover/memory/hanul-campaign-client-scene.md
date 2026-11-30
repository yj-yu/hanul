---
name: hanul-campaign-client-scene
description: Hanul Godot campaign map scene at commit 4317562 (2026-11-28) - zoom/pan/clip map, season clock and tint, controls (march, pursue, raid, merge), hand-off objects, and the headless screenshot recipe
metadata:
  type: project
  modified: 2026-11-28T21:46:57.814Z
---

# Godot campaign map scene (commit 4317562, 2026-11-28)

`Main.tscn` opens `Campaign.tscn` unless `--skirmish`, `--autoplay` (battle) or `--connect=`; `--campaign` forces the
map. `client/src/Campaign/CampaignScene.cs`: a `MapLayer : Node2D` inside a `Control{ClipContents=true}` frame draws the
region graph (owner ring, terrain fill, walls number, capital star, roads thick), armies as their culture's general
sprite with a strength label (militia get a banner), capture arcs, the selected army's path; right-hand info panel
(shows "추격: X군" and "약탈 중"), last 5 chronicle lines, a two-line help label, and a HUD with scenario, season clock
("가을 21일 00시" from `CampaignRun.Clock`), speed, zoom, territory, hash and the winner. The map frame is painted in the
season's `tint` from the calendar content. Region names show when zoomed in; at zoom 1 only capitals.

**Controls:** left-click army; right-click region = march, right-click enemy army = pursue; H halt (also ends a raid or
chase); R raid / stop raiding; M merge into the strongest own army in the same region; Tab next army; F follow; wheel
zoom; middle-drag or arrows pan; Home fit all; Space pause; 1/2/3 speed (default 8x; 1x = a day per 30 real minutes);
Esc. Meeting the enemy stops the clock: Enter fights on the field, A lets the AI fight it headless. `CampaignRun`
holds the war across scenes (AI for other factions, Korean chronicle, Pursue/Raid/Merge submit commands);
`CampaignHandoff` opens the battle with the player's army on side 0 and `Finish(world)` returns the result.

**Headless recipe** (from `client/`, after `dotnet build Hanul.Client.csproj -c Debug`; Godot path in
[[env-cloud-container]]): `LIBGL_ALWAYS_SOFTWARE=1 xvfb-run -a -s "-screen 0 1920x1080x24" $GODOT --path .
--rendering-driver opengl3 --resolution 1280x720 -- --campaign [--scenario=border|world|<id>] [--culture=<culture id>]
--autoplay --seed=N --fast-forward=TICKS --select=N [--zoom=N] [--look=<region id>] --map-screenshot=<png>`; add
`--fight --auto-return` for the map->battle->map loop. Raw shots 640x360; upscale 2x nearest (PIL). Border war
day 92 (`--fast-forward=330000`) shows winter; seasons flip every 90 days from the scenario's opening season.

**Gaps:** no campaign save/load from the client, no online campaign, no minimap, no diplomacy screen, no raid/pursue
feedback beyond the info panel and chronicle.

**Painted map (2026-11-29):** terrain picture + territory shader, see [[hanul-campaign-map-art]]; zoom levels are now 1/2/4.

**Why:** the map is the screen the game opens on. Sim rules: [[hanul-campaign-layer]].
