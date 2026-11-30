---
name: hanul-town-hub
description: Town-as-hub (2026-11-29): office and barracks doors open DoorCards (출사 now, board, court, 고을 살림 hook, 내정, manor; war map, 출전 TakeField, StandDown, raise army, ride to join); sim ActNow/TakeField/StandDown; sworn heroes may travel.
metadata:
  type: project
---

Youngjae (2026-11-29 15:01): RPG where war orders on the map, joining battles and 내정 all happen through walking the city in pixel play; "확장하도록 하자". Built in thread "장수제 중심으로 메인 진행 바꾸기" on top of [[hanul-hero-month-flow]].

**Sim** (`CampaignWorld.Hub.cs`, `People/HubCommands.cs`, tests `CampaignHubTests`): `ActNowCommand{Slot}` does a Serve/Visit/Rest/Activity part at once (obstacles = agenda obstacles + "busy"); `TakeFieldCommand{ArmyId}` = 출전: sworn hero at the army's node, army idle at home, not governing (unless ruler), outranks the general (`FieldMerit` 20 and >= general's merit; generalless needs none); previous general -> courtier. `StandDownCommand` hands it back. `MusterAt(region, faction)`. `MayTravel` now also lets a played hero who is a Courtier with no town ride (needed to join armies). No new state, so no hash/save changes.

**Client:** `DoorCard` (generic card with provider func, re-asked every 0.25 s; any building can get one). `CampaignScene.Hub.cs`: `OpenDoorCard(venue)` for "office"/"barracks" in hero mode, `OfficeCard`, `BarracksCard`, `OpenWarMap` (leave town, pause, select hero's/court's army), `EnterHubTown` (after "이 달을 보낸다"). Hook for the city-economy thread: `partial void OpenCityPanel(int region, ref bool opened)` (implement in CampaignScene.City.cs). `CampaignRun.Commands` lets a ruling hero order every army of the court (the AI skips the hero's seat). Month screen may now open over the walking town. `HotkeyButtons.Press(id)`. New townpaint piece "barracks" (appended last). Flag `--door=office|barracks`.

Merged in PR #43 (squash 1ca80f1, 2026-11-29 16:5x UTC; repo Actions runners were failing instantly repo-wide from ~16:34 UTC, merged on the local full suite). Painted hero portraits: `PortraitArt.StoryHero(world, person, heroId, size, bust)` for the played hero and companions (a companion sharing culture+sex with the hero or an earlier companion keeps the genetic face); HeroSetup shows the culture's painted hero with the genetic face inset.

Next: per-culture town layouts (Higgsfield city concepts in tools/higgsfield/library/cities/, five-places rule), war-room as a dedicated map overlay, court posts offered at the office.
