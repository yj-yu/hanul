using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal Node3D AddFieldMemorial(Vector2 place, bool bloom)
    {
        var model = new Node3D { Position = GroundSpatial(place) };
        _fortifications.AddChild(model);
        var baseStone = new[]
        {
            LocalStone(0f, 1.1f, 0f, new Vector3(18f, 4f, 11f), 0.18f),
            LocalStone(-1f, 3.5f, 0.7f, new Vector3(7.7f, 8.1f, 5.5f), -0.16f),
            LocalStone(-1.7f, 8.6f, 0.8f, new Vector3(5.5f, 8.8f, 4.1f), 0.07f),
            LocalStone(8f, 1.4f, 2.4f, new Vector3(5f, 3.7f, 5.4f), 0.73f),
            LocalStone(-8.2f, 1.6f, -2.8f, new Vector3(4.4f, 4f, 5.2f), 1.2f),
        };
        AddFieldInstances(CliffRock("#77716d"), baseStone, model);

        var leaves = new List<Transform3D>();
        var ivory = new List<Transform3D>();
        var rose = new List<Transform3D>();
        int plants = bloom ? 84 : 18;
        Vector2[] patches = { new(-17f, 3f), new(12f, 10f), new(3f, -18f) };
        for (int i = 0; i < plants; i++)
        {
            float angle = i * 2.39996f;
            float radius = 5.5f + Mathf.Sqrt(i / 3f) * 2.7f + 2.2f * Mathf.Sin(angle * 3f);
            Vector2 feet = place + patches[i % patches.Length] + Vector2.FromAngle(angle) * radius;
            float height = 2.1f + i % 7 * 0.43f;
            Transform3D stalk = FieldTransform(feet, 0f, new Vector3(3.6f, height, 3.1f), angle);
            leaves.Add(new Transform3D(stalk.Basis, stalk.Origin - model.Position));
            if (bloom && i % 6 != 0)
            {
                float width = 2.3f + 0.32f * (i % 5);
                Transform3D top = FieldTransform(feet, height * 0.75f,
                    new Vector3(width, width * 0.58f, width), angle);
                (i % 3 == 0 ? rose : ivory).Add(new Transform3D(top.Basis, top.Origin - model.Position));
            }
        }
        AddFieldInstances(GrassTuft(bloom ? "#637849" : "#646954"), leaves, model, castShadows: false);
        AddFieldInstances(FieldOrb("#dcd0bd"), ivory, model, castShadows: false);
        AddFieldInstances(FieldOrb("#ad687a"), rose, model, castShadows: false);
        return model;

        static Transform3D LocalStone(float x, float y, float z, Vector3 size, float yaw) =>
            new(new Basis(Vector3.Up, yaw).ScaledLocal(size), new Vector3(x, y, z));
    }
}
