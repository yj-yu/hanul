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

    private void ObservePlayerBattleReview(CampaignEvent e)
    {
        if (e.LandBattle is not { } result || !_battleReviewsAwaited.Remove(result.BattleId, out var army))
            return;

        int remaining = army.Army == e.ArmyA ? result.StrengthA : result.StrengthB;
        int retreatTo = army.Army == result.WinningArmy ? -1 : result.RetreatTo;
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
            army.Deployed, remaining, result.WinningArmy, retreatTo, status, escapeRegion);
        _recentBattleReviews.Add(report);
        _unreadBattleReviews.Add(report);
        Time.Pause();
    }
}
