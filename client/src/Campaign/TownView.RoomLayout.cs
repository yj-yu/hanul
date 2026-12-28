using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A planned doorway owns its furniture and anonymous seats. No live
    // residents, work shifts or table invitations move until entry.
    private sealed class RoomLayout
    {
        public readonly List<Furnishing> Furniture = new();
        public readonly List<Adornment> Adornments = new();
        public readonly List<RoomPatron> Patrons = new();
        public Vector2 Keeper;
        public Vector2? SecondKeeper;
    }

    private RoomLayout PlanRoom(Placed place)
    {
        var layout = new RoomLayout();
        string venue = place.Venue ?? "home";
        Furnish(layout, place, venue);
        Adorn(layout, venue);
        return layout;
    }

    private void UseRoom(RoomLayout layout)
    {
        _furniture.Clear();
        _furniture.AddRange(layout.Furniture);
        _adornments.Clear();
        _adornments.AddRange(layout.Adornments);
        // BeginTableWalk may vacate a seat for a real guest on this visit.
        _patrons.Clear();
        _patrons.AddRange(layout.Patrons);
        _keeper = layout.Keeper;
        _secondKeeper = layout.SecondKeeper;
        _nearKeeperFeet = null;
    }
}
