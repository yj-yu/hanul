using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The mesh and pick volumes use spatial units. Walking uses floor units.
    private const float SillEnd = 2.5f;
    private const float FirstTread = 8.5f;
    private const float TreadDepth = 5f;
    private const int TreadCount = 4;
    private const float CourtLevel = -12f;
    private const float FootOfStairs = FirstTread + TreadCount * TreadDepth;
    private const float LaneHalfWidth = 20f;
    private const float PavingDepth = 10f;
    private const float StreetStart = FootOfStairs + .6f * PavingDepth;
    private const float StreetEnd = StreetStart + 2.4f * PavingDepth;
    private const float LaneShoulder = (StreetEnd - StreetStart) * .5f - 4f;
    private const float LaneEnd = StreetEnd + 3f * PavingDepth;
    private const float CourtFence = StreetStart - 10.5f;
    private float _courtReach = LaneEnd;
    private readonly List<(Aabb Box, bool Exit)> _roomSteps = new();
    internal static float RoomStreetEdge => (FootOfStairs + 6.5f) / DepthScale;
    private const float LandingLevel = -2.3f;
    private static float TreadLevel(int i) => -4.6f - 2f * i;
    internal static float LastRoomStep => (FirstTread + (TreadCount - .5f) * TreadDepth) / DepthScale;

    private float RoomStepHeight(Vector2 feet)
    {
        float z = (feet.Y - _roomBounds.End.Y) * DepthScale;
        if (z < SillEnd) return 0f;
        if (z < FirstTread) return LandingLevel;
        if (z >= FootOfStairs) return CourtLevel;
        int index = Mathf.Min(TreadCount - 1, Mathf.FloorToInt((z - FirstTread) / TreadDepth));
        return TreadLevel(index);
    }

    internal bool OnRoomSteps(Vector2 pointer, out float side)
    {
        bool exit = CastRoomSteps(pointer, out var hit, out float distance)
            && !BehindShutters(pointer, distance);
        side = exit && hit.Z >= StreetStart && hit.Z <= StreetEnd && Mathf.Abs(hit.X) > LaneHalfWidth ? hit.X : 0f;
        return exit;
    }

    // Billboard depths start at the camera, orthographic rays at its near plane.
    internal bool RoomLaneVisible(Vector2 pointer, float depth)
    {
        CastRoomSteps(pointer, out _, out float nearest);
        return depth < nearest + _camera.Near && !BehindShutters(pointer, depth - _camera.Near)
            && !BehindBoard(pointer, depth);
    }

    private bool BehindShutters(Vector2 pointer, float distance)
    {
        // Both the hinged windows and a nearby tree or roof can cover
        // the lane. Do not let the veranda block its own walking plane.
        var (pixel, _, ray) = StreetRay(pointer);
        Vector3 eye = _camera.ProjectRayOrigin(pixel);
        Vector3 end = eye + ray * (distance - .025f);
        return _roomFrontFrame is { Visible: true } frame && RoomWallInFront(eye, end, frame)
            || RoomStreetInFront(eye, end);
    }

    // Cast in the same local coordinates as the veranda batch. The nearest face
    // wins, so an oblique view cannot pick a step or guard through a lamp or wall.
    private bool CastRoomSteps(Vector2 pointer, out Vector3 hit, out float nearest)
    {
        var (pixel, _, direction) = StreetRay(pointer);
        Vector3 entrance = Spatial(new Vector2(_roomBounds.GetCenter().X, _roomBounds.End.Y));
        Vector3 eye = _camera.ProjectRayOrigin(pixel) - entrance;
        bool exit = false;
        nearest = _camera.Far;
        foreach (var (box, path) in _roomSteps)
        {
            float start = 0f, end = nearest;
            for (int axis = 0; axis < 3 && start <= end; axis++)
            {
                float d = direction[axis];
                if (Mathf.Abs(d) < .000001f)
                {
                    if (eye[axis] < box.Position[axis] || eye[axis] > box.End[axis]) end = -1f;
                    continue;
                }
                float a = (box.Position[axis] - eye[axis]) / d;
                float b = (box.End[axis] - eye[axis]) / d;
                start = Mathf.Max(start, Mathf.Min(a, b));
                end = Mathf.Min(end, Mathf.Max(a, b));
            }
            if (start > end) continue;
            nearest = start;
            exit = path;
        }
        hit = eye + direction * nearest;
        return exit;
    }

    // Work in spatial units relative to the existing central doorstep. The street
    // lies 12 units below the floor, and the open side must stay low from all angles.
    private void AddRoomVeranda(Rect2 bounds, TownStyleDef? style)
    {
        Vector2 entrance = new(bounds.GetCenter().X, bounds.End.Y);
        float half = bounds.Size.X / 2f;
        float depth = bounds.Size.Y * DepthScale;
        Color wood = new Color("#975437").Lerp(MaterialColor(style?.Colors.Trim ?? "#99513b"), 0.55f);
        Color roof = new Color("#356366").Lerp(MaterialColor(style?.Colors.Roof ?? "#315475"), 0.6f);
        Color plaster = new Color("#aaa192").Lerp(MaterialColor(style?.Colors.Wall ?? "#baa084"), 0.45f);
        var door = DoorMaterials(_roomDoorShape);
        Color slate = door.Stone;
        Color rim = new("#424055");
        var pieces = new List<(Transform3D Placement, Color Color)>();
        var lanterns = new List<Transform3D>();

        _roomSteps.Clear();
        void Block(float x, float y, float z, float width, float height, float length, Color paint, bool? exit = null)
        {
            var scale = new Vector3(width, height, length);
            var centre = new Vector3(x, y, z);
            pieces.Add((new Transform3D(Basis.Identity.ScaledLocal(scale), centre), paint));
            if (exit.HasValue) _roomSteps.Add((new Aabb(centre - scale * .5f, scale), exit.Value));
        }

        // Stone footing and four broad treads descending from the existing sill.
        Block(0, -8.2f, -depth / 2, half * 2 + 3, 8, depth + 3, slate.Darkened(0.28f));
        // Include the five floor pixels just inside the door in the same depth
        // test. At a low angle the lantern caps can overlap this strip.
        _roomSteps.Add((new Aabb(-TownGround.Tile, -1f, -5f * DepthScale,
            2 * TownGround.Tile, 1f, 5f * DepthScale), true));
        _roomSteps.Add((new Aabb(-15f, -3.1f, 0, 30f, 3.1f, SillEnd), true));
        Block(0, (LandingLevel + CourtLevel) / 2, (SillEnd + FirstTread) / 2, 31.5f, LandingLevel - CourtLevel,
            FirstTread - SillEnd, door.Beam, exit: true);
        // Keep the walking plane and the wood at exactly the same level.
        // The rails stop at the two posts, leaving the entire landing open.
        for (int i = 0; i < 2; ++i)
            Block(0, LandingLevel - .54f, SillEnd + 1.5f + i * 3f, 31.5f, 1.15f, 2.68f,
                door.Leaf.Lerp(wood, .36f + i * .26f));
        FoldDoorLeaves(Block, door, _roomDoorShape, 18.3f, -.85f, 2.85f, 1f, 1f);
        for (int i = 0; i < TreadCount; ++i)
        {
            float span = 33 + i * 2;
            float z = FirstTread + (i + .5f) * TreadDepth;
            float glow = 1f - i / (float)TreadCount;
            DoorTread(Block, i, 0, z, span, TreadDepth, CourtLevel, TreadLevel(i),
                slate.Lerp(door.Pin, .2f * glow), slate.Lightened(.23f).Lerp(door.Pin, .42f * glow));
        }
        Block(0, CourtLevel, FootOfStairs, 40f, .12f, 2.8f, rim.Darkened(.52f));

        // The paving is part of the room stage. Use its exact surface height
        // and span for both arms of the junction, including the mortar joints.
        _roomSteps.Add((new Aabb(-LaneHalfWidth, CourtLevel, FootOfStairs, LaneHalfWidth * 2,
            0f, _courtReach - FootOfStairs), true));
        float left = LaneReach(-1), right = LaneReach(1);
        _roomSteps.Add((new Aabb(-left, CourtLevel, StreetStart, left + right,
            0f, StreetEnd - StreetStart), true));
        Color stone = slate.Lerp(roof, .16f);

        // The inside face of the stonework is the end of the pickable street.
        // Keep the spaces between the rails open to oblique pointer rays.
        void StopLane(int side, float reach)
        {
            const float start = StreetStart - 7f, end = StreetEnd + 3.2f;
            const float length = end - start, centre = (start + end) * .5f;
            float x = side * (reach + 3.5f);
            Color cedar = new Color("#ce6731").Lerp(wood, .24f);
            Block(x, CourtLevel + 1.6f, centre, 6.6f, 3.6f, length, rim, exit: false);
            for (int i = 0; i < 5; i++)
                Block(x, CourtLevel + 4f, start + (i + .5f) * length / 5f,
                    7f, 2.1f, length / 5f - .35f, stone.Lightened(i % 2 * .12f), exit: false);
            Block(x, CourtLevel + 6.7f, centre, 2.4f, 1.8f, length, cedar.Darkened(.22f), exit: false);
            Block(x, CourtLevel + 10.4f, centre, 3.4f, 2.4f, length, cedar, exit: false);
            for (int i = -1; i <= 1; i++)
            {
                float z = centre + i * (length * .5f - 3.5f);
                // Keep the last footfall visible at the shallowest room tilt.
                float cap = i == 0 ? 14f : 12.1f;
                Block(x, CourtLevel + (cap + 4f) * .5f, z, 5f, cap - 5f, 5f, cedar.Darkened(.1f), exit: false);
                Block(x, CourtLevel + cap - 1.5f, z, 5.6f, 1.5f, 5.6f, rim.Darkened(.39f), exit: false);
                Block(x, CourtLevel + cap, z, 6f, 1.6f, 6f, new Color("#efaa5c"), exit: false);
            }

            // A few tufts grow on the unpaved shoulders beyond the rails.
            for (int i = -1; i <= 1; i += 2)
            {
                float turf = side * (reach + 21f - i * 3f);
                float z = centre + i * 15f;
                Block(turf, CourtLevel + .45f, z, 10f, 1.1f, 6f, new Color("#314437"), exit: false);
                Block(turf - 2f, CourtLevel + 2f, z, 2.3f, 4f, 3f, new Color("#618347"), exit: false);
                Block(turf + 1f, CourtLevel + 3f, z - 1f, 2f, 6f, 2.5f, new Color("#93a858"), exit: false);
                Block(turf + 3f, CourtLevel + 1.5f, z + 1f, 2f, 3f, 2.5f, new Color("#6a994e"), exit: false);
            }
        }

        foreach (int side in new[] { -1, 1 })
        {
            float span = half - 16;
            for (float z = FootOfStairs + PavingDepth * .5f; z < StreetStart; z += PavingDepth)
                Block(side * (LaneHalfWidth + 1.5f), CourtLevel + .75f, z, 3f, 1.8f, PavingDepth - .3f,
                    slate.Darkened(.2f), exit: false);
            // The gutter and the kerb turn the same corner as the paving.
            float reach = LaneReach(side);
            float width = reach - LaneHalfWidth;
            if (width > 0f)
            {
                float bank = side * (LaneHalfWidth + width * .5f);
                Block(bank, CourtLevel - .35f, StreetStart - 3.5f, width, 1f, 7f, rim.Darkened(.44f), exit: false);
                Block(bank, CourtLevel + .55f, StreetStart - 1f, width, 1.5f, 2f, stone.Darkened(.4f), exit: false);
                int count = Mathf.CeilToInt(width / (LaneStride * .5f));
                float size = width / count;
                for (int i = 0; i < count; i++)
                {
                    float kerbX = LaneHalfWidth + (i + .5f) * size;
                    Block(side * kerbX, CourtLevel + .55f, StreetEnd + 1.6f, size - .3f, 1.5f, 3.2f,
                        stone.Darkened(.22f + .41f * Mathf.SmoothStep(half * .65f, half + LaneHalfWidth, kerbX)),
                        exit: false);
                }
            }
            if (LaneSteps(side) < LaneLimit) StopLane(side, reach);
            float rail = side * (half / 2 + 26f);
            Block(rail, -8f, CourtFence, half, 8.5f, 6, plaster, exit: false);
            Block(rail, -10.6f, CourtFence, half, 2.8f, 6.8f, stone.Darkened(.37f), exit: false);
            Block(rail, -5f, CourtFence, half, 1.8f, 6.5f, wood.Darkened(.32f), exit: false);
            Block(rail, -3f, CourtFence, half + 2, 2.5f, 9, roof, exit: false);
            Block(rail, -1.5f, CourtFence, half + 1, 1.3f, 4, roof.Lightened(.18f), exit: false);
            for (int i = 0; i <= 4; i++)
            {
                float pier = side * (26 + i * half / 4f);
                Block(pier, -6f, CourtFence, 5, 12.5f, 7, wood, exit: false);
                Block(pier, .4f, CourtFence, 7, 2, 9, roof, exit: false);
            }
            float x = side * (16 + span / 2);
            Block(x, -7.5f, 6.7f, span, 9.3f, 13.5f, wood.Darkened(0.34f), exit: false);
            for (int board = 0; board < 3; ++board)
                Block(x, -1.9f, 2.6f + board * 4.5f, span, 2f, 4.15f, wood.Lightened(0.08f * board), exit: false);
            Block(x, -3.3f, 13.7f, span, 1.5f, 1.2f, wood, exit: false);

            // Bolt the lamp to the porch rather than suspending it over
            // the boards. Keep its cap outside the opening at either yaw.
            float post = side * 33;
            Block(post, -.77f, 10, 8.1f, .36f, 6.8f, door.Iron);
            Block(post, -.1f, 10, 6.3f, 1.2f, 5.8f, slate, exit: false);
            Block(post, 1.6f, 10, 4.2f, 2.4f, 4.2f, door.Beam, exit: false);
            Block(post, 3.3f, 10, 7, 1.5f, 7, rim, exit: false);
            lanterns.Add(new Transform3D(Basis.Identity.ScaledLocal(new Vector3(5, 5, 5)), new Vector3(post, 6.4f, 10)));
            _roomSteps.Add((new Aabb(post - 2.5f, 3.9f, 7.5f, 5, 5, 5), false));
            Block(post, 9.4f, 10, 8, 1.3f, 8, roof, exit: false);
            Block(post, 10.6f, 10, 5, 1.3f, 5, roof.Lightened(0.15f), exit: false);

            // A low rail returns to the outer corner bay. Leave the gaps
            // between the rails pickable, as on the lane boundary below.
            Block(side * 59f, 5.5f, 11.5f, 42f, 1.55f, 2.4f, door.Leaf, exit: false);
            Block(side * 59f, 1.35f, 11.5f, 42f, 1.55f, 1.8f, door.Beam, exit: false);
            for (int n = 0; n < 2; ++n)
            {
                float support = side * (38f + 21f * n);
                Block(support, 3f, 11.5f, 3f, 7.95f, 3f, door.Beam, exit: false);
                Block(support, 7.25f, 11.5f, 4.2f, 1.1f, 4.2f, door.Leaf.Lightened(.13f), exit: false);
            }

            // Outer courtyard walls stand clear of the cutaway walls in every room.
            float edge = side * (half + 30);
            Block(edge, -6f, -depth / 2, 5, 12.2f, depth + 46, plaster);
            Block(edge, 0, -depth / 2, 9, 2.4f, depth + 48, roof);
            Block(edge, 1.9f, -depth / 2, 3.6f, 1.9f, depth + 48, roof.Lightened(0.15f));
            for (int i = 0; i <= 6; ++i)
                Block(edge, -5f, 22 - i * (depth + 44) / 6f, 7, 13f, 4.5f, wood);
        }

        // All opaque masonry, wood and tiles share a single batch across the room.
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One, Material = _streetMaterial },
            InstanceCount = pieces.Count,
        };
        for (int i = 0; i < pieces.Count; ++i)
        {
            batch.SetInstanceTransform(i, pieces[i].Placement);
            batch.SetInstanceColor(i, pieces[i].Color);
        }
        var veranda = new MultiMeshInstance3D
        {
            Name = "Doorstep",
            Position = Spatial(entrance),
            Multimesh = batch,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(veranda);
        var flame = new StandardMaterial3D
        {
            AlbedoColor = new Color("#ffc05a"),
            EmissionEnabled = true,
            Emission = new Color("#ff9634"),
            Roughness = 1f,
        };
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = flame }, lanterns, veranda, castShadows: false);
        AddRoomFixtureLight(entrance, 13f, new Color("#ffbd77"), 42f, 0.68f);
    }
}
