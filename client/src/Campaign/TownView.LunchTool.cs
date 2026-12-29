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

    private abstract record DoorStand(Placed Door, Vector2? Feet, ImageTexture Art)
    {
        public int Slot { get; set; } = -1;
    }

    private sealed record LunchStand(InnBreak Visit, Vector2? Shelf, Vector2? Feet, ImageTexture Art, bool Knotted)
        : DoorStand(Visit.Door, Feet, Art);
    private sealed record WorkLamp(Npc Person, Placed Door, Vector2? Shelf, Vector2? Avoid, Vector2? Feet, ImageTexture Art)
        : DoorStand(Door, Feet, Art);

    private LunchStand? _lunchStand;
    private WorkLamp? _workLamp;

    // Use the exact doorstep the worker crossed. Only a change of guest
    // or the arrival of a bowl rack can move the stand, never a camera turn.
    private LunchStand? PrepareLunchTool(bool throughDoor = false)
    {
        if (Inside != throughDoor || Building || _innBreak is not { } visit || !VisitingInn(visit.Person, visit.Door))
            return _lunchStand = null;

        bool tied = KnownHand(visit.Person) != null;
        if (_lunchStand == null || !ReferenceEquals(_lunchStand.Visit, visit) || _lunchStand.Shelf != ReturnStackFeet
            || _lunchStand.Knotted != tied)
            _lunchStand = new(visit, ReturnStackFeet, FindDoorShoulder(visit.Door, lunch: true),
                WorkGearArt(visit.Person.Trade, left: false, held: false, stand: true, knotted: tied), tied);
        if (!throughDoor) _lunchStand.Slot = -1;
        return _lunchStand;
    }

    // Leave the actual search pennant at the sill when its bearer
    // switches to a tool. A restored shift may already be inside.
    private (Npc Person, Placed Door)? PostedLamp(bool checkDuty = false)
    {
        // The square board and its view through a door share one edition.
        // Indoors it can still show the search mark, but never start a walk.
        if (Building || (Inside && checkDuty) || _run is not { } run) return null;
        if (_searchShift is { Working: true, LampPost: { } door } shift
            && _townDoors.Contains(door) && VisitingWorker(door) == null
            && LanternBearerKey(shift.Person) == shift.Key && RestingAfterWork(shift.Person)
            && run.FinishedSearchHand(_region, shift.Key) && (!checkDuty || WorkStop(shift.Person) == door))
            return (shift.Person, door);
        foreach (var job in _workVisits)
            if (job.BroughtLamp && job.Person.InWorkshop && job.Person.Path == job.Route && job.Day == run.World.Day
                && _townDoors.Contains(job.Door) && VisitingWorker(job.Door) == job.Person
                && run.FinishedSearchHand(_region, LanternBearerKey(job.Person)) && (!checkDuty || CanLendHand(job.Person)))
                return (job.Person, job.Door);
        return null;
    }

    private bool PostedLampAt(Npc person, Placed door) =>
        PostedLamp(checkDuty: true) is { } post && post.Person == person && post.Door == door;

    private WorkLamp? PrepareWorkLamp(bool throughDoor = false)
    {
        if (Inside != throughDoor || PostedLamp() is not { } post) return _workLamp = null;
        var avoid = _lunchStand?.Feet;
        if (_workLamp == null || _workLamp.Person != post.Person || _workLamp.Door != post.Door
            || _workLamp.Shelf != ReturnStackFeet || _workLamp.Avoid != avoid)
            _workLamp = new(post.Person, post.Door, ReturnStackFeet, avoid,
                FindDoorShoulder(post.Door, lunch: true, avoid: avoid), TownSpatialView.PostedLampTexture);
        if (!throughDoor) _workLamp.Slot = -1;
        return _workLamp;
    }

    private void OrderDoorTools(List<(float Y, int Kind, int Index)> order, Rect2 view)
    {
        if (PrepareLunchTool() is { Feet: { } feet } && view.HasPoint(feet))
            order.Add((feet.Y, 13, 0));
        if (PrepareWorkLamp() is { Feet: { } at } && view.HasPoint(at))
            order.Add((at.Y, 13, 1));
    }

    private void PaintDoorTool(Node2D canvas, int index)
    {
        DoorStand? stand = index == 0 ? _lunchStand : _workLamp;
        if (stand is not { Feet: { } feet, Art: var art }) return;
        canvas.DrawRect(new Rect2(feet - new Vector2(6, 1), new Vector2(12, 2)), Shadow);
        canvas.DrawTexture(art, feet - new Vector2(art.GetWidth() / 2, art.GetHeight()));
    }

    private bool WalkToDoorTool(Vector2 screen)
    {
        // Light mode can still display a previous frame after the shift turns.
        if (_workLamp is { Feet: { } at } lamp && DoorstepInk(screen, at, lamp.Art, lamp.Slot)
            && PostedLampAt(lamp.Person, lamp.Door))
        {
            WalkToGuidedDoor(lamp.Door, useFoodStall: false);
            return true;
        }
        if (_lunchStand is not { Feet: { } feet, Visit: var visit } stand
            || !ReferenceEquals(_innBreak, visit) || !VisitingInn(visit.Person, visit.Door)
            || !DoorstepInk(screen, feet, stand.Art, stand.Slot)) return false;
        WalkToGuidedDoor(visit.Door);
        return true;
    }
}
