---
name: hanul-hero-band-war
description: How the hero's band ties into war (2026-11-30): per-squad veterancy and its battle effect, the drill action, the Seasoned event and UI, fame-drawn volunteers; constants and test pitfalls.
metadata:
  type: project
---

Hero band -> war links shipped on main 2026-11-30 (commits 3bb48788, 1bb8cc6a, 0432449b, + volunteers).

- Veterancy (2026-11-30 cycle 07): `ArmySquad.Veterans` (hashed/saved after People) = survivors of a fought battle (`Seasoned`), losses use `Shrunk` (veterans fall last on paper), merges carry them; `CampaignBattles.Veterans(army, divisor)` goes into `BattleSetup.FromArmies/ManorSiege` optional `*Veterans` lists → `SquadSetup.Veterans` → `Squad.Veterans`: front slots +`Veterancy.HpPercent` 10 hp, casualty shock ×(1−40%·veterans/men). Zero veterans is bit-identical, so sweeps are safe. Campaign `Army.Morale` still never reaches the field (war-supply thread's seam).
- Drill (cycle 08): `DrillCommand` (verb "drill", war category, army intent) seasons `max(1, green*DrillPercent 10%)` per squad, costs `DrillFatigue` 15, once a day via `DailyRecord.DrilledDay`; `DrillObstacle` codes band/march/weary/drilled (LifeText words added). Hero-only, so AI/balance untouched.
- Cycle 09: `Seasoned` event (ArmyA, CharacterA general, Amount new veterans) fires in `ResolveBattle` via `NewlySeasoned` before `ApplySurvivors`; HeroScreen `BandLine` shows "무리 N명 · 노련병 M명"; BattleResultPanel adds a veterans line; screenshot flag `--hero-band=30 --hero-drill`. Youngjae got the veterancy+drill milestone report 2026-11-30 ~09:45 UTC.
- Volunteers (cycle 10): `Volunteers(band, captain)` at the end of `BandDaily` (hero captains only, band idle in a town with recruits): odds min(25, Fame/4)%, 1+Fame/40 men (≤5) into the first own block, event `VolunteersJoined`; dice from `BandStream` per day+band so the main sequence never moves.

**Why:** Youngjae: battle fun is the core and many systems should link into war; hero-only rules keep the culture balance sweeps untouched.
**How to apply:** keep new band rules hero-only or bit-identical at zero (sweeps use fresh armies); per-day dice from a dedicated stream; `CampaignEventKind` goes at the very end; screenshot flag `--hero-band=30 --hero-drill`. Related: [[hanul-hero-daily-life-2]], [[hanul-sim-test-pitfalls]].

Direction 2026-11-30 10:19 (Youngjae, via coordinator): approved four big ideas (천추사 legacy across runs, living rumours, generational handover, one general commanding huge wars) plus "계책력과 암계" to work well; this thread owns #3 generational handover: when the hero ages or dies, play continues as child/disciple/sworn sibling inheriting temperament, talents, grudges and promises — build on the hero line (HeirOf/NameSuccessor).
