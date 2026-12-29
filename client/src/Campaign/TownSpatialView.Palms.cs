using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddPalms(IReadOnlyList<(Vector2 Feet, float Height, uint Seed)> palms)
    {
        if (palms.Count == 0)
        {
            return;
        }
        var trunks = new List<Transform3D>(palms.Count * 4);
        var blades = new List<Transform3D>(palms.Count * 8);
        foreach ((Vector2 feet, float height, uint seed) in palms)
        {
            Vector3 root = GroundSpatial(feet);
            Vector2 bend = Vector2.FromAngle(seed % 101 * 0.062f) * height * (0.12f + seed % 5 * 0.021f);
            Vector3 previous = root;
            for (int i = 1; i <= 4; i++)
            {
                float t = i / 4f;
                Vector3 next = root + new Vector3(bend.X * t * t, t * height, bend.Y * t * t);
                Vector3 up = (next - previous).Normalized();
                Vector3 across = up.Cross(Vector3.Forward).Normalized();
                var basis = new Basis(across, up, across.Cross(up)).ScaledLocal(new Vector3(
                    Mathf.Lerp(3.6f, 1.75f, t), previous.DistanceTo(next) + 0.1f, Mathf.Lerp(3.6f, 1.75f, t)));
                trunks.Add(new Transform3D(basis, (previous + next) * 0.5f));
                previous = next;
            }

            for (int i = 0; i < 8; i++)
            {
                float angle = seed % 31 * 0.22f + i * Mathf.Tau / 8f;
                float reach = height * (0.54f + (seed + (uint)(i * 31)) % 5 * 0.035f);
                var lance = new Basis(Vector3.Up, angle)
                    .Rotated(Vector3.Back.Rotated(Vector3.Up, angle), i % 3 == 1 ? -0.17f : 0.04f)
                    .ScaledLocal(new Vector3(reach, reach * 0.68f, reach * 0.48f));
                blades.Add(new Transform3D(lance, previous));
            }
        }
        AddGroveInstances(new CylinderMesh { TopRadius = 0.41f, BottomRadius = 0.5f, Height = 1f,
            RadialSegments = 7, Rings = StraightRings, Material = FieldMaterial(new Color("#786449")) }, trunks);
        AddGroveInstances(PalmFrond(), blades, wind: 4f);
    }

    private ArrayMesh PalmFrond()
    {
        var wing = FieldSurface();
        wing.SetMaterial(FoliageMaterial(new Color("#587247"), seasonal: false));
        const int segments = 8;
        for (int i = 0; i < segments; i++)
        {
            float t = (float)i / segments;
            float next = (float)(i + 1) / segments;
            Vector3 spine = Edge(t, 0f);
            Vector3 end = Edge(next, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = Edge(t, side);
                Vector3 b = Edge(next, side);
                AddQuad(wing, spine, end, a, b, flip: side < 0);
                AddQuad(wing, spine, end, a, b, flip: side > 0);
            }
        }
        wing.GenerateNormals();
        return wing.Commit();

        static Vector3 Edge(float t, float side)
        {
            float blade = Mathf.Sin(t * Mathf.Pi) * (0.23f - t * 0.07f);
            if (side != 0f && Mathf.RoundToInt(t * segments) % 2 == 1)
            {
                blade *= 0.66f;
            }
            float arc = Mathf.Sin(t * Mathf.Pi) * 0.27f - t * t * 0.30f;
            return new Vector3(t, arc - Mathf.Abs(side) * blade * 0.32f, blade * side);
        }
    }
}
