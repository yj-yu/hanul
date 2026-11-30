---
name: hanul-races
description: The eight non-human peoples (맥겨레) designed 2026-11-29 - 돌메, 솔바람, 두억, 해인, 모래이리, 여우비, 바르가, 가람 - with their battle trait, mercenary bands, standing bands and where the full design lives
metadata:
  type: project
  modified: 2026-11-29T01:10:00.000Z
---

Designed 2026-11-29 for Youngjae's "환상의 종족들도 용병처럼" ask ([[feedback-directions-2026-11-29]]). Full text: bible section "맥겨레: 사람 아닌 여덟 겨레" and game design "용병과 맥겨레" (docs/ exports, commit d5f7560). They are "vein-born" peoples, neighbours not factions: villages inside regions, wandering mercenary bands, recruitable characters.

| people | look | homeland | trait (UnitTraits) | bands |
| --- | --- | --- | --- | --- |
| 돌메 stone-folk | short, broad, granite skin | 한뫼/엘드마르크 mountains, 서리땅 | stone_footed: no charge shock, hill melee +1, speed -1/5 | shield wall, heavy crossbow |
| 솔바람 pine-wind | tall, leaf-veined | 엘드마르크/한뫼 forests, 새벽땅 | forest_born: no forest slowdown, cover x2 | longbow (range 7), shadow-blade scouts |
| 두억 horned brutes | red-brown, short horns | 한뫼 gorges, 천원 border, 아마나기 volcano isles | terrifying: enemy morale drain x2, own morale low | club band, sling |
| 해인 sea-folk | grey-blue, fin ears | 아마나기 reefs, 마하디파 coast, 바람섬 | amphibious: no water/marsh slowdown, water melee +2 | harpoon spears, conch (fog support) |
| 모래이리 sand-wolves | fox-bodied, sand fur | 카람사르 dunes, 자르가이 dry steppe, 볕땅 | swift: +1/5 speed on open ground/roads, night-proof | javelin chasers, guides (march speed) |
| 여우비 fox-spirits | fox ears/tails, shapeshift | 천원 cities, 아마나기 shrines, markets | elusive: shots hit 2/3, fog skill | illusionists, shadow scouts |
| 바르가 giants | 3-4 m furred | 자르가이 steppe edge, 서리땅 tundra, 끝땅 | giant: ignores charge, trample, slow, no cover | 12-soldier giant squads |
| 가람 river-scale | crocodile scale, long tail | 마하디파 rivers, 천원 marsh, 볕땅 | marsh_born: no marsh/ford slowdown, marsh melee +2, poison shots | poison dart blowguns, marsh fighters |

**Standing** per faction and people, -100..100: 적대 (<-40) villages revolt/bands join enemies; 냉담 no hire or double pay; 보통 hire; 우호 (40+) half pay, recruit/marry their characters; 맹약 (80+) levy one of their units. Villages: protect/tax/expel commands. Bands: upfront silver + seasonal pay, own morale (half response to the employer's skills), leave with -20 standing if unpaid, do not refill losses. Marriage: 여우비/해인/솔바람 marry humans; 돌메/두억/모래이리/가람 only by event; 바르가 never. Character trait offsets e.g. 돌메 통+2 매-1, 여우비 매+2 무-1, 바르가 무+3 지-2.

**Implementation plan:** `content/core/peoples/<name>.json` (id `core:people/dolme`), `people.schema.json`, unit `culture` may be a people id, region `peoples` array, `Standing[faction, people]`, `MercenaryBand`, commands HireBand/DismissBand/ProtectVillage/TaxVillage/ExpelVillage, eight new UnitTraits with BattleWorld rules, culture `favoredPeoples` for AI. Portraits for the eight are still to be generated ([[hanul-art-pipeline]]).
