using Godot;

namespace Hanul.Client;

public partial class BattleRelief
{
    internal const float DefaultPitch = 38f;
    internal const float MinPitch = 8f;
    internal const float MaxPitch = 80f;
    internal const float MaxYaw = 180f;
    internal static readonly float MeshStretch = 1f / Mathf.Sin(Mathf.DegToRad(DefaultPitch));
    private const float VisibleElevation = 0.93f;
    private const float PerspectiveStartsAt = 36f;
    private const float LowFieldOfView = 28f;

    private float _pitch;
    private float _yaw;
    private float _groundStretch;
    private float _heightOffset;
    private float _heightOnScreen;
    private float _depthScale;
    private Vector2 _projectionCentre;
    private float _perspectiveInverseDistance;
    private float _depthTowardCamera;
    private float _heightTowardCamera;
    internal bool HasPerspective => _perspectiveInverseDistance > 0f;
    internal float OpticalPitch { get; private set; }
    internal float LensHalfFovTangent { get; private set; }
    private Vector2 _groundRight = Vector2.Right;
    private Vector2 _groundDepth = Vector2.Down;
    private Basis _sceneryProjection = Basis.Identity;
    private Vector3 _sceneryLift;
    private readonly Dictionary<Node3D, GroundedModels> _groundedModels = [];

    private readonly record struct GroundedTransform(Transform3D Rest, float Elevation);
    private const int GroundedTransformStride = 12;
    private readonly record struct GroundedBatch(MultiMesh Mesh, GroundedTransform[] LiftedPoses,
        int[]? InstanceIndices, float[]? Buffer);

    private sealed class GroundedModels
    {
        internal readonly List<GroundedBatch> Batches = [];
        internal readonly List<(Node3D Node, GroundedTransform Pose)> Pieces = [];
    }

    internal void SetView(float pitch, float yaw)
    {
        if (_pitch == pitch && _yaw == yaw)
        {
            return;
        }

        bool pitchChanged = _pitch != pitch;
        _pitch = pitch;
        _yaw = yaw;
        // At eye level the optical axis levels off enough to put the geometric horizon inside the view.
        float opticalPitch = pitch - 3f * (1f - Mathf.SmoothStep(MinPitch, 26f, pitch));
        OpticalPitch = Mathf.DegToRad(opticalPitch);
        float inclination = OpticalPitch;
        float blend = 1f - Mathf.SmoothStep(14f, PerspectiveStartsAt, pitch);
        LensHalfFovTangent = Mathf.Tan(Mathf.DegToRad(LowFieldOfView * blend * 0.5f));
        float azimuth = Mathf.DegToRad(yaw);
        _camera.RotationDegrees = new Vector3(-opticalPitch, 0f, 0f);
        _depthScale = Mathf.Lerp(0.47f, 1f, Mathf.SmoothStep(MinPitch, DefaultPitch, pitch));
        _groundStretch = _depthScale / Mathf.Sin(inclination);
        _heightOnScreen = Mathf.Cos(inclination) * VisibleElevation;
        _heightOffset = (Mathf.Cos(inclination) - _heightOnScreen) / _depthScale;
        _depthTowardCamera = Mathf.Cos(inclination) * _groundStretch;
        _heightTowardCamera = Mathf.Sin(inclination) + _depthTowardCamera * _heightOffset;
        _groundRight = Vector2.FromAngle(azimuth);
        _groundDepth = new Vector2(-_groundRight.Y, _groundRight.X);
        if (pitchChanged && _terrain?.Mesh is not null)
        {
            UpdateTerrainBounds();
        }

        // Place models in the rotated, stretched ground plane. Their vertical geometry stays upright.
        // The small elevation compensation is shared by ground, scenery and sprite feet.
        _sceneryProjection = new Basis(
            new Vector3(_groundRight.X, 0f, _groundDepth.X * _groundStretch),
            Vector3.Up,
            new Vector3(_groundRight.Y / MeshStretch, 0f, _groundDepth.Y * _groundStretch / MeshStretch));
        _sceneryLift = new Vector3(_groundDepth.X, 0f, _groundDepth.Y * MeshStretch) * _heightOffset;

        foreach ((Node3D root, GroundedModels models) in _groundedModels)
        {
            root.Basis = _sceneryProjection;
            foreach (GroundedBatch batch in models.Batches)
            {
                UpdateGroundedBatch(batch);
            }
            foreach ((Node3D node, GroundedTransform pose) in models.Pieces)
            {
                node.Transform = Lift(pose);
            }
        }

        if (_terrain?.MaterialOverride is ShaderMaterial material)
        {
            SetTerrainProjection(material);
            if (_lighting is { } lighting)
            {
                SetProjectedSun(material, lighting.Direction);
            }
        }

        if (_hamletShadows?.MaterialOverride is ShaderMaterial shadow)
        {
            SetTerrainProjection(shadow);
        }

        _visibleWorld = default;
        RefreshTerrain();
    }

    private void UpdateTerrainBounds()
    {
        // The vertex shader rotates the surface and stretches depth at shallow angles.
        float reach = _terrainHorizontalReach;
        float depth = (reach + Mathf.Abs(_heightOffset) * ReliefMargin) * _groundStretch;
        _terrain.CustomAabb = new Aabb(new Vector3(-reach, _minGroundHeight - 1f, -depth),
            new Vector3(reach * 2f, _maxGroundHeight - _minGroundHeight + ApronReliefLimit + 2f, depth * 2f));
    }

    private void SetTerrainProjection(ShaderMaterial material)
    {
        material.SetShaderParameter("ground_right", _groundRight);
        material.SetShaderParameter("ground_depth", _groundDepth);
        material.SetShaderParameter("ground_stretch", _groundStretch);
        material.SetShaderParameter("ground_offset", _heightOffset);
    }

    private void SetProjectedSun(ShaderMaterial material, Vector3 light)
    {
        Vector2 horizontal = new(light.X, light.Z);
        Vector3 sun = new(_groundRight.Dot(horizontal), light.Y, _groundDepth.Dot(horizontal));
        _sun.LookAt(-sun);
        material.SetShaderParameter("sun_direction", sun);
    }

    private Vector3 GroundPosition(Vector2 at, float height) =>
        new(_groundRight.Dot(at), height, (_groundDepth.Dot(at) + _heightOffset * height) * _groundStretch);

    private void PlaceTerrainCamera(Vector2 centre, float viewHeight)
    {
        float blend = 1f - Mathf.SmoothStep(14f, PerspectiveStartsAt, _pitch);
        float fov = LowFieldOfView * blend;
        float distance;
        if (fov >= 1f)
        {
            distance = viewHeight * 0.5f / LensHalfFovTangent;
            _perspectiveInverseDistance = 1f / distance;
            float fieldReach = _terrainHorizontalReach * _depthTowardCamera;
            _camera.SetPerspective(fov, Mathf.Max(0.15f, distance * 0.006f), distance + fieldReach + 2f * ReliefMargin);
            SetDistanceFog();
        }
        else
        {
            _perspectiveInverseDistance = 0f;
            _environment.FogEnabled = false;
            float halfDepth = viewHeight * 0.5f / Mathf.Tan(Mathf.DegToRad(_pitch));
            float margin = ReliefMargin / Mathf.Sin(Mathf.DegToRad(_pitch)) + 120f;
            distance = Mathf.Max(180f, halfDepth + margin);
            _camera.SetOrthogonal(viewHeight, 0.15f, distance + halfDepth + margin);
        }
        _camera.Position = GroundPosition(centre, 0f) + _camera.Basis.Z * distance;
    }

    private void SetDistanceFog()
    {
        if (!HasPerspective)
        {
            return;
        }
        float distance = 1f / _perspectiveInverseDistance;
        float blend = 1f - Mathf.SmoothStep(14f, PerspectiveStartsAt, _pitch);
        float density = _lighting?.DistanceAir(_terrainLook).A ?? 0.21f;
        _environment.FogEnabled = true;
        _environment.FogDensity = Mathf.Min(0.66f, density * 2f) * blend;
        _environment.FogDepthBegin = distance * 1.32f;
        _environment.FogDepthEnd = distance * 3.62f;
    }

    internal Vector2 ProjectGroundFoot(Vector2 at) => ProjectGroundFoot(at, HeightAt(at));

    private Vector2 ProjectGroundFoot(Vector2 at, float height)
    {
        Vector2 delta = at - _projectionCentre;
        float depth = _groundDepth.Dot(delta);
        Vector2 offset = delta + _groundDepth * ((_depthScale - 1f) * depth - _heightOnScreen * height);
        return _projectionCentre + offset * LensScale(depth, height);
    }

    internal float PerspectiveScaleAt(Vector2 at) =>
        LensScale(_groundDepth.Dot(at - _projectionCentre), HeightAt(at));

    private float LensScale(float depth, float height)
    {
        float relativeDepth = 1f - (depth * _depthTowardCamera + height * _heightTowardCamera) * _perspectiveInverseDistance;
        return 1f / Mathf.Max(0.006f, relativeDepth);
    }

    internal bool GroundSpriteInView(Vector2 feet, float margin) =>
        ProjectedSpriteInView(ProjectGroundFoot(feet), margin);

    internal bool ProjectedSpriteInView(Vector2 projected, float margin)
    {
        Vector2 at = projected - _projectionCentre;
        Vector2 half = _visibleWorld.Size * 0.5f + Vector2.One * margin;
        return Mathf.Abs(_groundRight.Dot(at)) <= half.X && Mathf.Abs(_groundDepth.Dot(at)) <= half.Y;
    }

    // Centre a ground point vertically, retaining a specified horizontal
    // displacement in the view even when the eye is near the road.
    internal Vector2 FrameGroundPoint(Vector2 at, float offsetX)
    {
        float height = HeightAt(at);
        float depth = _heightOnScreen * height / _depthScale;
        return at - _groundDepth * depth - _groundRight * (offsetX / LensScale(depth, height));
    }

    internal Vector2 ExpandBattleDepth(Vector2 delta) =>
        delta + _groundDepth * (_groundDepth.Dot(delta) * (1f / _depthScale - 1f));

    internal Vector2 PickGround(Vector2 at)
    {
        // Intersect the height field from the near side so the front bank wins over the slope behind it.
        Vector2 top = GroundAtPlane(at, _maxGroundHeight);
        Vector2 bottom = GroundAtPlane(at, _minGroundHeight);
        float rise = _maxGroundHeight - _minGroundHeight;
        if (rise == 0f)
        {
            return top;
        }
        int samples = Mathf.Clamp(Mathf.CeilToInt(top.DistanceTo(bottom) / 3f), 1, 512);
        for (int i = 0; i <= samples; i++)
        {
            float progress = (float)i / samples;
            Vector2 sample = top.Lerp(bottom, progress);
            if (_maxGroundHeight - rise * progress > HeightAt(sample) && i < samples)
            {
                continue;
            }
            float lo = Mathf.Max(0f, (float)(i - 1) / samples);
            float hi = progress;
            for (int j = 0; j < 10; j++)
            {
                float mid = (lo + hi) * 0.5f;
                if (_maxGroundHeight - rise * mid > HeightAt(top.Lerp(bottom, mid)))
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }
            return top.Lerp(bottom, (lo + hi) * 0.5f);
        }
        return bottom;
    }

    internal bool CanPointAtGround(Vector2 at)
    {
        if (!HasPerspective)
        {
            return true;
        }
        float screenY = _groundDepth.Dot(at - _projectionCentre);
        if (_depthScale + screenY * _depthTowardCamera * _perspectiveInverseDistance <= 0.025f)
        {
            return false;
        }
        Vector2 near = GroundAtPlane(at, _maxGroundHeight);
        Vector2 far = GroundAtPlane(at, _minGroundHeight);
        float size = (_groundStride - 1) * BattleScene.PixelsPerTile;
        Vector2 low = near.Min(far);
        Vector2 high = near.Max(far);
        return high.X >= 0f && high.Y >= 0f && low.X <= size && low.Y <= size;
    }

    private Vector2 GroundAtPlane(Vector2 at, float height)
    {
        Vector2 screen = at - _projectionCentre;
        float screenY = _groundDepth.Dot(screen);
        float denominator = Mathf.Max(0.025f, _depthScale + screenY * _depthTowardCamera * _perspectiveInverseDistance);
        float depth = (screenY + height * (_heightOnScreen - screenY * _heightTowardCamera * _perspectiveInverseDistance))
            / denominator;
        float relativeDepth = 1f - (depth * _depthTowardCamera + height * _heightTowardCamera) * _perspectiveInverseDistance;
        return _projectionCentre + _groundRight * (_groundRight.Dot(screen) * relativeDepth) + _groundDepth * depth;
    }

    internal Rect2 PerspectiveGroundBounds()
    {
        Vector2 half = _visibleWorld.Size * 0.5f;
        var bounds = new Rect2(_projectionCentre, Vector2.Zero);
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = _projectionCentre + _groundRight * ((i & 1) == 0 ? -half.X : half.X)
                + _groundDepth * ((i & 2) == 0 ? -half.Y : half.Y);
            bounds = bounds.Expand(GroundAtPlane(corner, _minGroundHeight)).Expand(GroundAtPlane(corner, _maxGroundHeight));
        }
        float size = (_groundStride - 1) * BattleScene.PixelsPerTile;
        return bounds.Intersection(new Rect2(0, 0, size, size));
    }

    private static Vector3 RestGroundPosition(Vector2 at, float height) => new(at.X, height, at.Y * MeshStretch);

    private Transform3D Lift(GroundedTransform pose)
    {
        Transform3D transform = pose.Rest;
        transform.Origin += _sceneryLift * pose.Elevation;
        return transform;
    }

    private Node3D CreateGroundedRoot()
    {
        var root = new Node3D { Basis = _sceneryProjection };
        _viewport.AddChild(root);
        _groundedModels.Add(root, new GroundedModels());
        return root;
    }

    private void RemoveGroundedRoot(Node3D root)
    {
        _groundedModels.Remove(root);
        _viewport.RemoveChild(root);
        root.QueueFree();
    }

    private void AddGroundedBatch(Node3D root, Mesh mesh, List<GroundedTransform> poses)
    {
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = poses.Count,
        };
        int liftedCount = poses.Count(static pose => pose.Elevation != 0f);
        // One buffer upload is cheaper than crossing the managed boundary for every raised prop during a camera orbit.
        float[]? packed = liftedCount >= 24 ? new float[poses.Count * GroundedTransformStride] : null;
        GroundedTransform[] lifted = liftedCount == 0 ? [] : new GroundedTransform[liftedCount];
        int[]? instanceIndices = liftedCount > 0 && liftedCount < poses.Count ? new int[liftedCount] : null;
        int cursor = 0;
        for (int i = 0; i < poses.Count; i++)
        {
            GroundedTransform pose = poses[i];
            if (pose.Elevation != 0f)
            {
                lifted[cursor] = pose;
                if (instanceIndices is not null)
                {
                    instanceIndices[cursor] = i;
                }
                cursor++;
            }

            Transform3D transform = Lift(pose);
            if (packed is null)
            {
                batch.SetInstanceTransform(i, transform);
            }
            else
            {
                StoreGroundedTransform(packed.AsSpan(i * GroundedTransformStride, GroundedTransformStride), transform);
            }
        }
        if (packed is not null)
        {
            batch.Buffer = packed;
        }
        if (liftedCount != 0)
        {
            _groundedModels[root].Batches.Add(new GroundedBatch(batch, lifted, instanceIndices, packed));
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = batch, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void UpdateGroundedBatch(GroundedBatch batch)
    {
        // Zero-height props follow the shared root and require no per-instance update during an orbit.
        for (int i = 0; i < batch.LiftedPoses.Length; i++)
        {
            GroundedTransform pose = batch.LiftedPoses[i];
            int instance = batch.InstanceIndices?[i] ?? i;
            if (batch.Buffer is not { } buffer)
            {
                batch.Mesh.SetInstanceTransform(instance, Lift(pose));
                continue;
            }

            int offset = instance * GroundedTransformStride;
            buffer[offset + 3] = pose.Rest.Origin.X + _sceneryLift.X * pose.Elevation;
            buffer[offset + 11] = pose.Rest.Origin.Z + _sceneryLift.Z * pose.Elevation;
        }
        if (batch.Buffer is { } packed)
        {
            batch.Mesh.Buffer = packed;
        }
    }

    private static void StoreGroundedTransform(Span<float> elements, Transform3D pose)
    {
        // Godot stores three rows of four floats, including each translation component.
        elements[0] = pose.Basis.X.X;
        elements[1] = pose.Basis.Y.X;
        elements[2] = pose.Basis.Z.X;
        elements[3] = pose.Origin.X;
        elements[4] = pose.Basis.X.Y;
        elements[5] = pose.Basis.Y.Y;
        elements[6] = pose.Basis.Z.Y;
        elements[7] = pose.Origin.Y;
        elements[8] = pose.Basis.X.Z;
        elements[9] = pose.Basis.Y.Z;
        elements[10] = pose.Basis.Z.Z;
        elements[11] = pose.Origin.Z;
    }
}
