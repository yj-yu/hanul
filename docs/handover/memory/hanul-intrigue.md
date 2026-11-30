---
name: hanul-intrigue
description: CK-style intrigue layer (2026-11-29, b8e763e + ba11708): schemes, secrets/hooks, stress, claims and claim wars, court factions, legacies, court events; where it lives and the rules to keep consistent.
metadata:
  type: project
  modified: 2026-11-29T05:33:39.612Z
---

Code: `sim/Hanul.Sim/Campaign/CampaignWorld.Intrigue.cs` (rules), `People/Intrigue.cs` + `People/IntrigueCommands.cs`, AI `Ai/CampaignAi.Intrigue.cs` (CampaignAi is partial), content `content/core/events/*.json` + `content/schema/court_event.schema.json` (category `event`), client `client/src/Campaign/CourtPanel.Intrigue.cs` (tab 음모, `--court=intrigue`). Tests `CampaignIntrigueTests` + `WorldInvariants.CheckIntrigue`.

Rules to keep:
- Courtiers plot on their own by traits (1/240 days); rulers plot only through CampaignAi, so player courts are never auto-plotted. Heroes act through `ActsAs`.
- Stress lives on Character but is hashed/saved in the intrigue block. At 100 a person breaks (Melancholy/Paranoia/Drink) and drops to 50.
- Ancestral claims belong to a court (holder -1) and lapse after 8 years. Taking a pressed region ends the claim war (MakePeace). Declaring war without a claim costs Pious/Kind courtiers loyalty (`UnjustWar`).
- Succession goes through `Enthrone(f, heir, old, house)`; passed-over grown children get throne claims.
- Factions gather every 4 days; a refused demand is a revolt rolled at power %.
- House renown grows with every positive prestige delta; legacies apply at ComeOfAge.
- Court events: ruler/hero subjects wait 6 days for a choice; everyone else picks by trait weights.
- Tests that need an exact treasury must neutralise Greedy governors, who skim 30 silver.

Tuning (border scenario, seed 9, 2 years): ~13 schemes, 23 court events, 1 claim war won, nobody past stress 50. Stress sources could be stronger.

Next ideas: court-event popup, imprisoning vassals, marriage hooks, foreign claimant invasions, 50+ events.

See [[feedback-directions-ck-bannerlord]], [[hanul-hero-mode]].
