using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // A room opens out like a section through the town. Its floor is wider
    // than the lot on the map. Open the corresponding gaps between blocks
    // instead of drawing the adjacent houses through the counter.
    // Slots correspond to bits in the roof picker. Close lots keep
    // their full timber frames, distant roofs share the very same batch.
    private const int FullLots = 14, VisibleLots = 30;
    private const int StreetRadius = 20;
    private const int StreetMapSize = StreetRadius * 2 + 1;
    private const int RoomFlank = 3, RoomRear = 5, FarKerb = 1;
    private const float BlockScale = 2f, BlockHeight = 1.65f;
    private const float BlockStride = BlockScale * LaneStride;
    // Only the row that contains the cutaway needs to be expanded around
    // its floor. Across the road the doors can keep the town's true spacing.
    private const float FarPavement = StreetEnd + 1.5f;
    private Vector2 _oppositeStride;

    // Turn the actual depth axis along with the doorway. A west door
    // exposes the long side of a town tile across the screen.
    internal static Vector2 CourtAxes(bool sideDoor) =>
        sideDoor ? new Vector2(DepthScale, 1f) : new Vector2(1f, DepthScale);
    private Vector2 AcrossCourt(Vector2 cell) =>
        new(cell.X * _oppositeStride.X, FarPavement + (cell.Y - FarKerb - .5f) * _oppositeStride.Y);
    private ImageTexture? _roomGroundMap;
    private StandardMaterial3D? _roomStreetMaterial;
    private readonly List<StreetLot> _roomLots = new();
    private readonly record struct StreetLot(int Id, Rect2 Ground, Vector2 Facing, StructureShape Shape,
        float Distance, bool Opposite, Rect2I Cells);

    private static Vector2I StreetFacing(Facing facing) => facing switch
    {
        Facing.North => Vector2I.Up,
        Facing.East => Vector2I.Right,
        Facing.West => Vector2I.Left,
        _ => Vector2I.Down
    };

    internal void SurveyRoomStreet(TownPlan? plan, TownLot? host, IReadOnlyList<StructureDef> defs,
        Rect2 bounds, IEnumerable<(Vector2 Feet, bool Bush)> plantings)
    {
        _roomLots.Clear();
        _courtReach = LaneEnd;
        _roomDoorShape = host == null || plan == null ? StructureShape.House : defs[host.Structure].Shape;
        if (plan == null || host == null)
        {
            _roomGroundMap = null;
            return;
        }
        var def = defs[host.Structure];
        var (width, height) = TownPlan.Footprint(def.Width, def.Depth, host.Facing);
        var (x, y) = TownPlan.DoorTile(host.X, host.Y, width, height, host.Facing);
        var origin = new Vector2I(x, y);
        Vector2I forward = StreetFacing(host.Facing);
        _oppositeStride = CourtAxes(forward.X != 0) * (TownGround.Tile * SquareScale);
        Vector2I right = new(forward.Y, -forward.X);
        Vector2I Local(Vector2I v) => new(right.X * v.X + right.Y * v.Y, forward.X * v.X + forward.Y * v.Y);
        Rect2I Footprint(TownLot lot, int w, int h)
        {
            Vector2I first = new(lot.X - x, lot.Y - y);
            Vector2I a = Local(first), b = Local(first + new Vector2I(w - 1, h - 1));
            return new(a.Min(b), (b - a).Abs() + Vector2I.One);
        }
        Rect2I room = Footprint(host, width, height);
        int back = RoomRear + room.Position.Y;
        int left = RoomFlank + room.Position.X;
        int rightGap = RoomFlank - (room.End.X - 1);
        float halfWidth = bounds.Size.X * .5f;
        float depth = bounds.Size.Y * DepthScale;
        Rect2 yard = new(-halfWidth - 45f, -depth - 23f, bounds.Size.X + 90f, depth + LaneEnd);
        var map = new byte[StreetMapSize * StreetMapSize * 4];
        static int Offset(int u, int v) => ((v + StreetRadius) * StreetMapSize + u + StreetRadius) * 4;

        // Keep the front row in exactly the frame used by the lane walkers.
        // The crossing, its kerbs and the playable landing have priority.
        for (int v = -StreetRadius; v <= StreetRadius; v++)
        for (int u = -StreetRadius; u <= StreetRadius; u++)
        {
            int across = u, along = v;
            if (v > 0) along = Math.Max(1, v - FarKerb);
            else if (v < -RoomRear) along += back;
            else if (v < 0)
            {
                if (Math.Abs(u) <= RoomFlank) continue;
                across += u < 0 ? left : -rightGap;
                along = Math.Max(v, room.Position.Y);
            }
            Vector2I at = origin + right * across + forward * along;
            if (!plan.InBounds(at.X, at.Y)) continue;
            TownTile tile = plan[at.X, at.Y];
            // Extend only roads that cross the extra strip in front of a
            // house. A road running along the far kerb stays one tile wide.
            var near = at - forward;
            if (v > 0 && v <= FarKerb && (!plan.InBounds(near.X, near.Y)
                || !TownPlan.IsStreet(plan[near.X, near.Y]))) continue;
            if (TownPlan.IsStreet(tile)) map[Offset(u, v)] = 255;
            else if (tile == TownTile.Water) map[Offset(u, v) + 1] = 255;
        }

        void Stage(int id, StructureShape shape, Vector2 facing, Rect2 ground, bool opposite, Rect2I cells = default)
        {
            // A short alley stops at the actual frontage rather than
            // discarding the house standing at the end of the approach.
            if (opposite && ground.Position.X < LaneHalfWidth && ground.End.X > -LaneHalfWidth)
                _courtReach = Mathf.Min(_courtReach, ground.Position.Y - .25f);
            float dx = Math.Max(0, Math.Max(ground.Position.X, -ground.End.X) - halfWidth);
            float dz = Math.Max(0, Math.Max(ground.Position.Y - StreetEnd, -ground.End.Y - depth));
            float distance = dx * dx + dz * dz;
            if (distance < 480f * 480f)
                _roomLots.Add(new(id, ground, facing, shape, distance, opposite, cells));
        }
        foreach (TownLot lot in plan.Lots)
        {
            if (lot.Id == host.Id) continue;
            StructureDef other = defs[lot.Structure];
            var (w, h) = TownPlan.Footprint(other.Width, other.Depth, lot.Facing);
            var cells = Footprint(lot, w, h);
            // Shift each lot as a unit. A long roof spanning two rows
            // must not split in half or be stretched across the court.
            bool opposite = cells.Position.Y > 0;
            if (opposite) cells.Position += Vector2I.Down * FarKerb;
            else if (cells.End.Y <= room.Position.Y) cells.Position += Vector2I.Up * back;
            else if (cells.End.X <= room.Position.X) cells.Position += Vector2I.Left * left;
            else if (cells.Position.X >= room.End.X) cells.Position += Vector2I.Right * rightGap;
            else continue;
            int channel = other.Shape switch
            {
                StructureShape.Pond => 1,
                StructureShape.Tree or StructureShape.Field or StructureShape.Garden => 2,
                _ => 3,
            };
            for (int j = Math.Max(-StreetRadius, cells.Position.Y); j < Math.Min(StreetRadius + 1, cells.End.Y); j++)
            for (int i = Math.Max(-StreetRadius, cells.Position.X); i < Math.Min(StreetRadius + 1, cells.End.X); i++)
            {
                int offset = Offset(i, j);
                map[offset] = map[offset + 1] = 0;
                if (channel == 3) map[offset + 2] = 0;
                else map[offset + channel] = 255;
            }
            if (other.Shape is StructureShape.Yard or StructureShape.Statue or StructureShape.Dock) continue;
            var first = (Vector2)cells.Position - Vector2.One * .5f;
            Rect2 ground = opposite
                ? new Rect2(AcrossCourt(first), (Vector2)cells.Size * _oppositeStride).Grow(-1.2f * SquareScale)
                : new Rect2(first * BlockStride + Vector2.Down * CourtTurn, (Vector2)cells.Size * BlockStride).Grow(-4);
            if (!opposite && ground.End.Y > FarPavement)
            {
                // Keep a long side building on this side of the cross street.
                ground.Size = new Vector2(ground.Size.X, FarPavement - ground.Position.Y);
            }
            Stage(lot.Id, other.Shape, Local(StreetFacing(lot.Facing)), ground, opposite, cells);
        }
        // An older plan may still list a tree on a subsequently built lot.
        bool Occupied(Rect2 patch, bool includeTrees = true)
        {
            foreach (var lot in _roomLots)
                if ((includeTrees || lot.Shape != StructureShape.Tree) && lot.Ground.Intersects(patch)) return true;
            return false;
        }
        for (int i = _roomLots.Count - 1; i >= 0; --i)
            if (_roomLots[i].Shape == StructureShape.Tree && Occupied(_roomLots[i].Ground, false)) _roomLots.RemoveAt(i);
        // A town's planted street trees are independent of the lots. Keep
        // their actual offsets rather than rolling new ones when walking in.
        foreach (var (feet, bush) in plantings)
        {
            Vector2 from = feet / TownGround.Tile - (Vector2)origin - Vector2.One * .5f;
            Vector2 cell = new(from.Dot(right), from.Dot(forward));
            bool opposite = cell.Y >= .5f;
            if (opposite) cell.Y += FarKerb;
            else if (cell.Y < room.Position.Y - .5f) cell.Y -= back;
            else if (cell.X < room.Position.X - .5f) cell.X -= left;
            else if (cell.X >= room.End.X - .5f) cell.X += rightGap;
            else continue;
            Vector2 spot = opposite ? AcrossCourt(cell) : cell * BlockStride + Vector2.Down * CourtTurn;
            float radius = opposite ? bush ? 5.5f : 10.5f : bush ? 9f : 23f;
            var patch = new Rect2(spot - Vector2.One * radius, Vector2.One * radius * 2);
            if (patch.Intersects(yard) || !opposite && patch.End.Y > FarPavement || Occupied(patch)) continue;
            int seed = -(int)(feet.Y * plan.Width + feet.X);
            Stage(seed, bush ? StructureShape.Garden : StructureShape.Tree, Vector2.Down, patch, opposite);
        }
        _roomLots.Sort(static (a, b) => a.Distance != b.Distance
            ? a.Distance.CompareTo(b.Distance) : a.Id.CompareTo(b.Id));
        // Mark the lot under an actual roof only. Never leave flat dark
        // foundations in place of houses omitted by the distance budget.
        for (int i = 0; i < Math.Min(VisibleLots, _roomLots.Count); ++i)
        {
            var lot = _roomLots[i];
            if (!RoomHouse(lot)) continue;
            var cells = lot.Cells;
            for (int v = Math.Max(-StreetRadius, cells.Position.Y); v < Math.Min(StreetRadius + 1, cells.End.Y); ++v)
            for (int u = Math.Max(-StreetRadius, cells.Position.X); u < Math.Min(StreetRadius + 1, cells.End.X); ++u)
                map[Offset(u, v) + 3] = 255;
        }
        using var survey = Image.CreateFromData(StreetMapSize, StreetMapSize, false, Image.Format.Rgba8, map);
        if (_roomGroundMap == null) _roomGroundMap = ImageTexture.CreateFromImage(survey);
        else _roomGroundMap.Update(survey);
    }

    private void AddRoomStreet(Rect2 bounds, TownStyleDef? style)
    {
        ResetRoomPicking();
        if (_roomLots.Count == 0) return;
        using var batch = FieldSurface();
        using var front = FieldSurface();
        int count = 0;
        bool opposite = false;
        foreach (var lot in _roomLots)
        {
            var target = lot.Opposite ? front : batch;
            float scale = lot.Opposite ? SquareScale : BlockScale;
            Rect2 block = new(lot.Ground.Position / scale, lot.Ground.Size / scale);
            opposite |= lot.Opposite;
            if (lot.Shape is StructureShape.Garden or StructureShape.Field or StructureShape.Pond or StructureShape.Tree)
                AddRoomOrchard(target, block, lot.Shape, style, lot.Id, lot.Opposite);
            else
                AddRoomNeighbour(target, block, lot.Shape, lot.Facing, style, lot.Id, lot.Opposite, count >= FullLots);
            if (++count == VisibleLots) break;
        }
        // Merge on construction. The street and its picking triangles still
        // share one depth buffer, one transform and one instanced draw.
        Vector3 blockScale = new(BlockScale, BlockHeight, BlockScale);
        if (opposite)
        {
            using var mesh = front.Commit();
            if (mesh.GetSurfaceCount() > 0)
                batch.AppendFrom(mesh, 0, new Transform3D(Basis.FromScale(Vector3.One * SquareScale / blockScale), Vector3.Zero));
        }
        batch.GenerateNormals();
        // Match the veranda's instanced, vertex-coloured program, including the
        // instance colour stream. The whole neighbourhood is already one mesh.
        _roomStreetMaterial ??= (StandardMaterial3D)_streetMaterial.Duplicate();
        var neighbours = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = FinishFieldSurface(batch, _roomStreetMaterial),
            InstanceCount = 1,
        };
        neighbours.SetInstanceTransform(0, Transform3D.Identity);
        neighbours.SetInstanceColor(0, Colors.White);
        _roomStreet = new MultiMeshInstance3D
        {
            Name = "RoomStreet",
            Scale = blockScale,
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y), CourtLevel),
            Multimesh = neighbours,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(_roomStreet);
        _roomStreetCount = count;
    }

    private void GradeRoomStreet(float hour, float day, Color outside)
    {
        if (_roomStreetMaterial is not { } street) return;
        // The room sun already turns amber before the ambient light changes.
        // Leave some sky blue in the glaze instead of warming the tiles twice.
        float dawn = Mathf.Max(0f, day - RoomDaylight(hour));
        Color gain = new Color(1.90f, 1.62f, 1.48f).Lerp(new Color(.96f, 1.00f, 1.09f), day);
        street.AlbedoColor = new Color(
            outside.R * (gain.R - .20f * dawn),
            outside.G * (gain.G + .12f * dawn),
            outside.B * (gain.B + .46f * dawn));
    }
}
