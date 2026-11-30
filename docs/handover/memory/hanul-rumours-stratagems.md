---
name: hanul-rumours-stratagems
description: Living rumours + 계책력 (cunning) + stratagems/plots (PR #217, 2026-11-30): where the code lives, rules, constants, gotchas.
metadata:
  type: project
  modified: 2026-11-30T11:35:46.249Z
---

Shipped in PR #217 (2026-11-30, requested by Youngjae: "계책력과 암계 등도 잘 구현이 되도록").

- Rumours (`CampaignWorld.Rumours.cs`): each rumour keeps a sorted `Regions` list; every 2 days spreads a ring (roads always, off-road/strait 50% via hash `RumourMix`, no random stream), up to `MaxReach`; armies on the march and people with `TravelTo` carry talk <=12 days old one region ahead (so Reach can be MaxReach+1). `TwistAt` = hops*Swell/100 clamped 0..3; twists are data (`content/core/rumourtwists`).
- Stratagems (`CampaignWorld.Stratagems.cs`, enum `WileKind` because `Hanul.Sim.Battle.StratagemKind` already exists): ploys Slander/Praise/Provoke/Unrest are planted rumours acting per region reached; plots Discord/Defect/Sabotage/FalseOrders/Ambush ripen after days. Odds clamp(50+(power-resistance)/2,5,95). Own stream `_plotRandom`. Debunk per mille from guard vs planter cunning; `SeeThroughCunning` 55.
- `CunningOf` 0..100 is the 계책력 stat. War link: `WarSpirit.Wiles` (+3 ambush laid, -4 walked into, +1/+2 sharper general), clamped by MaxSpirit.
- AI `CampaignAi.Stratagems.cs`: every 3 days, keeps 150 silver.
- Content from `tools/stratagems/content.py`; rumour lines in `tools/souls/content.py` (running it deletes talks/aims: `git checkout -- content/core/talks content/core/aims` after).
- Client: `StratagemScreen` Shift+R (MenuGroup Talk), `CampaignRun.Stratagems.cs`.
- sense.bin was not re-distilled (distill.py > 20 min on 4 cores); do it in a later round.

Ideas left: battle-side stratagems in the battle sim itself, hero-mode tavern rumour planting UI polish, screenshot of the screen.
