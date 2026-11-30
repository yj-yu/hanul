---
name: hanul-outlaw-chiefs-hero-marriage
description: Hero-mode v3 (2026-11-29): named outlaw chiefs (CharacterPost.Chief), hero outlawry + pardon fee, hero-side marriage command, road births; rules, keys and test file.
metadata:
  type: project
---

Shipped 2026-11-29 (commit "Add named outlaw chiefs, hero outlawry with pardons and hero-side marriage"). Tests: sim/Hanul.Sim.Tests/CampaignOutlawTests.cs (9 tests, incl. a 20-day border run with invariants).

**Outlaw chiefs (sim/Hanul.Sim/Campaign/CampaignWorld.Bands.cs)**
- `CharacterPost.Chief` leads an outlaw band (`Army.Outlaw`, General = chief). Invariant: an outlaw band's General is -1 or a Chief; Chief has Faction -1, Army alive+Outlaw.
- `SpawnOutlaws(region)`: a grown drifter standing there with Greedy/Cruel/Ambitious (not a hero, not a hero's spouse) turns chief (event TurnedOutlaw + deed); else 50% a new `NewPerson(culture, -1, 20-39)` chief; else nameless. OutlawsGathered event carries CharacterA = chief.
- Daily (`OutlawDaily`): chief banks `Loot/2` into their purse, +1 Fame per raiding day. Hero-led bands never auto-move/raid/flee (player commands only).
- Bounty = `OutlawBountyBase(20) + men/2 + chiefFame/2` (`BountyOf(army)` public); hunt reward = `8 + men/4 + chiefFame/2`, fame 4 instead of 3. OutlawsScattered event CharacterB = chief id.
- Beaten chief goes through `FateOfBeatenGeneral`: capture (Prisoner, Faction -1, court may recruit/release), death, or escape as Drifter at the region (can rise again).
- `TurnOutlawCommand` (hero): drifter gathers a fresh band where they stand (blocked if any non-militia army stands there: "guarded"), captain turns their band outlaw (contract quits). Every ruler's relation -10 (`OutlawGrudge`). `OutlawObstacle(person)` for UI.
- Pardon: `EnterServiceCommand` accepts a Chief when `Silver >= PardonFee = 50 + Fame`; fee + loot go to the treasury, band becomes the court's army, Loyalty 50, event/deed Pardoned, hunts on the band withdrawn (`OnOutlawsPardoned`). `ServiceObstacle(person, faction)` for UI.

**Hero marriage (CampaignWorld.People.cs)**
- `HeroProposeCommand { SpouseId, Gift }` (hero player id): both must stand in the same region; `ProposeObstacle` codes self/post/state(ruler)/hero/wed/taken/sex/age/kin/silver/place/wait; `ProposalChance` = 40 + charm/4 + relations + min(20,fame/10) + min(20,gift/10), -10 drifter/-5 captain/-25 chief, other court -5 (Loyal -20, Ambitious -15 if hero less famous), Greedy +gift/20, clamp 5..95. Gift paid only on yes.
- Spouse follows: hero in a court -> spouse joins as Courtier (Loyalty 60); hero on the road -> spouse leaves their court, Drifter at the wedding region and never wanders (`Wander` skipped for a hero's spouse). Ruler-hero marrying across courts still signs the marriage truce.
- Courtship (court auto-matchmaking) skips heroes both as single and as match. Births: `TryBirth` now runs for married women of the road (Drifter/Captain/Chief) too; children of the road have Faction -1 (allowed by invariants) and come of age as drifters.

**Client**: HUD line for a Chief (men/loot/bounty/pardon fee) + spouse/children; `ArmyLabel` "{name} 패거리"; keys Shift+O (turn outlaw), J (pardon when chief), court panel opens on the road (`C`) as a "길 위" list of people standing with the hero (columns 사이/청혼 가망), W propose, Shift+W propose with 100 silver; screenshot flag `--hero-outlaw`. Headless chronicle names chiefs ("X's gang").

**Ideas not done**: NPC chiefs seeking pardons/joining courts, chief bands recruiting, companions riding with the hero, data-driven life events, quests. See [[hanul-hero-mode]], [[hanul-service-missions]].
