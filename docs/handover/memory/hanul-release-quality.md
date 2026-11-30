---
name: hanul-release-quality
description: Product-quality thread (2026-11-29): export pitfalls (keep importer, .NET data folder), how to run the exported build headless, save/load + Esc menu design, what is still open (settings, crash log).
metadata:
  type: project
  modified: 2026-11-29T09:22:08.796Z
---

Thread "출시 가능한 품질로 다듬기" owns product quality (export, save/load, menus, settings, perf, Steam readiness).

**Export pitfalls found 2026-11-29**
- Godot .NET export needs `client/Hanul.Client.sln`, else no `data_Hanul.Client_<platform>` folder and the game dies with 0xC0000005 after the splash (Youngjae hit this on Win11). Export workflow checks `build/<os>/data_Hanul.Client_*`.
- The client reads every asset with `FileAccess` (UiKit, GameAudio, PortraitArt, GroundArt, maps, key art). An imported asset is exported only as `.ctex`, so all `client/assets/**/*.import` must be `importer="keep"` (PR #18). CI `content` job fails otherwise; new PNGs from uipaint/mappaint need a keep `.import` before commit. Export smoke test fails on "Missing UI picture/sound/..." in the log.
- Repo is private: Releases `latest` (pre-release) needs the user signed in to GitHub.

**Run the exported build here**: Godot 4.7.2 mono + templates from GitHub releases into /opt/godot and `~/.local/share/godot/export_templates/4.7.2.stable.mono`; `--export-release "Linux"`, copy `content/` beside it, run under `xvfb-run` with `LIBGL_ALWAYS_SOFTWARE=1 --rendering-driver opengl3 --audio-driver Dummy -- <args>`. Screenshot flags: `--title-screenshot=`, `--map-screenshot= --screenshot-frame=N`, battle `--screenshot= --screenshot-tick=`.

**Save/load (PR #19)**: `CampaignSaveFile` (sim) = header + chronicle + answered battles + `CampaignWorld.Save`; restore = rebuild setup from header, `Load`. AIs are stateless so a loaded war plays on identically (test `CampaignSaveFileTests`). Slots `user://saves/{auto,quick,1..4}.hsav`; autosave every 10 days and before player battles; F5/F9; `GameMenu` (Esc) pauses the tree, GameAudio players are ProcessMode Always. Any new world state must stay in `Save/Load` or saves break silently; bump `CampaignSaveFile.Version` if the header layout changes.

**Also in PR #19**: new-game card on the title (`NewGamePanel`, `GameStart.Pending` read by CampaignScene/BattleScene; the hero-mode thread will route Kind.Hero to its hero-creation scene); `GameOptions` (default 1280x720 windowed per Youngjae 2026-11-29, fullscreen/borderless, vsync, volumes) in user://settings.cfg [display]/[audio]; user dir is `%APPDATA%\Heavenspire` (custom_user_dir); release zips named `-YYYYMMDD-sha7`; `smoke-windows` job boots the Windows export on windows-latest; playtest demo preset "Windows Demo" (feature `demo` or `--demo`): border war only, closes after 60 days (Youngjae approved a demo for outside feedback before Steam).
- All UI text must be `Loc.T`/`Loc.F` with English rows in client/assets/i18n/ui.csv (`tools/i18n/extract.py --check` in CI).

**Perf (PR #23 merged 4066e00, 2026-11-29)**: the map-tick speedup itself came from main #24 (`Simulation.Advance()` without per-tick hash, parallel `FightAllHeadless`). #23 adds `HeadlessBatch` (sim/Campaign/CampaignBattles.cs: Prepare on map thread, Fight via Parallel.For) so the client fights AI battles on `Task.Run`; `CampaignRun.StepOnce(wait:false)` holds the map meanwhile, the speed chip says "전투 중", saves skip battles still in flight. Remaining cost is the battle sim (~230 ms per AI battle; Fix64.Sqrt in MoveTowards/Separate). Profile: `dotnet-trace collect --format Speedscope -- server/Hanul.Server/bin/Release/net8.0/hanul-server ...`.
- macOS bundle is Heavenspire.app; export check globs `macos/*.app`. `config/version="0.3.0"` in project.godot; release zips are `v<version>-YYYYMMDD-sha7`; title shows the version.
- Credits card `client/src/Ui/CreditsCard.cs` (title settings "만든 사람들", `--open-credits`), ends with `Engine.GetLicenseText()`.
- Key bindings `client/src/KeyBinds.cs`: only the general's battle controls (move/attack/dash/rally/skills/duel), [keys] in settings.cfg, swap on conflict, squad/menu keys reserved. Esc menu Options -> "조작 키" page (`--menu=keys`).
- First-war guide `client/src/Campaign/FirstSteps.cs`: six ticked steps on court wars, [tutorial] campaign=true once done/skipped, `--first-steps` forces it.
- New game Kind.Hero -> CampaignHandoff + `Main.HeroSetupScenePath` (hero thread's screen).
- Steam checklist Claude Doc: https://claude.ai/artifact/BJud6hiWYLE2Z83UZFmTyc

- Crash guard (PR #86, 2026-11-30): `client/src/CrashGuard.cs` Logger -> user://logs/errors.log (header: version/OS/GPU), crash.log for unhandled, `running.lock` marker -> title `CrashNotice`; a scene throwing in `_Ready` returns to the title (not under --map-screenshot/--screenshot=/--setup-screenshot). `--crash-notice` forces the card. Use errors.log line count after headless runs as the stability sweep.

- Gamepad (PR #92, 2026-11-30): `client/src/GamepadBridge.cs` turns pad input into keys/clicks (d-pad arrows, A Enter, B/Start Esc, left stick = KeyBinds move keys, right stick cursor, RT/LT clicks, X/Y/LB/RB/R3 general controls, Back Tab); Esc menu Controls -> Gamepad page; test with `--pad-script=down,a`. Same PR: English pass on title/new game/menu/HUD (ui.csv; edit with python csv module to keep quoting).

- Release polish (PR #104, 2026-11-30): hero-mode first-hour guide (`FirstSteps.Key`, [tutorial] per key, `BuildHeroFirstSteps`); saves keep `<slot>.hsav.bak`, writes are read back, a corrupt load falls back to .bak with a toast (`SaveSlots.RecoveredNote`); options frame cap / screen shake / autosave days (`GameOptions.AutosaveDays`). ui.csv merge conflicts: save ours (`git show HEAD:...ui.csv`), take theirs, run extract.py, refill empty English from ours.
- Battle bottom hint row must stay short in English or it runs under the order bar (LMB/RMB wording, no zoom hint).

- macOS (PR #136, 2026-11-30): Godot exports the .app unsigned from Linux -> "damaged" on Apple Silicon. export.yml job `sign-macos` (macos-latest) ad-hoc signs with .NET entitlements, ditto-zips, replaces the release asset, boots headless; fallback `xattr -cr Heavenspire.app`. Not notarized (needs an Apple Developer account).
- Same PR: new-game seed is random and hidden (no seed row; hero setup title no seed; map hash only with --debug-hud; --seed= for tests). `GameOptions.Apply` only touches the window when screen/size/vsync change (re-applying flickered on macOS). Default volumes 6/4/5, old untouched 8/7/8 migrated once ([audio] defaults=2).

- Sound names (PR #154): `ClientSoundTests` (sim tests) fails when client/src names a sound file not in client/assets/audio; 17 silent misses fixed. Sweep recipe: run each mode flag on the export, check errors.log AND grep the stdout for "Missing" warnings.

**Open**: tooltips on map/battle HUD (other threads' panels lack them), battle-sim speed, deeper English review of the remaining ~2600 strings, Steamworks hooks (achievements, cloud saves).

Related: [[feedback-autonomous-expansion]], [[hanul-ui-kit]], [[env-cloud-container]].
