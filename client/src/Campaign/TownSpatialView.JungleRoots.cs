using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddJungleRoots(IReadOnlyList<(Vector2 Feet, float Height, uint Seed)> trees,
        Material bark, Func<Vector2, bool> canPlace)
    {
        var roots = FieldSurface();
        var vines = new List<Transform3D>();
        var leaves = new List<Transform3D>();
        bool hasRoots = false;
        for (int i = 0; i < trees.Count; i += 2)
        {
            var (feet, height, seed) = trees[i];
            float phase = seed % 47 * 0.132f;
            for (int root = 0; root < 3; root++)
            {
                Vector2 direction = Vector2.FromAngle(phase + root * 2.04f);
                float reach = height * (0.21f + (seed + (uint)root) % 6 * 0.025f);
                if (!canPlace(feet + direction * reach))
                {
                    continue;
                }

                Vector2 lateral = direction.Orthogonal();
                var previous = CrossSection(0f);
                for (int section = 1; section <= 4; section++)
                {
                    var next = CrossSection(section * 0.25f);
                    AddQuad(roots, previous.Ridge, next.Ridge, previous.Left, next.Left, flip: true);
                    AddQuad(roots, previous.Right, next.Right, previous.Ridge, next.Ridge, flip: true);
                    previous = next;
                }
                hasRoots = true;

                (Vector3 Left, Vector3 Ridge, Vector3 Right) CrossSection(float t)
                {
                    Vector2 at = feet + direction * (t * reach) + lateral * (Mathf.Sin(t * 2.6f) * reach * 0.17f);
                    float width = height * (0.014f + 0.035f * Mathf.Sin(t * 2.84f) * (1f - t));
                    float ridge = height * (0.01f + 0.24f * (1f - t) * (1f - t));
                    return (GroundSpatial(at - lateral * width, -0.32f), GroundSpatial(at, ridge),
                        GroundSpatial(at + lateral * width, -0.32f));
                }
            }

            if (i % 4 == 0)
            {
                AddVine(feet, height, phase + 0.24f);
                AddVine(feet, height * 0.87f, phase + 1.37f);
            }
        }
        if (hasRoots)
        {
            roots.GenerateNormals();
            _fortifications.AddChild(new MeshInstance3D { Name = "JungleButtresses", Mesh = FinishFieldSurface(roots, bark) });
        }
        AddFieldInstances(new CylinderMesh
        {
            Height = 1f, TopRadius = 0.44f, BottomRadius = 0.5f, RadialSegments = 5,
            Material = FieldMaterial(new Color("#5a633b")),
        }, vines, castShadows: false);
        AddFieldInstances(CanopyVolume(FoliageMaterial(new Color("#5f8548"), seasonal: false)), leaves, castShadows: false);

        void AddVine(Vector2 feet, float height, float phase)
        {
            Vector2 axis = Vector2.FromAngle(phase);
            Vector3 pivot = GroundSpatial(feet + axis * (height * 0.16f), height * 0.77f);
            Vector3 side = new(axis.X, 0f, axis.Y);
            Vector3 previous = Point(0f);
            for (int i = 1; i <= 6; i++)
            {
                float t = i / 6f;
                Vector3 next = Point(t);
                Vector3 up = (previous - next).Normalized();
                Vector3 cross = up.Cross(Vector3.Forward).Normalized();
                var span = new Basis(cross, up, cross.Cross(up)).ScaledLocal(
                    new Vector3(Mathf.Lerp(1.3f, 0.52f, t), previous.DistanceTo(next) + 0.21f, Mathf.Lerp(1.3f, 0.52f, t)));
                vines.Add(new Transform3D(span, (previous + next) * 0.5f));
                if (i < 6)
                {
                    float sign = i % 2 == 0 ? -1f : 1f;
                    var blade = new Basis(Vector3.Up, -phase + 0.45f * sign).ScaledLocal(new Vector3(2.9f, 0.65f, 1.55f));
                    leaves.Add(new Transform3D(blade, next + side * (1.1f * sign)));
                }
                previous = next;
            }

            Vector3 Point(float t) => pivot + side * (Mathf.Sin(t * 4.7f) * height * 0.052f) - Vector3.Up * (t * height * 0.57f);
        }
    }
}
