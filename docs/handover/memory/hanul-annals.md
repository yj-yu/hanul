---
name: hanul-annals
description: 천추사 / Annals of the Ages (PR #209, 2026-11-30): finished games recorded as ages and seeded into new worlds as ruins, barrows with relics, haunted fields; files, rules, flags.
metadata:
  type: project
  modified: 2026-11-30T10:59:17.417Z
---

Youngjae approved 2026-11-30 10:19Z ("전부 적용해보자", with 계책력/암계 asked to work well too; other ideas — living rumours, generational play, one-general command of great wars — are other threads).

- Sim: `WorldLegacy.cs` (AgeRecord: realms+fate, people (played first, fame>=20, max 10), relics (stage>=2 or played hero's gear, max 10), fields (>=3 won battles, max 4); binary file "HAGT" v1, max 12 ages, same Key replaces). `ILegacyNames` (client `AgeBook.ClientNames`, server `PlainLegacyNames`).
- `CampaignWorld.Ages.cs`: `CampaignSetup.Legacy`/`WithLegacy`; InitAges right after InitExploration (before InitWilds); newest 6 ages, max 32 sites, 3 tombs/3 ruins/2 fields per age, one per region, appended after own sites with their own seeded rng (no-legacy world hash unchanged). Kinds core:sitekind/age_ruin|age_tomb|age_field (weight 0, tools/explore/kinds.py). Heart -> TakeAgeRelic: forge with renown = max(base, old/2), ItemMarkKind.FromPastAge, event AgeRelicFound. Annals saved in snapshot (SaveAges before SaveExplore) so header-restored saves rebuild the sites.
- Client: `Story/AgeBook.cs` (user://annals.hleg + .bak, user://annals.cfg carry switch), `AgeText.cs`, `AnnalsCard.cs` (title entry 천추사 when any age exists). Auto-record on victory or line end; Esc menu "천추사에 남기기". Flags `--annals=PATH`, `--open-annals`. Server `--legacy FILE --write-legacy FILE`.
- Next-round ideas: past heroes as rumours/legends in town talk and codex, descendants claiming old houses, courts remembering fallen dynasties, age-site list in the journal codex.
