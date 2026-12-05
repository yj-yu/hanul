using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed record PlayerBattleReview(int Tick, int Region, int Army, int Commander, int Deployed, int Remaining, int WinningArmy, int RetreatTo);

public sealed partial class CampaignRun
{
    private readonly Dictionary<int, (int Army, int Commander, int Deployed)> _battleReviewsAwaited = new();
    private readonly List<PlayerBattleReview> _recentBattleReviews = new(6);
    private bool _battleReviewUnread;

    internal IEnumerable<PlayerBattleReview> RecentBattleReviews
    {
        get
        {
            for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
            {
                PlayerBattleReview review = _recentBattleReviews[i];
                if (World.Tick - review.Tick > 2 * CampaignWorld.TicksPerDay)
                    yield break;

                yield return review;
            }
        }
    }

    internal PlayerBattleReview? TakeBattleReview()
    {
        if (!_battleReviewUnread)
            return null;

        _battleReviewUnread = false;
        return RecentBattleReviews.FirstOrDefault();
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
        if (_recentBattleReviews.Count == 6)
            _recentBattleReviews.RemoveAt(0);

        _recentBattleReviews.Add(new PlayerBattleReview(e.Tick, e.Region, army.Army, army.Commander, army.Deployed, remaining,
            result.WinningArmy, retreatTo));
        _battleReviewUnread = true;
        Time.Pause();
    }
}
