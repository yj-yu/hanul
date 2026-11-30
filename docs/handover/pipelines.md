# Pipelines: art, build and export

## Build and test

```bash
dotnet build Hanul.sln -c Release
dotnet test Hanul.sln -c Release            # ~15 min; CI splits it into 4 shards
node tools/content-check/check.mjs content
python3 tools/i18n/extract.py               # then fill the en column of client/assets/i18n/ui.csv
```

The Godot client (`client/`, Godot 4.7.x .NET) is outside `Hanul.sln`; it builds through `client/Hanul.Client.sln`.
In a cloud container install .NET via apt (Microsoft hosts are blocked); NuGet and GitHub are reachable
(`memory/env-cloud-container.md`). Headless screenshot flags per screen are listed in the feature memories
(e.g. `--map-screenshot`, `--walk`, `--clock-stop`).

## Playable builds

- `.github/workflows/export.yml` runs on every push to `main`: Godot 4.7.2 mono exports Windows, macOS universal and
  Linux, copies `content/` beside the executable, and uploads to the rolling pre-release tag **`latest`**
  (https://github.com/yj-yu/hanul/releases/tag/latest). Youngjae plays the Windows build (Windows 11, RTX 4060 laptop)
  and macOS builds (Gatekeeper "damaged" fix: `xattr -cr`).
- Verify locally: download the Linux zip, then
  `xvfb-run ./Hanul.x86_64 --rendering-driver opengl3 --audio-driver Dummy -- --campaign --scenario=border --seed=3 --fast-forward=600 --map-screenshot=PATH --screenshot-frame=8`
  must exit 0 with no `ERROR:` lines.
- README "플레이하기" lists downloads, flags and keys; keep it current when keys change.
- Details: `memory/hanul-playable-builds.md`, `hanul-release-quality.md`.

## Art: Higgsfield -> pixel atlases

1. **Generators first.** Most art is drawn by in-repo generators (SpriteGen, mappaint, townpaint, facepaint, uipaint,
   fxpaint...; commands in `CLAUDE.md`). Only what they cannot draw goes to Higgsfield.
2. **Higgsfield** (MCP connected on Youngjae's account): write a request file in `tools/higgsfield/requests/`,
   `estimate_image_cost`, then `generate_image_batch` (`gpt_image_2_6`, low/1k, transparent background, ~0.75-1
   credit per image), `jobs_wait`, `python3 tools/higgsfield/fetch.py --jobs ...`. Pack many pieces per image (8x8 = 64)
   to save credits. Sources are kept as WebP under `tools/higgsfield/library/`.
3. **Cut and pixelize.** `tools/higgsfield/sheet.py --atlas <name>` and `tools/artsheets/cut.py` cut packed sheets into
   pixel atlases under `client/assets/...` (icons/armoury, bestiary/monsters, bestiary/mercs, town/hf, ground/hf,
   portraits/hf, bank_<culture>). `tools/pixelize/pixelize.py` (OKLab k-means, fixed palettes, folder mode) turns any
   image into 32x32 / 16-colour pixel art; a browser version is the private artifact "도트 축소기".
4. Record every external asset's source and licence in `THIRD_PARTY.md`. Higgsfield commercial-use wording was never
   verified (terms page unreachable): check before Steam release.
5. Pending: `art/places_sheet_70da7523.png` (64 places, already generated) needs cutting and wiring; steps in
   `pixelart-backlog.md` under 인수인계.

Details: `memory/hanul-higgsfield-pipeline.md`, `hanul-art-tools.md`, `hanul-artbook.md`, `hanul-pixelize-tool.md`,
`hanul-pixelart-thread.md`, `hanul-art-pipeline.md`, `hanul-open-assets.md`. Style guide: `pixelart-style.md`.

## Balance sweep

48 games per culture pairing, band 37.5-62.5%; re-run seeds before trimming. Method and current tables:
`memory/hanul-battle-balance-findings.md`, `hanul-balance-21-cultures.md`.
