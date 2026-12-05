using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float GateRidge = 43f;
    internal readonly record struct Building(Rect2 Bounds, StructureShape Shape, Facing Facing, string RoofStyle)
    {
        public bool Open => Shape is StructureShape.Stall or StructureShape.Market or StructureShape.Pavilion;
        public bool Civic => Shape is StructureShape.Hall or StructureShape.Palace or StructureShape.Temple
            or StructureShape.School or StructureShape.Library or StructureShape.Barracks;
        public float Ridge => Shape switch
        {
            StructureShape.Stall => 23f,
            StructureShape.Pavilion or StructureShape.Yard => 26f,
            StructureShape.Market or StructureShape.House or StructureShape.Workshop => 30f,
            StructureShape.Lookout or StructureShape.Tower => 47f,
            StructureShape.Mansion => 40f,
            StructureShape.Stable or StructureShape.Warehouse => 28f,
            _ => Civic ? 44f : 34f,
        };
        public float Eave => 27f * Ridge / GateRidge;
        public float RoofHeight => RoofStyle switch
        {
            "flat" => Eave + 5.5f,
            "felt" => Eave + 3f + (Ridge - Eave) * 0.72f,
            _ => Ridge + 3f,
        };
    }
    private readonly StandardMaterial3D _lanternPaper = new()
    {
        AlbedoColor = new Color("#d09449"),
        Emission = new Color("#ffb24d"),
        EmissionEnergyMultiplier = 1.2f,
        Roughness = 1f,
    };
    private bool _lanternEmitting;

    private void SetLanternEmission(bool night)
    {
        if (_lanternEmitting != night)
        {
            _lanternEmitting = night;
            _lanternPaper.EmissionEnabled = night;
        }
    }

    internal Vector2 ProjectHeight(Vector2 world, float height) => ProjectToView(Spatial(world, height));

    private Node3D? _townCrests;
    private readonly StandardMaterial3D _townCrestFace = new()
    {
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
        Roughness = 0.92f,
    };

    internal bool HasTownCrests => _townCrests is not null;

    internal void SetTownCrestHeraldry(Texture2D? heraldry)
    {
        if (_townCrests is { } crests && !ReferenceEquals(_townCrestFace.AlbedoTexture, heraldry))
        {
            crests.Visible = heraldry is not null;
            _townCrestFace.AlbedoTexture = heraldry;
        }
    }

    internal void PresentTownCrests(Texture2D? heraldry, IReadOnlyList<Building> buildings, IReadOnlyList<Vector2> gates, bool wagonGates)
    {
        var frames = new List<Transform3D>();
        var faces = new List<Transform3D>();
        var trims = new List<Transform3D>();
        foreach (Building building in buildings)
        {
            Vector2 front = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Vector2 facade = building.Bounds.GetCenter() + front * building.Bounds.Size * new Vector2(0.375f, 0.354f);
            Vector3 outward = new(front.X, 0f, front.Y);
            Vector3 origin = Spatial(facade, Mathf.Min(19f, building.Eave - 5f)) + outward * 0.4f;
            PlaceCrest(origin, front);
        }
        if (!wagonGates)
        {
            foreach (Vector2 gate in gates)
            {
                Vector3 beam = Spatial(gate, 22f);
                PlaceCrest(beam + Vector3.Back * 8.4f, Vector2.Down);
                PlaceCrest(beam + Vector3.Forward * 8.4f, Vector2.Up);
            }
        }

        if (frames.Count == 0)
        {
            return;
        }
        var crests = new Node3D { Visible = heraldry is not null };
        _fortifications.AddChild(crests);
        _townCrests = crests;
        _townCrestFace.AlbedoTexture = heraldry;
        AddFieldInstances(new BoxMesh { Material = WeatheredTimber() ?? FieldMaterial(new Color("#543d30")) },
            frames, crests, castShadows: false);
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#a38353")) }, trims, crests, castShadows: false);
        AddFieldInstances(new QuadMesh { Size = Vector2.One, Material = _townCrestFace }, faces, crests, castShadows: false);

        void PlaceCrest(Vector3 origin, Vector2 front)
        {
            var facing = new Basis(Vector3.Up, Mathf.Atan2(front.X, front.Y));
            frames.Add(new Transform3D(facing.ScaledLocal(new Vector3(8.7f, 10.2f, 0.9f)), origin));
            faces.Add(new Transform3D(facing.ScaledLocal(new Vector3(6.5f, 8.45f, 1f)),
                origin + facing.Z * 0.49f));
            foreach (float side in new[] { -1f, 1f })
            {
                trims.Add(new Transform3D(facing.ScaledLocal(new Vector3(8.9f, 0.55f, 0.98f)),
                    origin + Vector3.Up * (side * 4.85f)));
            }
        }
    }

    private void AddGate(Vector2 centre, float span, Material stone, Material timber, Material ceramic)
    {
        // Keep both pillars outside the opening and put the beam above the walking space.
        float halfSpan = span / 2f;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 pier = centre + new Vector2(side * (halfSpan + 2f), 0f);
            GatePiece(pier, 2f, new Vector3(7f, 4f, 17f), stone);
            GatePiece(pier, 12f, new Vector3(4f, 20f, 14f), timber);
            Vector2 lantern = pier + new Vector2(-side * 2f, 7f);
            GatePiece(lantern, 16f, new Vector3(4f, 6f, 4f), _lanternPaper);
            GatePiece(lantern, 19f, new Vector3(6f, 1.5f, 6f), timber);
            GatePiece(lantern, 13f, new Vector3(5f, 1.5f, 5f), timber);
        }
        GatePiece(centre, 22f, new Vector3(span + 10f, 5f, 16f), timber);
        GatePiece(centre, 25f, new Vector3(span + 14f, 3f, 28f), timber);
        GatePiece(centre, GateRidge, new Vector3(span + 18f, 2f, 3f), ceramic);
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(halfSpan + 10f, ceramic),
            Position = Spatial(centre),
        });
    }

    private readonly record struct RoofMeshKey(Material Material, float HalfWidth, string Style);

    private void AddBuildings(IReadOnlyList<Building> buildings, Shader shader, Material stone, Material timber,
        Material ceramic, Color roofColor, TownStyleDef? style, Func<Vector2, bool>? nearWater = null)
    {
        TownColors? colors = style?.Colors;
        string? roofStyle = style?.Roof;
        bool shells = roofStyle == "shell";
        Color accent = MaterialColor(shells ? "#aba487" : colors?.Accent ?? "#a66b53");
        ShaderMaterial plaster = WallMaterial(shader, MaterialColor(shells ? "#aa9680" : colors?.Wall ?? "#ad8b6b"),
            new Vector2(17f, 14f), stagger: false);
        PaintArchitecture(plaster, TerrainMaterial.PaintedPlaster);
        bool glaze = SurfaceForRoof(roofStyle).Family is RoofFamily.Tile or RoofFamily.Wood || roofStyle == "slate";
        Color marketPigment = roofColor.Lerp(accent, shells ? 0.34f : glaze ? 0.53f : 0.47f);
        Material marketRoof = RoofMaterial(shader, marketPigment.Darkened(glaze ? 0.06f : 0.11f), roofStyle);
        Material houseRoof = RoofMaterial(shader, roofColor.Darkened(glaze ? 0.08f : 0.16f), roofStyle, varyPigment: glaze);
        ShaderMaterial door = WallMaterial(shader, accent.Darkened(0.53f), new Vector2(4f, 21f), stagger: false);
        PaintArchitecture(door, TerrainMaterial.PaintedPine);
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
        var willows = new List<(Vector2 Feet, float Height, uint Seed)>();
        var feltDwellings = new List<Building>();
        var blocks = new Dictionary<Material, List<Transform3D>>();
        var shellRoofs = new Dictionary<Material, List<Transform3D>>();
        var roofMeshes = new Dictionary<RoofMeshKey, ArrayMesh>();
        Material bark = WallMaterial(shader, new Color("#594335"), new Vector2(4f, 21f), stagger: false);
        foreach (Building building in buildings)
        {
            if (building.Shape is StructureShape.Tree or StructureShape.Garden)
            {
                if (building.Shape == StructureShape.Garden)
                {
                    Vector2 size = building.Bounds.Size;
                    GatePiece(building.Bounds.GetCenter(), 1f, new Vector3(size.X - 2f, 2f, (size.Y - 2f) * DepthScale), stone);
                }
                Vector2 centre = building.Bounds.GetCenter();
                uint seed = TownGround.Hash((int)centre.X, (int)centre.Y, 873);
                if (nearWater?.Invoke(centre) == true)
                {
                    willows.Add((centre, 29f + seed % 12, seed));
                }
                else
                {
                    trees.Add((centre, 24f + seed % 11, seed));
                }
                continue;
            }
            if (building.RoofStyle == "felt" && building.Shape is (StructureShape.House or StructureShape.Tavern or StructureShape.Shop))
            {
                feltDwellings.Add(building);
                continue;
            }
            Material roof = building.Open || building.Shape is StructureShape.Tavern or StructureShape.Shop ? marketRoof
                : building.Civic ? ceramic : houseRoof;
            AddBuilding(building, stone, timber, plaster, roof, door, blocks, shellRoofs, roofMeshes);
        }
        foreach ((Material material, List<Transform3D> pieces) in blocks)
        {
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = material }, pieces);
        }
        foreach ((Material material, List<Transform3D> roofs) in shellRoofs)
        {
            AddFieldInstances(ShellRoof(material), roofs);
        }
        if (feltDwellings.Count != 0)
        {
            AddFeltDwellings(feltDwellings, stone, timber, door, houseRoof, ceramic);
        }
        if (style?.Culture.Name == "amanagi")
        {
            AddAmanagiDoorCloth(buildings);
        }
        if (style?.Culture.Name == "haein_tidecourt")
        {
            AddTideCourtMarketShades(buildings, timber);
        }
        AddBroadleafTrees(trees, bark, onField: false);
        AddWillows(willows, onField: false);
    }

    private void AddFeltDwellings(List<Building> buildings, Material stone, Material timber, Material door,
        Material roof, Material canvas)
    {
        var plinths = new List<Transform3D>();
        var curtains = new List<Transform3D>();
        var lowerRoof = new List<Transform3D>();
        var upperRoof = new List<Transform3D>();
        var ties = new List<Transform3D>();
        var vents = new List<Transform3D>();
        var frames = new List<Transform3D>();
        var doors = new List<Transform3D>();
        foreach (Building building in buildings)
        {
            Vector2 centre = building.Bounds.GetCenter();
            float width = building.Bounds.Size.X;
            float depth = building.Bounds.Size.Y * DepthScale;
            float eave = building.Eave * 0.88f;
            float lift = building.RoofHeight - eave - 3f;
            Place(plinths, centre, 1.2f, new Vector3(width, 2.4f, depth));
            Place(curtains, centre, eave * 0.5f + 2.4f, new Vector3(width * 0.85f, eave, depth * 0.84f));
            Place(lowerRoof, centre, eave + 2.4f + lift * 0.225f, new Vector3(width, lift * 0.45f, depth));
            Place(upperRoof, centre, eave + 2.4f + lift * 0.725f, new Vector3(width, lift * 0.55f, depth));
            Place(ties, centre, eave * 0.73f + 2.4f, new Vector3(width * 0.88f, 1.5f, depth * 0.87f));
            Place(ties, centre, eave * 0.26f + 2.4f, new Vector3(width * 0.88f, 1.15f, depth * 0.87f));
            Place(vents, centre, building.RoofHeight - 0.6f, new Vector3(width * 0.22f, 1.2f, depth * 0.22f));

            Vector2 facing = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Vector2 entry = centre + facing * building.Bounds.Size * 0.427f;
            Vector3 frame = facing.X == 0f ? new Vector3(10.3f, 11.7f, 1.9f) : new Vector3(1.9f, 11.7f, 10.3f);
            Vector3 leaf = facing.X == 0f ? new Vector3(7.2f, 9.2f, 1.05f) : new Vector3(1.05f, 9.2f, 7.2f);
            Place(frames, entry, 8.0f, frame);
            Place(doors, entry + facing * 1.1f, 7.5f, leaf);
        }

        AddFieldInstances(Ring(stone), plinths);
        AddFieldInstances(Ring(canvas), curtains);
        AddFieldInstances(Ring(roof, top: 0.36f), lowerRoof);
        AddFieldInstances(Ring(roof, top: 0.092f, bottom: 0.36f), upperRoof);
        AddFieldInstances(Ring(timber), ties, castShadows: false);
        AddFieldInstances(Ring(door), vents);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, frames);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = door }, doors);

        void Place(List<Transform3D> batch, Vector2 at, float height, Vector3 size) =>
            batch.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(at, height)));

        static CylinderMesh Ring(Material material, float top = 0.5f, float bottom = 0.5f) =>
            new() { Height = 1f, TopRadius = top, BottomRadius = bottom, RadialSegments = 16, Rings = 1, Material = material };
    }

    private void AddBuilding(Building building, Material stone, Material timber, Material plaster, Material ceramic, Material door,
        Dictionary<Material, List<Transform3D>> blocks, Dictionary<Material, List<Transform3D>> shellRoofs,
        Dictionary<RoofMeshKey, ArrayMesh> roofMeshes)
    {
        Rect2 lot = building.Bounds;
        Vector2 centre = lot.GetCenter();
        float width = lot.Size.X;
        float depth = lot.Size.Y * DepthScale;
        float heightScale = building.Ridge / GateRidge;
        float eave = building.Eave;
        string roofStyle = building.RoofStyle;
        Piece(centre, 1.5f, new Vector3(width, 3f, depth), stone);
        if (!building.Open)
        {
            Piece(centre, 3f + eave / 2f, new Vector3(width * 0.74f, eave, depth * 0.70f), plaster);
            Vector2 front = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Vector2 porch = centre + front * lot.Size * new Vector2(0.375f, 0.354f);
            bool xFacade = front.X == 0f;
            float frontWidth = xFacade ? width : depth;
            Vector2 across = new(-front.Y, front.X);
            float doorWidth = building.Civic ? 10f : 7f;
            Piece(porch, 8.5f, FaceSize(doorWidth + 2.5f, 12f, 1.8f), timber);
            Piece(porch + front * 0.45f, 8.3f, FaceSize(doorWidth, 10.3f, 1.1f), door);
            Piece(porch + front * 0.6f, 14.8f, FaceSize(doorWidth + 3f, 1.4f, 2.5f), timber);
            if (roofStyle == "curved_tile" && (building.Civic || building.Shape is StructureShape.Shop or StructureShape.Tavern))
            {
                // The stone step leads into a deep lintel, with timber arms carrying the eave.
                Piece(porch + front * 2.4f, 1.15f, FaceSize(doorWidth + 4.6f, 2.3f, 4.6f), stone);
                Piece(porch + front * 1.55f, 2.05f, FaceSize(doorWidth + 2.8f, 1.7f, 2.9f), stone);
                Piece(porch + front * 0.4f, eave - 1.65f, FaceSize(frontWidth * 0.74f, 1.45f, 2.7f), timber);
                float reach = Mathf.Min(doorWidth * 0.78f, frontWidth * 0.30f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 brace = porch + across * (reach * side);
                    Piece(brace + front * 0.4f, eave - 5.0f, FaceSize(1.8f, 5.1f, 2.8f), timber);
                    Piece(brace + front * 1.1f, eave - 3.45f, FaceSize(2.65f, 1.4f, 4.1f), timber);
                    Piece(brace + front * 1.8f, eave - 2.10f, FaceSize(3.3f, 1.4f, 5.35f), timber);
                }
            }

            if (frontWidth >= 27f)
            {
                float reach = Mathf.Clamp(frontWidth * 0.23f, 7.5f, 16f);
                float paneWidth = building.Civic ? 7.5f : 5.8f;
                RoofFamily family = SurfaceForRoof(roofStyle).Family;
                bool lattice = roofStyle == "curved_tile";
                bool shutters = family is RoofFamily.Living or RoofFamily.Thatch;
                Vector2 paneAcross = xFacade ? across : across / DepthScale;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 window = porch + across * (reach * side);
                    Piece(window, 12.7f, FaceSize(paneWidth + 2f, 6.6f, 1.75f), timber);
                    Piece(window + front * 0.5f, 12.7f, FaceSize(shutters ? paneWidth * 0.62f : paneWidth, 5.1f, 1.25f), TownWindowPaper(lattice));
                    Vector2 frontOfPane = window + front;
                    if (lattice)
                    {
                        float bar = paneWidth * 0.17f;
                        Piece(frontOfPane - paneAcross * bar, 12.7f, FaceSize(0.47f, 5.1f, 0.81f), timber);
                        Piece(frontOfPane + paneAcross * bar, 12.7f, FaceSize(0.47f, 5.1f, 0.81f), timber);
                    }
                    else if (shutters)
                    {
                        float panel = paneWidth * 0.36f;
                        Piece(frontOfPane - paneAcross * panel, 12.68f, FaceSize(1.65f, 5.55f, 1.28f), door);
                        Piece(frontOfPane + paneAcross * panel, 12.68f, FaceSize(1.65f, 5.55f, 1.28f), door);
                    }
                    else
                    {
                        Piece(frontOfPane, 12.7f, FaceSize(0.75f, 5.0f, 1.0f), timber);
                        Piece(frontOfPane, 12.7f, FaceSize(paneWidth, 0.66f, 1.0f), timber);
                    }
                    Piece(window + front * 1.05f, 9.45f, FaceSize(paneWidth + 2.3f, 1.1f, 2.75f), stone);
                }
            }

            Vector3 FaceSize(float length, float height, float thick) => xFacade
                ? new Vector3(length, height, thick) : new Vector3(thick, height, length);
        }
        for (int i = 0; i < 4; i++)
        {
            var corner = new Vector2((i & 1) == 0 ? -0.42f : 0.42f, i < 2 ? -0.42f : 0.42f) * lot.Size;
            Piece(centre + corner, 3f + eave / 2f, new Vector3(3f, eave, 3f), timber);
        }
        float fascia = eave + (roofStyle == "curved_tile" ? 0.75f : 2f);
        Piece(centre, fascia, new Vector3(width + 4f, 3f, depth + 4f), timber);
        if (roofStyle == "flat")
        {
            Piece(centre, eave + 4f, new Vector3(width + 6f, 3f, depth + 6f), ceramic);
            return;
        }
        if (roofStyle == "shell")
        {
            if (!shellRoofs.TryGetValue(ceramic, out List<Transform3D>? roofs))
            {
                roofs = new List<Transform3D>();
                shellRoofs.Add(ceramic, roofs);
            }
            var size = new Vector3(width * 0.5f + 3f, building.Ridge - eave, depth * 0.5f + 3f);
            roofs.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(centre, eave + 3f)));
            return;
        }
        if (roofStyle is "dome" or "felt")
        {
            float lift = (building.Ridge - eave) * (roofStyle == "felt" ? 0.72f : 1f);
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1f, Height = 2f, IsHemisphere = true, RadialSegments = 12, Rings = 6, Material = ceramic },
                Position = Spatial(centre, eave + 3f),
                Scale = new Vector3(width / 2f + 3f, lift, depth / 2f + 3f),
            });
            return;
        }
        bool roofTurns = building.Facing is Facing.East or Facing.West;
        float roofWidth = roofTurns ? depth : width;
        float roofDepth = roofTurns ? width : depth;
        var key = new RoofMeshKey(ceramic, roofWidth / 2f + 4f, roofStyle);
        if (!roofMeshes.TryGetValue(key, out ArrayMesh? mesh))
        {
            mesh = roofStyle == "hide" ? HideRoof(key.HalfWidth, ceramic)
                : GateRoof(key.HalfWidth, ceramic, curved: roofStyle == "curved_tile");
            roofMeshes.Add(key, mesh);
        }

        // The geometry is shared, but each building's bounds can still be culled on its own.
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            Position = Spatial(centre, 3f),
            Rotation = Vector3.Up * (roofTurns ? Mathf.Pi / 2f : 0f),
            Scale = new Vector3(1f, heightScale, (roofDepth + 8f) / 38f),
        });
        Vector3 crest = roofTurns ? new Vector3(3f, 1.2f, roofWidth + 3.5f) : new Vector3(roofWidth + 3.5f, 1.2f, 3f);
        Piece(centre, building.Ridge + 3.25f, crest, ceramic);

        void Piece(Vector2 at, float height, Vector3 size, Material material)
        {
            if (!blocks.TryGetValue(material, out List<Transform3D>? pieces))
            {
                pieces = new List<Transform3D>();
                blocks.Add(material, pieces);
            }
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(at, height)));
        }
    }

    private void GatePiece(Vector2 centre, float height, Vector3 size, Material material)
    {
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = material },
            Position = Spatial(centre, height),
        });
    }

    private static ArrayMesh ShellRoof(Material shell)
    {
        var roof = FieldSurface();
        roof.SetMaterial(shell);
        const int sectors = 36;
        const int panels = 6;
        for (int sector = 0; sector < sectors; sector++)
        {
            float first = sector * Mathf.Tau / sectors;
            float next = (sector + 1) * Mathf.Tau / sectors;
            for (int panel = 1; panel < panels; panel++)
            {
                float inside = panel / (float)panels;
                float outside = (panel + 1) / (float)panels;
                AddQuad(roof, Point(first, outside), Point(next, outside), Point(first, inside), Point(next, inside), flip: false);
            }
            roof.AddVertex(Point(first, 1f / panels));
            roof.AddVertex(Point(next, 1f / panels));
            roof.AddVertex(Vector3.Up);
        }
        roof.GenerateNormals();
        roof.Index();
        return roof.Commit();

        static Vector3 Point(float angle, float radius)
        {
            float rib = Mathf.Cos(angle * 9f);
            float hem = radius * (1f + rib * 0.026f * radius);
            float dome = Mathf.Sqrt(1f - radius * radius);
            float arch = dome + rib * radius * dome * 0.22f;
            return new Vector3(Mathf.Cos(angle) * hem, arch, Mathf.Sin(angle) * hem);
        }
    }

    private static ArrayMesh HideRoof(float halfWidth, Material hide)
    {
        var roof = FieldSurface();
        roof.SetMaterial(hide);
        const int panels = 7;
        float[] depth = { -22f, -18f, -11f, -5f, 0f, 5f, 11f, 18f, 22f };
        float[] rib = { 29.3f, 30.3f, 34.4f, 39.8f, GateRidge, 39.8f, 34.4f, 30.3f, 29.3f };
        for (int column = 0; column < panels; column++)
        {
            for (int row = 0; row < depth.Length - 1; row++)
            {
                AddQuad(roof, Point(column, row), Point(column + 1, row), Point(column, row + 1), Point(column + 1, row + 1), flip: false);
            }
        }
        roof.GenerateNormals();
        return roof.Commit();

        Vector3 Point(int column, int row)
        {
            float across = (column / (float)panels) * 2f - 1f;
            float lower = Mathf.Abs(depth[row]) / 22f;
            float sag = Mathf.Abs(across) * Mathf.Abs(across) * (0.62f + lower * 1.60f);
            float strip = Mathf.Sin(column * 2.3f) * lower * 0.55f;
            return new Vector3(halfWidth * across, rib[row] - sag + strip, depth[row]);
        }
    }

    private static ArrayMesh GateRoof(float halfWidth, Material ceramic, bool curved = true)
    {
        var roof = new SurfaceTool();
        roof.Begin(Mesh.PrimitiveType.Triangles);
        roof.SetMaterial(ceramic);
        // Short outer eaves turn back up, and the ends of the ridge and eaves lift.
        float[] depth = { -19f, -15f, -7f, 0f, 7f, 15f, 19f };
        float[] height = curved ? new[] { 30f, 27f, 33f, GateRidge, 33f, 27f, 30f }
            : new[] { 27f, 30f, 37f, GateRidge, 37f, 30f, 27f };
        float[] x = { -halfWidth, -halfWidth + 6f, halfWidth - 6f, halfWidth };
        // A tiled roof has a lip and a visible underside when seen from a low angle.
        Vector3 thickness = Vector3.Up * (curved ? 1.75f : 1.35f);
        Vector3 Point(int column, int row) => new(x[column], height[row] + (curved && column is 0 or 3 ? 2f : 0f), depth[row]);
        for (int column = 0; column < x.Length - 1; column++)
        {
            for (int row = 0; row < depth.Length - 1; row++)
            {
                Vector3 a = Point(column, row);
                Vector3 b = Point(column + 1, row);
                Vector3 c = Point(column, row + 1);
                Vector3 d = Point(column + 1, row + 1);
                Quad(a, b, c, d);
                Quad(b - thickness, a - thickness, d - thickness, c - thickness);
                if (row == 0)
                {
                    Quad(b, a, b - thickness, a - thickness);
                }
                if (row == depth.Length - 2)
                {
                    Quad(c, d, c - thickness, d - thickness);
                }
                if (column == 0)
                {
                    Quad(a, c, a - thickness, c - thickness);
                }
                if (column == x.Length - 2)
                {
                    Quad(d, b, d - thickness, b - thickness);
                }
            }
        }
        roof.Index();
        return roof.Commit();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // Godot considers clockwise triangles front-facing.
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            roof.SetNormal(normal);
            roof.AddVertex(a);
            roof.AddVertex(b);
            roof.AddVertex(c);
            roof.AddVertex(b);
            roof.AddVertex(d);
            roof.AddVertex(c);
        }
    }
}
