---
name: hanul-peoples-mercenaries
description: The eight peoples (맥겨레) and mercenary bands shipped 2026-11-29 (commit "Bring the eight peoples") - where the data lives, the standing and price rules, the battle trait rules, what the court page does, and what is still open (wages, villages, people characters)
metadata:
  type: project
---

# Peoples and mercenary bands (2026-11-29)

**Data:** `content/core/peoples/<id>.json` (dolme 돌메 stone_footed, solbaram 솔바람 forest_born, dueok 두억 terrifying,
haein 해인 amphibious, moraeiri 모래이리 swift, yeoubi 여우비 elusive, barga 바르가 giant, garam 가람 marsh_born), each
with two bands = units whose `culture` is `core:people/<id>` and whose tags carry the trait; 39 regions list `peoples`.
Sim type is `Folk` (content) because `People` clashes with the `Hanul.Sim.Campaign.People` namespace.
Sprites: 28 parts, `sprite.head` overrides the human head, `SpritePalette.For(Folk, coat)` uses the people's palette/skin.
Portraits: `client/assets/portraits/people_<id>_{64,128}.png` (art thread, Higgsfield), `PortraitArt.People(id, size)`.

**Rules (CampaignWorld.Peoples.cs):** standing per faction x people, -100..100, bands Hostile <-40 / Cold <0 /
Neutral <40 / Friendly <80 / Sworn; seeds from the people's `standing` by culture. Price = max(10, unit cost x 2),
x2 cold, /2 friendly, /4 sworn, none when hostile. Hire +3, dismiss -3, band dies to the last +2, raiding a region
with their village -2 per day. An army rests at the region, max 2 bands, bands never refill from recruits.
Court AI (`CampaignAi.HireBands`) buys one band a day when silver >= price x 2 + 250.
Battle traits live in `Battlefield.SpeedFactor/CoverFactor/TraitFooting` and `BattleWorld` (terror kills count twice
in the morale shock via `Squad.TerrorLosses`, poison darts cost half a morale point per hit, giants/stone-footed ignore
charge bonus). Tests: `CampaignMercenaryTests`, trait tests in `BattlefieldTests`.

**Client:** court page 4 "용병" (`--court=mercenaries`): offers at the selected army's region, E hire, D dismiss,
people portrait + soldier sprite. Title screen `TitleScene` (key art + title theme) on bare launch.

**Open next:** band wages/seasonal upkeep and desertion, village actions (protect/tax/expel) and uprisings when
hostile, people characters (겨레 인물) joining courts when friendly/sworn and the marriage rule, bands in battle AI
orders, balance of the 16 units (giants untested in sweeps), design-doc tech note.

**Why:** Youngjae asked for Warhammer-like fantasy peoples living inside the cultures and hired as mercenaries
([[feedback-directions-2026-11-29]]). Related: [[hanul-general-skills]], [[hanul-art-tools]].
