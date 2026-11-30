---
name: feedback-directions-ck-bannerlord
description: Youngjae (2026-11-29 02:38, 03:07): combine Bannerlord, Crusader Kings and 영웅입지전 mechanics; houses as deep as CK; maximum depth, no contradictions between systems, verify with interaction tests + long headless runs; keep learning from open-source indie code; RPG elements every cycle.
metadata:
  type: feedback
  modified: 2026-11-29T02:40:13.382Z
---

Youngjae, 2026-11-29 02:38 UTC (project chat, relayed by the coordinator):
1. "좋아, 최신 인디게임 코드도 보고 배우면서 좋은 게임으로 계속 개선해보자. rpg 요소를 계속 업데이트해줘." — keep studying open-source modern indie games and keep shipping RPG elements (growth, items, quests, hero mode) in every cycle.
2. "배너로드와 크루세이더 킹즈, 삼국지 입지전 등등 게임 요소들을 조합하고, 가문 관련은 크루세이더 킹즈처럼 해보자" — blend Mount & Blade Bannerlord (wandering warband leader, party/companion management, fiefs and vassalage, renown), Crusader Kings (houses/dynasties, bloodlines, inherited traits, succession laws, intrigue/schemes, marriage alliances, dynasty prestige) and 영웅입지전-style personal life events; the HOUSE/DYNASTY system in particular should be as deep as Crusader Kings. Genre mechanics only; all names, world and content stay Hanul's own.

3. 03:07 UTC: "응 최대한 깊게 만들어, 모순 없게 잘 디버깅 하면서 그리고 각 게임의 깊이가 절대 모자람 없게 잘 만들자" — go as deep as possible; debug so systems never contradict each other; each referenced game's depth (Bannerlord, CK, 입지전, Civ, Stellaris) must not be lacking. Coordinator's gloss: add interaction tests and long headless simulations for every new feature.

**Why:** These three games are the taste reference for the whole life layer (가문·결혼·육아·등용·계승) and for the wandering-hero mode; Youngjae wants to "live in the world" and grow a house over generations.

**How to apply:**
- Design the house system first-class in the sim: `House` (id, name, founder, members, head, heirlooms, prestige, claims), succession law per culture (primogeniture / elective / chosen heir / strongest), trait inheritance at birth with culture and people modifiers, marriage as alliance contract (dowry, standing), scheme/intrigue later. Deeds and items feed house prestige; death triggers succession with an event.
- Hero mode borrows Bannerlord's loop: start as nobody with a small band, take contracts (quests) from lords, earn renown, get fiefs or found a house; vassalage = faction membership with obligations.
- Study open-source structure, not copy: Unciv (MPL-2.0, Kotlin, JSON rulesets with string "uniques" modifiers) can be borrowed; Wesnoth / Endless Sky / Shattered Pixel Dungeon / Flare / Veloren are GPL → structure and data grammar only. Only CC0/CC-BY/OFL/MIT/Apache/MPL code or assets enter the repo; record sources in THIRD_PARTY.md.
- Every new system ships with (a) an interaction test against the systems it touches and (b) a world-invariant check over a long headless campaign (`CampaignInvariantTests`: owners alive, one item per slot, heirs in house, rulers of their faction, deeds in day order, ...). Fix contradictions before adding breadth.
- Report RPG progress each cycle in Korean with screenshots. See [[feedback-directions-2026-11-29]], [[hanul-world-scale-and-hero-mode]], [[feedback-modern-presentation]].
