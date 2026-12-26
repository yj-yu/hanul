using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The serving guest and both households can have Id == -1. A receipt
    // names the actual household by its own serial, appearance and doorstep.
    private sealed class HouseTrace(SavedBowlBearer receipt, Vector2I source)
    {
        public readonly SavedBowlBearer Receipt = receipt;
        public readonly Vector2I Source = source;
        public readonly List<Vector2> Steps = new();
        public Npc? Resident;
        public BowlRoute? Delivery;
        public Vector2I[] Road = [];
    }

    private readonly HouseTrace?[] _houseTraces = new HouseTrace?[2];

    private IReadOnlyList<Vector2> HousePath(int slot) =>
        _houseTraces[slot] is { } trace ? trace.Steps : Array.Empty<Vector2>();

    private Npc? HouseResident(int slot) => _houseTraces[slot]?.Resident;

    private void ResetHousePaths()
    {
        Array.Clear(_houseTraces);
        _houseCall = _secondCall = _houseVisit = -1;
        if (_houseWalk >= 0) ClearWalk();
    }

    private void UpdateHousePaths()
    {
        if (_plan == null || _run is not { LastHostStop: { FirstBowl: not null } stop, BowlRound: { } round } run
            || round.Region != _region || round.Layout != _signature || round.Hero != run.HeroId
            || round.Day != run.World.Day || round.BeforeDawn && Hour >= 5.5f
            || stop.Day != round.Day || stop.Region != _region || stop.Layout != _signature
            || stop.Hero != run.HeroId || stop.FirstBowl != round.First.Home)
        {
            if (_houseTraces[0] != null || _houseTraces[1] != null) ResetHousePaths();
            return;
        }
        UpdateHousePath(0, round.First, stop);
        UpdateHousePath(1, round.Second, stop);
    }

    private void UpdateHousePath(int slot, SavedBowlBearer? bearer, SavedHostStop stop)
    {
        if (bearer is not { Returned: false } || slot == 1 && stop.SecondBowl != bearer.Home
            || _homeDoor?.Door == (bearer.Home.X, bearer.Home.Y))
        {
            _houseTraces[slot] = null;
            return;
        }

        var source = new Vector2I(stop.X, stop.Y);
        var trace = _houseTraces[slot];
        if (trace == null || !ReferenceEquals(trace.Receipt, bearer) || trace.Source != source)
        {
            // Cache failed lookups too. A rebuild clears the sills and both
            // routes, and a second handoff keeps the first person's steps.
            trace = new HouseTrace(bearer, source);
            _houseTraces[slot] = trace;
            StartHousePath(slot, trace, stop);
        }
        if (trace.Resident is not { } npc) return;
        if (_doorBowls[slot] != null)
        {
            trace.Delivery = null;
            return;
        }
        if (trace.Delivery is not { } trip || trip.Back != npc.Path || !ReferenceEquals(Collecting(npc), trip))
        {
            // An interrupted trip never leaves a trail to an unserved house.
            trace.Resident = null;
            trace.Steps.Clear();
            return;
        }

        // WalkNpcRoute consumes its list. Reveal only completed stones,
        // including turns skipped over by a single long frame.
        int passed = trace.Road.Length - trip.Back.Count;
        if (passed <= 0) return;
        if (trace.Steps.Count == 1) trace.Steps.Add(TileCentre(trip.Stand));
        for (int i = trace.Steps.Count - 2; i < passed; ++i)
            trace.Steps.Add(TileCentre(trace.Road[i]));
    }

    private void StartHousePath(int slot, HouseTrace trace, SavedHostStop stop)
    {
        var source = trace.Source;
        if (stop.Venue is not ("market" or "temple" or "office" or "school")
            || !IsLocalStop(source) || !_run!.World.SharedTableToday(stop.Hero, stop.Person, _region)
            || !_townDoors.Exists(p => p.Venue == stop.Venue && Doorsteps(p).Contains(source))
            || FindBearer(trace.Receipt) is not { Home: { } home } npc
            || !IsLocalStop(home) || !PrivateSill(home, HomeDoors())) return;

        if (Collecting(npc) is { ReturnSlot: < 0 } trip && trip.Back == npc.Path && trip.Home == home)
        {
            trace.Delivery = trip;
            trace.Road = trip.Back.ToArray();
            trace.Steps.Add(TileCentre(source));
        }
        else
        {
            // A restored visit remembers the doors, not the old queue.
            // Only reconstruct a walk if restoration put the dish there.
            if (_doorBowls[slot] == null || FolkPath(source, home) is not { } path) return;
            trace.Steps.Add(TileCentre(source));
            foreach (var tile in path) trace.Steps.Add(TileCentre(tile));
        }
        trace.Resident = npc;
    }
}
