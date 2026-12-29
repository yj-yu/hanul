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
        float[] Visible, int Stride, IReadOnlyList<Transform3D>? Pieces, MultiMeshInstance3D Instance)
    {
        public bool ShadowOnly;

        // The gate builder moves entire blocks after creating the instances,
        // before their first frame. Test in field space, keeping the renderer's
        // CustomAabb and instance buffer in the node's original local space.
        private bool _placed;
        public void Place()
        {
            if (_placed) return;
            _placed = true;
            Transform3D frame = Instance.Transform;
            if (frame == Transform3D.Identity) return;
            for (int i = 0; i < Cells.Count; ++i)
            {
                StreetCell cell = Cells[i];
                Aabb bounds = frame * new Aabb(cell.Centre - cell.Extent, cell.Extent * 2f);
                Cells[i] = cell with { Centre = bounds.GetCenter(), Extent = bounds.Size * .5f };
            }
        }
    }

    // Only static outdoor foliage goes through this path. Mountain passes can
    // receive shadows far below the lowest bank used by FrameStreetBatches.
    private bool CullFieldGroves => _fieldRelief is { MountainPass: false } && GameOptions.LowGraphics;

    private void AddGroveInstances(Mesh mesh, IReadOnlyList<Transform3D> instances,
        bool castShadows = true, float wind = 0f)
    {
        if (CullFieldGroves && instances.Count >= 24)
            AddStreetBatch(mesh, instances, castShadows, wind);
        else
            AddFieldInstances(mesh, instances, castShadows: castShadows);
    }

    private void AddStreetBatch(Mesh mesh, IReadOnlyList<Transform3D> instances, bool casts, float wind, bool pickable = false)
    {
        // Crowns carry dozens of triangles per tuft. A single visible tree
        // should not pull in a whole row of neighbours at a low sun angle.
        float width = casts && wind > 0f && !pickable ? 24f : 56f;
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
        var node = new MultiMeshInstance3D
        {
            Multimesh = batch,
            CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(node);
        _streetBatches.Add(new StreetBatch(batch, casts, groups, data, new float[data.Length], stride, pieces, node));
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
            group.Place();
            bool changed = false;
            bool hasBody = false, retained = false;
            foreach (var cell in group.Cells)
            {
                // Extend the entire box along the light toward the lowest
                // bank. Never cut off an offscreen tree's on-screen shadow.
                Vector3 reach = group.Casts ? shadow * Math.Max(0f, cell.Centre.Y + cell.Extent.Y + 32f) : Vector3.Zero;
                Vector3 delta = cell.Centre - pose.Origin;
                // A single point along the sweep must satisfy all four
                // planes. Testing each plane at a different end can retain
                // a whole grove whose shadow passes outside a corner.
                float enter = 0f, exit = 1f;
                bool visible = true;
                foreach (Vector3 n in normals)
                {
                    float start = delta.Dot(n) - cell.Extent.Dot(n.Abs());
                    float step = reach.Dot(n);
                    if (start > 0f)
                    {
                        if (start + step > 0f) { visible = false; break; }
                        enter = Math.Max(enter, -start / step);
                    }
                    else if (start + step > 0f) exit = Math.Min(exit, -start / step);
                    if (enter > exit) { visible = false; break; }
                }
                hasBody |= visible && enter == 0f;
                retained |= visible;
                changed |= cell.Visible != visible;
                cell.Visible = visible;
            }
            // The same cells may still be needed after their last branch
            // leaves the view. Switch passes even if no buffer changed.
            bool shadowOnly = !hasBody;
            if (group.Casts && retained && group.ShadowOnly != shadowOnly)
            {
                group.ShadowOnly = shadowOnly;
                group.Instance.CastShadow = hasBody ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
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
