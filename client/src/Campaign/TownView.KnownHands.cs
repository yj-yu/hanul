using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Enter and a layout rebuild both replace the street grid. A new meal
    // can also appear while we stay inside, without rebuilding the street.
    private bool[]? _breakGrid;
    private (SavedSharedBreak? Meal, string? Trade)[]? _breakDoors;

    private string? BreakTrade(CampaignRun run, SavedSharedBreak meal, int index, int looks, List<Vector2I>? homes = null)
    {
        if (meal.Region != _region || meal.Layout != _signature || meal.Hero != run.HeroId
            || meal.Tick > run.World.Tick || run.World.Day - meal.Tick / CampaignWorld.TicksPerDay > 1
            || meal.Serial < ResidentSlots || meal.Serial >= ResidentSlots + LocalCrowd(3, 6)
            || (uint)meal.Look >= (uint)looks) return null;

        if (_breakGrid != _blocked)
        {
            _breakGrid = _blocked;
            _breakDoors = null;
        }
        _breakDoors ??= new (SavedSharedBreak?, string?)[SavedSharedBreak.Limit];
        ref var doors = ref _breakDoors[index];
        // Cache rejected doors too. Drawing a name should never rebuild the
        // town plan or scan the housing lots again for the same encounter.
        if (doors.Meal != meal)
            doors = (meal, CheckBreakDoors(run, meal, homes));
        return doors.Trade;
    }

    private string? CheckBreakDoors(CampaignRun run, SavedSharedBreak meal, List<Vector2I>? homes)
    {
        if (!meal.Fits(run.World, run.HeroId) || !IsLocalStop(new Vector2I(meal.Inn.X, meal.Inn.Y))
            || !_townDoors.Exists(p => p.Venue == "tavern" && p.Door == (meal.Inn.X, meal.Inn.Y)))
            return null;
        homes ??= HomeDoors();
        if (meal.Home is { } home ? !homes.Contains(new Vector2I(home.X, home.Y)) : homes.Count != 0)
            return null;
        // A replacement business can keep the same lot and doorstep.
        // Innkeepers take their own break away from the inn.
        return HouseholdTrade(meal.Work) is { } trade && trade == meal.Trade && trade != "tavern" ? trade : null;
    }

    private Household?[]? SeatKnownHands(Household?[]? slots, int crowd, List<Vector2I> homes, int looks)
    {
        _breakGrid = null;
        _breakDoors = null;
        if (_run is not { } run || run.SharedBreaks is not { Count: > 0 and <= SavedSharedBreak.Limit } meals)
            return slots;

        // The active appointments already own their slots. Fill the usual
        // places first, then give displaced neighbours any remaining room.
        for (int pass = 0; pass < 2; ++pass)
        for (int i = meals.Count - 1; i >= 0; --i)
        {
            var meal = meals[i];
            if (BreakTrade(run, meal, i, looks, homes) == null) continue;
            slots ??= new Household?[crowd];
            if (Seated(slots, meal.Serial)) continue;
            int slot = meal.Serial - ResidentSlots;
            if (slot >= crowd || slots[slot] != null)
            {
                if (pass == 0) continue;
                slot = Array.FindLastIndex(slots, static p => p == null);
                if (slot < 0) break;
            }
            slots[slot] = new(meal.Serial, meal.Look, meal.Home, meal.Work);
        }
        return slots;

        static bool Seated(Household?[] seats, int serial)
        {
            foreach (var seat in seats)
                if (seat?.Serial == serial) return true;
            return false;
        }
    }

    private SavedSharedBreak? KnownHand(Npc person)
    {
        if (person is not { Id: -1, Householder: true, Role: NpcRole.Folk, Work: { } work, Trade: { } trade }
            || _run is not { } run || _sprites == null
            || run.SharedBreaks is not { Count: > 0 and <= SavedSharedBreak.Limit } meals) return null;
        for (int i = meals.Count - 1; i >= 0; --i)
        {
            var meal = meals[i];
            if (meal.Serial != person.Serial || meal.Region != _region || meal.Layout != _signature) continue;
            Vector2I? home = meal.Home is { } at ? new Vector2I(at.X, at.Y) : null;
            return person.Look == meal.Look && person.Home == home && work == new Vector2I(meal.Work.X, meal.Work.Y)
                && BreakTrade(run, meal, i, _sprites.FolkLooks.Count) == trade && _npcs.Contains(person)
                ? meal : null;
        }
        return null;
    }
}
