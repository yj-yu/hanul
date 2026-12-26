using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static Random StreetRandom(CampaignRun run, int region) =>
        new(unchecked((int)(run.World.Seed * 31 + (ulong)region * 7919)));

    private IEnumerable<Npc> AvailableHands(RallyReport report) =>
        _npcs.Where(n => n is { Id: < 0, Role: NpcRole.Folk, AtWork: false }
            && CanGiveLocalLead(n) && (report.Won ? !DueAtWork(n) : CanCarrySearchLamp(n)));

    // A battle replaces the whole campaign scene. Reconstruct just the entry
    // roster, without entering town, running time, or restoring/consuming jobs.
    // Both sides of the gate draw the very same street slots in the same order.
    internal static int SearchHandAtGate(CampaignRun run, UnitSprites sprites, RallyReport loss)
    {
        int region = loss.Offer.Town;
        var world = run.World;
        var plan = world.TownPlanOf(region);
        var roster = new TownView
        {
            _run = run, _region = region, _sprites = sprites, _rng = StreetRandom(run, region),
            _sheets = TownSheets.For(world.RegionData(region).Culture.Name) ?? TownSheets.For("cheonwon"),
            _defs = world.StructureList, _plan = plan, _signature = Signature(plan)
        };
        try
        {
            roster.LoadAmbience();
            roster.LayoutStreets(plan, rosterOnly: true);
            roster.PlaceFoodStall();
            roster.LayGarlands();
            if (roster._marketDoor is not { } market) return -1;
            roster._hero = roster.StartPoint(inset: 1);
            var counter = roster._stall.HasValue ? TileOf(roster._stallStep) : market;
            if (roster.ClearRoute(TileOf(roster._hero), counter).Count < 3) return -1;
            var visit = run.RecentHost(region);
            roster.PeopleIntoStreets(visit?.Person ?? run.GateHostAt(region),
                visit?.Layout == roster._signature ? TileCentre((visit.X, visit.Y)) : null, -1);
            foreach (var hand in roster.AvailableHands(loss))
            {
                if (!hand.Householder || run.InnLunch is { } meal && meal.Region == region && meal.Serial == hand.Serial
                        && meal.Layout == roster._signature && meal.Fits(world, run.HeroId)
                    || run.ShiftWalk is { } work && work.Region == region && work.Serial == hand.Serial
                        && work.Layout == roster._signature && work.Fits(world, run.HeroId)) continue;
                return LanternBearerKey(hand);
            }
            return -1;
        }
        finally { roster.Free(); }
    }
}
