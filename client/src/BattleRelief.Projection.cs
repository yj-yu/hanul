using Godot;

namespace Hanul.Client;

public partial class BattleRelief
{
    internal const float DefaultPitch = 38f;
    internal const float MinPitch = 14f;
    internal const float MaxPitch = 64f;
    internal const float MaxYaw = 180f;
    private static readonly float MeshStretch = 1f / Mathf.Sin(Mathf.DegToRad(DefaultPitch));
    private const float VisibleElevation = 0.93f;

    private float _pitch;
    private float _yaw;
    private float _groundStretch;
    private float _heightOffset;
    private float _heightOnScreen;
    private float _depthScale;
    private Vector2 _projectionCentre;
    private Vector2 _groundRight = Vector2.Right;
    private Vector2 _groundDepth = Vector2.Down;
    private Basis _sceneryProjection = Basis.Identity;
    private Vector3 _sceneryLift;
    private readonly Dictionary<Node3D, GroundedModels> _groundedModels = [];

    private readonly record struct GroundedTransform(Transform3D Rest, float Elevation);
    private const int GroundedTransformStride = 12;
    private readonly record struct GroundedBatch(MultiMesh Mesh, GroundedTransform[] Poses, float[]? Buffer);

    private sealed class GroundedModels
    {
        internal readonly List<GroundedBatch> Batches = [];
        internal readonly List<(MeshInstance3D Node, GroundedTransform Pose)> Pieces = [];
    }

    internal void SetView(float pitch, float yaw)
    {
        if (_pitch == pitch && _yaw == yaw)
        {
            return;
        }

        _pitch = pitch;
        _yaw = yaw;
        float inclination = Mathf.DegToRad(pitch);
        float azimuth = Mathf.DegToRad(yaw);
        _camera.RotationDegrees = new Vector3(-pitch, 0f, 0f);
        _depthScale = Mathf.Lerp(0.47f, 1f, Mathf.SmoothStep(MinPitch, DefaultPitch, pitch));
        _groundStretch = _depthScale / Mathf.Sin(inclination);
        _heightOnScreen = Mathf.Cos(inclination) * VisibleElevation;
        _heightOffset = (Mathf.Cos(inclination) - _heightOnScreen) / _depthScale;
        _groundRight = Vector2.FromAngle(azimuth);
        _groundDepth = new Vector2(-_groundRight.Y, _groundRight.X);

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
            foreach ((MeshInstance3D node, GroundedTransform pose) in models.Pieces)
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

    internal Vector2 ProjectGroundFoot(Vector2 at) =>
        at + _groundDepth * ((_depthScale - 1f) * _groundDepth.Dot(at - _projectionCentre) - _heightOnScreen * HeightAt(at));

    internal Vector2 ExpandBattleDepth(Vector2 delta) =>
        delta + _groundDepth * (_groundDepth.Dot(delta) * (1f / _depthScale - 1f));

    internal Vector2 PickGround(Vector2 at)
    {
        // Intersect the height field from the near side so a bank or cliff occludes the slope behind it.
        at = _projectionCentre + ExpandBattleDepth(at - _projectionCentre);
        float rise = _heightOnScreen / _depthScale;
        float near = _maxGroundHeight * rise;
        float far = _minGroundHeight * rise;
        if (near == far)
        {
            return at + _groundDepth * near;
        }
        float previous = near;
        for (float offset = near; ; offset = Mathf.Max(far, offset - 4f))
        {
            Vector2 sample = at + _groundDepth * offset;
            if (offset <= rise * HeightAt(sample) || offset == far)
            {
                float lo = offset, hi = previous;
                for (int i = 0; i < 10; i++)
                {
                    float test = (lo + hi) * 0.5f;
                    if (test < rise * HeightAt(at + _groundDepth * test))
                    {
                        lo = test;
                    }
                    else
                    {
                        hi = test;
                    }
                }
                return at + _groundDepth * ((lo + hi) * 0.5f);
            }
            previous = offset;
        }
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
        for (int i = 0; i < poses.Count; i++)
        {
            Transform3D transform = Lift(poses[i]);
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
            _groundedModels[root].Batches.Add(new GroundedBatch(batch, poses.ToArray(), packed));
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = batch, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void UpdateGroundedBatch(GroundedBatch batch)
    {
        for (int i = 0; i < batch.Poses.Length; i++)
        {
            GroundedTransform pose = batch.Poses[i];
            if (pose.Elevation == 0f)
            {
                continue;
            }
            if (batch.Buffer is not { } buffer)
            {
                batch.Mesh.SetInstanceTransform(i, Lift(pose));
                continue;
            }

            int offset = i * GroundedTransformStride;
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
