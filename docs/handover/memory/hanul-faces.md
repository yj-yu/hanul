---
name: hanul-faces
description: Genetic pixel portraits (2026-11-29,): Character.Looks genome, facepaint parts, Hanul.Shared.Faces composer, FaceArt client wiring, hero-setup picker, preview tool.
metadata:
  type: project
  modified: 2026-11-29T14:04:13.053Z
---

Youngjae (2026-11-29 13:38) asked for generals' faces made from combined "genes" in pixel art so everyone looks different; then (13:46) "자연스럽게", endless generals must all get faces (another thread generates generals endlessly), and many general-to-general dialogues (left to other threads).

- **Sim:** `Character.Looks` = 12 `LookGene`s × 2 alleles (byte: top 2 bits dominance, low 6 variant). More dominant shows, ties show lower variant, skin averages. `CampaignWorld.Looks.cs`: own stream `Seed ^ LooksStream` (moves no other dice), `FounderLooks` in NewPerson/Hero/manor promotion, `InheritLooks` in NewChild (3% mutation per allele), `ChosenLooks` from `HeroSetup.Looks` (variants, -1 = random). Hashed/saved after manors. Any new place that adds to `_people` must call FounderLooks or InheritLooks.
- **Art:** `tools/facepaint/paint.py` draws 32x32 role-letter grids (face, ears, eyes, brows, nose, mouth, hair_back/front, beard, mark, trinket, feature, scar, garb, crown) + culture styles from `content/core/sprites/faces.json` -> `client/assets/faces/faces.json` (CI regenerates and diffs). Pools map variant % len (skin: ramp order).
- **Composer:** `shared/Hanul.Shared/Faces` (FaceBook, FaceComposer.Choose/Compose, FaceSubjects.Of(world, person)). Age greys hair from 50, wrinkles 45+, bald for some men 55+, no beard <17; ruler crown, general/captain armour, drifter plain; LostEye eyepatch, FaceScar; blood: comely/radiant sparkle+blush, dragon_blood gold slit eyes, spirit_eye odd eye, titan broad face, frail/sickly pale.
- **Client:** `FaceArt.Of(world, person)` everywhere a portrait shows (court, battle HUD/result, campaign HUD, encounters, hero setup F3).
- **Adult busts:** grown people (15+, `FaceComposer.AdultAge`) get 64x80 busts from `tools/facepaint/bust.py`; children keep 32 px faces; 32 px frames use `FaceArt.Fit`.
- **Comic style:** big heavy-lid eyes; Youngjae dislikes crooked jaws and flat bodies.
- **Painted founders (PR #53, with Higgsfield PR #57):** `FaceArt.Of(world, person)` returns `PortraitArt.CultureBust` for the first 4 founders (no parents, not IsHero, lowest ids) per culture+sex once grown; everyone else genetic. Jaw: `face_edges` (chin moves 0.45x the feature shift; Youngjae rejected both a front-on jaw and an over-turned hollow cheek). Poses erase the hanging sleeve with '_' (composer restores the backdrop).
- **Portrait bank (PR #83, 2026-11-30):** grown non-founders get the nearest painted bust. bank.py (sets 1-2, set 2 adds a `charm` tag) -> sheet.py --atlas bank_<culture> -> hf/bank_<culture>.webp/.json; variants.py adds 5 recolours (576/culture, 15 MB). `FaceBank.Best` matches tags, spreads ties by id. Children stay genetic.
- **Matching chibis (PR #83, Youngjae: each general a unique chibi like the portrait):** 14 hair_* parts; SpriteGen commanders rows 8+ are one bare-headed row per hair (atlas hairRows/hairOf, recolour cloth/trim); client CommanderArt.Of(world, person) picks the row from FaceArt.LookOf (bust hair/skin/hair colour/cloth) and recolours; used on map, battle, town, field. Beards: beard_* rows after hair rows (atlas beardRows/beardOf/bareRow), overlay = beard row minus bare row (PR #91). Peoples (own heads) recolour skin+cloth, fox/jackal fur from portrait hair (recolour own/fur flags).
- **Living portraits (PR #119):** PortraitLife shader on every bust (breath, blink, lips, light, age, moods); preview --portrait-life=<dir>.
- **Hero setup (PR #135):** 용모/빛깔 rows browse the bank (FaceArt.Gallery) with a thumb strip; FaceBank.LooksFor finds genes that match the picked bust; bank tie-break seed is FaceBank.SeedOf(looks), not id. Bank set 3 (CHARMS3) -> 144 painted/culture, 864 with recolours, 22 MB. Youngjae: no old composed face anywhere beside bank art.
