---
name: hanul-pixelart-prs
description: Log of pixel-art thread PRs #44-#142 (siege, ships, weather, helmets, icons, battle juice, lights, tilt-shift, wet/snow ground) with file pointers and gotchas.
metadata:
  type: project
---

- PR #44: siege sheet (fxpaint/siege.py) + map army tokens (ArmyTokens.cs, SpriteGen commanders_<culture>.png).
- PR #62 (merged 2026-11-29 ~18:15, 8a11441): `Rgba.Ramp` hue-shifted shading in SpritePalette; `SpriteComposer.SelOut` sel-out on silhouette outlines (bottom edge and inner lines keep ink). Next: same rules in fxpaint/townpaint/uipaint.
- PR #70 (2026-11-29, 6a248e0): town animals via tools/fxpaint/animals.py; TownView.Animals.cs. Godot runs the Debug assembly: build client with -c Debug before screenshots or changes will not show. Daytime town shot: --campaign --seed=3 --hero --fast-forward=13000 --walk=0:square (xvfb-run, opengl3).
- PR #84 (2026-11-30, 419f84f): soldier helmets per culture + four looks per soldier sheet (rows: skin/accent swap/iron/`_v2` helmet); client picks row by soldier id via UnitSprites.FrameRect(frame, sheet, pick).

See [[hanul-pixelart-thread]].
- PR #102 (2026-11-30, f3fd9f5): tools/iconpaint/paint.py paints 32px icons for items missing from the Higgsfield items.png (forged.png/json, recipes in ICONS, fails on a new item without one); ItemIcons merges both atlases, painted wins. Only CourtPanel treasury shows item icons so far. Lesson: always use the PR number returned by create_pull_request, never guess it.
- PR #108 (2026-11-30, ba479b4): FIXED left-facing sprites drawn 24px off (Godot negative-width rect draws rightward from Position; use Rect2(feet.X - size/2, .., -size, size)). FootLayer (behind scene+CrowdLayer) draws foot shadows ringed blue ours / red theirs. Use --crowd=off to compare draw paths.
- PR #111 banners (fx/banners.png pole/cloth/trim, flags drawn over ranks); PR #113 hit-stop (BattleFx.HitStop, skip QueueRedraw while Frozen), trauma shake, DrawTrail crescents. Acclaimed-effects list lives in the backlog.
- PR #114 dust/debris (BattleFx.Debris); PR #115 BattleLights pool (14 PointLight2D) + PostFx bloom param (battle 0.5). --hour=21 for night shots.
- PR #117 PostFx tilt-shift (battle 0.7, campaign 0.45 + bloom 0.3).
- PR #122 weather: BattleWeatherFx.Wind/FlapClock (banners flap with wind), field shader wet/snow uniforms via GroundArt.Settle; --weather=rain|snow for shots. Keep snow white <=0.88 or bloom blows it out.
- #140 (8821ab4): culture town trees + street props, tools/townpaint/decor.py (alpha blobs, crumbs join nearest).
- #142 resource icons (tools/uipaint/resources.py, UiKit.Painted/SetIcon).
- #144 (6a49a2b): Heraldry.cs (32 charges tools/heraldry/charges.py, realm picks by culture, woven banner + DrawFlying ripple); ArmyTokens = general + banner, strength plaque in CampaignScene.DrawPlaque. #148: battle squads fly Heraldry.Woven banners (SideCharge in BattleScene), fx banner fallback. #153: Heraldry.ArmsOf/Shield house shields on CourtPanel house page. #173 gate flags (TownView._gateFlags); #175 office/barracks roof flags (Ridge), --walk=N:@venue. #183 manor hall banner. #184 city banners 8x10/12x14; Heraldry.ArmyBanner/HouseArms: non-ruling generals/governors fly house arms with realm hoist band. #162 Heraldry.Badge on portraits.
- #194 TownView.Seasons: winter snow ground (noise) + roof snow caps per sprite, summer wet tint + puddles; --town-season=winter|summer.
- #208 culture night light: townstyle ambience.light (tools/townpaint/content.py LIGHT) -> TownView._light for windows/lanterns/lamps.
- #210 codex vignettes: tools/codexpaint (2 packed HF sheets, boxes in PICTURES) -> client/assets/codex; CodexArt; CodexPanel gilt frame, dark until known.
- #214 tools/artsheets/cut.py: packed 8x8 HF sheets (blob-by-centroid cut, sheets.json names; null = empty cell) -> icons/armoury (ItemIcons "items" aliases), bestiary/monsters+mercs (Bestiary.cs); map beasts CampaignScene.Beasts.cs; --look=monster.
