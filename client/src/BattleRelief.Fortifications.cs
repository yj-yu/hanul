using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private const string SiegeStoneShader = """
        shader_type spatial;
        render_mode diffuse_toon, specular_disabled;
        uniform vec4 pigment : source_color;
        uniform vec2 course = vec2(9.0, 4.3);
        varying vec3 world_at;
        varying vec3 world_normal;

        void vertex() {
            world_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
        }

        void fragment() {
            vec3 axis = abs(world_normal);
            vec2 at = axis.y > 0.68 ? world_at.xz : vec2(axis.x > axis.z ? world_at.z : world_at.x, world_at.y);
            vec2 brick = at / course;
            float row = floor(brick.y);
            brick.x += mod(row, 2.0) * 0.5;
            vec2 edge = 0.5 - abs(fract(brick) - 0.5);
            float aa = clamp(length(fwidth(brick)), 0.026, 0.30);
            float seam = (1.0 - smoothstep(0.027, 0.064 + aa, min(edge.x, edge.y))) * (1.0 - aa * 1.65);
            float chip = fract(sin(dot(floor(brick), vec2(17.3, 93.7))) * 4231.9);
            float grain = 0.5 + 0.5 * sin(at.x * 1.41 + cos(at.y * 0.78)) * cos(at.y * 1.12 + at.x * 0.46);
            float falloff = smoothstep(0.12, 0.82, dot(world_normal, normalize(vec3(-0.49, 0.72, -0.40))));
            vec3 face_tone = mix(vec3(0.77, 0.84, 0.94), vec3(1.23, 1.12, 0.94), falloff);
            ALBEDO = face_tone * pigment.rgb * (0.81 + chip * 0.18 + grain * (0.06 - aa * 0.12)) * (1.0 - seam * 0.32);
            ROUGHNESS = 0.94;
        }
        """;

    private Node3D? _siegeWallRoot;
    private static readonly Vector3 SiegeWallRise = new(0.54f, 1f, 0f);
    private Node3D? _siegeGateLeaves;
    private Node3D? _siegeGateCracks;
    private Node3D? _siegeGateTimbers;
    private int _siegeGateCondition = -1;
    internal bool HasSiegeWalls => _siegeWallRoot is not null;
    internal Vector2? SiegeGateHealthAnchor { get; private set; }

    internal void PresentSiegeWalls(BattleWorld world)
    {
        if (_siegeWallRoot is { } previous)
        {
            RemoveGroundedRoot(previous);
        }
        _siegeWallRoot = _siegeGateLeaves = _siegeGateCracks = _siegeGateTimbers = null;
        _wallFooting = [];
        BeginTerrainTroops();
        CommitTerrainTroops();
        _siegeGateCondition = -1;
        SiegeGateHealthAnchor = null;
        if (!world.IsSiege)
        {
            return;
        }

        Battlefield field = world.Field;
        int mainFace = world.WallFaceX(field.Size / 2);
        if (mainFace < 0)
        {
            return;
        }

        Node3D walls = CreateGroundedRoot();
        _siegeWallRoot = walls;
        SetWallFooting(world);
        const int tile = BattleScene.PixelsPerTile;
        BattleWalls.WallPalette palette = BattleWalls.PaletteFor(field.Terrain);
        var shader = new Shader { Code = SiegeStoneShader };
        Mesh contact = SceneryMesh(Scenery.Shadow);
        Mesh masonry = Box(Stone(palette.Stone, new Vector2(10.5f, 4.6f)));
        Mesh border = Box(Stone(palette.Walk, new Vector2(8.5f, 4.0f)));
        Mesh timber = Box(Solid(new Color("#785637")));
        Mesh iron = Box(Solid(new Color("#3b3932")));
        Mesh trim = Box(Solid(palette.RoofDark));
        Mesh roof = new PrismMesh { Size = Vector3.One, Material = Stone(palette.Roof, new Vector2(4.7f, 3.8f)) };
        Mesh stake = new CylinderMesh
        {
            Height = 1f, TopRadius = 0.20f, BottomRadius = 0.5f, RadialSegments = 6,
            Material = Solid(new Color("#756045")),
        };
        var batches = new Dictionary<(int Zone, Mesh Mesh), List<GroundedTransform>>();
        var posterns = world.PosternRows.ToHashSet();
        int gateTop = -1;
        int gateBottom = -1;
        int gateInside = -1;
        for (int row = 0; row < field.Size; row++)
        {
            int face = world.WallFaceX(row);
            int inside = world.WallInsideX(row);
            if (face < 0 || inside <= face)
            {
                continue;
            }
            if (field.At(face, row) == Ground.Gate)
            {
                gateTop = gateTop < 0 ? row : gateTop;
                gateBottom = row + 1;
                gateInside = inside;
                continue;
            }

            float front = face * tile;
            float depth = (inside - face) * tile;
            Vector2 at = new(front + depth * 0.5f, (row + 0.5f) * tile);
            bool palisade = inside - face == 1 && field.Terrain is Terrain.Forest or Terrain.Jungle;
            float wallHeight = SiegeWallHeight(field.Terrain, inside - face);
            if (row % 2 == 0)
            {
                Batch(contact, new Vector2(front - 3.0f, at.Y), 0.15f,
                    new Vector3(16.9f + wallHeight * 0.29f, 1f, tile * MeshStretch * 2.52f));
            }
            if (palisade)
            {
                Batch(timber, at, 4.2f, new Vector3(depth - 1.4f, 8.4f, tile * MeshStretch + 0.2f));
                for (int pole = 0; pole < 4; pole++)
                {
                    float lift = 14.8f + Mathf.Sin(row * 2.1f + pole * 1.5f) * 2.4f;
                    Batch(stake, at + new Vector2(-depth * 0.32f, (pole - 1.5f) * 4f), lift * 0.48f,
                        new Vector3(4.1f, lift, 4.9f));
                }
            }
            else
            {
                Batch(masonry, at, (wallHeight - 1.1f) * 0.5f, new Vector3(depth, wallHeight + 1.1f, tile * MeshStretch + 0.12f));
                Batch(border, at, wallHeight, new Vector3(depth + 1.55f, 1.5f, tile * MeshStretch + 0.11f));
                Batch(masonry, at + Vector2.Left * (depth * 0.5f - 2.75f), wallHeight + 3.25f,
                    new Vector3(6.8f, 6.5f, tile * 0.55f * MeshStretch));
                Batch(border, at + Vector2.Right * (depth * 0.5f - 1.7f), wallHeight + 1.6f,
                    new Vector3(3.7f, 3.2f, tile * MeshStretch + 0.12f));
            }
            if (posterns.Contains(row))
            {
                Batch(timber, new Vector2(front - 0.35f, at.Y), 5.75f, new Vector3(1.32f, 11.5f, 8.8f));
                Batch(iron, new Vector2(front - 1.08f, at.Y), 7.35f, new Vector3(0.43f, 1.11f, 9f));
            }
            if (face < mainFace && world.WallFaceX(row - 1) == face && world.WallFaceX(row - 2) != face)
            {
                Tower(at, depth, 30f);
            }
        }

        if (gateTop >= 0 && gateInside > mainFace)
        {
            float front = mainFace * tile;
            float depth = (gateInside - mainFace) * tile;
            float midX = front + depth * 0.5f;
            float gateLength = (gateBottom - gateTop) * tile;
            float y = gateTop * tile + gateLength * 0.5f;
            float lift = depth >= 40f ? 26f : 22f;
            Tower(new Vector2(midX, (gateTop - 0.66f) * tile), depth + 4.8f, lift + 9f);
            Tower(new Vector2(midX, (gateBottom + 0.66f) * tile), depth + 4.8f, lift + 9f);
            Batch(masonry, new Vector2(midX, y), lift + 3.3f, new Vector3(depth + 5.6f, 6.3f, gateLength * MeshStretch));
            Batch(border, new Vector2(midX, y), lift + 7.0f, new Vector3(depth + 7.0f, 1.5f, gateLength * MeshStretch + 1.1f));
            SiegeGateHealthAnchor = new Vector2(front - 8f, gateTop * tile - tile * 3f - 10f);

            _siegeGateLeaves = new Node3D();
            _siegeGateCracks = new Node3D();
            _siegeGateTimbers = new Node3D();
            walls.AddChild(_siegeGateLeaves);
            walls.AddChild(_siegeGateCracks);
            walls.AddChild(_siegeGateTimbers);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 panel = new(front + 2.1f, y + side * gateLength * 0.25f);
                Piece(_siegeGateLeaves, timber, panel, lift * 0.49f, new Vector3(4.2f, lift, gateLength * 0.48f * MeshStretch));
                for (int ironRow = 0; ironRow < 3; ironRow++)
                {
                    Piece(_siegeGateLeaves, iron, panel + Vector2.Left * 2.2f, 4.1f + ironRow * (lift * 0.28f),
                        new Vector3(0.68f, 1.2f, gateLength * 0.48f * MeshStretch));
                }
                Piece(_siegeGateCracks, iron, panel + Vector2.Left * 2.6f, lift * (0.51f + side * 0.11f),
                    new Vector3(0.64f, 6.8f, 2.1f), new Basis(Vector3.Right, side * 0.63f));
                for (int plank = 0; plank < 3; plank++)
                {
                    Vector2 wreck = new(front - 1.7f - plank * 2.0f, panel.Y + (plank - 1) * gateLength * 0.10f);
                    Piece(_siegeGateTimbers, timber, wreck, 1.3f + plank * 0.21f, new Vector3(12.8f, 2.2f, 3.1f),
                        new Basis(Vector3.Up, side * (plank * 0.38f + 0.39f)));
                }
            }
        }

        foreach (var (key, placements) in batches)
        {
            AddGroundedBatch(walls, key.Mesh, placements);
        }
        SyncSiegeWalls(world);
        RefreshTerrain();

        void Batch(Mesh mesh, Vector2 at, float height, Vector3 scale)
        {
            var key = (Mathf.FloorToInt(at.Y / (tile * 16f)), mesh);
            if (!batches.TryGetValue(key, out List<GroundedTransform>? transforms))
            {
                transforms = new List<GroundedTransform>();
                batches.Add(key, transforms);
            }
            transforms.Add(Placement(at, height, scale, Basis.Identity));
        }

        void Tower(Vector2 at, float depth, float height)
        {
            float width = Mathf.Max(21f, depth + 6.3f);
            Batch(masonry, at, height * 0.48f, new Vector3(width, height, 25f * MeshStretch));
            Batch(border, at, height * 0.78f, new Vector3(width + 1.9f, 2.3f, 27f * MeshStretch));
            Batch(trim, at, height - 0.5f, new Vector3(width + 6.0f, 1.8f, 32f * MeshStretch));
            Batch(roof, at, height + 5.1f, new Vector3(width + 7.1f, 10.0f, 33f * MeshStretch));
            Batch(trim, at, height + 10.0f, new Vector3(1.85f, 1.4f, 33.7f * MeshStretch));
        }

        ShaderMaterial Stone(Color color, Vector2 course)
        {
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("pigment", color);
            material.SetShaderParameter("course", course);
            return material;
        }
    }

    private static float SiegeWallHeight(Terrain terrain, int depth) =>
        depth == 1 && terrain is Terrain.Forest or Terrain.Jungle ? 14f : 17.5f + (depth - 1) * 2f;

    internal void SyncSiegeWalls(BattleWorld world)
    {
        if (_siegeGateLeaves is null || _siegeGateCracks is null || _siegeGateTimbers is null)
        {
            return;
        }

        int condition = !world.GateStands ? 2 : world.GateHp * 2 < world.GateStartingHp ? 1 : 0;
        if (condition == _siegeGateCondition)
        {
            return;
        }
        _siegeGateCondition = condition;
        _siegeGateLeaves.Visible = condition < 2;
        _siegeGateCracks.Visible = condition == 1;
        _siegeGateTimbers.Visible = condition == 2;
        RefreshTerrain();
    }

    private GroundedTransform Placement(Vector2 at, float height, Vector3 scale, Basis basis)
    {
        // Keep the footprint on the tactical grid and expose the tall structures' lit side.
        var angle = new Basis(Vector3.Right, SiegeWallRise, Vector3.Back);
        float elevation = HeightAt(at);
        var transform = new Transform3D((angle * basis).ScaledLocal(scale), RestGroundPosition(at, elevation) + SiegeWallRise * height);
        return new GroundedTransform(transform, elevation);
    }

    private void Piece(Node3D parent, Mesh mesh, Vector2 at, float height, Vector3 scale, Basis? basis = null)
    {
        GroundedTransform pose = Placement(at, height, scale, basis ?? Basis.Identity);
        var node = new MeshInstance3D { Mesh = mesh, Transform = Lift(pose) };
        parent.AddChild(node);
        if (pose.Elevation != 0f)
        {
            _groundedModels[_siegeWallRoot!].Pieces.Add((node, pose));
        }
    }

    private static BoxMesh Box(Material material) => new() { Size = Vector3.One, Material = material };

    private static StandardMaterial3D Solid(Color color) => new()
    {
        AlbedoColor = color, Roughness = 0.93f, DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
    };
}
