using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleRelief
{
    private const float TowerDeck = 21f;
    private const float TowerHinge = 13f;
    private const float BridgeLength = 25f;
    private const float WheelRadius = 5f;

    private Node3D? _equipmentRoot;
    private readonly Dictionary<int, EngineModel> _equipment = [];
    private int _equipmentTick = -1;
    private float _equipmentTime;
    internal bool HasSiegeEquipment => _equipmentRoot is not null;

    private sealed class EngineModel(Node3D root, Node3D intact, Node3D wreck, Node3D hinge, Aabb bounds, Node3D[] wheels, Vector2 position)
    {
        internal readonly Node3D Root = root;
        internal readonly Node3D Intact = intact;
        internal readonly Node3D Wreck = wreck;
        internal readonly Node3D Hinge = hinge;
        internal readonly Aabb Bounds = bounds;
        internal readonly Node3D[] Wheels = wheels;
        internal Vector2 Previous = position;
        internal Vector2 Current = position;
        internal Vector2 Shown = position;
        internal float WheelAngle;
    }

    internal void PresentSiegeEquipment(BattleWorld world)
    {
        if (_equipmentRoot is { } previous)
        {
            RemoveGroundedRoot(previous);
        }
        _equipment.Clear();
        _equipmentRoot = null;
        _equipmentTick = -1;
        _equipmentTime = 0f;
        if (!world.IsSiege || world.Engines.Count == 0)
        {
            return;
        }

        _equipmentRoot = CreateGroundedRoot();
        var kit = new EquipmentKit();
        foreach (SiegeEngine engine in world.Engines)
        {
            var root = new Node3D();
            _equipmentRoot.AddChild(root);
            var intact = new Node3D();
            root.AddChild(intact);
            var wreck = new Node3D { Visible = false };
            root.AddChild(wreck);
            AddModel(wreck, kit.Wreck);
            AddModel(root, kit.Shade, new Vector3(0f, 0.12f, 0f), new Vector3(49f, 1f, 31f));

            var hinge = new Node3D();
            intact.AddChild(hinge);
            Node3D[] wheels = [];
            Aabb bounds;
            switch (engine.Kind)
            {
                case SiegeEngineKind.Tower:
                    AddModel(intact, kit.Tower);
                    hinge.Position = new Vector3(TowerHinge, TowerDeck, 0f);
                    hinge.Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f);
                    AddModel(hinge, kit.Bridge);
                    wheels = AddWheels(intact, kit.Wheel, 10.5f, 11.7f);
                    bounds = new Aabb(new Vector3(-17f, -1f, -15f), new Vector3(34f, 37f, 30f));
                    break;
                case SiegeEngineKind.Ram:
                    AddModel(intact, kit.Ram);
                    AddModel(hinge, kit.Beam, new Vector3(0f, 10f, 0f));
                    wheels = AddWheels(intact, kit.Wheel, 15f, 10.3f);
                    bounds = new Aabb(new Vector3(-26f, -1f, -14f), new Vector3(56f, 31f, 28f));
                    break;
                default:
                    AddModel(hinge, kit.Ladder);
                    bounds = new Aabb(new Vector3(-3f, -1f, -5f), new Vector3(28f, 32f, 10f));
                    break;
            }
            _equipment.Add(engine.Id, new EngineModel(root, intact, wreck, hinge, bounds, wheels, EquipmentPixels(engine.Position)));
        }
        SyncSiegeEquipment(world, 0f);
    }

    internal void SyncSiegeEquipment(BattleWorld world, float fraction)
    {
        if (_equipmentRoot is null)
        {
            return;
        }

        float seconds = (world.Tick + fraction) / SimClock.BattleTicksPerSecond;
        float step = Mathf.Clamp(seconds - _equipmentTime, 0f, 0.20f);
        bool redraw = false;
        foreach (SiegeEngine engine in world.Engines)
        {
            if (!_equipment.TryGetValue(engine.Id, out EngineModel? model))
            {
                continue;
            }

            bool changed = false;
            if (_equipmentTick != world.Tick)
            {
                Vector2 at = EquipmentPixels(engine.Position);
                model.Previous = world.Tick == _equipmentTick + 1 && engine.Stands ? model.Current : at;
                model.Current = at;
            }
            Vector2 point = model.Previous.Lerp(model.Current, fraction);
            float elevation = HeightAt(point);
            Vector3 grounded = RestGroundPosition(point, elevation) + _sceneryLift * elevation;
            if (model.Root.Position != grounded)
            {
                model.Root.Position = grounded;
                changed = true;
            }
            if (model.Intact.Visible != engine.Stands)
            {
                model.Intact.Visible = engine.Stands;
                model.Wreck.Visible = !engine.Stands;
                changed = true;
            }
            bool visible = EquipmentInView(point) || EquipmentInView(model.Shown);
            if (!engine.Stands)
            {
                redraw |= changed && visible;
                continue;
            }

            float travel = point.X - model.Shown.X;
            if (travel != 0f)
            {
                model.WheelAngle = Mathf.PosMod(model.WheelAngle - travel / WheelRadius, Mathf.Tau);
                foreach (Node3D wheel in model.Wheels)
                {
                    wheel.Rotation = new Vector3(0f, 0f, model.WheelAngle);
                }
            }
            model.Shown = point;
            switch (engine.Kind)
            {
                case SiegeEngineKind.Ram:
                    float swing = engine.State == SiegeEngineState.Docked && world.GateStands ? 2f + 5f * Mathf.Cos(seconds * Mathf.Tau) : 0f;
                    Vector3 beam = new(swing, 0f, 0f);
                    changed |= SetPose(model.Hinge, beam, Vector3.Zero, Vector3.One);
                    break;
                case SiegeEngineKind.Tower:
                    float angle = Mathf.Pi * 0.5f;
                    float yaw = 0f;
                    float reach = BridgeLength;
                    Vector3 pivot = new(TowerHinge, TowerDeck, 0f);
                    if (engine.State == SiegeEngineState.Docked)
                    {
                        Vector3 span = WallLip(world, engine, point) - grounded - pivot;
                        Vector3 rotation = EquipmentRotation(span);
                        angle = rotation.Z;
                        yaw = rotation.Y;
                        reach = span.Length();
                    }
                    float tilt = _equipmentTick < 0 ? angle : Mathf.MoveToward(model.Hinge.Rotation.Z, angle, step * 3.6f);
                    changed |= SetPose(model.Hinge, pivot, new Vector3(0f, yaw, tilt), new Vector3(reach / BridgeLength, 1f, 1f));
                    break;
                case SiegeEngineKind.Ladder:
                    Vector3 top = WallLip(world, engine, point) - grounded;
                    changed |= SetPose(model.Hinge, Vector3.Zero, EquipmentRotation(top), new Vector3(top.Length() / 30f, 1f, 1f));
                    break;
            }
            redraw |= changed && visible;
        }
        _equipmentTime = seconds;
        _equipmentTick = world.Tick;
        if (redraw)
        {
            RefreshTerrain();
        }
    }

    private bool EquipmentInView(Vector2 point)
    {
        Vector2 offset = (ProjectGroundFoot(point) - _visibleWorld.GetCenter()).Rotated(-Mathf.DegToRad(_yaw)).Abs();
        Vector2 allowance = _visibleWorld.Size * 0.5f + Vector2.One * 90f;
        return offset.X <= allowance.X && offset.Y <= allowance.Y;
    }

    private static Vector3 EquipmentRotation(Vector3 span) =>
        new(0f, -Mathf.Atan2(span.Z, span.X), Mathf.Atan2(span.Y, new Vector2(span.X, span.Z).Length()));

    private Vector3 WallLip(BattleWorld world, SiegeEngine engine, Vector2 point)
    {
        const int tile = BattleScene.PixelsPerTile;
        int row = engine.Dock.Y.FloorToInt();
        int face = world.WallFaceX(row);
        int depth = world.WallInsideX(row) - face;
        if (face < 0 || depth <= 0)
        {
            Vector2 reach = point + Vector2.Right * 33f;
            float ground = HeightAt(reach);
            return RestGroundPosition(reach, ground) + _sceneryLift * ground + Vector3.Up * TowerDeck;
        }

        Vector2 wallCenter = new((face + depth * 0.5f) * tile, (row + 0.5f) * tile);
        float elevation = HeightAt(wallCenter);
        float wallHeight = SiegeWallHeight(world.Field.Terrain, depth);
        if (depth == 1 && world.Field.Terrain is Terrain.Forest or Terrain.Jungle)
        {
            Vector2 stake = new(wallCenter.X - tile * 0.32f, point.Y);
            return RestGroundPosition(stake, elevation) + _sceneryLift * elevation + Vector3.Up * wallHeight;
        }

        Vector2 walkway = new(face * tile + Mathf.Min(9f, depth * tile * 0.5f), point.Y);
        return RestGroundPosition(walkway, elevation) + _sceneryLift * elevation + SiegeWallRise * (wallHeight + 1.4f);
    }

    internal float? SiegeEquipmentHit(SiegeEngine engine, Vector2 at)
    {
        if (!_visibleWorld.HasArea() || !_equipment.TryGetValue(engine.Id, out EngineModel? model) || !engine.Stands)
        {
            return null;
        }
        Vector2 offset = (at - _visibleWorld.GetCenter()).Rotated(-Mathf.DegToRad(_yaw));
        Vector2 pixel = (offset / _visibleWorld.Size + Vector2.One * 0.5f) * (Vector2)_viewport.Size;
        Vector3 ray = _camera.ProjectRayOrigin(pixel);
        Transform3D inverse = model.Root.GlobalTransform.AffineInverse();
        Vector3 from = inverse * ray;
        Vector3 to = inverse * (ray + _camera.ProjectRayNormal(pixel) * _camera.Far);
        return model.Bounds.IntersectsSegment(from, to) ? ray.DistanceSquaredTo(model.Root.GlobalPosition) : null;
    }

    internal Vector2? SiegeEquipmentEffectAt(SiegeEngine engine, Vector3 offset)
    {
        if (!_visibleWorld.HasArea() || !_equipment.TryGetValue(engine.Id, out EngineModel? model))
        {
            return null;
        }
        if (!EquipmentInView(model.Current))
        {
            return null;
        }
        Vector2 uv = _camera.UnprojectPosition(model.Root.ToGlobal(offset)) / (Vector2)_viewport.Size;
        return _visibleWorld.GetCenter() + ((uv - Vector2.One * 0.5f) * _visibleWorld.Size).Rotated(Mathf.DegToRad(_yaw));
    }

    private static Node3D[] AddWheels(Node3D parent, Mesh mesh, float length, float width)
    {
        var wheels = new Node3D[4];
        for (int i = 0; i < wheels.Length; i++)
        {
            var wheel = new Node3D { Position = new Vector3(i < 2 ? -length : length, WheelRadius, i % 2 == 0 ? -width : width) };
            parent.AddChild(wheel);
            AddModel(wheel, mesh);
            wheels[i] = wheel;
        }
        return wheels;
    }

    private static void AddModel(Node3D root, Mesh mesh, Vector3 at = default, Vector3? scale = null) =>
        root.AddChild(new MeshInstance3D
        {
            Mesh = mesh, Position = at, Scale = scale ?? Vector3.One,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

    private static bool SetPose(Node3D part, Vector3 position, Vector3 rotation, Vector3 scale)
    {
        if (part.Position.IsEqualApprox(position) && part.Rotation.IsEqualApprox(rotation) && part.Scale.IsEqualApprox(scale))
        {
            return false;
        }
        part.Position = position;
        part.Rotation = rotation;
        part.Scale = scale;
        return true;
    }

    private static Vector2 EquipmentPixels(FixVec2 at) => new(
        (float)at.X.ToDouble() * BattleScene.PixelsPerTile, (float)at.Y.ToDouble() * BattleScene.PixelsPerTile);
}
