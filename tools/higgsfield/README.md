# Higgsfield art pipeline

Generated 2D art for Hanul: portraits, key art and (later) illustrations, made through the Higgsfield MCP tools
and turned into native-size pixel art by scripts in this repository. Generation is done by an agent with the
Higgsfield tools; everything after the download is reproducible from the kept sources.

## Flow

1. **Write a request file** in `requests/<batch>.json`: `kind` (a key of `style.json`), and per item the content
   `id`, the file `name` and the `prompt` without the style line. The kind's `suffix` is appended at submission so a
   series stays consistent.
2. **Price it first.** `estimate_image_cost` with the kind's model and params, multiplied by the item count. Check
   `balance` before a batch. Draft at `quality: low` (0.75 credits) when a look is untried; switch to `medium` for the
   keeper.
3. **Submit** with `generate_image_batch` (up to 12 per call, `use_unlim: false`), wait with `jobs_wait`.
4. **Look before keeping.** Download and view a contact sheet; regenerate only items that fail the brief.
5. **Fetch and process:** put `{batch, jobs: [{name, job_id, url}]}` in `jobs/<batch>.json` (git-ignored: the URLs
   carry the account path) and run

   ```bash
   python3 tools/higgsfield/fetch.py --jobs tools/higgsfield/jobs/<batch>.json
   python3 tools/higgsfield/fetch.py --reprocess --batch <batch>      # after changing the processing only
   ```

   It keeps a half-size source in `library/<kind>/src/<name>_src.png`, writes the native picture to
   `library/<kind>/<name>.png`, the client sizes to `client/assets/...`, and records model, params, job id, batch,
   date and full prompt in `library/<kind>/manifest.json`. Never hand-edit the PNGs; change the prompt or the
   processing and rerun.

## Kinds and outputs

| kind | model / params | processing | client files |
| --- | --- | --- | --- |
| `portrait` | gpt_image_2_6, medium, 1k, 1:1 (~1 credit) | `tools/portraits/process.py`: block sampling to 128 px, 48 colours, no dither | `client/assets/portraits/<name>_128.png`, `_64.png` |
| `keyart` | gpt_image_2_6, medium, 1k, 16:9 (~1 credit) | box-shrink to 640 px wide, 96 colours; extra widths sampled from the source | `client/assets/keyart/<name>_640.png`, `_1280.png` (2x nearest), `_960.png` |

Names: culture generals `<culture>_general`, peoples `people_<id>` (dolme, solbaram, dueok, haein, moraeiri, yeoubi,
barga, garam), key art `<subject>_keyart`.

## Look

Target (Youngjae, 2026-11-29): the quality of current premium pixel-art indie games, with cute pixels — chibi-leaning
proportions (slightly large head, small shoulders), round soft silhouettes, big bright eyes with highlights, friendly
expressions, clean dark outlines and chunky readable clusters, lit with a warm key and a cool rim light, pixel glow
and a cosy tinted background. Portraits keep 48 colours, key art 96. Never a retro SNES pastiche and never grim
realism. `style.json` keeps the history of style versions; any new kind should reuse these words.

## Sprite sheets, story panels and store art (2026-11-29)

**Sheets** (`sheet.py`, `sheets.json`): one generation can hold a whole grid of separate objects on a transparent
background (`background: transparent`, "strict grid of N columns and M rows, one object per cell"). That costs one
credit for up to 20 pieces. `sheet.py --atlas <manor|sites|items>` cuts every cell, drops specks and hazy backdrops
(`alpha_min` per sheet), shrinks into the box from `sheets.json` with premultiplied box sampling, snaps alpha, reduces
the palette, adds a 1-px ink outline, sets the piece on its feet line and packs the atlas plus JSON:

| atlas | client files | schema | read by |
| --- | --- | --- | --- |
| `manor` | `client/assets/manor/hf/manor.png` + `.json` | `{tile:16, pieces:{name:{x,y,w,h,rise}}}` | manor scene, preferred over the procedural sheet by name |
| `sites` | `client/assets/explore/hf/sites.png` + `.json` | `{pieces:{name:{x,y,w,h,feet,door}}}` | exploration field map |
| `items` | `client/assets/icons/items.png` + `.json` | `{size:32, pieces:{item_id:{x,y,w,h}}}` | inventory / item cards (ids are the item file names) |

Sources stay in `library/sheets/src/` (full size, needed to re-cut); job ids in `library/sheets/manifest.json`, the
full prompts in `library/sheets/prompts.json`.

**Story panels** (kind `story`): `client/assets/story/prologue_{1,2,3}_{640,960,1280}.png`, the three title-prologue
beats.

**Store art** (`capsules.py`): two 2k key-art pictures in `library/store/src/` plus the 천추 / HEAVENSPIRE logo set
in Song Myung give every Steam size in `marketing/steam/` (header, small, main, vertical, library capsule, library
hero, page background, library logo). Rerun after changing the logo or the crops.

**Town atlases** (`sheet.py --atlas town_<culture>`): one 5x4 sheet per culture (`requests/towns-2026-11-29.json`,
sources as WebP in `library/sheets/src/town_<culture>.webp`) cut into `client/assets/town/hf/<culture>.png` + `.json` on
the town-plan contract: a piece is `<structure>:s` (door facing the viewer), its width is the structure's footprint
width x 16 px, its height follows the art, `feet` is the bottom row and `door` the door x. The cell order and widths
live in `sheets.json` under `town_pieces`; TownView prefers these pieces over the painted
`client/assets/town/<culture>.png` one by one. Twenty pieces per culture: landmark, temple, office, tavern, market,
smithy, school, yard, harbour, palace, alley, cottage, house, house_large, stall, tree, well, statue, shop, barracks
(the two test sheets, hanmoe and karamsar, lack palace, shop and barracks).

**Hero portraits** (kind `hero`): `client/assets/portraits/hero_<culture>_<f|m>_{128,64}.png`, attractive adult
heroes and heroines (style `hero`, more mature proportions than the chibi generals, always fully clothed and
store-safe). The client loads them with `PortraitArt.Hero(cultureKey, woman, size)`; 18 so far (two per original
culture, plus fox, sea-folk, forest-folk and frost-hall heroes).

**City concepts** (kind `concept`): `library/cities/city_<culture>.webp`, one street scene per culture at the town
view's high three-quarter angle, and `library/cities/README.md`, the per-culture city style guide (walls, roofs,
landmark, market, governor's office, barracks, people, what to mix in). Reference only: `fetch.py` keeps a
1024-wide WebP and never copies concept art into `client/assets`.

## What else Higgsfield can do for the game (and when to use it)

Prices are the quotes seen on 2026-11-29 (Plus plan). Prefer the in-repo generators (`tools/Hanul.SpriteGen`,
`tools/mappaint`) and CC0 assets (`THIRD_PARTY.md`) first; use Higgsfield for what they cannot draw.

| need | tool / model | cost | notes |
| --- | --- | --- | --- |
| portraits, event illustrations, key art | `generate_image` gpt_image_2_6 | 0.75 low / 1 medium per 1k image | Best prompt-following for "pixel art, limited palette". |
| consistent character from a reference | gpt_image_2_6 or nano_banana_2 with `medias` image_references (a prior job id) | ~1-1.5 | Keeps a general's face across ages, moods, injured/old variants. |
| transparent cut-outs (standing busts for dialogue) | `remove_background` on a job id, or gpt_image_2_6 `background: transparent` | small | Then run through the portrait processing with alpha kept. |
| icons, emblems, UI ornaments | recraft_v4_1 `model_type: vector` / gpt_image_2_6 `output_format: svg` | ~1 | SVG can be rasterised to 16/32 px and quantised. |
| tiny animated loops (spirit-fire, banners) | gpt_image_2_6 `output_format: gif`, `size`, `frame_count` | check quote | Split frames into a sheet; only for UI flourishes, not unit sprites (those stay generated by SpriteGen). |
| upscaling a keeper for store art | `upscale_image` | check quote | For Steam capsule and store page art, not in-game. |
| title or ambient music | `generate_audio` elevenlabs_music_v2_5 (`force_instrumental`, `duration`) | ~8.7 per 60 s | Draft `client/assets/audio/music/title_theme.ogg` (manifest in `library/music/`). Check the provider's licence before shipping. |
| voice lines (narrator, battle cries) | `generate_audio` elevenlabs_v4 / seed_audio | per character count | Korean supported; record voice id in the manifest. |
| trailer / store video | `generate_video`, editing room | expensive | Only for the Steam page, later. |

Not used: Epidemic Sound search (`search_sound_effects`) — its licence is tied to a subscription, not suitable for
bundling in a sold game.

## Licence

Outputs are generated on Youngjae's paid Higgsfield plan (Plus). Higgsfield answers commercial use on its help page
"Who owns my generations and can I use them commercially" and in https://higgsfield.ai/terms, but neither page is
reachable from the build container, so the wording has **not been checked yet**. Before release, read both pages,
note the answer in `THIRD_PARTY.md`, and keep every asset traceable through `library/*/manifest.json` so it can be
replaced if needed.

**Culture busts** (`bust_pieces` in sheets.json): one transparent 4x2 sheet per culture (request `requests/busts-2026-11-29.json`, ~1 credit each) cut by `python3 tools/higgsfield/sheet.py --atlas busts_<culture>` into `client/assets/portraits/hf/busts_<culture>.png/.json`, pieces `f0..f3`, `m0..m3`, 64x80, mirrored so heads turn to the viewer's right like FaceArt, top 88% kept so the head fills the frame. Client: `PortraitArt.CultureBust(cultureKey, woman, seed)`.
