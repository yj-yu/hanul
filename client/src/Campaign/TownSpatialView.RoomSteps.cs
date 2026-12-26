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
        {
            foreach (var (at, ahead) in _marketPavers)
            {
                if (count == prints.Length) break;
                Vector2 foot = ahead.Orthogonal() * (count % 2 == 0 ? 1.5f : -1.5f);
                prints[count++] = (at + foot, ahead);
            }
            return count;
        }

        float sign = Mathf.Sign(side);
        for (float x = 7f; x < Mathf.Abs(side) && count < prints.Length; x += 10f)
        {
            float z = CourtTurn + (count % 2 == 0 ? 1.5f : -1.5f);
            prints[count++] = (door + new Vector2(x * sign, z / DepthScale), Vector2.Right * sign);
        }
        return count;
    }

    // One instanced draw on the room floor. The two parts of each sole share
    // the furniture's depth buffer, even in a fixed or reduced-motion camera.
    internal void ShowRoomFootsteps(ReadOnlySpan<(Vector2 At, Vector2 Ahead)> prints)
    {
        if (prints.IsEmpty && !_showingPrints) return;
        _showingPrints = !prints.IsEmpty;
        if (!AttachedToField(_roomPrints)) _roomPrints = null;
        if (prints.IsEmpty)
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
                    InstanceCount = TownView.RoomPrintLimit,
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _fortifications.AddChild(_roomPrints);
        }

        MultiMesh mesh = _roomPrints.Multimesh;
        mesh.VisibleInstanceCount = prints.Length;
        for (int i = 0; i < prints.Length; i++)
        {
            var (at, ahead) = prints[i];
            var pose = new Basis(Spatial(new Vector2(-ahead.Y, ahead.X)), Vector3.Up, -Spatial(ahead) / DepthScale);
            mesh.SetInstanceTransform(i, new Transform3D(pose, GroundActorSpatial(at)));
        }
        _roomPrints.Show();
    }
}
