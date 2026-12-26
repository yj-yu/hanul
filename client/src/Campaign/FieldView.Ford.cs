using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private FieldFord? _ford;

    private WayNode? _fordRod;
    private TownSpatialView.FordFlag? _fordFlag;
    private FordWalk? _fordWalk;

    // The crossing is a presentation of an already confirmed harvest. If the
    // traveller leaves, the next layout reads the new bank from the saved stock.
    private sealed class FordWalk(Vector2 start, Vector2 west, Vector2 east, Vector2 finish)
    {
        internal Vector2[] Route { get; } = [start, west, east, finish];
        internal int Next = 1;
        internal Vector2 Feet = start;
        internal float Distance;
        internal bool Carrying => Next < Route.Length;
    }

    private void MoveFordSignal(CampaignWorld world, int gather)
    {
        if (_ford is null || _fordRod is not { Used: true } rod || rod.Def != gather || _fordWalk is not null) return;
        Vector2 next = FordLanding(world, world.Ways[_way]).Feet;
        if (next.X <= rod.Feet.X) return;
        Vector2 centre = _ford.Deck.GetCenter() + Vector2.Down * 10f;
        _fordWalk = new FordWalk(KeeperAt(rod.Feet), centre + Vector2.Left * 61f,
            centre + Vector2.Right * 61f, KeeperAt(next));
    }

    private Vector2 KeeperAt(Vector2 landing) => landing + new Vector2(
        landing.X < _ford!.Deck.GetCenter().X ? -13f : 13f, -6f);

    private void AdvanceFordKeeper(float delta)
    {
        if (_fordWalk is not { Carrying: true } walk || !_run!.Time.Running) return;
        float remaining = UiFx.Still ? float.PositiveInfinity : 59f * delta;
        while (remaining > 0f && walk.Carrying)
        {
            Vector2 destination = walk.Route[walk.Next];
            float step = Mathf.Min(remaining, walk.Feet.DistanceTo(destination));
            walk.Feet = walk.Feet.MoveToward(destination, step);
            walk.Distance += step;
            remaining -= step;
            if (walk.Feet.IsEqualApprox(destination)) walk.Next++;
        }
    }

    private static Vector2 KeeperFacing(FordWalk? walk) =>
        walk is { Carrying: true } ? (walk.Route[walk.Next] - walk.Feet).Normalized() : Vector2.Down;

    private void StageFordKeeper(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_fordRod is not { } rod || _fordFlag is not { } flag) return;
        bool carrying = _fordWalk is { Carrying: true };
        Vector2 feet = _fordWalk?.Feet ?? KeeperAt(rod.Feet);
        flag.Mast.Visible = !rod.Used || carrying;
        if (flag.Mast.Visible)
            view.FlyFordFlag(flag, carrying ? feet : rod.Feet, carrying, _time);
        if (!InView(feet, 52f)) return;
        Vector2 direction = FieldScreenDirection(KeeperFacing(_fordWalk));
        var (sheet, frame) = RoadFolkFrame(world.RegionData(_reverseFord ? _wayTo : _wayFrom).Culture,
            "farmwife", direction.Y < -0.1f, _fordWalk?.Distance ?? 0f, _way, female: true,
            moving: carrying && _run!.Time.Running);
        if (sheet is null) return;
        view.AddContact(feet, field: true, scale: PersonScale);
        view.AddSprite(sheet, frame, feet, PersonSpriteOffset, tint, direction.X < -0.1f, pixelSize: PersonScale);
    }

    private void OrderFlatKeeper(List<(float Y, Action Draw)> order, CampaignWorld world)
    {
        if (SpatialActive || _fordRod is not { } rod) return;
        Vector2 feet = _fordWalk?.Feet ?? KeeperAt(rod.Feet);
        if (!InView(feet, 52f)) return;
        order.Add((FieldDepth(feet), () =>
        {
            Vector2 face = KeeperFacing(_fordWalk);
            bool carrying = _fordWalk is { Carrying: true };
            DrawFolk(world.RegionData(_reverseFord ? _wayTo : _wayFrom).Culture, "farmwife",
                feet - _camera, face.X < -0.1f, face.Y < -0.1f, _fordWalk?.Distance ?? 0f, _way,
                female: true, moving: carrying && _run!.Time.Running);
            if (carrying) DrawFlatFordFlag(feet - _camera - Vector2.Down * 3f);
        }));
    }

    // Small wetland pools can fall entirely inside the upstream channel. Painting
    // their sandy rims over the water would imply an island that cannot be walked on.
    private bool UnderMainChannel(Vector2 centre, Vector2 radii)
    {
        if (_ford is null) return false;
        var main = _ford.Basin;
        Vector2 outside = ((centre - main.Centre).Abs() + radii) / main.Radii;
        return outside.LengthSquared() <= 0.98f;
    }

    private bool ClickFordFlag(Vector2 point)
    {
        if (_fordRod is not { Used: false } rod) return false;
        Vector2 centre = SpatialActive
            ? _spatial!.ProjectHeight(rod.Feet, 24f) : rod.Feet - _camera - new Vector2(0f, 24f);
        if (point.DistanceSquaredTo(centre) > 14f * 14f) return false;
        if (WalkToFieldPoint(rod.Feet + new Vector2(0f, 6f), approach: true)) _pendingNode = rod;
        return true;
    }

    // Reuse one of the existing fishing spots, never a bonus harvest. The quiet
    // bank stays fished out on return, including after reloading the campaign.
    private WaterGatherBank FordLanding(CampaignWorld world, Way way)
    {
        FieldFord ford = _ford!;
        float side = world.BountyCapacity(way) - way.Bounty >= CampaignWorld.SpentStock / 2 ? 1f : -1f;
        float y = ford.LandingY;
        Vector2 edge = new(ford.CentreAt(y) + side * ford.HalfWidthAt(y), y);
        return new WaterGatherBank(edge + Vector2.Right * (side * 13f), edge - Vector2.Right * (side * 11f));
    }
}
