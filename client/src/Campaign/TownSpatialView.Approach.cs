using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddTownApproach(Vector2 centre, Vector2 entrance, TownStyleDef? style, Shader shader,
        Material stone, Material timber, Material roof)
    {
        string wall = style?.Wall ?? "stone";
        Color trim = MaterialColor(style?.Colors.Trim ?? "#805041");
        Color accent = MaterialColor(style?.Colors.Accent ?? "#a66b53");
        switch (wall)
        {
            case "hedge":
            case "palisade":
            case "thorn":
            case "reed":
            case "wagon":
                AddTimberApproach(centre, entrance, wall, trim, accent, shader, timber, roof);
                break;
            case "mud":
            case "brick":
            case "coral":
                AddMasonryApproach(centre, entrance, wall, style?.Roof, stone, timber, roof);
                break;
            default:
                AddGate(entrance, 30f, stone, timber, roof);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector2 foot = centre + new Vector2(side * 72f, 28f);
                    GatePiece(foot, 6f, new Vector3(102f, 12f, 10f), stone);
                    GatePiece(foot, 12f, new Vector3(103f, 2f, 12f), roof);
                    GatePiece(foot + Vector2.Right * side * 48f, 8f, new Vector3(8f, 17f, 13f), stone);
                }
                break;
        }
    }

    private void AddTimberApproach(Vector2 centre, Vector2 entrance, string wall, Color trim, Color accent,
        Shader shader, Material timber, Material roof)
    {
        bool hedge = wall is "hedge" or "thorn";
        bool low = hedge || wall == "wagon";
        bool reed = wall == "reed";
        var stakes = new List<Transform3D>();
        var slats = new List<Transform3D>();
        var foliage = new List<Transform3D>();
        var lanterns = new List<Transform3D>();
        foreach (float side in new[] { -1f, 1f })
        {
            float row = centre.Y + 28f;
            Vector2 pier = entrance + Vector2.Right * (side * 18.2f);
            ApproachPiece(stakes, pier, 12.5f, new Vector3(4.3f, 26f, 5.8f));
            ApproachPiece(slats, pier, 1.4f, new Vector3(7.5f, 2.8f, 9.5f));
            ApproachPiece(lanterns, pier + Vector2.Down * 5.8f, 15.3f, new Vector3(3.2f, 4.5f, 3.1f));
            Vector2 mid = new(centre.X + side * 72f, row);
            ApproachPiece(slats, mid, low ? 5f : 7.8f, new Vector3(97f, 1.9f, 2.4f));
            if (!low)
            {
                ApproachPiece(slats, mid, 12f, new Vector3(96f, 1.35f, 2.2f));
            }
            int count = reed ? 28 : 18;
            for (int i = 0; i < count; i++)
            {
                float x = 24f + 94f * i / (count - 1f);
                float turn = MathF.Sin(i * 3.3f + side * 1.6f);
                float height = (low ? 9f : 15.3f) + turn * 2.1f;
                Vector2 foot = new(centre.X + side * x, row + turn * 0.76f);
                ApproachPiece(stakes, foot, height * 0.49f, new Vector3(reed ? 2.4f : 4.4f, height, reed ? 2f : 3.1f),
                    new Basis(Vector3.Back, turn * 0.055f));
                if (hedge && i % 2 == 0)
                {
                    ApproachPiece(foliage, foot + new Vector2(0f, 2.1f), 4.2f,
                        new Vector3(13f + turn * 3f, 10f + turn * 1.9f, 8.2f), new Basis(Vector3.Up, turn * 1.8f));
                }
            }
        }
        if (wall == "wagon")
        {
            // The nomad enclosure is open overhead. Its entry is marked by two hanging woven panels.
            Material cloth = FieldMaterial(accent.Lerp(trim, 0.31f));
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 at = entrance + Vector2.Right * (side * 20.8f);
                GatePiece(at, 23f, new Vector3(13f, 1.1f, 1.4f), timber);
                GatePiece(at + Vector2.Down, 17.8f, new Vector3(10.6f, 9.5f, 0.62f), cloth);
            }
        }
        else
        {
            ApproachPiece(slats, entrance, 24.4f, new Vector3(41f, 3f, 12f));
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = GateRoof(23f, roof, curved: false),
                Position = Spatial(entrance, 10.5f),
                Scale = new Vector3(1f, 0.48f, reed ? 0.69f : 0.51f),
            });
        }

        Material aged = WallMaterial(shader, trim.Lerp(new Color("#8b7151"), 0.23f), new Vector2(3.4f, 19f), false);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = aged }, stakes);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, slats);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = _lanternPaper }, lanterns, castShadows: false);
        AddFieldInstances(Canopy(wall == "thorn" ? "#6b7643" : "#52794a"), foliage);
    }

    private void AddMasonryApproach(Vector2 centre, Vector2 entrance, string wall, string? roofStyle,
        Material stone, Material timber, Material roof)
    {
        var columns = new List<Transform3D>();
        var coping = new List<Transform3D>();
        var lanterns = new List<Transform3D>();
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 pier = entrance + Vector2.Right * (side * 18.8f);
            ApproachPiece(columns, pier, 3f, new Vector3(13f, 6f, 15f));
            ApproachPiece(columns, pier, 14.4f, new Vector3(10f, 23f, 13f));
            ApproachPiece(coping, pier, 26f, new Vector3(14f, 3.2f, 16f));
            ApproachPiece(lanterns, pier + Vector2.Down * 9f, 16f, new Vector3(3.1f, 4f, 3.1f));
            Vector2 foot = centre + new Vector2(side * 72f, 28f);
            bool coral = wall == "coral";
            ApproachPiece(columns, foot, 4.4f, new Vector3(99f, 8.8f, 12f));
            ApproachPiece(columns, foot, 9.2f, new Vector3(99f, 4f, coral ? 9.5f : 10.5f));
            for (int i = 0; i < 7; i++)
            {
                float offset = i * 15f - 45f;
                float height = coral ? 3.2f + 1.3f * Mathf.Sin(i * 2.2f) : i % 3 == 0 ? 3f : 1.9f;
                ApproachPiece(coping, foot + Vector2.Right * offset, 11.7f + height * 0.5f,
                    new Vector3(coral ? 12.5f : 14.4f, height, coral ? 9.3f : 12f));
            }
        }
        ApproachPiece(columns, entrance, 24.5f, new Vector3(42f, 4.7f, 11f));
        ApproachPiece(coping, entrance, 28.4f, new Vector3(45f, 2.9f, 14f));
        if (roofStyle is "dome" or "shell")
        {
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh
                {
                    Radius = 1f, Height = 2f, IsHemisphere = true,
                    RadialSegments = 16, Rings = 6, Material = roof,
                },
                Position = Spatial(entrance, 29.7f),
                Scale = new Vector3(18.2f, roofStyle == "shell" ? 7.2f : 9.3f, 7.1f),
            });
        }
        else
        {
            GatePiece(entrance, 30.8f, new Vector3(42f, 2.8f, 11.4f), timber);
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, columns);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = roof }, coping);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = _lanternPaper }, lanterns, castShadows: false);
    }

    private static void ApproachPiece(List<Transform3D> pieces, Vector2 feet, float height, Vector3 size, Basis? turn = null) =>
        pieces.Add(new Transform3D((turn ?? Basis.Identity).ScaledLocal(size), Spatial(feet, height)));
}
