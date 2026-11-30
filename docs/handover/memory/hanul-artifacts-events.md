---
name: hanul-artifacts-events
description: CK-style artifacts (renown stages, titles, commissions), the event pop-up window with skill checks, and the Taiwu-style tale events (2026-11-30)
metadata:
  type: project
  modified: 2026-11-30T05:13:42.445Z
---

Shipped 2026-11-30 on branch claude/project-thread-3o4jdp (Youngjae asked: CK artifacts + commissioning + renown upgrades + CK-like event pop-ups + many Taiwu/CK-style events).

- Sim: `CampaignWorld.Artifacts.cs`. Item.Renown/Stage(0-3: 무명/이름난/칭송받는/전설의 at 0/30/90/220)/Title/Maker/Keeper/Marks (history). Renown from victories, months held, heirloom, fame of holder. Stage adds ability, prestige, gear %. Titles from `relictitles` (Victory/Crafted/Heirloom/Renown). Commissions (`crafts`, Commission/NameArtifact commands, max 2, artisan skill + funds -> quality -> renown). Own random streams (`_soulSeed ^ ArtifactSalt`), never the world stream.
- Events: CourtEventDef got `check` (ability, difficulty, trait bonuses; odds = 50 + ability - difficulty, clamp 10-95), `failure` effects, success/failure text, `artifact` flag, `art` key. Artifact events are drawn only by ArtifactsDaily (excluded from court/road lists; tests that count event lists must add `Count(d => d.Artifact)`).
- Generators (edit these, not JSON; named relics because `artifacts/` is gitignored): `tools/relics/content.py` (crafts, crafted items, relic titles, 12 artifact events) and `tools/relics/tales.py` (48 tale_* events, chains via next).
- Client: `EventWindow.cs` (CK-style pop-up, art banner from `res://assets/events/<art>.png` else story-scene stand-ins), `TreasuryScreen.cs` (Shift+B, treasures + workshop), `CampaignRun.Events.cs`, `CampaignScene.Events.cs`. Screenshot flags `--fire-event=ID`, `--treasury=0|1`.
- Recovery (PR #172): `LostPieceOf(person)` = unowned piece they last held; events with `recovery: true` (drawn 30% on artifact turns, only for people with a lost piece) and effect `artifact_recover` (Recovered mark, +10 renown). Test counts: chain-only artifact events count once (`Artifact && !ChainOnly`).
- Event art (PR #172): 12 banners cut by `tools/relics/eventart.py` from two packed Higgsfield sheets in `tools/relics/art/` into `client/assets/events/<key>.png`.
- Ideas next: more chains, artifact theft by intrigue schemes, more banner keys.

Related: [[hanul-intrigue]], [[hanul-faith]], [[hanul-quests-travel-roles]].
