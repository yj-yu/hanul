---
name: hanul-blood
description: Blood and inheritance (2026-11-29, 9ad7058 + 8ea782b): aptitudes 1..10, Mendelian blood traits from content, upgrades, inbreeding taints, twins, forecasts, AI matchmaking; Youngjae asked for 태오회권-style child combination.
metadata:
  type: project
  modified: 2026-11-29T08:45:11.187Z
---

Youngjae (2026-11-29) asked for children made by combining their parents, with traits inherited well. The reference was 태오회권 (The Scroll of Taiwu, genre only).

Code: `sim/Hanul.Sim/Campaign/CampaignWorld.Blood.cs`, content `content/core/bloodlines/*.json` (16 traits, category `blood`, schema `blood_trait.schema.json`, `BloodTraitDef`). Client: `CourtPanel.Blood.cs` and `BloodText.cs`. Tests: `CampaignBloodTests` plus `WorldInvariants.CheckBlood`.

Rules:
- `Character.Aptitudes[5]` holds the inborn 1..10 aptitude. A child takes each ability's aptitude from a random parent, with a 12% chance to drift down, 12% + 4% per Blood-legacy step to drift up, and 2% to leap ±2.
- Effective aptitude adds the shown traits. A child's starting ability is aptitude×2 + 2..7, and each year it grows 1..3 + (aptitude−5)/2.
- `Character.Genes` holds (trait index, copies 1..2), sorted by index; saves store the id string. Each parent passes one copy (always with 2 copies, half the time with 1). Dominant traits show at 1 copy, recessive at 2. Within a group, only the highest |tier| shows.
- If both parents show a trait that has an `upgrade`, the child gets the upgrade at `upgradeOdds` (quick→genius, sturdy→titan, comely→radiant).
- `Kinship` is per ten thousand: siblings 2500, cousins 625. Inbred taints (weak_blood, madness) appear with probability kinship/10000.
- Founders: aptitude = ability/10 ±1. Traits come from `birthOdds`/`carrierOdds` (per mille), and the trait's ability bonuses are added.
- Blood modifies death odds (lifespan steps ×(8+2L)/8), birth odds (fertility %), twins % (`AfterBirth`) and stress taken (`BloodStress` inside AddStress).
- `Forecast(a,b)` and `BloodScore` are public. The AI `Match` now picks the best-scoring courtier (score minus age) instead of the first one.
- Events `TwinsBorn` and `BloodTraitBorn` (rare traits) are appended to CampaignEventKind.
- Client: the person detail shows a 혈통 line and a forecast against the spouse, or against the person pinned with Q. Screenshots can open a court row with `--court=court:N`.

Fixed along the way: WorldInvariants checked "grown child" one day early. Birthdays run at the day's last tick, so it now uses day−1.

Ideas: portraits combined from parents' features, house-wide bloodline tree view, breeding goals in AI, more traits per culture/people.
