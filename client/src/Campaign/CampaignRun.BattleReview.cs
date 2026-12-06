using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private readonly Dictionary<int, (int Army, int Commander, int Deployed)> _battleReviewsAwaited = new();
    private readonly List<SavedBattleReview> _recentBattleReviews = new(SavedBattleReview.Limit);
    private readonly List<SavedBattleReview> _unreadBattleReviews = new();

    internal IEnumerable<SavedBattleReview> RecentBattleReviews
    {
        get
        {
            for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
            {
                SavedBattleReview review = _recentBattleReviews[i];
                if (World.Tick - review.Tick > SavedBattleReview.Lifetime)
                    yield break;

                yield return review;
            }
        }
    }

    internal SavedBattleReview[] TakeBattleReviews()
    {
        if (_unreadBattleReviews.Count == 0)
            return Array.Empty<SavedBattleReview>();

        SavedBattleReview[] reports = _unreadBattleReviews.ToArray();
        _unreadBattleReviews.Clear();
        return reports;
    }

    private void RequestPlayerBattleReview(PendingBattle battle)
    {
        if (Autoplay || !InvolvesPlayer(battle))
            return;

        int id = CampaignHandoff.PlayerArmyIsB(this, battle) ? battle.ArmyB : battle.ArmyA;
        if (World.ArmyById(id) is { } army)
            _battleReviewsAwaited.TryAdd(battle.Id, (army.Id, army.General, army.Strength));
    }

    internal (ArmyMarchForecast March, int EngageFrom)? QuoteBattlePursuit(SavedBattleReview review)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || _campWait is not null
            || review.PursuitArmy < 0 || review.WinningArmy != review.Army || review.RetreatTo < 0
            || World.Tick - review.Tick >= CampaignWorld.RetreatGraceTicks
            || RecentBattleReviews.FirstOrDefault(item => item.Army == review.Army) != review
            || World.ArmyById(review.Army) is not { Militia: false } army || !CanReadArmySupplyLine(army)
            || World.IsDazed(army) || army.Pursuing == review.PursuitArmy || PendingArmyManeuver(army.Id) is not null
            || World.ArmyById(review.PursuitArmy) is not { IsAlive: true, GraceTicks: > 0 } quarry
            || !World.Hostile(army, quarry) || ArmySupplyCamp(quarry) != review.RetreatTo)
        {
            return null;
        }

        int from = ArmySupplyCamp(army);
        bool staysOnRoute = from != review.RetreatTo && army.Path.Count > 0 && army.Path[^1] == review.RetreatTo;
        IReadOnlyList<int>? path = staysOnRoute ? army.Path : World.FindPath(army, from, review.RetreatTo);
        if (path is null || World.ForecastMarch(army, path, newOrder: !staysOnRoute) is not { } forecast)
        {
            return null;
        }

        return (forecast, World.Tick + Math.Max(quarry.GraceTicks, army.GraceTicks));
    }

    internal bool PursueBattleRetreat(SavedBattleReview review)
    {
        if (QuoteBattlePursuit(review) is null)
            return false;

        Pursue(review.Army, review.PursuitArmy);
        return true;
    }

    private void ObservePlayerBattleReview(CampaignEvent e)
    {
        if (e.LandBattle is not { } result || !_battleReviewsAwaited.Remove(result.BattleId, out var army))
            return;

        int remaining = army.Army == e.ArmyA ? result.StrengthA : result.StrengthB;
        int opponent = army.Army == e.ArmyA ? e.ArmyB : e.ArmyA;
        int pursuitArmy = army.Army == result.WinningArmy && result.RetreatTo >= 0 ? opponent : -1;
        if (_recentBattleReviews.Count == SavedBattleReview.Limit)
            _recentBattleReviews.RemoveAt(0);

        Character? commander = World.CharacterById(army.Commander);
        BattleReviewCommanderStatus status = commander switch
        {
            { IsAlive: false } => BattleReviewCommanderStatus.Killed,
            { Post: CharacterPost.Prisoner } => BattleReviewCommanderStatus.Captured,
            { IsAlive: true } when remaining == 0 => BattleReviewCommanderStatus.Escaped,
            _ => BattleReviewCommanderStatus.None,
        };
        int escapeRegion = status == BattleReviewCommanderStatus.Escaped ? World.LocationOf(commander!) : -1;
        var report = new SavedBattleReview(result.BattleId, e.Tick, e.Region, army.Army, army.Commander,
            army.Deployed, remaining, result.WinningArmy, result.RetreatTo, status, escapeRegion, pursuitArmy);
        _recentBattleReviews.Add(report);
        _unreadBattleReviews.Add(report);
        Time.Pause();
    }
}
