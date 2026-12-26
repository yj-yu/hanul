using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Hearing a tip and committing to a particular road are separate acts.
    // The chronicle keeps the report. Only this short-lived pointer crosses views.
    private SavedNewsLeg? _newsLeg;
    private TownDirections? _newsDirections;

    internal TownDirections? TrackedNewsRoad => _newsLeg is { ArrivalTick: < 0 } ? _newsDirections : null;
    internal TownDirections? NewsArrival => _newsLeg is { ArrivalTick: >= 0 } ? _newsDirections : null;

    private void RestoreNewsLeg(SavedNewsLeg? saved)
    {
        if (saved is not { } leg || _heardInStreet is not { } heard
            || NewsReport(heard) is not { } news || !leg.Fits(World, HeroId)) return;
        _newsLeg = leg;
        _newsDirections = TownDirections.ForNews(leg.From, leg.To, leg.Army, news);
    }

    internal bool FollowNewsLeg(TownDirections guide)
    {
        if (guide.Hero != HeroId || guide.News is not { } news || _heardInStreet is not { } heard
            || news != NewsReport(heard) || RoadPlan != null) return false;
        var leg = new SavedNewsLeg(guide.From, guide.To, guide.Sortie ?? -1);
        if (!leg.Fits(World, HeroId)) return false;
        _newsLeg = leg;
        _newsDirections = guide;
        return true;
    }

    private void CheckNewsLeg()
    {
        if (_newsLeg is not { } leg) return;

        // The map can reach the milestone before the player reopens the field.
        // Keep a single hand-off for one day. This does not extend the time for
        // asking the original speaker or submit any further travel commands.
        if (leg.ArrivalTick < 0 && (leg.Army < 0
            ? Hero is { TravelTo: < 0 } rider && rider.Region == leg.To
            : World.ArmyById(leg.Army) is { State: ArmyState.Idle } unit && unit.Node == leg.To))
        {
            leg = leg with { ArrivalTick = World.Tick };
            _newsLeg = leg;
        }
        if (!leg.Fits(World, HeroId) || RoadPlan != null
            || _newsDirections?.News is not { } news || !StillNews(news))
            ForgetNewsLeg();
    }

    internal void ForgetNewsLeg()
    {
        _newsLeg = null;
        _newsDirections = null;
    }
}
