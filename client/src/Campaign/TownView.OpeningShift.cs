using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A returned dish lets a worker make one early trip to their own bench.
    // Both entry points require a real route, even when the player was away.
    private bool BeginOpeningShift(Npc npc) => SendToWork(npc, returningToTown: false);

    private void RestoreOpeningShift(Npc npc) => SendToWork(npc, returningToTown: true);

    private bool SendToWork(Npc npc, bool returningToTown)
    {
        if (_run is not { BowlRound: { } round } run || round.Region != _region || round.Layout != _signature
            || round.ReturnDay != run.World.Day || Hour is < 5.5f or >= 12f || npc.OpeningDay == run.World.Day
            || _tavernDoor is not { } inn || npc.Work is not { } work || npc.Trade is not { } trade
            || !WorkAisles.ContainsKey(trade) || !AvailableForCommute(npc) || !npc.Householder
            || npc.Dining || npc == _hostTrip?.Walker || npc == _rice?.Neighbour || npc == TableGuest
            || npc == _marketHand || npc == _roadTalk?.Speaker || WaitingForDeliveryTalk(npc)
            || npc.Path.Count != 0 || !returningToTown && TileOf(npc.Position) != inn) return false;

        if (!_townDoors.Exists(place => place.Venue == trade && place.Door == (work.X, work.Y))) return false;
        var path = work == inn ? null : FolkPath(inn, work);
        if (work != inn && path == null) return false;

        npc.OpeningDay = run.World.Day;
        npc.Jitter = Vector2.Zero;
        if (!returningToTown && path != null)
        {
            npc.Path = path;
            npc.Wait = 1.8f;
            npc.WorkRouteChecked = true;
            npc.FaceAlong(TileCentre(path[0]) - npc.Position);
            return true;
        }

        // During town entry nobody is visible yet. A worker who already
        // returned their dish can be found at the tool, past the inner aisle.
        if (returningToTown) npc.Position = TileCentre(work);
        if (!StartStint(npc))
        {
            npc.OpeningDay = -1;
            return false;
        }
        // Skip the entrance animation, without starting another countdown.
        if (returningToTown) npc.StintLength += AisleAllowance;
        return true;
    }
}
