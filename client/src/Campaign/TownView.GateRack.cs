using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The rack belongs to the field. Never move a road, a wall or a
    // canal to make room in the street for a copy of the stall.
    private Vector2? SharedRackFoot(GateSurvey gate)
    {
        if (_rackFeet is not { } at) return null;
        // Houses can occupy open tiles outside the walls. The rack, its
        // counter and the seller's walk to the customer need clear ground
        // on both sides of the cut, including at a side gate.
        var stall = new Rect2(at - new Vector2(17f, 5f), new Vector2(38f, 27f));
        foreach (var building in gate.Buildings)
            if (gate.FieldLot(building).Intersects(stall)) return null;
        ReadOnlySpan<Vector2> feet =
            [new(-15, 0), default, new(15, 0), new(19, 7), new(6, 20), RackStep(at) - at, _salterFeet - at];
        foreach (var offset in feet)
        {
            Vector2 field = at + offset;
            Vector2 town = gate.ToTown(field);
            Vector2 cell = town / TownGround.Tile;
            int x = Mathf.FloorToInt(cell.X), y = Mathf.FloorToInt(cell.Y);
            // A seller can step past the last row to hand over a meal.
            // The shared road continues onto the actual field there.
            if (!gate.Plan.InBounds(x, y))
            {
                if (!gate.ApproachesGate(town) || !Walkable(field) || IsWater(field)) return null;
                continue;
            }
            if (gate.Plan[x, y] is TownTile.Wall or TownTile.Tower or TownTile.Water)
                return null;
        }
        return at;
    }

    // The seller's last position is frozen in the suspended field. The
    // actual order, however, can finish drying during a visit to the inn.
    internal bool StageGateRack(TownSpatialView view, GateSurvey gate, CampaignRun run, int region, Rect2 visible)
    {
        if (gate.RackFoot is not { } at || _rackFeet != at || _region != region || !ReferenceEquals(run, _run)
            || !ReferenceEquals(gate, _spatial?.SurveyedGate) || run.Hero is not { } hero) return false;
        var world = run.World;
        var order = world.FishRackOf(hero.Id);
        int total = order?.Region == region ? order.Value.Units : 0;
        if (!view.ShowGateRack(gate, at, total, order is { } fish && world.Tick >= fish.ReadyTick)) return false;
        var seller = gate.ToTown(_salterFeet);
        if (!visible.HasPoint(seller)) return true;
        var facing = view.FieldDirection(gate.ToTown(_salterFeet + _salterFacing) - seller);
        var (sheet, frame) = RoadFolkFrame(world.RegionData(region).Culture, "merchant",
            facing.Y < -.1f, 0f, region, female: true, moving: false);
        if (sheet != null)
        {
            var tint = FieldClock(world).ActorTint;
            if (world.IsNight) tint = tint.Lerp(new Color("#ffe0b2"), .4f);
            view.AddGateSeller(sheet, frame, seller, PersonSpriteOffset, tint, facing.X < -.1f, PersonScale);
        }
        return true;
    }
}

public partial class TownView
{
    // Walk to the same step as ApproachRack. An order or a collection
    // still needs an explicit interaction after the crossing.
    private GateCrossing? PointedGateRack(Vector2 screen)
    {
        if (!SpatialActive || Inside || Building || _arrivalPending || _streetSurvey is not { RackFoot: { } at } gate
            || GateField is not { } field || !_spatial!.HitsGateRack(gate, screen) || !field.WaitingAtGate(gate)) return null;
        Vector2 step = FieldView.RackStep(at);
        return field.CanStepOnRoad(gate, step) ? new GateCrossing(gate, step) : null;
    }
}

internal sealed partial class TownSpatialView
{
    private GateSurvey? _rackGate;
    private Transform3D _rackPose;
    private Aabb _gateRackBounds;
    private DeliveryPart? _gateFrame, _gateCatch;
    private int _gateSeller;

    internal void HideGateRack()
    {
        if (_rackGate != null) ResetFishRack();
    }

    internal bool ShowGateRack(GateSurvey gate, Vector2 at, int total, bool ready)
    {
        if (RoomView || _gateRim == null || !OnCurrentFork(gate)) return false;
        if (!ReferenceEquals(_rackGate, gate) || !AttachedToField(_fishRack))
        {
            HideGateRack();
            Vector2 foot = gate.ToTown(at);
            var turn = _gateRim.Turn * new Basis(Vector3.Up, Mathf.DegToRad(9f));
            _rackPose = new Transform3D(turn, Spatial(foot, GateRoadHeight(foot)));
            _rackGate = gate;
            _gateRackBounds = _rackPose * new Aabb(-18f, -2f, -4f, 36f, 32f, 12f);
        }
        ShowFishRack(at, ready ? 0 : total, ready ? total : 0, total, _rackPose);
        _gateSeller = -1;
        return true;
    }

    internal void AddGateSeller(Texture2D sheet, Rect2 frame, Vector2 feet, Vector2 offset, Color tint, bool left, float scale)
    {
        int start = StreetSpriteCount;
        AddGateEscort(sheet, frame, feet, offset, tint, left, scale);
        if (StreetSpriteCount > start) _gateSeller = start;
    }

    // Broad rejection for the common road and wall rays. Share the
    // frame's exact triangles across orders. Open air under the line
    // and holes between fish stay transparent to clicks on the road.
    private float? GateRackDepth(Transform3D camera, Vector3 ray, float limit)
    {
        if (_rackGate == null || RoomView || !_gateRackBounds.IntersectsSegment(camera.Origin + ray * CameraNear,
            camera.Origin + ray * limit) || _fishRack is not { } rack || !AttachedToField(rack)) return null;
        _gateFrame ??= PickableCartPart(_fishRackFrame!);
        var hit = WatchLoadDepth(rack, _gateFrame, camera.Origin, ray, -camera.Basis.Z, CameraNear, limit);
        if (_hangingFish is not { Mesh: ArrayMesh catchMesh } line) return hit;
        _gateCatch ??= PickableCartPart(catchMesh);
        return WatchLoadDepth(line, _gateCatch, camera.Origin, ray, -camera.Basis.Z, CameraNear, hit ?? limit) ?? hit;
    }

    internal bool HitsGateRack(GateSurvey gate, Vector2 screen)
    {
        if (!ReferenceEquals(_rackGate, gate) || !OnCurrentFork(gate)) return false;
        var (pixel, camera, ray) = StreetRay(screen);
        var hit = GateRackDepth(camera, ray, CameraFar);
        if ((uint)_gateSeller < (uint)_visibleBillboards)
        {
            var (slot, depth) = PointerInk(camera.Origin, ray, camera.Basis, _gateSeller, _gateSeller + 1);
            if (slot >= 0 && depth > CameraNear && depth < (hit ?? CameraFar)) hit = depth;
        }
        if (hit is not { } nearest) return false;
        float reach = nearest - .025f;
        return !CoversDelivery(camera.Origin, ray, reach) && !StreetMeshInFront(camera, ray, pixel, reach)
            && !GateStandInFront(gate, camera.Origin, camera.Origin + ray * reach)
            && (_gateCart == null || !AttachedToField(_gateCart.Bed) || !_gateCart.Bed.Visible
                || !CartHit(_gateCart, camera.Origin, ray, -camera.Basis.Z, CameraNear, reach).HasValue);
    }
}
