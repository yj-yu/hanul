---
name: hanul-artbook
description: Art book round (2026-11-30): 8x8 Higgsfield sheets of 64 pieces (relic icons, monsters, styled portrait banks), how they are cut and wired, costs.
metadata:
  type: project
  modified: 2026-11-30T11:29:17.036Z
---

Youngjae (2026-11-30 11:13) asked for artwork sheets of 64+ pieces each (mercenaries, monsters, weapons), pixelized, and portraits in several art styles.

- `tools/higgsfield/artbook.py` writes `requests/art-2026-11-30.json` (art_relics, art_monsters; 8x8, gpt_image_2_6 low 2k 1:1, ~1.25 credits each) and adds atlases `relics` (-> client/assets/icons/hf.png, 32 px; ItemIcons order items > hf > forged, so it replaces the 49 iconpaint-generated icons; 15 extra weapons kept for later items) and `monsters` (-> client/assets/art/monsters.png, 64 px; first 8 cells are content/core/monsters by file name, 56 more bestiary creatures for future content). `MonsterArt` + `CampaignScene.DrawMonsters` stand loose monsters on the campaign map.
- `bank.py --set 4`: one 8x8 sheet (64 busts, 32 f + 32 m, cells f72-f103/m72-m103, sheet bank_<culture>_7, 3:4 2k low) per culture, art style rotating over STYLES (ink, gothic, cel, storybook, oil) by culture order; the eight peoples' cultures get SELLSWORDS charms (the mercenary request). Banks now 1248 pieces per culture (atlas ~521x12.6k webp; webp max side 16383, so a further set needs a second atlas or narrower variants).
- Sources downscaled 50% before saving as webp q90 (~650 KB each). 23 sheets cost about 29 credits; balance was 240 before.
- 64-cell sheets came back clean and well separated at 2k; good value per credit. [[hanul-higgsfield-pipeline]] [[hanul-faces]]
