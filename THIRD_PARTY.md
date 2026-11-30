# Third-party assets and code

Hanul is headed for a commercial Steam release, so everything pulled in from outside must carry a licence that
allows commercial use without copyleft on the game itself (CC0, CC-BY, SIL OFL, MIT, Apache-2.0, MPL-2.0 and
the like). GPL/AGPL code and CC-BY-NC/ND art are never copied in; open-source projects under those licences are
read for their structure only (see `docs/open-source-references.md`).

Add a row here for every asset or library that enters the repository, keep the licence text next to the files,
and note anything the licence asks for (attribution wording, change notices).

## Assets

| What | Where in the repo | Source | Licence | Notes |
| --- | --- | --- | --- | --- |
| Galmuri pixel font (Galmuri9, Galmuri11, Galmuri11-Bold, Galmuri14) | `client/assets/fonts/` | https://github.com/quiple/galmuri (v2.404) | SIL Open Font License 1.1 (`client/assets/fonts/OFL-Galmuri.md`) | Korean, Latin, kana and common Hanja/Kanji at 1:1 pixel scale. Reserved font name "Galmuri" must stay if the font is modified. |
| Pretendard (Regular, SemiBold) | `client/assets/fonts/` | https://github.com/orioncactus/pretendard (Kil Hyung-jin) | SIL Open Font License 1.1 (`client/assets/fonts/OFL-Pretendard.txt`) | Reading font of the UI: body text, tables and buttons. Reserved font name "Pretendard". |
| Song Myung | `client/assets/fonts/` | https://github.com/google/fonts/tree/main/ofl/songmyung (The SongMyung Project Authors) | SIL Open Font License 1.1 (`client/assets/fonts/OFL-SongMyung.txt`) | Display font: the logo, screen titles and panel headings. |
| Kenney "Pixel UI pack" (9-slice panels, 16 px UI sprite sheet) | `client/assets/ui/kenney_pixel_ui/` | https://opengameart.org/content/pixel-ui-pack-750-assets (Kenney Vleugels, www.kenney.nl) | CC0 1.0 (`client/assets/ui/kenney_pixel_ui/LICENSE-CC0.txt`) | Credit not required; we credit Kenney in the game's credits anyway. Only the "Ancient" 9-slice set, `list`/`space` pieces and the sheet are checked in. |
| Kenney "50 RPG sound effects" (sword, book, coins, footsteps, cloth, latches) | `client/assets/audio/kenney/` | https://opengameart.org/content/50-rpg-sound-effects (Kenney) | CC0 1.0 (`client/assets/audio/kenney/LICENSE-CC0.txt`) | Curated subset as OGG; `knifeSlice.ogg` is checked in as `knifeSlice1.ogg` and `handleCoins.ogg` as `handleCoins1.ogg` so variations share a prefix. |
| Kenney "Interface Sounds" (click, back, confirmation, error, drop, bong, select, tick, toggle, open, close, question) | `client/assets/audio/kenney/` | https://opengameart.org/content/interface-sounds (Kenney) | CC0 1.0 | Curated subset. |
| Kenney "85 Short music jingles" (jingles_HIT03, jingles_NES00/05/13) | `client/assets/audio/kenney/` | https://opengameart.org/content/85-short-music-jingles (Kenney) | CC0 1.0 | Battle-open stinger and win/loss/draw jingles. |
| Action-search embedding (`sense.bin`, 35,413 sub-word pieces × 256 int8 dims), a static table distilled from the multilingual-e5-small-ko-v2 sentence encoder | `client/assets/sense/` | Teacher: dragonkue/multilingual-e5-small-ko-v2 (https://huggingface.co/dragonkue/multilingual-e5-small-ko-v2, rev fcfc26b), fine-tuned from intfloat/multilingual-e5-small (MIT); taken as ONNX from npm `@jee1/memento-embedding-e5-small-ko-v2@1.0.0`; distilled by `tools/sense/distill.py` | Apache License 2.0 (`client/assets/sense/LICENSE-Apache-2.0.txt`); base model MIT (notice in the same folder) | Derived work: pieces kept (Hangul + 30k Latin), PCA to 256 dims, refitted on the game's own text, int8. Changes are listed in `tools/sense/distill.py`. |
| AI-generated portraits (seven culture generals, eight peoples) and title key art | `client/assets/portraits/*_general_*`, `client/assets/portraits/people_*`, `client/assets/keyart/`; sources and prompts in `tools/higgsfield/library/` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan, processed by `tools/higgsfield/fetch.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Every file's job id, model and full prompt is in `tools/higgsfield/library/*/manifest.json`. |
| AI-generated title music draft (`title_theme.ogg`, 60 s instrumental) | `client/assets/audio/music/` | Generated 2026-11-29 with Higgsfield (model elevenlabs_music_v2_5) on the project's paid Plus plan, converted to OGG with ffmpeg | Higgsfield / ElevenLabs music terms: commercial use **to be confirmed before release** | Job id and prompt in `tools/higgsfield/library/music/manifest.json`. Replace if the licence does not allow bundling in a sold game. |
| AI-generated art, second pass: 14 new culture generals, manor building and exploration landmark sprites, 40 item icons, three prologue panels, Steam store art | `client/assets/portraits/`, `client/assets/manor/hf/`, `client/assets/explore/hf/`, `client/assets/icons/`, `client/assets/story/`, `marketing/steam/`; sources in `tools/higgsfield/library/` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan; cut and packed by `tools/higgsfield/sheet.py`, store sizes by `tools/higgsfield/capsules.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids and prompts in `tools/higgsfield/library/*/manifest.json` and `library/sheets/prompts.json`. |
| AI-generated city concept art (one street scene per culture, reference for the pixel towns; not shipped) | `tools/higgsfield/library/cities/` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan, previews by `tools/higgsfield/fetch.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids and prompts in `tools/higgsfield/library/cities/manifest.json`. |
| AI-generated town building sprites (20 structures per culture, 21 cultures) | `client/assets/town/hf/`; source sheets in `tools/higgsfield/library/sheets/src/town_*.webp` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan; cut, shrunk, palette-reduced and outlined by `tools/higgsfield/sheet.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids in `tools/higgsfield/library/sheets/manifest.json`, prompts in `tools/higgsfield/requests/towns-2026-11-29.json`. |
| AI-generated hero portraits (18 attractive adult heroes and heroines across cultures and peoples) | `client/assets/portraits/hero_*`; sources in `tools/higgsfield/library/heroes/` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan, pixelated by `tools/portraits/process.py` via `tools/higgsfield/fetch.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids and prompts in `tools/higgsfield/library/heroes/manifest.json`. |
| AI-generated culture busts (8 per culture, 4 women and 4 men, 21 cultures; 64x80 pixel half-body portraits) | `client/assets/portraits/hf/busts_*.png/.json`; sources in `tools/higgsfield/library/sheets/src/busts_*.webp` | Generated 2026-11-29 with Higgsfield (model gpt_image_2_6, one transparent sheet per culture) on the project's paid Plus plan, cut by `tools/higgsfield/sheet.py` | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids in `tools/higgsfield/library/sheets/manifest.json`, prompts in `tools/higgsfield/requests/busts-2026-11-29.json`. |
| AI-generated battlefield ground textures (meadow, steppe, hills, desert, forest, jungle, mountain, road, coast, marsh) | `client/assets/ground/*.png`; 1024 px sources in `tools/mappaint/painted/*.webp` | Generated 2026-11-30 with Higgsfield (model gpt_image_2_6) on the project's paid Plus plan; downscaled, calmed, made seamless and palette-snapped by `tools/mappaint/painted.py` (run through `ground.py`) | Higgsfield terms for paid plans (commercial-use wording to be confirmed at https://higgsfield.ai/terms before release) | Job ids and prompts in `tools/mappaint/painted/manifest.json`. |

## Code and tools

| What | Where | Source | Licence | Notes |
| --- | --- | --- | --- | --- |
| Godot Engine 4 (.NET) | engine, not vendored | https://godotengine.org | MIT | Client runtime. Export templates carry the same licence; the engine's third-party notices must ship with the game (Godot: Project Settings → Licence). |
| .NET 8 runtime and SDK | toolchain | https://dotnet.microsoft.com | MIT | |
| NuGet packages | `*.csproj` | see each package | MIT / Apache-2.0 | Only permissive packages are referenced; check before adding one. |

## Credits text (for the in-game credits screen)

```
Galmuri font by quiple (SIL Open Font License 1.1)
Pixel UI pack, RPG sound effects, Interface Sounds and Short music jingles by Kenney (www.kenney.nl), CC0
Action search model distilled from multilingual-e5-small-ko-v2 by dragonkue (Apache 2.0) and multilingual-e5-small by intfloat (MIT)
Made with Godot Engine (MIT)
```
