using Godot;

namespace Hanul.Client;

public partial class BattleRelief
{
    internal const float DefaultPitch = 38f;
    internal const float MinPitch = 27f;
    internal const float MaxPitch = 64f;
    internal const float MaxYaw = 45f;
    private static readonly float MeshStretch = 1f / Mathf.Sin(Mathf.DegToRad(DefaultPitch));
    private static readonly float MeshHeightOffset = Mathf.Cos(Mathf.DegToRad(DefaultPitch));

    private float _pitch;
    private float _yaw;
    private float _groundStretch;
    private float _heightOffset;
    private Vector2 _groundRight = Vector2.Right;
    private Vector2 _groundDepth = Vector2.Down;
    private Basis _sceneryProjection = Basis.Identity;
    private Vector3 _sceneryLift;
    private readonly Dictionary<Node3D, GroundedModels> _groundedModels = [];

    private readonly record struct GroundedTransform(Transform3D Rest, float Elevation);
    private sealed class GroundedModels
    {
        internal readonly List<(MultiMesh Batch, GroundedTransform[] Poses)> Batches = [];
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
        _groundStretch = 1f / Mathf.Sin(inclination);
        _heightOffset = Mathf.Cos(inclination);
        _groundRight = Vector2.FromAngle(azimuth);
        _groundDepth = new Vector2(-_groundRight.Y, _groundRight.X);

        // Place models in the rotated, stretched ground plane. Their vertical geometry stays upright.
        // Only the terrain elevation of their footprint receives the compensation for the pitch.
        _sceneryProjection = new Basis(
            new Vector3(_groundRight.X, 0f, _groundDepth.X * _groundStretch),
            Vector3.Up,
            new Vector3(_groundRight.Y / MeshStretch, 0f, _groundDepth.Y * _groundStretch / MeshStretch));
        _sceneryLift = new Vector3(_groundDepth.X, 0f, _groundDepth.Y * MeshStretch) * _heightOffset;

        foreach ((Node3D root, GroundedModels models) in _groundedModels)
        {
            root.Basis = _sceneryProjection;
            foreach ((MultiMesh batch, GroundedTransform[] poses) in models.Batches)
            {
                for (int i = 0; i < poses.Length; i++)
                {
                    if (poses[i].Elevation != 0f)
                    {
                        batch.SetInstanceTransform(i, Lift(poses[i]));
                    }
                }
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
        for (int i = 0; i < poses.Count; i++)
        {
            batch.SetInstanceTransform(i, Lift(poses[i]));
        }
        if (poses.Exists(static pose => pose.Elevation != 0f))
        {
            _groundedModels[root].Batches.Add((batch, poses.ToArray()));
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = batch, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
