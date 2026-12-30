using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class JourneyVista
{
    private readonly MultiMeshInstance3D _plums = new();
    private ShaderMaterial? _foliage;

    // The same pack also supplies travel landmarks. Older, small-update installations can
    // draw the original geometric trees before they have downloaded the new art.
    private Mesh Orchard(bool dry, bool cold, bool forest, int seed)
    {
        const string shader = "res://scenes/hd2d/journey_leaves.gdshader";
        if (PropMeshes.Journey("pass-pine") is not { } pine || !ResourceLoader.Exists(shader))
        {
            return Copse(cold || forest, dry || (!cold && seed % 3 == 1));
        }

        if (_foliage == null)
        {
            _foliage = new ShaderMaterial { Shader = GD.Load<Shader>(shader) };
            _trees.MaterialOverride = _plums.MaterialOverride = _foliage;
            if (PropMeshes.Journey("sword-grass") is { } iris)
            {
                _view.AddChild(new MultiMeshInstance3D
                {
                    MaterialOverride = _foliage,
                    Multimesh = Grove(iris, [
                        (-30, 105, 1.1f, 1.8f), (-39, 104, 1.4f, .1f), (-73, 110, 1.3f, .25f),
                        (46, 105, 1.2f, 2.6f), (76, 109, 1.05f, 1.35f), (82, 109, .9f, -.4f),
                        (-15, 124, 1.08f, 1.77f), (-11, 136, .63f, 1.47f), (19, 158, .85f, 1.33f),
                        (-42, 169, 1.24f, .31f), (-29, 182, .9f, 3.1f), (-19, 188, .96f, -.98f),
                        (36, 187, .8f, 1f), (15, 217, 1.17f, 2.05f), (-18, 220, .78f, -.62f),
                        (-27, 238, 1.48f, -.1f), (-46, 233, 1.74f, -.4f), (-119, 225, 2.47f, -.08f),
                        (-175, 238, 1.82f, .9f), (-93, 241, 1.67f, .16f), (101, 235, 2.15f, 2f),
                        (49, 237, 1.55f, .34f), (61, 240, 2.08f, -.13f), (88, 241, 1.26f, .4f),
                    ]),
                });
            }
            if (PropMeshes.Journey("way-lantern") is { } post)
            {
                _view.AddChild(new MultiMeshInstance3D
                {
                    MaterialOverride = _foliage,
                    Multimesh = Grove(post, [
                        (-12, 97, .54f, 0), (12, 97, .54f, Mathf.Pi),
                        (-16, 206, .90f, 0), (13, 206, .90f, Mathf.Pi),
                    ]),
                });
            }
        }
        _foliage.SetShaderParameter("climate", cold ? -1f : dry ? 1f : 0f);
        _plums.Visible = !dry;
        if (!dry && _plums.Multimesh == null && PropMeshes.Journey("river-plum") is { } plum)
        {
            // Outside the furrows, the road, and the two silhouettes on the bridge.
            _plums.Multimesh = Grove(plum, [
                (-143, 218, 6.6f, .16f), (106, 237, 5.9f, 2.58f),
            ]);
            _plums.AddChild(new MultiMeshInstance3D
            {
                MaterialOverride = _foliage,
                Multimesh = Grove(PropMeshes.Journey("bank-plum") ?? plum, [
                    (-52, 107, 1.77f, -.34f), (77, 110, 1.46f, 2.19f),
                    (-111, -23, 2.1f, 0f), (107, -37, 2.35f, 2.65f),
                ]),
            });
        }
        return pine;
    }

    private static MultiMesh Grove(Mesh mesh, ReadOnlySpan<(float X, float Z, float Scale, float Yaw)> seats)
    {
        var grove = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = seats.Length,
        };
        for (int i = 0; i < seats.Length; i++)
        {
            var (x, z, scale, yaw) = seats[i];
            Basis basis = new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale);
            grove.SetInstanceTransform(i, new Transform3D(basis, new(x, 0, z)));
        }
        return grove;
    }
}
