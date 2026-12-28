using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // The report identifies a surviving formation, never an individual soldier.
    // Require veterans in the same unit type. The simulation can merge and train new troops.
    internal SavedBattleReview? ReturningGuardAt(int town) => GuardCompanyAt(town, ledHome: false);

    internal SavedBattleReview? GuardCompanyAt(int town, bool ledHome)
    {
        if ((uint)town >= (uint)World.RegionCount || !HeroMode || Autoplay || Hero is not { IsAlive: true, Army: >= 0, TravelTo: < 0 } hero
            || World.LocationOf(hero) != town || hero.Faction < 0 || World.Regions[town].Owner != hero.Faction
            || World.ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle } army
            || army.Node != town || army.General != HeroId || army.Faction != hero.Faction
            || World.PendingBattles.Any(b => b.ArmyA == army.Id || b.ArmyB == army.Id))
            return null;

        for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
        {
            SavedBattleReview report = _recentBattleReviews[i];
            if (report.Army != army.Id || report.Commander != HeroId || !report.HasRecentGuardReturn(World.Tick)
                || report.GuardReturn is not { } guard) continue;
            // The latest march supersedes older invitations, even after the lantern was put away.
            if (guard.LedHome != ledHome || guard.Survivors <= guard.Wounded || report.CommanderStatus != BattleReviewCommanderStatus.None)
                return null;
            foreach (ArmySquad squad in army.Squads)
                if (squad.Unit == guard.Unit && squad.Count > 0 && squad.Veterans > 0)
                    return report;
            return null;
        }
        return null;
    }

    internal bool CompleteGuardWalk(int town, SavedBattleReview invitation)
    {
        if (!ReferenceEquals(ReturningGuardAt(town), invitation) || invitation.GuardReturn is not { } guard)
            return false;

        int index = _recentBattleReviews.IndexOf(invitation);
        _recentBattleReviews[index] = invitation with { GuardReturn = guard with { LedHome = true } };
        string account = Loc.F("{0}에서 {1} 장수가 마중 나갔던 {2}. 이번엔 그들이 {3} 성문에 등을 들고 나왔다.",
            RegionName(invitation.Region), PersonName(HeroId), Loc.Of(Content.GetUnit(guard.Unit).Names), RegionName(town));
        Chronicle.Add(World.Tick, account, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            key: $"lantern:{invitation.BattleId}", region: town, namedPeople: [HeroId]);
        return true;
    }
}
