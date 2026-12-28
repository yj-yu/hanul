using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const int MaxQuietGarlands = 7;
    private const int MaxFestiveGarlands = 12;
    private Node3D? _localGarlands;

    internal void PresentLocalGarlands(IReadOnlyList<TownView.Garland> spans, Vector2 plaza, bool festive)
    {
        if (_localGarlands is { } previous)
        {
            _viewport.RemoveChild(previous);
            previous.QueueFree();
            _localGarlands = null;
            _garlandHalos = null;
        }
        if (spans.Count == 0)
        {
            return;
        }

        var holder = new Node3D();
        _viewport.AddChild(holder);
        _localGarlands = holder;
        var poles = new Dictionary<Vector2, float>();
        var cords = new List<Transform3D>();
        var paper = TownView.LanternColors.Select(_ => new List<Transform3D>()).ToArray();
        var cloth = FieldSurface();
        cloth.SetSmoothGroup(uint.MaxValue);
        bool hasCloth = false;

        foreach (TownView.Garland g in spans
            .OrderByDescending(g => g.RiseFrom > 20f || g.RiseTo > 20f)
            .ThenBy(g => ((g.From + g.To) * 0.5f).DistanceSquaredTo(plaza))
            .Take(festive ? MaxFestiveGarlands : MaxQuietGarlands))
        {
            poles[g.From] = Mathf.Max(poles.GetValueOrDefault(g.From), g.RiseFrom);
            poles[g.To] = Mathf.Max(poles.GetValueOrDefault(g.To), g.RiseTo);
            float length = g.From.DistanceTo(g.To);
            int pieces = Mathf.Clamp(Mathf.CeilToInt(length / 7f), 4, 12);
            Vector3 last = GarlandPoint(g, 0f);
            for (int i = 1; i <= pieces; i++)
            {
                Vector3 end = GarlandPoint(g, i / (float)pieces);
                Vector3 delta = end - last;
                Vector3 along = delta.Normalized();
                Vector3 side = along.Cross(Vector3.Up).Normalized();
                Vector3 up = side.Cross(along);
                var basis = new Basis(along, up, side).ScaledLocal(new Vector3(delta.Length() + 0.2f, 0.48f, 0.48f));
                cords.Add(new Transform3D(basis, (last + end) * 0.5f));
                last = end;
            }

            int lanterns = Mathf.Clamp((int)(length / 9f), 2, 9);
            Vector3 width = (Spatial(g.To) - Spatial(g.From)).Normalized();
            for (int i = 1; i < lanterns; i++)
            {
                float t = i / (float)lanterns;
                Vector3 at = GarlandPoint(g, t);
                if (g.Festive && i % 2 == 0)
                {
                    Color shade = TownView.PennantColors[Mathf.PosMod(i / 2 + (int)at.X, TownView.PennantColors.Length)];
                    cloth.SetColor(shade.Lightened(0.1f));
                    cloth.AddVertex(at - width * 2.5f);
                    cloth.AddVertex(at + width * 2.5f);
                    cloth.SetColor(shade.Darkened(0.14f));
                    cloth.AddVertex(at - Vector3.Up * (4f + i % 3) + width * 0.55f);
                    hasCloth = true;
                    continue;
                }

                int shadeIndex = Mathf.PosMod(i + (int)g.From.Y, paper.Length);
                var size = new Vector3(3.65f, 4.9f, 3.65f);
                paper[shadeIndex].Add(new Transform3D(Basis.Identity.ScaledLocal(size), at - Vector3.Up * 2.85f));
            }
        }

        var timber = new BoxMesh { Material = WeatheredTimber() ?? FieldMaterial(new Color("#695244")) };
        var stands = poles.Select(pair =>
            new Transform3D(Basis.Identity.ScaledLocal(new Vector3(1.45f, pair.Value + 1f, 1.45f)),
                Spatial(pair.Key, (pair.Value + 1f) * 0.5f))).ToList();
        AddFieldInstances(timber, stands, holder);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#4d382e")) }, cords, holder, castShadows: false);
        for (int i = 0; i < paper.Length; i++)
        {
            if (paper[i].Count == 0)
            {
                continue;
            }

            Color shade = TownView.LanternColors[i];
            var paperLight = new StandardMaterial3D
            {
                AlbedoColor = shade,
                Roughness = 0.9f,
                EmissionEnabled = true,
                Emission = shade,
                EmissionEnergyMultiplier = 0.32f,
            };
            var globe = new SphereMesh { Radius = 0.5f, Height = 1f, Rings = 2, RadialSegments = 6, Material = paperLight };
            AddFieldInstances(globe, paper[i], holder, castShadows: false);
        }

        _garlandHalos = LampHalos(paper.SelectMany(group => group), holder);
        if (hasCloth)
        {
            cloth.GenerateNormals();
            AddFieldSurface(cloth, new StandardMaterial3D
            {
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                VertexColorUseAsAlbedo = true,
                Roughness = 0.95f,
            }, holder);
        }
    }

    private static Vector3 GarlandPoint(TownView.Garland g, float t)
    {
        float sag = Mathf.Min(7f, g.From.DistanceTo(g.To) * 0.09f);
        float height = Mathf.Lerp(g.RiseFrom, g.RiseTo, t) - sag * 4f * t * (1f - t);
        return Spatial(g.From.Lerp(g.To, t), height);
    }
}
