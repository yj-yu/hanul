using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private SavedSearchWatch? _searchWatch;

    private (int Tick, int Way, int Resident)? _searchOrder;

    internal void GatherWithSearcher(int way, int searcher)
    {
        // The halt and the gather can be submitted on the same paused tick,
        // before the first local footing has been recorded.
        _searchOrder = (World.Tick, way, searcher);
        GatherWild(way, -1);
    }

    // Remember the actual bearer, not whoever wins tomorrow's watch. Only a
    // confirmed salvage can send them back. A failed or aborted order cannot.
    private void SendSearcherHome(CampaignEvent gathered)
    {
        if (Hero is not { } hero || World.RoadHaltStamp(hero) is not { } stop
            || World.RallyAt(hero.Region) is not { Won: false } report || report.Offer.To != hero.TravelTo
            || report.Offer.Way != gathered.Value || stop.Walked > int.MaxValue - gathered.Tick) return;
        int resident = _searchOrder is { } order && order.Tick == gathered.Tick && order.Way == gathered.Value
            ? order.Resident
            : RoadFooting is { } feet && feet.Way == gathered.Value && feet.Fits(World, HeroId) ? feet.Searcher : -1;
        if (resident < 0 && !SearchNeighbour.TryRead(resident, out _)) return;
        var watch = new SavedSearchWatch(HeroId, hero.Region, report.Offer.Day, gathered.Value, resident,
            gathered.Tick, gathered.Tick + stop.Walked);
        if (watch.Fits(World, HeroId)) _searchWatch = watch;
    }

    internal int ReturnedSearcher(int town)
    {
        if (_searchWatch is not { Finished: false } watch || watch.Town != town || World.Tick < watch.Due
            || Hero is not { TravelTo: < 0, Army: < 0 } || !watch.Fits(World, HeroId)) return -1;
        if (SearchNeighbour.TryRead(watch.Resident, out _)) return watch.Resident;
        if (World.CharacterById(watch.Resident) is not { } person || StationaryTownOf(person) != town
            || World.IsBusy(person) || World.IsAsleep(person) || DayPay(person.Id) is { Left: true })
            return -1;
        return person.Id;
    }

    // Household workers have no character record or host stop. Keep the
    // same street identity, but never replay yesterday's shift.
    internal SearchNeighbour? SearchHousehold(int town) =>
        _searchWatch is { } watch && watch.Town == town && SearchNeighbour.TryRead(watch.Resident, out var hand)
        && (!watch.Finished || World.Day == watch.Due / CampaignWorld.TicksPerDay)
        && watch.Fits(World, HeroId) ? hand : null;

    internal bool FinishedSearchHand(int town, int person) =>
        _searchWatch?.Resident == person && SearchWatchFinished(town);

    internal bool SearchWatchFinished(int town) => _searchWatch is { Finished: true } watch
        && watch.Town == town && watch.Fits(World, HeroId);

    internal (int X16, int Y16, int ToX, int ToY)? SearchWatchWalk(int town, int id) =>
        _searchWatch is { X16: >= 0 } watch && watch.Town == town && watch.Resident == id
        && watch.Fits(World, HeroId) ? (watch.X16, watch.Y16, watch.ToX, watch.ToY) : null;

    internal bool OnSearchShift(int town, int id) => SearchWatchWalk(town, id) != null;

    internal void MoveSearchWatch(int town, int id, int x16, int y16, int toX, int toY)
    {
        if (_searchWatch is not { Finished: false } watch || watch.Town != town || watch.Resident != id
            || (watch.X16, watch.Y16, watch.ToX, watch.ToY) == (x16, y16, toX, toY)) return;
        _searchWatch = watch with { X16 = x16, Y16 = y16, ToX = toX, ToY = toY };
    }

    internal void FinishSearchWatch(int town, int id)
    {
        if (_searchWatch is { Finished: false } watch && watch.Town == town && watch.Resident == id)
            _searchWatch = watch with { Finished = true, X16 = -1, Y16 = -1, ToX = -1, ToY = -1 };
    }

    internal void TurnForHome(RoadReturn offered)
    {
        if (Hero is not { } hero || World.QuoteRoadReturn(hero) != offered) return;
        _simulation.Submit(new ReturnOnRoadCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Return = offered,
        });
        if (!Time.Running) StepOnce(wait: false);
    }
}
