using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _roomPrints;
    private bool _showingPrints;
    private const float CourtTurn = (StreetStart + StreetEnd) * .5f;
    private const float FirstCourtPrint = FootOfStairs + 6f;
    private const float CourtStride = 11f;
    private static readonly int CourtPrints = Mathf.CeilToInt((CourtTurn - FirstCourtPrint) / CourtStride);

    // Mark only the steps crossed by the chosen segment, even when the
    // aisle meets the entrance at an angle. Anchor the alternation to the
    // stair itself so the remaining feet do not swap sides on each stride.
    internal int StepPrints(Span<(Vector2 At, Vector2 Ahead)> prints, Vector2 from, Vector2 to)
    {
        float run = to.Y - from.Y;
        if (Mathf.IsZeroApprox(run)) return 0;
        Vector2 ahead = run > 0f ? Vector2.Down : Vector2.Up;
        int count = 0;
        for (int i = -1; i < TreadCount && count < prints.Length; ++i)
        {
            float z = i < 0 ? (SillEnd + FirstTread) * .5f : FirstTread + (i + .5f) * TreadDepth;
            float y = _roomBounds.End.Y + z / DepthScale;
            float t = (y - from.Y) / run;
            if (t < 0f || t > 1f || Mathf.Abs(y - from.Y) < 3f) continue;
            float x = Mathf.Lerp(from.X, to.X, t) + (i % 2 == 0 ? 1.5f : -1.5f);
            prints[count++] = (new Vector2(x, y), ahead);
        }
        return count;
    }

    // Continue the indoor prints from the foot of the stairs around the
    // chosen corner. Both runs sit on the same plane used by the pointer.
    internal int CrossingPrints(Span<(Vector2 At, Vector2 Ahead)> prints, int steps, bool toStall = false)
    {
        float side = steps * LaneStride;
        int count = 0;
        Vector2 door = new(_roomBounds.GetCenter().X, _roomBounds.End.Y);
        for (float z = FirstCourtPrint; z < CourtTurn && count < prints.Length; z += CourtStride)
        {
            float x = count % 2 == 0 ? 1.5f : -1.5f;
            prints[count++] = (door + new Vector2(x, z / DepthScale), Vector2.Down);
        }

        if (toStall && _marketPavers.Count > 0)
            return count + PavingPrints(prints[count..], _marketPavers, count);

        float sign = Mathf.Sign(side);
        for (float x = 7f; x < Mathf.Abs(side) && count < prints.Length; x += 10f)
        {
            float z = CourtTurn + (count % 2 == 0 ? 1.5f : -1.5f);
            prints[count++] = (door + new Vector2(x * sign, z / DepthScale), Vector2.Right * sign);
        }
        return count;
    }

    internal static int PavingPrints(Span<(Vector2 At, Vector2 Ahead)> prints,
        List<(Vector2 At, Vector2 Ahead)> paving, int previous = 0)
    {
        int count = 0;
        foreach (var (at, ahead) in paving)
        {
            if (count == prints.Length) break;
            Vector2 foot = ahead.Orthogonal() * ((previous + count) % 2 == 0 ? 1.5f : -1.5f);
            prints[count++] = (at + foot, ahead);
        }
        return count;
    }

    // One instanced draw on the room floor. The two parts of each sole share
    // the furniture's depth buffer, even in a fixed or reduced-motion camera.
    internal void ShowRoomFootsteps(ReadOnlySpan<(Vector2 At, Vector2 Ahead)> prints, Vector2? goal, bool mat)
    {
        const int rim = 8;
        bool visible = !prints.IsEmpty || goal.HasValue;
        if (!visible && !_showingPrints) return;
        _showingPrints = visible;
        if (!AttachedToField(_roomPrints)) _roomPrints = null;
        if (!visible)
        {
            _roomPrints?.Hide();
            return;
        }

        if (_roomPrints == null)
        {
            using var surface = FieldSurface();
            surface.SetColor(new Color("#ffdc89"));
            FieldQuad(surface, new(-1.4f, -2.65f), new(1.4f, -2.65f), new(-1.25f, .25f), new(1.25f, .25f), .29f);
            surface.SetColor(new Color("#dc9443"));
            FieldQuad(surface, new(-1.1f, 1.25f), new(1.1f, 1.25f), new(-1.1f, 2.75f), new(1.1f, 2.75f), .29f);
            var material = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            };
            _roomPrints = new MultiMeshInstance3D
            {
                Multimesh = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = FinishFieldSurface(surface, material),
                    InstanceCount = TownView.RoomPrintLimit + rim,
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _fortifications.AddChild(_roomPrints);
        }

        MultiMesh mesh = _roomPrints.Multimesh;
        mesh.VisibleInstanceCount = prints.Length + (goal.HasValue ? rim : 0);
        for (int i = 0; i < prints.Length; i++)
        {
            var (at, ahead) = prints[i];
            Vector3 forward = Spatial(ahead) / DepthScale;
            float z = (at.Y - _roomBounds.End.Y) * DepthScale;
            // Both halves of the sole must fit between the risers.
            if (z >= SillEnd && z < FootOfStairs) forward *= .74f;
            var pose = new Basis(Spatial(new Vector2(-ahead.Y, ahead.X)), Vector3.Up, -forward);
            mesh.SetInstanceTransform(i, new Transform3D(pose, GroundActorSpatial(at)));
        }
        // Dashes at the destination share the soles' draw and depth buffer.
        // Feet, tables and the visitor all pass in front of the marks.
        if (goal is { } target)
        {
            Vector3 centre = GroundActorSpatial(target);
            for (int i = 0; i < rim; ++i)
            {
                float angle = Mathf.Tau * i / rim;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var tangent = radial.Cross(Vector3.Up);
                var pose = new Basis(radial * .52f, Vector3.Up, tangent * .88f);
                Vector3 offset = radial * (mat ? new Vector3(14f, 1f, 10f) : Vector3.One * 9f);
                mesh.SetInstanceTransform(prints.Length + i, new Transform3D(pose, centre + offset));
            }
        }
        _roomPrints.Show();
    }
}
