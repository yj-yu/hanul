---
name: hanul-higgsfield-pipeline
description: Higgsfield art pipeline in tools/higgsfield (commit bc6c0af, 2026-11-29) - costs, CDN download works, file boundaries with the main thread, what was generated, licence still unverified
metadata:
  type: project
---

- Commit bc6c0af on main (2026-11-29). Flow: request file in tools/higgsfield/requests -> estimate_image_cost -> generate_image_batch (use_unlim false) -> jobs_wait -> jobs/<batch>.json (git-ignored, URLs carry account path) -> `python3 tools/higgsfield/fetch.py --jobs ...`.
- Costs (Plus plan, balance ~867 after): gpt_image_2_6 1k 0.75 low / 1 medium; nano_banana_2 1.5; elevenlabs_music_v2_5 ~8.7 per 60 s. Results on d8j0ntlcm91z4.cloudfront.net download fine via curl; higgsfield.ai web pages are proxy-blocked.
- gpt_image_2_6 medium follows "16-bit SNES portrait, limited palette" very well; first-try keepers for all 10 images.
- Generated: people_<id>_128/_64 for the eight peoples ([[hanul-races]]), amanagi_general v2, client/assets/keyart/title_keyart_480/_960.
- Boundary agreed with the main thread: this pipeline writes tools/higgsfield/, client/assets/portraits/, client/assets/keyart/ and THIRD_PARTY.md rows; never content/, sim/, client/src/, client/assets/sprites/.
- Style v3 (commit 7e9f123): Youngjae wants a look like current games ("최신 게임처럼, 뒤떨어지지 않게"), not retro SNES. All 15 portraits + key art redrawn: hue-shifted 64-colour palette, warm key + cool rim light, glow, tinted atmospheric backgrounds; key art 640 native/96 colours, 960 and 1280 copies. Total spend ~37 credits so far.
- Style v4 (2026-11-29, current): Youngjae "최신 인디게임 정도로, 도트 자체는 귀여운 느낌": chibi-leaning proportions, round silhouettes, big bright eyes, keep warm/cool lighting; portraits 48 colours. All 15 portraits + key art redrawn again. Spend ~54 credits total.
- Second pass (PR #31, 2026-11-29 evening): 14 new culture generals; sheet.py cuts transparent grid generations (1 credit per 12-20 pieces, gpt_image_2_6 background:transparent works; one sheet came back with a hazy white backdrop, fixed with alpha_min) into manor/hf, explore/hf, icons/items atlases; story kind (prologue panels); capsules.py -> marketing/steam/*.jpg. Every client PNG needs a keep .import (CI). Balance ~490 after.
- Title music draft client/assets/audio/music/title_theme.ogg (29f0609, elevenlabs_music_v2_5, 8.72 credits), not yet heard by Youngjae.
- Integrated by main thread (585545d): PortraitArt.People(id,size), court mercenary page faces, TitleScene with keyart + GameAudio.PlayMusic. Ownership: this pipeline owns tools/higgsfield/, client/assets/portraits, client/assets/keyart, client/assets/audio/music.
- Next art ask expected with hero mode: player-character portraits per culture and sex, 128/64.
- Open: Higgsfield/ElevenLabs commercial-use wording not verified (terms page unreachable).

**Why:** later threads should reuse the pipeline instead of re-learning costs and file rules.
**How to apply:** start from tools/higgsfield/README.md; keep [[hanul-art-tools]] credit rules.

City concepts (PR #45, 2026-11-29): kind `concept` -> tools/higgsfield/library/cities/city_<culture>.webp (21, ~21 credits, 1024 WebP only, never in client/assets) + README.md Korean per-culture city style guide (five places: gate, market, office, barracks, landmark). Copies in /mnt/project-files/screenshots/cities/. Some came with a side parts sheet (black_sails, garam, solbaram). Balance after: ~473.
Town atlases (PR #49, 2026-11-29): sheet.py --atlas town_<culture> -> client/assets/town/hf/<culture>.png/.json, 20 '<structure>:s' pieces, width = footprint x 16 (contract from the town-plan thread, branch 34v5e2; hf piece overrides painted one by name). Shared table sheets.json town_pieces; sources WebP.
Hero portraits (PR #51): kind `hero` (style v2, adult attractive store-safe, face large) -> client/assets/portraits/hero_<culture>_<f|m>_{128,64}.png, 18 made; PortraitArt.Hero(cultureKey, woman, size). Also 64x80 half-body busts (PR #54, PortraitArt.HeroBust) to match the procedural FaceArt busts (64x80, head turned ~20deg to viewer right, dark disc); prompt that facing in future hero batches. Not yet wired into hero setup/companion screens.
Culture busts (PR #57, 2026-11-29): one transparent 4x2 sheet per culture -> client/assets/portraits/hf/busts_<culture>.png/.json (f0-f3, m0-m3, 64x80, flipped to face right, top 88% crop, no outline; bust_pieces in sheets.json). PortraitArt.CultureBust(cultureKey, woman, seed). 21 credits; balance ~380. Contact sheet /mnt/project-files/screenshots/busts/.
Portrait bank (2026-11-30): bank.py -> requests/bank-2026-11-30.json, 42 sheets (6x4 = 24 tagged busts each, 2 per culture), gpt_image_2_6 low 1k 16:9 transparent, 0.75 credit each (~31.5 credits for 1,008 busts). Sources WebP in library/sheets/src/bank_<culture>_<n>.webp; sheet.py format "bank" + variants.py (3 recolours each, free). Long request lists: upload a JSON with media_upload (PUT needs header `If-None-Match: *`), curl it into the sandbox, then generate_image_batch with requests {"ref":"sandbox:/home/user/x.json#/part0/requests"}; base64 blobs in sandbox_exec are refused.
