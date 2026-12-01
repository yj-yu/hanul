using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Node3D? _cityWorkYard;

    internal void ShowCityWorkYard(Vector2? site, bool stocked = false)
    {
        if (_cityWorkYard is not null)
        {
            _viewport.RemoveChild(_cityWorkYard);
            _cityWorkYard.QueueFree();
            _cityWorkYard = null;
        }
        if (site is not { } centre)
        {
            return;
        }

        var yard = new Node3D { Position = Spatial(centre) };
        _viewport.AddChild(yard);
        _cityWorkYard = yard;
        var wood = new List<Transform3D>();
        var linen = new List<Transform3D>();
        var masonry = new List<Transform3D>();

        // Frame of a small raised platform and the lashings that hold it.
        foreach (int x in new[] { -9, 9 })
        {
            foreach (int z in new[] { -6, 5 })
            {
                Put(wood, x, 8.4f, z, 1.7f, 16.8f, 1.7f);
                Put(masonry, x, 0.6f, z, 3.2f, 1.2f, 2.7f);
                Put(linen, x, 12.1f, z, 2f, 0.8f, 2f);
            }
            Put(wood, x, 9.8f, -0.5f, 1.1f, 1.2f, 12.2f);
        }
        for (int i = -4; i <= 4; i++)
        {
            Put(wood, i * 2.15f, 9.4f, -0.5f, 1.95f, 0.85f, 11.6f);
        }
        Put(wood, 0f, 12.4f, 5f, 20f, 0.9f, 1.2f);
        Put(wood, 0f, 12.1f, -6f, 20f, 0.9f, 1.2f);
        Put(wood, 0f, 4.9f, 5f, 19.5f, 0.88f, 1.1f, -0.44f);
        Put(wood, 0f, 4.9f, -6f, 19.5f, 0.88f, 1.1f, 0.44f);
        foreach (float rail in new[] { -7.2f, -3.1f })
        {
            Put(wood, rail, 5f, 6.4f, 0.9f, 10.1f, 0.9f);
        }
        for (int i = 1; i <= 5; i++)
        {
            Put(wood, -5.15f, 1.65f * i, 6.5f, 4.8f, 0.62f, 0.85f);
        }

        Put(wood, 7.5f, 2.4f, 12f, 8.5f, 0.9f, 4f);
        Put(wood, 4.6f, 1.1f, 12f, 0.9f, 2.15f, 3.3f);
        Put(wood, 10.3f, 1.1f, 12f, 0.9f, 2.15f, 3.3f);
        if (stocked)
        {
            for (int i = 0; i < 4; i++)
            {
                Put(wood, -8f + i % 2 * 1.65f, 0.8f + i / 2 * 1.3f, 12f, 1.4f, 1.4f, 9f - i * 0.6f);
                Put(masonry, 0.3f + i % 2 * 3f, 0.8f + i / 2 * 1.5f, 17f, 3.1f, 1.6f, 3.6f);
            }
        }
        else
        {
            Put(wood, -8f, 2.05f, 12f, 8.2f, 0.85f, 5.6f);
            Put(wood, -12.2f, 2.85f, 12f, 0.7f, 1.3f, 5.6f);
            Put(wood, -8.5f, 2.85f, 9.1f, 7.8f, 1.3f, 0.75f);
            foreach (int z in new[] { 9, 15 })
            {
                Put(wood, -3f, 1.85f, z, 10f, 0.65f, 0.65f);
            }
            var wheel = new TorusMesh { InnerRadius = 1.25f, OuterRadius = 1.63f, Rings = 12, RingSegments = 6,
                Material = FieldMaterial(new Color("#433029")) };
            AddFieldInstances(wheel, new[] {
                new Transform3D(new Basis(Vector3.Right, Mathf.Pi * 0.5f), Spatial(new Vector2(-8f, 8.3f), 1.63f)),
                new Transform3D(new Basis(Vector3.Right, Mathf.Pi * 0.5f), Spatial(new Vector2(-8f, 15.6f), 1.63f)),
            }, yard);
        }

        AddFieldInstances(new BoxMesh { Material = WeatheredTimber() ?? FieldMaterial(new Color("#705147")) }, wood, yard);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#c7a46a")) }, linen, yard);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#989086")) }, masonry, yard);

        static void Put(List<Transform3D> batch, float x, float height, float z, float width, float tall, float depth, float slope = 0f)
        {
            var size = new Vector3(width, tall, depth * DepthScale);
            batch.Add(new Transform3D(new Basis(Vector3.Back, slope).ScaledLocal(size), Spatial(new Vector2(x, z), height)));
        }
    }
}
