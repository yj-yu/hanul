---
name: hanul-hero-mode
description: Hero's-rise (입지전) mode v1 (2026-11-29): how a player lives one character, the rules for free bands, outlaws, contracts, purses and heroes, and how to start/test it.
metadata:
  type: project
  modified: 2026-11-29T04:24:22.293Z
---

Shipped 2026-11-29 in sim/Hanul.Sim/Campaign/CampaignWorld.Bands.cs + Ai/BandsAi.cs (tests: CampaignHeroTests, invariants in WorldInvariants).

**Rules (keep consistent when extending):**
- Hero player id = `CampaignWorld.HeroPlayerBase (1000) + characterId`; a hero commands the army they lead (`CommandedArmy`), whatever faction; `CampaignAi` skips hero-led armies; `BandsAi` plays every NPC captain/drifter (exclude the human hero).
- `ClaimHeroCommand` marks a character as played: courts cannot recruit or marry them away, they never leave a lord on their own.
- Free band = `Army.Faction == -1`, led by a `CharacterPost.Captain`; wages 1 silver/10 men/day from `Character.Silver`, food bought 1 silver/day in non-hostile owned land, unpaid men desert 1/10 a day. `Employer` = court under contract (30 days, pay 5 + men/4 per day); the band's side (`SideOf`) decides hostility (`Hostile(Army, Army)`, `HostileTo`, `HostileToLand`). Uncontracted bands fight only outlaws.
- Outlaws = `Army.Outlaw` (faction -1, no general): gather daily where no army stands (1% + weariness/25 per owned region, 3% unclaimed, cap regions/4), raid food/recruits + 1 silver/hour into `Loot`, roam, scatter (destroyed) when beaten; victor's general gets bounty (20 + men/2, paid by the land's holder) + loot, +4 fame.
- Beaten generals vs a band: the band sells them back on the field (`FieldRansom`, half `RansomPrice`) else hands them to the employer; a band never holds prisoners.
- `EnterServiceCommand` (hero + band → faction general, band becomes a faction army), `LeaveServiceCommand` (men stay with the court).
- Purses: drifters start 60–180 silver and earn 1/day; generals get 12 spoils per victory.

**How to run:** client `--campaign --hero[=core:culture/x]` (keys B raise band / K contract / J enter service / L leave); headless runner and invariant tests already include `BandsAi`.

**Next ideas (not done):** named outlaw chiefs, vassal fiefs for heroes, hero marriage/proposals, intrigue, companions. See [[feedback-directions-ck-bannerlord]], [[hanul-world-scale-and-hero-mode]].
