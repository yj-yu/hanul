using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Texture2D? _coniferAtlas;
    private bool _coniferAtlasChecked;

    private void AddConifers(IReadOnlyList<(Vector2 Feet, float Height, uint Seed, string Species)> trees,
        Color foliage, Vector2 towardShore)
    {
        if (trees.Count == 0)
        {
            return;
        }
        if (!_coniferAtlasChecked)
        {
            _coniferAtlasChecked = true;
            _coniferAtlas = LoadFoliageAtlas("res://assets/travel-vistas/conifer-sprays-2x2.png");
        }

        var wood = new List<Transform3D>();
        var crowns = new List<Transform3D>();
        var sprays = new List<(Transform3D Placement, Color Variants)>();
        var inland = new Vector3(-towardShore.X, 0f, -towardShore.Y * DepthScale).Normalized();
        float windBearing = Mathf.Atan2(-inland.Z, inland.X);
        foreach ((Vector2 feet, float height, uint seed, string species) in trees)
        {
            Vector3 origin = GroundSpatial(feet);
            bool cypress = species == "cypress";
            bool fir = species == "fir";
            bool coastalPine = species == "pine" && inland != Vector3.Zero;
            float phase = coastalPine ? windBearing + (seed % 11 - 5f) * 0.063f : seed % 301 * 0.041f;
            float reachRatio = cypress ? 0.22f : fir ? 0.46f : 0.53f;
            float firstTier = cypress ? 0.29f : fir ? 0.37f : 0.46f + seed % 4 * 0.033f;
            int tierCount = coastalPine ? 3 : cypress || fir ? 5 : 4;
            Vector3 up = Vector3.Up;
            Vector3 lean = coastalPine
                ? new Basis(up, phase).X * height * (0.30f + seed % 7 * 0.026f)
                : new Vector3(Mathf.Cos(phase), 0f, Mathf.Sin(phase)) * height * (0.042f + seed % 5 * 0.017f);
            // Match fork positions to the two trunk segments. The lower half resists most of the wind.
            const float bendRise = 0.49f;
            const float topRise = 0.96f;
            Vector3 bend = origin + lean * 0.14f + up * (height * bendRise);
            Vector3 top = origin + lean + up * (height * topRise);
            Vector3 AtHeight(float rise)
            {
                if (!coastalPine)
                {
                    return origin + lean * rise + up * height * rise;
                }
                return rise < bendRise ? origin.Lerp(bend, rise / bendRise)
                    : bend.Lerp(top, (rise - bendRise) / (topRise - bendRise));
            }

            Vector3 foot = origin - up * 1.6f;
            if (coastalPine)
            {
                AddBranch(foot, bend, height * 0.122f);
                AddBranch(bend - (top - bend).Normalized() * (height * 0.025f), top, height * 0.057f);
            }
            else
            {
                AddBranch(foot, top, height * 0.087f);
            }

            for (int tier = 0; tier < tierCount; tier++)
            {
                float rise = Mathf.Lerp(firstTier, 0.91f, tier / (float)(tierCount - 1));
                float spread = height * reachRatio * Mathf.Lerp(1f, cypress ? 0.46f : 0.28f, tier / (float)(tierCount - 1));
                Vector3 fork = AtHeight(rise);
                if (coastalPine)
                {
                    spread *= 1.09f + tier * 0.08f;
                }
                float mass = _coniferAtlas is null ? 1.18f : 0.86f;
                float thickness = cypress ? 0.23f : fir ? 0.145f : 0.115f + tier * 0.008f;
                var crownSize = new Vector3(spread * mass, height * thickness, spread * mass * 0.94f);
                float crownHeading = phase + tier * (coastalPine ? 0.22f : 0.78f);
                Vector3 crownCentre = fork + up * height * 0.022f;
                if (coastalPine)
                {
                    crownSize *= new Vector3(1.24f, 0.72f, 0.89f);
                    crownCentre += inland * spread * 0.16f;
                }
                crowns.Add(new Transform3D(new Basis(up, crownHeading).ScaledLocal(crownSize), crownCentre));

                for (int spoke = 0; spoke < 4; spoke++)
                {
                    uint variant = seed + (uint)(tier * 19 + spoke * 23);
                    float direction = phase + tier * (coastalPine ? 0.22f : 0.69f) + spoke * Mathf.Pi * 0.5f
                        + (variant % 9 - 4f) * 0.051f;
                    float length = spread * (0.83f + variant % 17 * 0.023f);
                    float incline = fir ? 0.12f + tier * 0.019f : cypress ? 0.45f : 0.24f - spoke * 0.09f;
                    var heading = new Basis(up, direction);
                    if (coastalPine)
                    {
                        float shelter = heading.X.Dot(inland);
                        if (shelter < -0.7f)
                        {
                            continue;
                        }
                        length *= 1.07f + shelter * 0.49f;
                        incline = 0.05f + shelter * 0.16f + tier * 0.041f;
                    }
                    var sweep = heading * new Basis(Vector3.Back, incline);
                    if (tier < tierCount - 1)
                    {
                        AddBranch(fork, fork + sweep.X * length * 0.54f, height * (0.028f - tier * 0.003f));
                    }
                    if (_coniferAtlas is null)
                    {
                        var shape = sweep.ScaledLocal(new Vector3(length * 0.88f, length * 0.29f, length * 0.54f));
                        crowns.Add(new Transform3D(shape, fork + sweep.X * length * 0.48f));
                        continue;
                    }
                    float roll = (spoke & 1) == 0 ? 0.32f : -0.68f;
                    var basis = sweep * new Basis(Vector3.Right, roll);
                    var frame = basis.ScaledLocal(new Vector3(length, length * (fir ? 0.82f : 1f), length));
                    int cell = cypress ? 0 : fir ? (tier >= tierCount - 2 && (variant & 3) == 0 ? 3 : 2) : 1;
                    sprays.Add((new Transform3D(frame, fork - sweep.X * length * 0.035f),
                        new Color((cell + 0.25f) * 0.25f, 0f, 0.53f + (variant % 13) * 0.037f)));
                }
            }
        }

        AddGroveInstances(new CylinderMesh
        {
            Height = 1f, TopRadius = 0.19f, BottomRadius = 0.5f, RadialSegments = 6, Rings = StraightRings,
            Material = TreeBarkMaterials.Of(TreeBark.Conifer) ?? FieldMaterial(new Color("#5c493a")),
        }, wood);
        ShaderMaterial canopy = FoliageMaterial(foliage.Darkened(0.10f), seasonal: false);
        canopy.SetShaderParameter("needle_crown", true);
        AddGroveInstances(ForestCrownMesh(canopy), crowns, wind: 4f);
        if (_coniferAtlas is { } needles)
        {
            AddFoliageSprays(needles, sprays, seasonal: false, ConiferBoughMesh, conifer: true);
        }

        void AddBranch(Vector3 from, Vector3 to, float width)
        {
            Vector3 axis = (to - from).Normalized();
            Vector3 sideways = axis.Cross(Mathf.Abs(axis.X) > 0.92f ? Vector3.Forward : Vector3.Right).Normalized();
            var basis = new Basis(axis.Cross(sideways), axis, sideways)
                .ScaledLocal(new Vector3(width, from.DistanceTo(to), width));
            wood.Add(new Transform3D(basis, (from + to) * 0.5f));
        }
    }

    internal static ArrayMesh ConiferBoughMesh(Material material)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        const int segments = 4;
        for (int i = 0; i < segments; i++)
        {
            float first = i / (float)segments;
            float last = (i + 1) / (float)segments;
            AddStrip(first, last, 0f, 0.5f);
            AddStrip(first, last, 0.5f, 1f);
        }
        surface.GenerateNormals();
        return surface.Commit();

        void AddStrip(float u0, float u1, float v0, float v1)
        {
            Vertex(u0, v0);
            Vertex(u1, v0);
            Vertex(u0, v1);
            Vertex(u0, v1);
            Vertex(u1, v0);
            Vertex(u1, v1);
        }

        void Vertex(float u, float v)
        {
            // The short woody root is at the left middle of every atlas cell.
            float edge = 0.5f - v;
            float pitch = u * 0.17f - u * u * 0.20f;
            surface.SetUV(new Vector2(u, v));
            surface.AddVertex(new Vector3(u, edge * 0.58f + pitch, edge * (0.24f + u * 0.47f)));
        }
    }
}
