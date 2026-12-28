using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private SavedBowlBearer RememberBearer(Npc npc, Vector2I home) =>
        new(new BowlHome(home.X, home.Y), npc.Serial, npc.Look,
            npc.Work is { } work ? new BowlHome(work.X, work.Y) : null, Returned: false);

    private Npc? FindBearer(SavedBowlBearer bearer)
    {
        var home = new Vector2I(bearer.Home.X, bearer.Home.Y);
        foreach (var npc in _npcs)
            if (npc.Householder && npc.Serial == bearer.Serial && npc.Home == home && npc.Look == bearer.Look)
                return npc;
        return null;
    }

    private static int LocalCrowd(int tier, int development) => 8 + tier * 7 + Math.Min(development, 6);

    // A worker can finish a shift even in a town with no residential doors.
    private sealed record Household(int Serial, int Look, BowlHome? Home, BowlHome? Work)
    {
        public bool AppearanceOnly { get; init; }
    }

    private SavedBowlRound? ReturningRound() =>
        _run is { BowlRound: { } round } run && round.Region == _region
        && round.Layout == _signature && round.Fits(run.World, run.HeroId) ? round : null;

    private Household?[]? ReturningHouseholds(int crowd, List<Vector2I> homes, int looks)
    {
        var round = ReturningRound();
        var worker = ReturningHouseholdWorker(homes, looks, round);
        var hand = _run?.SearchHousehold(_region);
        if (round == null && worker == null && hand == null)
            return SeatKnownHands(null, crowd, homes, looks);

        var slots = new Household?[crowd];
        if (round != null) SeatBearer(round.First);
        if (round?.Second is { } other) SeatBearer(other);
        // A returning worker can be the very same neighbour we served yesterday.
        if (worker != null && worker.Serial != round?.First.Serial && worker.Serial != round?.Second?.Serial)
            Seat(worker);
        // Only the appearance needs restoring. The usual draws still
        // choose home and work, unless a saved appointment owns the slot.
        if (hand is { } h && h.Look < looks && !slots.Any(p => p?.Serial == h.Serial))
        {
            int slot = h.Serial - ResidentSlots;
            if ((uint)slot >= (uint)crowd || slots[slot] != null)
                slot = Array.FindLastIndex(slots, p => p == null);
            if (slot >= 0) slots[slot] = new(h.Serial, h.Look, null, null) { AppearanceOnly = true };
        }
        return SeatKnownHands(slots, crowd, homes, looks);

        void SeatBearer(SavedBowlBearer bearer)
        {
            var tile = new Vector2I(bearer.Home.X, bearer.Home.Y);
            if ((uint)bearer.Look >= (uint)looks || !PrivateSill(tile, homes)) return;
            Seat(new(bearer.Serial, bearer.Look, bearer.Home, bearer.Work));
        }

        void Seat(Household person)
        {
            // A smaller crowd may need a spare slot. Leave every other
            // remembered neighbour's usual slot clear until they take it.
            int slot = person.Serial - ResidentSlots;
            if ((uint)slot >= (uint)crowd)
            {
                slot = crowd - 1;
                while (slot >= 0 && (slots[slot] != null || round?.First.Serial == ResidentSlots + slot
                    || round?.Second?.Serial == ResidentSlots + slot || worker?.Serial == ResidentSlots + slot)) slot--;
            }
            if (slot >= 0) slots[slot] = person;
        }
    }

    private void RestoreHousehold(Npc npc, Household person)
    {
        if (person.AppearanceOnly) return;
        npc.Home = person.Home is { } home ? new Vector2I(home.X, home.Y) : null;
        npc.Work = null;
        npc.Trade = null;
        if (person.Work is not { } work) return;
        foreach (var (door, venue) in _workplaces)
            if (door.X == work.X && door.Y == work.Y)
            {
                npc.Work = door;
                npc.Trade = venue;
                return;
            }
    }

    private Household? ReturningHouseholdWorker(List<Vector2I> homes, int looks, SavedBowlRound? round)
    {
        if (_run is not { } run) return null;
        Household worker;
        string? returningTo = null;
        if (run.InnLunch is { } lunch)
        {
            var inn = new Vector2I(lunch.Inn.X, lunch.Inn.Y);
            if (lunch.Region != _region || lunch.Layout != _signature || !lunch.Fits(run.World, run.HeroId)
                || !IsLocalStop(inn) || !_townDoors.Exists(p => p.Venue == "tavern" && p.Door == (inn.X, inn.Y)))
                return null;
            worker = new(lunch.Serial, lunch.Look, lunch.Home, lunch.Work);
        }
        else if (run.ShiftWalk is { } walk)
        {
            if (walk.Region != _region || walk.Layout != _signature || !walk.Fits(run.World, run.HeroId)) return null;
            worker = new(walk.Serial, walk.Look, walk.Home, walk.Work);
            if (walk.Returning) returningTo = walk.Venue;
        }
        else return null;

        if ((uint)worker.Look >= (uint)looks || worker.Serial < ResidentSlots
            || worker.Serial >= ResidentSlots + LocalCrowd(3, 6) || worker.Work is not { } job) return null;

        // Ordinary workers draw from all homes, including shared doorsteps.
        // Only a bowl delivery needs a private sill.
        if (worker.Home is { } at ? !homes.Contains(new Vector2I(at.X, at.Y)) : homes.Count != 0) return null;
        string? trade = HouseholdTrade(job);
        if (trade == null || returningTo != null && returningTo != trade
            || !Agrees(round?.First) || !Agrees(round?.Second)) return null;
        return worker;

        bool Agrees(SavedBowlBearer? bearer) => bearer == null || bearer.Serial != worker.Serial
            || bearer.Look == worker.Look && bearer.Home == worker.Home && bearer.Work == worker.Work
                && PrivateSill(new Vector2I(bearer.Home.X, bearer.Home.Y), homes);
    }

    // A coordinate shared by two trades cannot identify the saved job.
    private string? HouseholdTrade(BowlHome job)
    {
        var work = new Vector2I(job.X, job.Y);
        if (!IsLocalStop(work)) return null;
        string? trade = null;
        foreach (var (door, venue) in _workplaces)
        {
            if (door != work) continue;
            if (trade != null && trade != venue) return null;
            trade = venue;
        }
        return trade;
    }

    private Npc? FindLunchGuest(SavedInnLunch lunch) =>
        _run?.InnLunch == lunch ? FindHouseholdWorker() : null;

    private Npc? FindShiftWalker(SavedShiftWalk walk) =>
        _run is { InnLunch: null } run && run.ShiftWalk == walk ? FindHouseholdWorker() : null;

    private Npc? FindHouseholdWorker(List<Vector2I>? homes = null)
    {
        if (_sprites == null) return null;
        var worker = ReturningHouseholdWorker(homes ?? HomeDoors(), _sprites.FolkLooks.Count, ReturningRound());
        if (worker?.Work is not { } job) return null;
        var work = new Vector2I(job.X, job.Y);
        Vector2I? home = worker.Home is { } at ? new Vector2I(at.X, at.Y) : null;
        Npc? match = null;
        foreach (var npc in _npcs)
        {
            if (!npc.Householder || npc.Serial != worker.Serial) continue;
            if (match != null || npc.Id != -1 || npc.Role != NpcRole.Folk || npc.Look != worker.Look
                || npc.Home != home || npc.Work != work || !HasWorkDoor(npc, work)) return null;
            match = npc;
        }
        return match;
    }

    private bool PrivateSill(Vector2I tile, List<Vector2I> homes) =>
        homes.Contains(tile) && !_townDoors.Exists(p => p.Door is { } door && door.X == tile.X && door.Y == tile.Y);

    // Version 44 retained the door only. Prefer a resident already living
    // there. If street spawning shifted the roster, use a spare household
    // slot, never a visitor, and keep the other saved door intact.
    private void SettleLegacyHomes(List<Vector2I> homes)
    {
        if (ReturningRound() != null || _run?.RecentHost(_region) is not { FirstBowl: { } first } visit
            || visit.Layout != _signature) return;
        var worker = FindHouseholdWorker(homes);
        var one = new Vector2I(first.X, first.Y);
        Vector2I? two = visit.SecondBowl is { } second ? new Vector2I(second.X, second.Y) : null;
        Settle(one, two);
        if (two is { } next) Settle(next, one);

        void Settle(Vector2I home, Vector2I? other)
        {
            if (!PrivateSill(home, homes) || LegacyBearer(home) != null) return;
            var reserved = other is { } door ? LegacyBearer(door) : null;
            var spare = _npcs.FindLast(n => n.Householder && n != worker && n != reserved && n.Home != other)
                ?? _npcs.FindLast(n => n.Householder && n != worker && n != reserved);
            if (spare != null) spare.Home = home;
        }
    }

    private Npc? LegacyBearer(Vector2I home) =>
        _townDoors.Exists(p => p.Door is { } door && door.X == home.X && door.Y == home.Y)
            ? null : _npcs.Find(n => n.Householder && n.Home == home);
}
