---
name: hanul-quests-travel-roles
description: Hero-mode cycle 5 (2026-11-29): data-driven quests (심부름/호위/천거) on court boards, lone-hero travel (TravelCommand), companion roles; rules, numbers, keys.
metadata:
  type: project
  modified: 2026-11-29T07:45:17.483Z
---

Shipped 2026-11-29 (hero-mode cycle 5). Files: `sim/Hanul.Sim/Campaign/CampaignWorld.Quests.cs`, `CampaignWorld.Travel.cs`,
`sim/Hanul.Sim/Content/QuestDef.cs`, `content/schema/quest.schema.json`, `content/core/quests/*.json` (9), tests `CampaignQuestTests` (7).

**Quests = Missions with `Quest` (ContentId), `TargetCharacter`, `Needs`, `Public`.** `MissionKind` Courier (reach the region; may not
already stand there when taking -> "here"), Escort (reach it leading >= Needs men; losing the band fails it), Introduce (make the named
drifter your companion and stand at the court's seat -> `IntroduceToCourt` makes them a Courtier). Public quests: anyone grown may take
them except companions/children/prisoners and people of a court at war with the poster (`MayCarry`). Posting: `PostQuests(f)` after
`PostMissions(f)` in `ServiceDaily`, odds 1/5 per court-day while open quests < `MaxOpenQuests` (2); weighted pick of defs that fit
(destination = owned non-seat land region without that kind; target = grown drifter with the ability >= `minAbility`, not already
sought). `world.PostQuest(f, def)` posts one directly for tests/tools. AI: court generals skip Public; BandsAi takes Courier/Escort of its
employer when `TakeObstacle` allows, never Introduce. Quest JSON: `kind courier|escort|introduce`, weight, days, needsMen (escort),
rewardSilver/rewardFame/merit, minAbility/ability (introduce); text uses {court} {region} {target}.

**Travel:** `TravelCommand { Region }` (hero player id). Only `MayTravel`: alive adult Drifter with Faction/Army/Follows/HeldBy < 0. One
link at a time (`TravelObstacle`: self/state/region/here/far); `TravelTicks` = LinkLength * TicksPerDay / (80 * terrain * road(2) *
season), sea links at SailUnitsPerDay, min 1 hour. `Character.TravelTo/ArriveTick` hashed/saved after Follows; the rider stays in the
origin until `TravellersStep()` (last call in Step) lands them (event `Arrived`) or clears stale travel. Naming the current region
cancels. **Heroes never `Wander`** (other drifters move 1/10 per day).

**Companion roles** (`CompanionRole` from `BestAbility`): Blade +3 attack% each (cap 30), Lieutenant +1 defence each (cap 6), Steward:
wages 2 -> 1 (`WageOf(leader)`), Counsel: hero stress -1 when `Day % 4 == 0`, Bard: fame +1 when `Day % 10 == 5`.
**Sworn kin (cycle 7):** `SwearKinshipCommand` / `SwearObstacle` (self/state/post/sworn/full/bond): companion of the hero, regard >= 60 both
ways, up to 3. `Character.Sworn` sorted ids both sides (hashed/saved, invariants check symmetry). Sworn: no wage, never Restless/
grudge parting, +2 attack each. Client S on the road page; flag `--hero-sworn`.

**Client:** on the road Tab toggles 곁의 사람 <-> 임무판 (board = owner of the hero's region), E take / X abandon; right-click a
neighbouring region with no army selected = travel (HUD "유랑 중, A → B (n시간)"); flags `--hero-quests`, `--hero-travel`.

**Chains (cycle 6, 2026-11-29):** `QuestDef.FollowUps` [{quest, odds}] rolled in order in `OfferFollowUps` after `CompleteMission`;
the sequel is posted with `Mission.OfferedTo` = finisher (TakeObstacle "other" for anyone else; withdrawn if they die; invariants check
it). `sequelOnly` defs never post on their own (courier_reply). The map draws the lone hero (`DrawHero`), on the road between regions
while travelling. Bounty hunts already exist as HuntOutlaws with a head price; pardons via J.

**Not done / ideas:** NPC chiefs seeking pardons on their own, chief bands recruiting, companion skills beyond roles, quests and travel
in the Claude Docs design doc (입지전 문서).
See [[hanul-companions-road-events]], [[hanul-sim-test-pitfalls]].
