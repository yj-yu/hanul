---
name: env-cloud-container
description: Cloud container facts for the Hanul game project (2026-11-28) - .NET only via apt, Microsoft download hosts blocked, NuGet/GitHub raw reachable, Godot 4.7.2 binary path, xvfb screenshot recipe, local repo state
metadata:
  type: project
  modified: 2026-11-28T15:23:35.060Z
---

Learned 2026-11-28 while building Hanul step 2 (vertical slice):

- Network policy denies dot.net, builds.dotnet.microsoft.com, download.visualstudio.microsoft.com (proxy 403). `dotnet-install.sh` cannot be used. Working alternative: `apt-get install -y dotnet-sdk-8.0` (Ubuntu 24.04 archive). api.nuget.org, github.com release downloads and raw.githubusercontent.com are reachable; `gh api` on third-party repos is refused (not attached).
- Godot 4.7.2 mono Linux binary (downloaded from GitHub releases) lives in the thread scratchpad under `dl/godot/Godot_v4.7.2-stable_mono_linux_x86_64/`; a new container must download it again. Godot.NET.Sdk 4.7.2 on NuGet.
- Rendering screenshots without a GPU: `apt-get install xvfb libgl1-mesa-dri ...` then `LIBGL_ALWAYS_SOFTWARE=1 xvfb-run -a -s "-screen 0 1920x1080x24" <godot> --path client --rendering-driver opengl3 -- --autoplay --seed=42 --screenshot=<png> --screenshot-tick=N` (switches handled by BattleScene.cs). `--connect=host:port --name=X --side=N` joins a battle server.
- GitHub was connected on 2026-11-28 15:15 UTC (owner `yj-yu`, listed by `list_repos`), but no `hanul` repository existed yet; `add_repo yj-yu/hanul` returned not found. The session cannot create repositories, so Youngjae was asked to create an empty `hanul` repo; then attach with `add_repo(owner=yj-yu, repo=hanul, access=push, save_to_project=true)` and `git push -u origin main`. Until then the repo lives only at `/home/user/hanul` in the thread container (author "Hanul Dev <dev@hanul.invalid>") and is lost when the container is reclaimed.
- An hourly scheduled task "한울 자기 개선 사이클" (`trig_018XHRLutwEMKGqJft81sjMK`, cron `21 * * * *` UTC, fires into session `session_014yX3q8a1MBrXGqaeNNGWKT`) was created on Youngjae's request ("30분마다 스스로 개선"); the platform minimum is one hour. Its prompt is the self-improvement loop; it may be tuned with `update_trigger`.
- Design doc Markdown copies: `/mnt/project-files/design/` (hanul-world-bible.md, hanul-game-design.md, hanul-tech-design.md) mirrored in the repo under `docs/`. Screenshots: `/mnt/project-files/screenshots/`.

**Why:** Each new thread would otherwise rediscover the blocked hosts, the install path and the screenshot recipe.
- 2026-11-29: the Ubuntu apt archive returned 503, so apt was unusable. Workaround that worked: pull the `mcr.microsoft.com/dotnet/sdk:8.0` image layers with curl (registry API, reachable), extract `usr/share/dotnet`, symlink `dotnet` into /usr/local/bin and export `DOTNET_ROOT`. xvfb was already installed that day.

**How to apply:** Install .NET with apt first thing in a new container; do not retry Microsoft hosts. See [[project-game-vision]], [[hanul-battle-balance-findings]] and [[user-youngjae-preferences]].
