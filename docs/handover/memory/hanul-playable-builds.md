---
name: hanul-playable-builds
description: Downloadable game builds (2026-11-29): export.yml workflow, rolling "latest" pre-release, client/export_presets.cfg + Hanul.Client.sln, how to verify a build, README 플레이하기 section.
metadata:
  type: project
  modified: 2026-11-29T09:27:20.972Z
---

Shipped 2026-11-29 (commits d248265..9c3adf5 + fixes from other threads 8bb7558, 4347bd9).

- `.github/workflows/export.yml`: on every push to main, installs Godot 4.7.2 mono + templates on ubuntu, exports the
  three presets in `client/export_presets.cfg` (Windows Desktop, macOS universal, Linux), copies `content/` + README beside
  the executable, zips, uploads artifacts, force-moves tag `latest` and (re)uploads to the pre-release
  https://github.com/yj-yu/hanul/releases/tag/latest . Repo is private: downloads need a GitHub login; from the container use
  `gh api -H "Accept: application/octet-stream" repos/yj-yu/hanul/releases/assets/<id>`.
- Pitfalls found: `env` context is not allowed in a job `name`; macOS universal needs
  `textures/vram_compression/import_etc2_astc=true` in project.godot; Godot's .NET export needs `client/Hanul.Client.sln`
  (without it the export silently ships no `data_Hanul.Client_<platform>` folder and the binary segfaults at start);
  UI PNGs must be exported as raw files (4347bd9). The workflow checks the data folder and boots the Linux build under xvfb
  for 300 ticks with `--map-screenshot` (headless mode cannot screenshot: dummy renderer).
- `ContentPaths.Resolve` looks beside the exe, then `../../../content` (beside a macOS .app), then the project.
- README "플레이하기" holds download/run-from-source steps, flags and key bindings per mode; keep it current when keys change.
- Verify a release locally: download Linux zip, `xvfb-run ./Hanul.x86_64 --rendering-driver opengl3 --audio-driver Dummy -- --campaign --scenario=border --seed=3 --fast-forward=600 --map-screenshot=PATH --screenshot-frame=8`, exit 0 and no `ERROR:` lines.

See [[hanul-campaign-client-scene]], [[env-cloud-container]].
