---
name: hanul-realm-management
description: Realm layer (내정, 2026-11-29): region development/order/buildings, tax, doctrines, edicts, affairs, wages, raising armies, three victories, AI, RealmPanel (N key); where it lives and tuning notes.
metadata:
  type: project
  modified: 2026-11-29T05:46:23.170Z
---

Built for Youngjae's "전략에 깊이를 더 세우고, 재미를 느낄 수 있게" (Civ/Stellaris taste).

**Sim**: `Campaign/CampaignWorld.Realm.cs` (+ `Realm.cs`, `RealmCommands.cs`, `Content/RealmContent.cs`,
`ContentDatabase.Realm.cs`). Core files only get one-line hooks (hash/save/load, InitRealm, RealmDaily, RegionIncome,
RealmRecruits, FoodCap, WallsOf, RealmRegionCaptured). Region: Development 1-10, Growth 10(d+1)(d+2) per level,
Order 0-100 drifting to `OrderBreakdownOf` (base 45, culture, seat, governor, tax, works, goods variety, weariness,
conquest memory 96 days, raids, crowding, sprawl > 7 regions). Order < 20 → rebels; ≤ 5 → may defect to its own culture.
Wages 1 silver/day per 10 own men; unpaid → morale and desertion. RaiseArmyCommand: cap 1 + regions/3.
Victory (`VictoryRules`, scenario `victory`): conquest 60%, prosperity (dev sum ≥ land*6/factions+40, avg order ≥ 55),
천추 (apex doctrine → wonder in seat, hold 48 days). Goods come from the world thread's Region.Goods/ImportsOf with a
terrain fallback; no stockpiles (agreed).

**Content**: content/core/{buildings,doctrines,edicts,affairs} (41/33/17/20), schemas, content-check. Edit JSON directly.
Stat names snake_case (`build_cost`).

**AI** `Ai/CampaignAi.Realm.cs`: affairs by worth, tax by order/balance, doctrines toward apex, edicts, levies, works.

**Client** `RealmPanel.cs` (N; pages 영지/건설/교리/칙령/나랏일/승리; R raise, T tax, G hovered region, 1-4 answer),
`CampaignRun.Realm.cs`; screenshot flag `--realm=<0..5>`.

Hurry: HurryBuildCommand (H on works page), price = days left × max(10, 2×paid/days), ×3 for wonders; rich AI (>3000) hurries.
AI BuildReserve = TournamentPurse×2+20 so court life (tournaments, errands) keeps silver. Merged as PR #8 (2026-11-29).
Region focus (방침, PR #13): content/core/focuses (7, two doctrine-gated), RegionRealm.Focus/FocusDay, 30-day turn,
cleared on capture, SetFocusCommand, F key on lands page; AI Focuses() via EffectsValue (never picks commerce/learning yet).
**Tuning**: without wages, courts hoarded 20k-80k silver by day 300 (main too). Linear growth let prosperity win by day 130.
See [[hanul-campaign-layer]], [[hanul-campaign-ai]].
