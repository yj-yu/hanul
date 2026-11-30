---
name: hanul-generations
description: Generational handover (세대 교대, approved by Youngjae 2026-11-30 10:19): lineage records, RetireCommand rules, what heirs inherit (nemesis, vengeance oath, talent, temper, fame), planned disciples; file map and test pitfalls.
metadata:
  type: project
---

Round 1 shipped 2026-11-30 (this thread): `sim/Hanul.Sim/Campaign/CampaignWorld.Lineage.cs`.
- `LineageEntry(Hero, Line=founder id, Generation, FromDay, ToDay(-1 open), How Founded/Death/Retired)`; `BeginLine` on ClaimHero; `PassLine` + `Inherit` = `PassStory`, called from `HeroLineOnDeath` and `Retire`. `GenerationOf`, `LineOf` for UI (HeroScreen "N대 · 시조 X").
- `RetireObstacle`: self/state/army/heir/age — allowed at `RetireAge` 50 or when a successor is named (`DailyRecord.Heir`). Retire: heir into `_heroes`, companions pass, half silver + half rations, home if none; elder stays alive as NPC. Events `HeroRetired` (A heir, B elder; client switches HeroId when B == HeroId, same as HeirSucceeded) and `StoryInherited` (Value generation, Amount flags 1 nemesis/2 oath/4 talent/8 temper/16 fame).
- Inherit: nemesis if alive and heir has none (+relation `InheritedGrudge` -30), vengeance `SwornOath` re-owned if heir has no oath, +1 aptitude in elder's best ability, heir facet += gap/4 on elder's `Strongest` facet, Fame += elder/4; deed `DeedKind.TookUpStory`.
- Test pitfalls: `Character.BirthDay` is get-only (cannot age a hero in tests; name a successor instead); a step may add a point or two of fame, so assert ranges; seed 52 border world has a parent with a grown child.
- 66cca08f: `PassCompanions` frees a companion heir (Post Drifter, Follows -1) before the company goes over; generation shows on the HeroScreen title line (the about label is 26 px and clips a 3rd line). Screenshot flag `--hero-retire` (after `--hero-companions=N`: names the first companion, retires). Godot's user dir here is `/root/.local/share/Heavenspire/settings.cfg` (`[tutorial] hero=true` hides the first-steps card in screenshots).
- Round 2 (disciples, 2026-11-30): `CampaignWorld.Disciples.cs`; `DailyRecord.Disciples` (list, taken order) + `TaughtDay`; `TakeDiscipleCommand` (companion only, `MaxDisciples` 3, regard +10, deed TookDisciple, event DiscipleTaken) and `TeachCommand` (disciples in the same region learn +1 in `TeachableAbility(pupil, hero)` = largest gap ≥10, regard +3, hero fatigue +15, event Taught Value ability Amount learners; obstacles weary/taught/pupils/teach). `HeirOf`: children → spouse → first disciple → siblings → sworn; disciples may be named successor. Verbs take_disciple/teach; HeroScreen ties 제자/스승; flag `--hero-disciple`. Test pitfall: a hero usually leads a drifter in several abilities, so set the pupil's abilities equal before opening one gap.
- Next rounds: inherited promises beyond vengeance (quests/contracts), saga view of the line (deeds per generation), disciples' own schools (a disciple heir keeps teaching).

**Why:** Youngjae wants multi-generation family sagas where temperament, talents, grudges and promises pass on.
**How to apply:** build on these records rather than adding parallel state; keep hero-only. Related: [[hanul-hero-line]], [[hanul-hero-band-war]].
