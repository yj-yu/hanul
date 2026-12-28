using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Appointments take priority. Do not run the street draw on every tick,
    // substitute an idle walker for an absent worker, or appoint a second
    // searcher after the party returns.
    private readonly record struct GateRoster(CampaignRun Run, RallyReport Loss, int Day, int Shift,
        int Lunch, int Job, SavedBowlRound? Bowls);
    private (GateRoster Roster, int Key)? _gateRoster;

    private int GateVolunteer(CampaignRun run, RallyReport loss)
    {
        var world = run.World;
        if (run.Hero is not { Army: < 0, TravelTo: < 0 } hero || run.Sleeping || run.Autoplay
            || loss.Offer.Town != _region || world.IsWorkingMarketShift(hero)
            || run.SearchWatchFinished(_region) || world.Day - loss.Offer.Day is < 0 or > 1) return -1;
        if (world.GrainWatchLeader(_region) is { } captain && captain.Id != hero.Id
            && !(_gateGuide is { Visible: true } guide && guide.Person.Id == captain.Id)
            && !world.IsAsleep(captain) && !world.IsWorkingMarketShift(captain)
            && run.DayPay(captain.Id) is not { Left: true } && AvailableSearcher(world, _region, captain.Id))
            return captain.Id;
        if (_sprites is not { FolkLooks.Count: > 0 } sprites) return -1;
        int hour = world.Tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        int shift = hour switch { < 9 => 0, < 12 => 1, < 13 => 2, < 17 => 3, _ => 4 };
        var now = new GateRoster(run, loss, world.Day, shift,
            run.InnLunch is { } meal && meal.Region == _region && meal.Fits(world, hero.Id) ? meal.Serial : -1,
            run.ShiftWalk is { } job && job.Region == _region && job.Fits(world, hero.Id) ? job.Serial : -1,
            run.BowlRound is { } bowls && bowls.Region == _region && bowls.Fits(world, hero.Id) ? bowls : null);
        if (_gateRoster is { } cached && cached.Roster == now) return cached.Key;
        int key = TownView.SearchHandAtGate(run, sprites, loss);
        _gateRoster = (now, key);
        return key;
    }
}
