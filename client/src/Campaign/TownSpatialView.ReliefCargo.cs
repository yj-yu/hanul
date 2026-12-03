using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Node3D? _reliefCargo;

    internal static Vector2 DefaultReliefForeground => ReliefForegroundAt(DefaultTownYaw);
    internal Vector2 ReliefForeground => ReliefForegroundAt(_baseCameraYaw);

    private static Vector2 ReliefForegroundAt(float yaw)
    {
        float angle = Mathf.DegToRad(yaw);
        return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle) / DepthScale).Normalized();
    }

    internal void ShowReliefCargo(Vector2? site, string? crisis = null)
    {
        if (_reliefCargo is not null)
        {
            _viewport.RemoveChild(_reliefCargo);
            _reliefCargo.QueueFree();
            _reliefCargo = null;
        }
        if (site is not { } centre)
        {
            return;
        }

        var root = new Node3D { Position = Spatial(centre) };
        _viewport.AddChild(root);
        _reliefCargo = root;
        var timber = new List<Transform3D>();
        var canvas = new List<Transform3D>();
        var seams = new List<Transform3D>();
        var boxes = new List<Transform3D>();
        var soft = new List<Transform3D>();
        var pots = new List<Transform3D>();

        // Open frontage and a simple hand-drawn canopy over the goods.
        foreach (int x in new[] { -11, 11 })
        {
            foreach (int z in new[] { -10, 2 })
            {
                Put(timber, x, 5.5f, z, 0.9f, 11f, 0.9f);
                Put(seams, x, 8.5f, z, 1.1f, 0.9f, 1.1f);
            }
        }
        Put(timber, 0, 10.7f, -10f, 24f, 0.85f, 0.9f);
        Put(timber, 0, 10.9f, 2f, 24f, 0.8f, 0.9f);
        Put(canvas, -6f, 12.38f, -4f, 12.55f, 0.47f, 15f, slope: 0.24f);
        Put(canvas, 6f, 12.38f, -4f, 12.55f, 0.47f, 15f, slope: -0.24f);
        for (int i = -2; i <= 2; i++)
        {
            Put(seams, -6f, 12.67f, i * 2.8f - 4f, 12.55f, 0.16f, 0.23f, slope: 0.24f);
            Put(seams, 6f, 12.67f, i * 2.8f - 4f, 12.55f, 0.16f, 0.23f, slope: -0.24f);
        }
        Put(seams, 0f, 13.88f, -4f, 0.53f, 0.38f, 15.2f);

        // A low handcart has a separate axle, narrow wood rails and two dark wheels.
        Put(timber, -7f, 2.7f, 8f, 10f, 0.7f, 5.6f);
        Put(timber, -7f, 3.7f, 5.2f, 10f, 1.35f, 0.65f);
        Put(timber, -7f, 3.7f, 10.8f, 10f, 1.35f, 0.65f);
        Put(timber, -1.3f, 2.42f, 6.4f, 7.2f, 0.55f, 0.66f);
        Put(timber, -1.3f, 2.42f, 9.4f, 7.2f, 0.55f, 0.66f);
        foreach (int z in new[] { 4, 12 })
        {
            Put(timber, -8f, 1.65f, z, 0.55f, 2.7f, 0.55f);
            Put(timber, -8f, 1.65f, z, 2.7f, 0.55f, 0.55f);
        }
        var tyre = new TorusMesh { InnerRadius = 1.62f, OuterRadius = 1.86f, Rings = 14, RingSegments = 6,
            Material = FieldMaterial(new Color("#49362c")) };
        AddFieldInstances(tyre, new[]
        {
            Wheel(4f), Wheel(12f),
        }, root);

        for (int i = 0; i < 4; i++)
        {
            float x = 3.9f + i % 2 * 3.1f;
            float z = 6f + i / 2 * 3.28f;
            if (crisis == "flood")
            {
                Put(boxes, x + i * 0.62f, 0.68f + i / 2 * 0.35f, z, 7.32f - i * 0.5f, 0.93f, 1.3f);
                Put(seams, x + 1.25f, 0.78f + i / 2 * 0.35f, z, 0.26f, 1.25f, 1.55f);
            }
            else if (crisis == "plague")
            {
                Put(pots, x, 0.99f, z, 1.85f, 1.95f, 1.85f);
                Put(boxes, x, 1.99f, z, 1.4f, 0.24f, 1.4f);
            }
            else
            {
                Put(soft, x, 1.22f, z, 2.65f, 2.43f, 2.3f);
                Put(seams, x - 0.16f, 2.34f, z, 0.8f, 0.29f, 0.65f);
            }
        }
        Put(boxes, -7.2f, 3.66f, 8f, 2.8f, 1.65f, 2.5f);

        AddFieldInstances(new BoxMesh { Material = WeatheredTimber() ?? FieldMaterial(new Color("#695040")) }, timber, root);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#9caa91")) }, canvas, root);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#c3af8e")) }, seams, root);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#927052")) }, boxes, root);
        if (soft.Count > 0)
        {
            AddFieldInstances(new SphereMesh { Material = FieldMaterial(new Color("#c9aa75")), RadialSegments = 8, Rings = 5 }, soft, root);
        }
        if (pots.Count > 0)
        {
            AddFieldInstances(new CylinderMesh { Material = FieldMaterial(new Color("#879785")), Height = 1f, TopRadius = 0.36f, RadialSegments = 8 }, pots, root);
        }

        static Transform3D Wheel(float z) => new(new Basis(Vector3.Right, Mathf.Pi / 2f), Spatial(new Vector2(-8f, z), 1.72f));

        static void Put(List<Transform3D> batch, float x, float y, float z, float width, float height, float depth, float slope = 0f)
        {
            var size = new Vector3(width, height, depth * DepthScale);
            batch.Add(new Transform3D(new Basis(Vector3.Back, slope).ScaledLocal(size), Spatial(new Vector2(x, z), y)));
        }
    }
}
