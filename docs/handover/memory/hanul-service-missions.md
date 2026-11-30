---
name: hanul-service-missions
description: Court service layer (2026-11-29): missions/errands, merit and five culture-named ranks, fiefs with income share and inheritance; where the code lives, the rules to keep consistent, known balance notes.
metadata:
  type: project
---

Shipped 2026-11-29 in sim/Hanul.Sim/Campaign/CampaignWorld.Service.cs (+ People/Mission.cs), AI in CampaignAi (Missions/Fiefs/OnMission) and BandsAi (PickMission/FollowMission), tests in CampaignServiceTests + WorldInvariants.

**Rules (keep consistent when extending):**
- Missions (`Mission`, kinds HuntOutlaws / DriveOut / TakeRegion) are posted daily per court with a living ruler: a hunt per outlaw band on its land, relief per region with >=10 invaders, up to 2 conquests of bordering enemy regions (richest first); at most 6 open. Taken via `TakeMissionCommand` (player = faction for its own general, or the hero's id); one errand per person; takers must lead a live army and `ServiceOf(person)` == court (sworn member, or captain whose band's Employer is the court).
- Credit: hunts in `OnOutlawsScattered`, conquests in `OnRegionCapturedForService` (assignee's army standing there), relief at the daily judge (assignee stands in the region with no invader). Lapses past DueDay or leaving the court = Failed (fame -2, ruler relation -6); target gone / peace / reassigned by the court = Withdrawn (no blame). Capture or death drops errands without blame. Closed missions are kept 30 days.
- Reward: silver min(treasury, reward) + fame; merit only when `person.Faction == court` (hired captains earn none). Merit also from victories (6, militia 2), scattering outlaws (4), capturing a region while standing there (10), 10-day service ticks (general 1, governor 2).
- Rank = `Character.RankOfMerit(Merit)` with thresholds 20/50/100/170/260 (derived, not stored); promotions raise fame/loyalty/prestige and fire `Promoted`. Merit resets to 0 on leaving a court (`ResetService`: Leave, prisoner release/recruit, marriage into another court, EnterService, succession). Rank titles per culture in `ranks` (5 localized names) in content/core/cultures/*.json; client falls back to PeopleText.RankTitle.
- Fiefs: `GrantFiefCommand` by the court player (AI grants one per day to the highest-merit member of rank >= 3 without one, richest unheld non-capital region). Holder takes income/4 in `CollectSilver`; loses it when the land falls (loyalty -10), leaves, or dies (heir: house heir > eldest child > spouse, same court, no fief). Rank*2 and a fief (+10) raise the loyalty target.
- Client: court panel page Missions (E take / X abandon; faction player assigns the selected army's general), Court page F grants the hovered region; heroes cannot use court-level actions unless they rule (`CampaignRun.RulesCourt`); `ViewFaction` follows the band's employer under contract. Scene flags `--hero-serve`, `--court=missions`.

**Balance notes (2026-11-29, border seed 5, 20 days):** hunts are mostly withdrawn because militia scatter outlaws within hours; conquests often withdrawn when another army takes the region first. Consider: militia should not pre-empt hunts, or credit anyone of the court present.

See [[hanul-hero-mode]], [[feedback-directions-ck-bannerlord]].
