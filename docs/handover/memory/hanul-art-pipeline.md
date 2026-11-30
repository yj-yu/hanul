---
name: hanul-art-pipeline
description: How generated art reaches the game (2026-11-29) - Figma MCP generate_image into file "Hanul art", capture via get_screenshot base64 (downloads are proxy-blocked), tools/portraits/process.py to native pixel art, manifest portraits.json, Starter-plan tool-call limit, and the client PortraitArt helper
metadata:
  type: project
  modified: 2026-11-29T01:10:00.000Z
---

**Figma:** file "Hanul art" key `wqOwsrHRg1IG6c0OPXUdzj` (session id changes per thread; call create_session with the key first). `generate_image` 1024x1024 (gpt-image-2.5-flare) places the image as a node; v2 portrait nodes 3:2 cheonwon, 3:3 hanmoe, 3:4 amanagi (not yet captured), 3:5 karamsar, 3:6 eldmark, 3:7 jargai, 3:8 mahadipa. The proxy blocks www.figma.com downloads, so capture with `get_screenshot(nodeId, enableBase64Response:true, maxDimension:512, contentsOnly:true)`; the PNG blob lands in the session's tool-results directory. The Figma Starter plan has an MCP tool-call limit that was hit on 2026-11-29 (one screenshot refused); retry later or batch generations.

**Prompts:** fantasy-fusion style line in `content/core/art/portraits/portraits.json` (manifest with per-culture file, source, figma_node, prompt, version). Portraits must read as Hanul's own fusion cultures, never a real-world nation ([[feedback-directions-2026-11-29]]).

**Processing:** `python3 tools/portraits/process.py --in content/core/art/portraits/src/<c>_general_512.png --name <c>_general --native 128 --source content/core/art/portraits --out client/assets/portraits` (always pass `--native 128`; auto-detection picked 64 once). Writes the native 128 PNG next to the source and `_128`/`_64` copies for the client; 32-colour median cut, no dither.

**Client:** `client/src/PortraitArt.cs` (General(culture, size) cached texture, Framed(...) 2-px bordered panel); used in BattleScene HUD (64 px at top-left), BattleResultPanel (both generals), CampaignScene HUD (player faction, top-right). Screenshots for reports go to `/mnt/project-files/screenshots/`.

**Next:** capture amanagi v2, portraits for the eight peoples ([[hanul-races]]), key art, culture emblems, event illustrations.
