---
name: hanul-campaign-ai
description: How the Hanul campaign AI (CampaignAi) decides at commit 4317562 (2026-11-28): the outmatched rule's real meaning, flee/rest/attack, the capital guard, the last army's sally, remnant merging, and what it does not use yet
metadata:
  type: project
  modified: 2026-11-28T21:46:44.540Z
---

# Campaign AI rules (commit 4317562, 2026-11-28)

`sim/Hanul.Sim/Campaign/Ai/CampaignAi.cs`, one per faction, `Think(world)` every tick, commands only.

**Outmatched(own, hostile) = own*4 < hostile*5**, i.e. the army is "outmatched" whenever the enemy has more than 80% of
its men: the AI wants a quarter-again superiority before it attacks, and gives ground without it. (The old doc comment
said the opposite; the tests and the world-war tuning were made against this behaviour, so keep it.)
Overrun(own, hostile) = own*2 < hostile.

**Per army, in order:** skip militia, non-idle or marching armies; flee to the nearest safe friendly region when
outmatched by the threat at its region (hostiles there or marching to it), unless it holds its own capital and is not
overrun; wait out retreat grace; the Guard follows `GuardOrder`; hungry (< 2 days food or < 20 men) at home rests,
abroad goes home; at home under 40 men and < 70% of establishment rests; the last field army holding the capital with a
hostile at the gates stays, except that it sallies to the neighbouring region holding the largest hostile force it is
not outmatched by (nothing marching on the capital itself) - this ended an 80-day freeze where 190 men watched 45 men
next door; otherwise it marches on the nearest enemy region that is neither outmatching nor blocked on the way.

**Guard** = strongest non-militia army when >= 2 armies are fit (food >= 2 days and >= 40 men or >= 70%): holds the
capital, sallies to own regions threatened within one day's march (threats include marches ending there), returns,
retakes a lost capital unless outmatched.

**MergeRemnants** (before the per-army loop): a resting army under 40 men and < 70% of establishment in a friendly
region joins the strongest other resting army there (ties: lower id hosts) with `ArmyMergeCommand`.

**Not used yet:** pursue and raid orders (players only), diplomacy, garrisons.

**Why:** the AI is what the seven-way war and every player's enemies run on; its thresholds decide how lively the map
is. **How to apply:** change a rule here with a `CampaignWorldTests` case and a 30-day `--scenario world` run (watch
capital captures, destroyed armies, frozen fronts). Rules of the world: [[hanul-campaign-layer]].
