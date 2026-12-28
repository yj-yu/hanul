using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A call, a basket or a new shift can replace the path. Never attach
    // the old destination to the new walk, even for the same householder.
    private static bool WalkingAfterWork(Npc npc) =>
        npc.AfterWorkRoute == npc.Path && npc.Path.Count > 0;

    private static bool RestingAfterWork(Npc npc) =>
        npc.AfterWorkRoute == npc.Path && npc.Path.Count == 0 && npc.Wait > 0f;

    private static string AfterWorkPlace(Npc npc) => npc.AfterWorkVenue switch
    {
        "home" => Loc.IsEnglish ? "Home" : "집",
        "plaza" => Loc.T("마을 광장"),
        { } venue => LifeText.Venue(venue),
        _ => string.Empty,
    };

    private bool BeginAfterWork(Npc npc)
    {
        if (_run == null || _plan == null || !AvailableForCommute(npc) || !CanWaitForVisitor(npc)
            || npc.LeavingWork || npc.Path.Count != 0 || npc.Work is not { } work
            || TileOf(npc.Position) != work || !HasWorkDoor(npc, work) || !_npcs.Contains(npc)
            || BusyAtStop(npc) || HasWarmBowl(npc) || npc == _hostTrip?.Walker || npc == _rice?.Neighbour
            || npc == TableGuest || npc == _streetSpeaker) return false;

        bool lunch = Hour is >= 12f and < 13f;
        if (!lunch && Hour is not (>= 17f and < 19.5f)) return false;

        // Home doors need not be public venues. Stop outside even at home,
        // so the visitor can catch up and speak before the night routine.
        if (!lunch && npc.Home is { } home && home != work
            && _placed.Find(p => p.Door is { } d && d.X == home.X && d.Y == home.Y) is { } house)
            foreach (var stop in WaitingPlaces(npc, house, shift: true))
                if (TryAfterWorkStop(npc, stop, "home")) return true;

        List<string> venues = [];
        if (lunch && npc.Trade != "tavern") venues.Add("tavern");
        if (npc.Trade != "market") venues.Add("market");
        if (venues.Count != 0 && ResidentDoorRoute(npc, null, venues, nearby: false, shift: true) is { Venue: { } venue } visit)
            return StartAfterWorkRoute(npc, visit.Path, venue);

        // Spread a whole shift across the square without consuming random
        // draws or sending two workers to the same occupied paving stone.
        int width = (int)_plaza.Size.X + 1;
        int count = width * ((int)_plaza.Size.Y + 1);
        for (int i = 0; i < count; i++)
        {
            int index = (npc.Serial + i) % count;
            var stop = (Vector2I)_plaza.Position + new Vector2I(index % width, index / width);
            if (TryAfterWorkStop(npc, stop, "plaza")) return true;
        }
        return false;
    }

    private bool TryAfterWorkStop(Npc npc, Vector2I stop, string venue) =>
        IsLocalStop(stop) && FreeStreetStop(npc, stop) && ClearForResident(npc, stop)
        && FolkPath(TileOf(npc.Position), stop) is { } route && StartAfterWorkRoute(npc, route, venue);

    private bool StartAfterWorkRoute(Npc npc, List<Vector2I> route, string venue)
    {
        npc.Path = npc.AfterWorkRoute = route;
        npc.AfterWorkStop = route[^1];
        npc.AfterWorkVenue = venue;
        npc.Jitter = Vector2.Zero;
        npc.Wait = 1.5f;
        npc.FaceAlong(TileCentre(route[0]) - npc.Position);
        OnAfterWorkStarted(npc);
        return true;
    }

    private const float ShiftStopSeconds = 18f;

    private void RestAtAfterWorkStop(Npc npc)
    {
        npc.Wait = ShiftStopSeconds;
        if (_errandWalk?.Leader == npc)
        {
            npc.FaceAlong(_hero - npc.Position);
            return;
        }

        var door = npc.AfterWorkVenue switch
        {
            "home" => npc.Home,
            "market" => _marketDoor,
            "tavern" => _tavernDoor,
            _ => null,
        };
        if (door is { } at && TileCentre(at).DistanceTo(npc.Position) <= Tile * 3f)
            npc.FaceAlong(TileCentre(at) - npc.Position);
    }
}
