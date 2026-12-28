using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private string CrossingName(CampaignWorld world, Exit exit) => world.IsIceRoad(_region, exit.Region)
        ? Loc.IsEnglish ? "Ice road" : "얼음길"
        : Loc.IsEnglish ? "Ford" : "여울";

    private bool SeasonClosed(Exit exit) => !OnWay && !OnGateMarch && !_sea && _region >= 0
        && _run is { Hero: { } hero } run
        && run.World.SeasonalCrossingSeason(_region, exit.Region) is not null
        && ExitObstacle(run, hero, exit.Region) == "seasonal_crossing";

    private bool ApproachingSeasonBar =>
        (_followingSwallow && _guide is { Returning: false } guide && SeasonClosed(guide.Exit))
        || (_surveyRoads && _walkTo == null && _pointedRoad is { Closed: true } sign && SeasonClosed(sign.Exit));

    // Set the rope beyond the road's last walkable point so the rider stops on this side.
    // Both renderers use the same bend and the same stop as the road label.
    private void StageSeasonBars(TownSpatialView? view, Vector2 offset = default)
    {
        int slot = 0;
        if (!OnWay && !OnGateMarch && !_sea && _run is { } run)
        {
            for (int i = 0; i < Math.Min(_roads.Count, _exits.Count); i++)
            {
                Exit exit = _exits[i];
                if (_roads[i] is not { Length: > 1 } lane || !SeasonClosed(exit)) continue;
                Vector2 heading = lane[^2].DirectionTo(exit.Point);
                Vector2 feet = exit.Point + heading * 27f;
                if (view == null) DrawSeasonStop(FieldPoint(feet, offset), 9);
                else view.ShowSeasonBar(feet, heading, run.World.IsIceRoad(_region, exit.Region), slot++);
            }
        }
        view?.HideUnusedSeasonBars(slot);
    }

    // Before the first order is processed the hero may not have an explorer or a calendar plan.
    // Offer only a known first stop on ordinary land. Walking never submits a travel order.
    private Exit? SeasonBypass(CampaignRun run, Character hero, Exit blocked)
    {
        if (!OnTownGround || !run.HeroMode || run.Autoplay || run.RoadPlan != null
            || hero.TravelTo >= 0 || _guide?.Directions != null)
            return null;

        CampaignWorld world = run.World;
        Exit? best = null;
        float nearest = float.PositiveInfinity;
        foreach (Exit via in _exits)
        {
            int mid = via.Region;
            if (via == blocked || via.ToSea || run.Explorer?.Regions[mid] == RegionKnowledge.Unknown
                || !world.CanMarkCrossingBypass(hero, mid, blocked.Region)) continue;
            float distance = via.Point.DistanceSquaredTo(blocked.Point);
            if (distance > nearest || distance == nearest && best != null && best.Region < mid) continue;
            nearest = distance;
            best = via;
        }
        return best;
    }

    private int BeyondPost(Exit exit) =>
        _guide is { Landed: true, Returning: false } guide && guide.Exit == exit ? guide.Beyond : -1;

    private bool AtPlannedPost(Exit exit) =>
        _guide is { Landed: true, Returning: false, Plan: { } plan } guide
        && guide.Exit == exit && ReferenceEquals(_run?.RoadPlan, plan) && plan.Shelter == null;

    private void KeepBypass(CampaignWorld world, Character hero, PendingFieldDeparture request)
    {
        if (request.Beyond < 0 || _run is not { RoadPlan: null } run || !world.IsHero(hero.Id)
            || world.ExplorerOf(hero.Id) is not { } map
            || map.Regions[request.From] == RegionKnowledge.Unknown || map.Regions[request.To] == RegionKnowledge.Unknown
            || map.Regions[request.Beyond] == RegionKnowledge.Unknown) return;
        run.RoadPlan = new CampaignRoadPlan(hero.Id, request.From, [request.To, request.Beyond], null);
        _directLeg = (run.RoadPlan, request.To);
        RoadDetourPinned?.Invoke();
    }
}
