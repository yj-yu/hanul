using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddBroadleafTrees(IEnumerable<(Vector2 Feet, float Height, uint Seed)> trees, Material bark, bool onField, Func<Vector2, float>? heightAt = null)
    {
        var limbs = new List<Transform3D>();
        var shade = new List<Transform3D>();
        var sun = new List<Transform3D>();
        var warm = new List<Transform3D>();
        foreach ((Vector2 feet, float height, uint seed) in trees)
        {
            Vector3 root = onField ? GroundSpatial(feet, 0f) : Spatial(feet, heightAt?.Invoke(feet) ?? 0f);
            float phase = seed % 93 * 0.073f;
            Vector3 fork = root + new Vector3(0.7f, height * 0.55f, 0.8f);
            Branch(root - Vector3.Up, fork, height * 0.088f);
            for (int i = 0; i < 5; i++)
            {
                float theta = phase + i * 2.40f;
                float rise = height * (0.73f + i % 3 * 0.078f);
                Vector2 outward = Vector2.FromAngle(theta);
                Vector3 tip = root + new Vector3(outward.X * height * 0.28f, rise, outward.Y * height * 0.27f);
                Branch(fork - Vector3.Up * (i % 3 * height * 0.042f), tip, height * 0.034f);
                for (int twig = 0; twig < 3; twig++)
                {
                    Vector2 spread = Vector2.FromAngle(theta + twig * 2.09f);
                    float reach = height * (0.105f + i % 2 * 0.025f);
                    Vector3 centre = tip + new Vector3(spread.X * reach, (twig - 1) * height * 0.068f, spread.Y * reach);
                    float radius = height * ((seed + (uint)(i * 13 + twig * 17)) % 9 * 0.006f + 0.158f);
                    List<Transform3D> band = seed % 11 == 0 ? warm : twig == 0 ? shade : sun;
                    var crown = new Basis(Vector3.Up, theta).ScaledLocal(new Vector3(radius * 1.55f,
                        radius * (seed % 3 == 0 ? 1.46f : 0.88f), radius * 1.45f));
                    band.Add(new Transform3D(crown, centre));
                    if (twig == 1 && i % 2 == 0)
                    {
                        shade.Add(new Transform3D(crown.ScaledLocal(new Vector3(0.48f, 1.08f, 0.55f)),
                            centre - Vector3.Up * (radius * 0.59f)));
                    }
                }
            }
        }
        var branch = new CylinderMesh { Height = 1f, TopRadius = 0.28f, BottomRadius = 0.5f, RadialSegments = 6, Material = bark };
        AddFieldInstances(branch, limbs);
        AddFieldInstances(Foliage("#3e5938"), shade);
        AddFieldInstances(Foliage("#6e8348"), sun);
        AddFieldInstances(Foliage("#a36e39"), warm);

        void Branch(Vector3 from, Vector3 to, float width)
        {
            Vector3 direction = (to - from).Normalized();
            Vector3 axis = direction.Cross(Vector3.Right).Normalized();
            var basis = new Basis(direction.Cross(axis), direction, axis)
                .ScaledLocal(new Vector3(width, from.DistanceTo(to), width));
            limbs.Add(new Transform3D(basis, (from + to) * 0.5f));
        }

        static Mesh Foliage(string hex) => new SphereMesh
        {
            Radius = 0.5f,
            Height = 1f,
            RadialSegments = 7,
            Rings = 4,
            Material = FieldMaterial(new Color(hex)),
        };
    }
}
