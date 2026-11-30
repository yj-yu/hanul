using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string EstateGroundShader = """
        shader_type spatial;
        render_mode specular_disabled;
        uniform sampler2D parcel : source_color, filter_nearest, repeat_disable;
        uniform sampler2D surround : source_color, filter_nearest, repeat_enable;
        uniform vec2 parcel_size;
        uniform vec2 ground_size;
        uniform vec4 tint : source_color = vec4(1.0);

        void fragment() {
            vec2 p = (UV - 0.5) * ground_size;
            vec2 parcel_half = parcel_size * 0.5;
            vec2 from_plot = max(abs(p) - parcel_half, vec2(0.0));
            float outside = length(from_plot);
            float variation = sin(p.x * 0.072 + p.y * 0.091) * 0.4 + sin(p.y * 0.045) * 0.6;
            float blend = smoothstep(0.0, 83.0, outside * (1.08 + 0.31 * variation));
            vec2 reflected = sign(p) * (parcel_half - abs(abs(p) - parcel_half));
            vec3 planned = texture(parcel, reflected / parcel_size + 0.5).rgb;
            vec3 wild = texture(surround, p / 76.0).rgb * vec3(0.67, 0.72, 0.57);
            ALBEDO = mix(planned, wild, blend) * tint.rgb;
            ROUGHNESS = 1.0;
        }
        """;

    private readonly List<(Rect2 Lot, float Roof)> _estateRoofBounds = new();
    private ShaderMaterial? _estateGround;
    private Color _estateLightTint;
    private int _framedEstate = -1;
    private Vector3 _estateCameraSettings;

    internal void PresentEstate(CampaignWorld world, Manor manor, ManorGround.Layout layout, Texture2D? surroundings)
    {
        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }
        _estateRoofBounds.Clear();
        _seasonRoofs.Clear();
        _seasonCanopy.Clear();
        _fieldRelief = null;

        Vector2 land = new(ManorField.Width, ManorField.Height);
        Vector2 middle = land * 0.5f;
        Vector2 extent = land + new Vector2(500f, 360f);
        _estateGround ??= new ShaderMaterial { Shader = new Shader { Code = EstateGroundShader } };
        _estateGround.SetShaderParameter("parcel", layout.Texture);
        _estateGround.SetShaderParameter("surround", surroundings ?? layout.Texture);
        _estateGround.SetShaderParameter("parcel_size", land);
        _estateGround.SetShaderParameter("ground_size", extent);
        _ground.Mesh = new PlaneMesh
        {
            Size = new Vector2(extent.X, extent.Y * DepthScale),
            Material = _estateGround,
        };
        _ground.Position = Spatial(middle, -0.045f);

        TownStyleDef? style = world.Content.TownStyleOf(ContentId.Parse(manor.Culture));
        TownColors? colors = style?.Colors;
        var shader = new Shader { Code = WallShader };
        Color roof = MaterialColor(colors?.Roof ?? "#4f6a57");
        Color trim = MaterialColor(colors?.Trim ?? "#745645");
        Material wall = WallMaterial(shader, MaterialColor(colors?.Wall ?? "#9b876d"), new Vector2(8f, 4.5f), stagger: true);
        Material timber = (Material?)WeatheredTimber() ?? WallMaterial(shader, trim, new Vector2(8f, 19f), stagger: false);
        Material tile = RoofMaterial(shader, roof, style?.Roof);
        var buildings = new List<Building>();
        var irrigated = new List<Prop>();
        var soil = new List<Transform3D>();
        var shoots = new List<Transform3D>();
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
        foreach (ManorBuilding site in manor.Buildings)
        {
            EstateDef estate = world.EstateList[site.Estate];
            var lot = new Rect2(new Vector2(site.X, site.Y) * ManorField.Tile,
                new Vector2(estate.Width, estate.Height) * ManorField.Tile);
            Vector2 at = lot.GetCenter();
            if (!site.Standing)
            {
                PlaceScaffold(lot, estate, site.BuildDays, timber, wall);
                continue;
            }

            switch (estate.Art)
            {
                case "grain_farm":
                    PlantLot(lot, soil, shoots);
                    continue;
                case "orchard":
                    for (float y = lot.Position.Y + 9f; y < lot.End.Y - 4f; y += 19f)
                    {
                        for (float x = lot.Position.X + 9f; x < lot.End.X - 4f; x += 19f)
                        {
                            uint seed = TownGround.Hash((int)x, (int)y, (ulong)manor.Region);
                            trees.Add((new Vector2(x, y), 13f + seed % 8, seed));
                        }
                    }
                    continue;
                case "fishery":
                    irrigated.Add(new Prop("sq_pond", at, lot.Grow(-3f)));
                    continue;
                case "palisade":
                case "stone_wall":
                    GatePiece(at, 4.1f, new Vector3(lot.Size.X, 8.1f, lot.Size.Y * DepthScale),
                        estate.Art == "palisade" ? timber : wall);
                    continue;
                case "gate":
                case "stone_gate":
                    AddGate(at, Mathf.Max(10f, lot.Size.X - 10f), wall, timber, tile);
                    _estateRoofBounds.Add((lot, GateRidge));
                    continue;
            }

            StructureShape shape = estate.Art switch
            {
                "market" => StructureShape.Market,
                "watchtower" or "stone_tower" => StructureShape.Tower,
                "garden" => StructureShape.Garden,
                "granary" => StructureShape.Granary,
                "barracks" => StructureShape.Barracks,
                _ => estate.Category switch
                {
                    EstateCategory.Hall => StructureShape.Hall,
                    EstateCategory.Housing => StructureShape.House,
                    EstateCategory.Storage => StructureShape.Warehouse,
                    _ => StructureShape.Workshop,
                },
            };
            var building = new Building(lot.Grow(-1.2f), shape, Facing.South, style?.Roof ?? "tile");
            buildings.Add(building);
            _estateRoofBounds.Add((lot, building.RoofHeight));
        }

        foreach ((Vector2 feet, string piece, _) in layout.Decor)
        {
            uint seed = TownGround.Hash((int)feet.X, (int)feet.Y, (ulong)manor.Region);
            if (piece.Contains("tree", StringComparison.Ordinal) || piece.Contains("pine", StringComparison.Ordinal))
            {
                trees.Add((feet, 20f + seed % 17, seed));
            }
            else if (piece.Contains("rock", StringComparison.Ordinal) || piece.Contains("boulder", StringComparison.Ordinal))
            {
                irrigated.Add(new Prop("stone", feet));
            }
        }
        irrigated.AddRange(layout.Props.Where(prop => prop.Piece != "prop_pond")
            .Select(prop => new Prop(prop.Piece, prop.Feet)));
        for (int i = 0; i < 24; i++)
        {
            uint seed = TownGround.Hash(i, manor.Region, world.Seed);
            float x = 9f + i % 12 * 41f + seed % 19f;
            float y = i < 12 ? -22f - seed % 83f : land.Y + 33f + seed % 72f;
            trees.Add((new Vector2(x, y), 20f + seed % 22, seed));
        }
        AddBuildings(buildings, shader, wall, timber, tile, roof, style);
        AddTownProps(irrigated, wall, timber);
        AddBroadleafTrees(trees, FieldMaterial(new Color("#64513c")), onField: false);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#927149")) }, soil);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#aab75e")) }, shoots);

        if (_framedEstate != manor.Region)
        {
            _framedEstate = manor.Region;
            _baseCameraYaw = 21f;
            _baseCameraTilt = 43f;
            ResetCamera();
            _estateCameraSettings = Vector3.Zero;
        }
        _ridge?.Hide();
        FrameAtmosphere(610f, 0f);
    }

    internal void BeginEstateFrame(float hour, Color tint)
    {
        FrameEstateCamera();
        SetOutdoorLight(hour);
        if (_estateGround is { } ground && _estateLightTint != tint)
        {
            _estateLightTint = tint;
            ground.SetShaderParameter("tint", tint);
        }
        _lanternPaper.EmissionEnabled = Daylight.IsNight(hour);
        _used = 0;
        _contactsUsed = 0;
    }

    private void FrameEstateCamera()
    {
        Vector3 settings = new(_orbitYaw, _orbitTilt, _fieldZoom);
        if (_estateCameraSettings == settings)
        {
            return;
        }
        _estateCameraSettings = settings;
        ApplyCameraOrbit();
        Vector2 land = new(ManorField.Width, ManorField.Height);
        _camera.Position = Spatial(land * 0.5f, 9f) + _camera.Basis.Z * 610f;
        float across = Mathf.DegToRad(_camera.RotationDegrees.Y);
        float side = Mathf.Abs(Mathf.Sin(across));
        float forward = Mathf.Abs(Mathf.Cos(across));
        float spanX = land.X * forward + land.Y * DepthScale * side;
        float spanZ = land.X * side + land.Y * DepthScale * forward;
        float height = spanZ * Mathf.Abs(Mathf.Sin(_camera.Rotation.X));
        _camera.Size = (Mathf.Max(spanX * ManorField.Height / ManorField.Width, height) + 54f) / _fieldZoom;
    }

    internal Vector2 EstatePick(Vector2 screen)
    {
        Vector2 feet = ViewToGround(screen);
        float closest = 0f;
        foreach ((Rect2 lot, float roof) in _estateRoofBounds)
        {
            if (roof <= closest)
            {
                continue;
            }
            Vector2 top = ViewToGround(screen, roof * 0.72f);
            if (lot.HasPoint(top))
            {
                closest = roof;
                feet = top;
            }
        }
        return feet;
    }

    private static void PlantLot(Rect2 lot, List<Transform3D> soil, List<Transform3D> shoots)
    {
        Rect2 beds = lot.Grow(-3.5f);
        for (float x = beds.Position.X + 3f; x < beds.End.X; x += 6f)
        {
            soil.Add(new Transform3D(Basis.Identity.Scaled(new Vector3(3.7f, 0.9f, beds.Size.Y * DepthScale)),
                Spatial(new Vector2(x, beds.GetCenter().Y), 0.58f)));
            for (float y = beds.Position.Y + 2.5f; y < beds.End.Y; y += 4.4f)
            {
                float rise = 2.7f + 1.3f * Mathf.Abs(Mathf.Sin(x + y));
                var shape = new Basis(Vector3.Back, 0.32f).ScaledLocal(new Vector3(1.05f, rise, 1.2f));
                shoots.Add(new Transform3D(shape, Spatial(new Vector2(x, y), 1.04f + rise * 0.5f)));
            }
        }
    }

    private void PlaceScaffold(Rect2 lot, EstateDef estate, int daysLeft, Material timber, Material wall)
    {
        float progress = estate.Days <= 0 ? 1f : 1f - Mathf.Clamp(daysLeft / (float)estate.Days, 0f, 1f);
        float raised = 1.4f + progress * 3.6f;
        GatePiece(lot.GetCenter(), raised * 0.5f,
            new Vector3(lot.Size.X - 3f, raised, (lot.Size.Y - 3f) * DepthScale), wall);
        float poles = 7f + progress * 9f;
        foreach (Vector2 at in new[] { lot.Position, new Vector2(lot.End.X, lot.Position.Y),
            new Vector2(lot.Position.X, lot.End.Y), lot.End })
        {
            Vector2 inside = at.MoveToward(lot.GetCenter(), 2f);
            GatePiece(inside, poles * 0.5f, new Vector3(1.6f, poles, 1.6f), timber);
        }
        GatePiece(lot.GetCenter() + Vector2.Up * (lot.Size.Y * 0.5f - 2f), poles * 0.74f,
            new Vector3(lot.Size.X - 4f, 1.15f, 1.45f), timber);
    }
}
