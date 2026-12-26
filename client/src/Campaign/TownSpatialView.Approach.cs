using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddTownApproach(Vector2 centre, Vector2 entrance, TownStyleDef? style, Shader shader,
        Material stone, Material timber, Material roof)
    {
        if (style?.Roof == "curved_tile")
        {
            AddTiledGateTown(centre, entrance, style, stone, timber, roof);
            return;
        }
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
            case "snow":
            case "rock":
            case "lava":
                AddHighlandApproach(centre, entrance, wall, shader, timber, roof);
                break;
            case "wreck":
                AddWreckApproach(centre, entrance, shader, timber, accent);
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
        var hedgeBase = new List<Transform3D>();
        var hedgeTips = new List<Transform3D>();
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
                    var sway = new Basis(Vector3.Up, turn * 0.26f);
                    ApproachPiece(hedgeBase, foot + new Vector2(0f, 2.0f + turn * 1.4f), 4.1f,
                        new Vector3(13.6f + turn * 1.5f, 8.7f + turn * 1.3f, 8.3f), sway);
                    ApproachPiece(hedgeTips, foot + new Vector2(1.8f + turn, 1.4f), 6.0f - turn * 1.1f,
                        new Vector3(8.7f, 5.4f + turn, 7.0f - turn * 0.8f), sway);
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
        if (hedge)
        {
            AddHedgeMasses(hedgeBase, hedgeTips, wall == "thorn", seasonal: false);
        }
    }

    private static float DomeRise(string? roofStyle) => roofStyle == "shell" ? 7.2f : 9.3f;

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
                Scale = new Vector3(18.2f, DomeRise(roofStyle), 7.1f),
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

    private void AddHighlandApproach(Vector2 centre, Vector2 entrance, string wall, Shader shader,
        Material timber, Material roof)
    {
        bool snowy = wall == "snow";
        bool lava = wall == "lava";
        Color rockColor = new(snowy ? "#827e77" : lava ? "#454040" : "#625c55");
        Color rimColor = new(snowy ? "#a7b3b9" : lava ? "#85604c" : "#81746a");
        Material footing = WallMaterial(shader, rockColor, new Vector2(10f, 5.4f), true);
        Material dressed = WallMaterial(shader, rimColor, new Vector2(10f, 4.1f), true);
        var baseStones = new List<Transform3D>();
        var rims = new List<Transform3D>();
        var wood = new List<Transform3D>();
        var lights = new List<Transform3D>();
        float rise = snowy ? 23f : lava ? 33f : 29f;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 pier = entrance + Vector2.Right * (side * 20.2f);
            ApproachPiece(baseStones, pier, 3.5f, new Vector3(15f, 7f, 18f));
            ApproachPiece(baseStones, pier, 9.1f, new Vector3(12.5f, 4.5f, 15f));
            ApproachPiece(snowy ? wood : baseStones, pier, (rise + 11f) * 0.5f,
                new Vector3(snowy ? 6.8f : 10.2f, rise - 11f, snowy ? 9.4f : 12.1f));
            ApproachPiece(rims, pier, rise - 2.1f, new Vector3(13.2f, 3.2f, 15.7f));
            Vector2 lamp = pier + new Vector2(-side * 1.3f, 8.8f);
            ApproachPiece(wood, lamp, rise * 0.64f + 3.1f, new Vector3(4.7f, 1.8f, 4.4f));
            ApproachPiece(lights, lamp, rise * 0.64f, new Vector3(3.1f, 4.5f, 2.6f));

            Vector2 first = centre + new Vector2(side * 28f, 28f);
            for (int section = 0; section < 8; section++)
            {
                Vector2 at = first + Vector2.Right * (side * (5.9f + section * 11.7f));
                float change = Mathf.Sin(section * 2.32f + side);
                float height = (snowy ? 6.6f : lava ? 8.9f : 10.1f) + change * 1.27f;
                // Short units follow the masonry joints and turn into the hillside at each end.
                float bend = Mathf.Max(0, section - 5);
                at.Y -= bend * bend * 2.6f;
                float yaw = side * bend * 0.3f;
                var turn = new Basis(Vector3.Up, yaw);
                ApproachPiece(baseStones, at, height * 0.5f, new Vector3(12.3f, height, 10.6f), turn);
                ApproachPiece(rims, at, height + 0.46f, new Vector3(11.6f, snowy ? 2.5f : 1.7f, 11.8f), turn);
            }
        }
        ApproachPiece(snowy ? wood : rims, entrance, rise + 0.9f, new Vector3(43f, 3.8f, 14f));
        if (snowy)
        {
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = GateRoof(24.6f, roof, curved: false),
                Position = Spatial(entrance, rise - 18.36f),
                Scale = new Vector3(1f, 0.75f, 0.68f),
            });
        }
        else
        {
            ApproachPiece(baseStones, entrance, rise + 4.3f, new Vector3(45f, 3.2f, 15.3f));
            ApproachPiece(rims, entrance, rise + 6.1f, new Vector3(lava ? 47.5f : 40.5f, 1.4f, 16.7f));
            ApproachPiece(baseStones, entrance, rise + 8f, new Vector3(lava ? 16.8f : 27f, 3.5f, 13.2f));
            if (lava)
            {
                ApproachPiece(lights, entrance + Vector2.Down * 7.4f, rise + 7.3f, new Vector3(7.5f, 0.9f, 2f));
            }
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = footing }, baseStones);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = dressed }, rims);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, wood);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = _lanternPaper }, lights, castShadows: false);
    }

    private void AddWreckApproach(Vector2 centre, Vector2 entrance, Shader shader, Material timber, Color accent)
    {
        var hull = new List<Transform3D>();
        var braces = new List<Transform3D>();
        var lights = new List<Transform3D>();
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 pier = entrance + Vector2.Right * (side * 20f);
            float rise = side < 0f ? 29.7f : 23.9f;
            var lean = new Basis(Vector3.Back, -side * 0.20f);
            ApproachPiece(hull, pier, rise * 0.49f, new Vector3(5.6f, rise, 8.3f), lean);
            ApproachPiece(braces, pier, 6.6f, new Vector3(8.1f, 1.9f, 10.1f), lean);
            ApproachPiece(braces, pier, 11f, new Vector3(7.5f, 1.4f, 9.4f), lean);
            ApproachPiece(lights, pier + Vector2.Down * 5.6f, rise * 0.58f, new Vector3(3.2f, 4f, 2.8f));
            for (int timberIndex = 0; timberIndex < 7; timberIndex++)
            {
                float frame = timberIndex / 6f;
                Vector2 at = centre + new Vector2(side * (31f + timberIndex * 13.4f), 30f - frame * frame * 11f);
                float height = 5.5f + Mathf.Sin(frame * Mathf.Pi) * 7.4f;
                float pitch = Mathf.Cos(frame * Mathf.Pi) * 0.14f * side;
                var taper = new Basis(Vector3.Up, side * frame * 0.32f) * new Basis(Vector3.Back, pitch);
                ApproachPiece(hull, at, 3f, new Vector3(14.2f, 5.7f, 7.2f), taper);
                ApproachPiece(hull, at + Vector2.Down * 2.1f, 6.5f, new Vector3(13.2f, 2.3f, 6.1f), taper);
                ApproachPiece(braces, at + Vector2.Down * 4.8f, height * 0.42f, new Vector3(2.9f, height, 3.2f),
                    new Basis(Vector3.Right, -0.28f));
            }

            GatePiece(pier + Vector2.Right * (side * 4.4f), rise - 6.4f, new Vector3(10.2f, 0.92f, 2f), timber);
            GatePiece(pier + new Vector2(side * 4.4f, 0.4f), rise - 9.3f, new Vector3(8.8f, 5.4f, 0.46f),
                FieldMaterial(accent.Darkened(side < 0f ? 0.15f : 0.32f)));
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, hull);
        Material splitWood = WallMaterial(shader, new Color("#8c7960"), new Vector2(4.3f, 21f), false);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = splitWood }, braces);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = _lanternPaper }, lights, castShadows: false);
    }

    private static void ApproachPiece(List<Transform3D> pieces, Vector2 feet, float height, Vector3 size, Basis? turn = null) =>
        pieces.Add(new Transform3D((turn ?? Basis.Identity).ScaledLocal(size), Spatial(feet, height)));
}
