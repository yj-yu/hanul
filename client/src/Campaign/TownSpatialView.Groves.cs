using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Godot culls a MultiMesh as a unit. One material can cover an entire
    // town. Keep a single draw and pack only the clusters which can cast
    // a shadow or a silhouette into this view.
    private readonly List<StreetBatch> _streetBatches = new();
    private (Transform3D Camera, Vector3 Sun, float Slope)? _streetBatchPose;

    private sealed record StreetCell(Vector3 Centre, Vector3 Extent, int Start, int Count)
    {
        public bool Visible;
    }

    private sealed record StreetBatch(MultiMesh Batch, bool Casts, List<StreetCell> Cells, float[] All,
        float[] Visible, int Stride, IReadOnlyList<Transform3D>? Pieces);

    private void AddStreetBatch(Mesh mesh, IReadOnlyList<Transform3D> instances, bool casts, float wind, bool pickable = false)
    {
        const float width = 56f;
        var cells = new Dictionary<Vector2I, List<Transform3D>>();
        foreach (Transform3D tr in instances)
        {
            var key = new Vector2I(Mathf.FloorToInt(tr.Origin.X / width), Mathf.FloorToInt(tr.Origin.Z / width));
            if (!cells.TryGetValue(key, out var cell)) cells.Add(key, cell = new());
            cell.Add(tr);
        }

        var sorted = new float[instances.Count * 12];
        var groups = new List<StreetCell>(cells.Count);
        Aabb shape = mesh.GetAabb();
        Aabb all = instances[0] * shape;
        int start = 0;
        foreach (var cell in cells.Values)
        {
            Aabb bounds = cell[0] * shape;
            for (int i = 0; i < cell.Count; i++)
            {
                bounds = bounds.Merge(cell[i] * shape);
                WriteFieldTransform(sorted, (start + i) * 12, cell[i]);
            }
            bounds = bounds.Grow(wind + 1f);
            all = all.Merge(bounds);
            groups.Add(new StreetCell(bounds.GetCenter(), bounds.Size * 0.5f, start, cell.Count));
            start += cell.Count;
        }
        CommitStreetBatch(mesh, casts, groups, all, sorted, pickable ? instances : null);
    }

    private void CommitStreetBatch(Mesh mesh, bool casts, List<StreetCell> groups, Aabb bounds,
        float[] data, IReadOnlyList<Transform3D>? pieces, bool custom = false)
    {
        int stride = custom ? FoliageStride : 12;
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh,
            UseCustomData = custom, InstanceCount = data.Length / stride,
            CustomAabb = bounds, VisibleInstanceCount = 0,
        };
        _fortifications.AddChild(new MultiMeshInstance3D
        {
            Multimesh = batch,
            CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _streetBatches.Add(new StreetBatch(batch, casts, groups, data, new float[data.Length], stride, pieces));
        _streetBatchPose = null;
    }

    private void FrameStreetBatches()
    {
        if (_streetBatches.Count == 0 || _visibleGroundPose is not { } pose) return;
        Vector3 sun = _sun.ShadowEnabled ? _sun.Basis.Z : Vector3.Zero;
        float slope = _openingFrustum ? _cameraHalfSlope * FieldView.OpeningPixels.Y / FieldView.Height : _cameraHalfSlope;
        var state = (pose, sun, slope);
        if (_streetBatchPose == state) return;
        _streetBatchPose = state;
        // Street cameras keep vertical FOV. Test the four side planes only
        // and let the renderer handle the near and far clips.
        Vector3 up = pose.Basis.Z * slope;
        Vector3 side = up * ((float)RenderSize.X / RenderSize.Y);
        Span<Vector3> normals = stackalloc Vector3[] {
            side + pose.Basis.X, side - pose.Basis.X, up + pose.Basis.Y, up - pose.Basis.Y,
        };
        Vector3 shadow = sun.Y > 0.001f ? -sun / sun.Y : Vector3.Zero;
        foreach (var group in _streetBatches)
        {
            bool changed = false;
            foreach (var cell in group.Cells)
            {
                // Extend the entire box along the light toward the lowest
                // bank. Never cut off an offscreen tree's on-screen shadow.
                Vector3 reach = group.Casts ? shadow * Math.Max(0f, cell.Centre.Y + cell.Extent.Y + 32f) : Vector3.Zero;
                Vector3 delta = cell.Centre - pose.Origin;
                bool visible = true;
                foreach (Vector3 n in normals)
                {
                    if (delta.Dot(n) + Math.Min(0f, reach.Dot(n)) <= cell.Extent.Dot(n.Abs())) continue;
                    visible = false;
                    break;
                }
                changed |= cell.Visible != visible;
                cell.Visible = visible;
            }
            if (!changed) continue;

            int count = 0;
            foreach (var cell in group.Cells)
            {
                if (!cell.Visible) continue;
                Array.Copy(group.All, cell.Start * group.Stride, group.Visible, count * group.Stride, cell.Count * group.Stride);
                count += cell.Count;
            }
            if (count > 0) group.Batch.Buffer = group.Visible;
            group.Batch.VisibleInstanceCount = count;
        }
    }
}
