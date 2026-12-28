using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Rest the bare tool on a single lacquered foot with a turquoise runner.
    // The top and the stand share a depth, shadow and transparent pixel mask.
    private static string[] OnLunchStand(string[] tool) =>
    [
        .. tool.Select(row => $"..{row}.."),
        ".kkkkkkkkkkkk.",
        "kyyycccccyyook",
        "kohkssysskhhbk",
        ".kkkcsssckkkk.",
        "....khbnbk....",
        "..kkohhhhbkk..",
        "..kkkkkkkkkk..",
    ];

    private sealed record LunchStand(InnBreak Visit, Vector2? Shelf, Vector2? Feet, ImageTexture Art, bool Knotted)
    {
        public int Slot { get; set; } = -1;
    }

    private LunchStand? _lunchStand;

    // Use the exact doorstep the worker crossed. Only a change of guest
    // or the arrival of a bowl rack can move the stand, never a camera turn.
    private LunchStand? PrepareLunchTool()
    {
        if (Inside || Building || _innBreak is not { } visit || !VisitingInn(visit.Person, visit.Door))
            return _lunchStand = null;

        bool tied = KnownHand(visit.Person) != null;
        if (_lunchStand == null || !ReferenceEquals(_lunchStand.Visit, visit) || _lunchStand.Shelf != ReturnStackFeet
            || _lunchStand.Knotted != tied)
            _lunchStand = new(visit, ReturnStackFeet, FindDoorShoulder(visit.Door, lunch: true),
                WorkGearArt(visit.Person.Trade, left: false, held: false, stand: true, knotted: tied), tied);
        _lunchStand.Slot = -1;
        return _lunchStand;
    }

    private void OrderLunchTool(List<(float Y, int Kind, int Index)> order, Rect2 view)
    {
        if (PrepareLunchTool() is { Feet: { } feet } && view.HasPoint(feet))
            order.Add((feet.Y, 13, 0));
    }

    private void PaintLunchTool(Node2D canvas)
    {
        if (_lunchStand is not { Feet: { } feet, Art: var art }) return;
        canvas.DrawRect(new Rect2(feet - new Vector2(6, 1), new Vector2(12, 2)), Shadow);
        canvas.DrawTexture(art, feet - new Vector2(art.GetWidth() / 2, art.GetHeight()));
    }

    private bool WalkToLunchTool(Vector2 screen)
    {
        // Light mode can still display a previous frame after the shift turns.
        if (_lunchStand is not { Feet: { } feet, Visit: var visit } stand
            || !ReferenceEquals(_innBreak, visit) || !VisitingInn(visit.Person, visit.Door)
            || !DoorstepInk(screen, feet, stand.Art, stand.Slot)) return false;
        WalkToGuidedDoor(visit.Door);
        return true;
    }
}
