---
name: hanul-open-assets
description: Open assets pulled into Hanul (2026-11-29) - Galmuri font (OFL), Kenney Pixel UI pack and four Kenney sound packs (CC0) - where they live, how they are loaded (UiSkin, GameAudio), what to fetch next and which hosts work
metadata:
  type: project
  modified: 2026-11-29T01:30:00.000Z
---

# Open assets in Hanul (2026-11-29)

Standing order from Youngjae (09:35 KST): keep searching the web for usable open assets and apply them; study
open-source projects for extensible structure ([[feedback-directions-2026-11-29]]). Commercial release, so only
CC0/CC-BY/OFL/MIT/Apache/MPL; every source goes in `THIRD_PARTY.md` with the licence text beside the files.

**In the repo:**
- Galmuri 9/11 pixel font (quiple, SIL OFL 1.1) at `client/assets/fonts/`, loaded by `PixelFont.cs`.
- Kenney "Pixel UI pack" (CC0, fetched from opengameart.org/content/pixel-ui-pack-750-assets) at
  `client/assets/ui/kenney_pixel_ui/` (Ancient 9-slice set + list/space + sheet). `client/src/UiSkin.cs` makes
  `StyleBoxTexture` boxes (`Box(piece)`, `Skin(panel, piece)`, `MakePanel`, `MakeButton`), corners 16 px.
  Campaign info panel = grey, chronicle board and prompts = brown, battle result = brown.
- Kenney sounds (CC0): "50 RPG sound effects", "Interface Sounds", "85 Short music jingles" (OGA zips
  RPGsounds_Kenney.zip, kenney_interfaceSounds.zip, jingleSounds_Kenney.zip; UI_SFX_Set.zip is WAV, unused).
  Curated 44 OGGs at `client/assets/audio/kenney/`; `client/src/GameAudio.cs` (pool of 10 players,
  `Play(name, volumeDb, minGapMs, pitchSpread)`, `PlayOneOf(prefix, count)`, `PlayInterface`). Hooks: battle
  casualties -> knifeSlice1/2 (+chop when 6+ fall a frame), rout -> cloth, orders -> drawKnife, result ->
  jingles_NES00 (win) / NES13 (loss) / NES05 (draw); campaign events -> bookFlip + per-kind sounds
  (BattleOpened jingles_HIT03, recruit handleCoins, refusal error_004, capture metalLatch, succession bong_001).
  Jingle moods were picked blind (all jingles are 0.4-1.8 s); retune once someone listens.

**Hosts:** opengameart.org and raw.githubusercontent.com reachable; kenney.nl, fonts.google.com, freesound.org,
github.com pages blocked. Public repos clone through the git proxy (`git clone --depth 1`).

**Next candidates:** CC0 music loops (OGA "CC0 Audio" search, e.g. tracks by Alexandr Zhelanov are CC-BY),
Kenney "Game icons"/"Board game icons" (CC0) for a resource/ability icon set, 16x16 CC0 item icons for the
RPG layer, OFL display font for titles (e.g. "Neo둥근모" is also OFL), ambient loops (wind, rain, camp).

**Why:** Youngjae wants proven assets pulled in rather than everything hand-made, and asked for licences to be
recorded ([[feedback-directions-2026-11-29]]). Structure notes from open-source games: `docs/open-source-references.md`.
