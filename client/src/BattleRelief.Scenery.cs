using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private enum Scenery
    {
        Trunk, Birch, Leaf, GoldenLeaf, Blossoms, WillowCrown, WillowSpray,
        Pine, FrostedPine, PineBough, FirBough, Stone, Boulder, Crag, HillCrag,
        BankStone, LowWall, BankMoss, ShoreLeaves, ShoreFan, Stump, Reed, Cactus, Shadow, WillowTrunk, ConiferTrunk,
        CompactLeaf, CompactGold, CompactBlossoms, CompactPine, CompactFir, CompactWillow,
        FieldGrass, FieldFlowers, FieldDryGrass, FieldLilies, FieldShrub, FieldMushrooms, SwordGrass, Bramble, WindPine,
        BlueSlate, FrostSlate, Quartz, MountainPine,
    }

    private Node3D? _scenery;
    private ImageTexture? _stoneGrain;

    internal void PresentScenery(List<GroundArt.Decoration> decor, Battlefield field, BattleLighting lighting)
    {
        if (_scenery is { } previous)
        {
            RemoveGroundedRoot(previous);
        }
        _scenery = CreateGroundedRoot();
        // Keep scenery bounded in a grand battle and let the viewport cull chunks off-camera.
        const int chunk = 768;
        bool distantScenery = _groundStride >= 320;
        // Use the lighter crowns on low graphics without thinning the woods
        // or dropping contact shadows and troop cover on regular fields.
        bool simpleCrowns = distantScenery || GameOptions.LowGraphics;
        bool meadow = !simpleCrowns && field.Terrain is Terrain.Plain or Terrain.Hills or Terrain.River or Terrain.Forest;
        ArrayMesh? grass = meadow ? PropMeshes.Journey("sword-grass") : null;
        ArrayMesh? shrub = meadow ? PropMeshes.Journey("bramble") : null;
        ArrayMesh? pine = meadow ? PropMeshes.Journey("pass-pine") : null;
        float woodlandScale = field.Terrain == Terrain.Forest ? 1.34f : 1f;
        int modelBudget = distantScenery ? 1200 : 4200;
        int stride = Math.Max(1, (decor.Count + modelBudget - 1) / modelBudget);
        const int compactTreeBudget = 3600;
        const int compactPropBudget = 1800;
        int treeCount = stride > 1 ? decor.Count(static piece => IsSceneryTree(piece.Name)) : 0;
        int propCount = stride > 1 ? decor.Count(static piece => IsSmallScenery(piece.Name)) : 0;
        int treeCredit = 0;
        int propCredit = 0;
        int order = -1;
        Vector3 sunDirection = lighting.Direction;
        Vector2 shadeDirection = new Vector2(-sunDirection.X, -sunDirection.Z).Normalized();
        float shadeLength = Mathf.Clamp(new Vector2(sunDirection.X, sunDirection.Z).Length() / sunDirection.Y, 0.4f, 2.4f);
        float shadeYaw = Mathf.Atan2(-shadeDirection.Y, shadeDirection.X);
        var batches = new Dictionary<(int X, int Y, Scenery Shape), List<GroundedTransform>>();
        if (field.Terrain == Terrain.Mountain) AddHighland(decor, field, batches, chunk);
        decor.RemoveAll(piece =>
        {
            order++;
            bool compact = order % stride != 0;
            bool compactTree = compact && IsSceneryTree(piece.Name);
            bool compactProp = compact && IsSmallScenery(piece.Name);
            if (compact && !compactTree && !compactProp)
            {
                return false;
            }
            if (compactTree && treeCount > compactTreeBudget)
            {
                treeCredit += compactTreeBudget;
                if (treeCredit < treeCount)
                {
                    // Spread the compact models across dense groves without retaining flat tree cut-outs.
                    return true;
                }
                treeCredit -= treeCount;
            }
            if (compactProp && propCount > compactPropBudget)
            {
                propCredit += compactPropBudget;
                if (propCredit < propCount)
                {
                    return true;
                }
                propCredit -= propCount;
            }
            Vector3 root = RestGroundPosition(piece.Feet, HeightAt(piece.Feet));
            int column = Mathf.FloorToInt(piece.Feet.X / chunk);
            int row = Mathf.FloorToInt(piece.Feet.Y / chunk);
            float variation = 0.5f + 0.5f * Mathf.Sin(piece.Feet.X * 0.413f + piece.Feet.Y * 0.638f);
            float turn = variation * Mathf.Tau;
            if (compactTree)
            {
                CompactTree();
                return true;
            }
            if (compactProp)
            {
                SmallProp();
                return true;
            }

            switch (piece.Name)
            {
                case "oak":
                case "maple":
                case "birch":
                case "cherry":
                case "mangrove":
                case "acacia":
                case "baobab":
                    float height = (16f + variation * 8.5f) * woodlandScale;
                    float width = 9.8f * Mathf.Sqrt(woodlandScale);
                    RegisterTroopCover(piece.Feet, height);
                    Scenery leaf = piece.Name == "maple" ? Scenery.GoldenLeaf
                        : piece.Name == "cherry" ? Scenery.Blossoms : Scenery.Leaf;
                    Scenery bark = piece.Name == "birch" ? Scenery.Birch : Scenery.Trunk;
                    Place(bark, new Vector3(0f, height * 0.36f, 0f), new Vector3(2.1f, height * 0.75f, 2.1f));
                    for (int i = 0; i < (simpleCrowns ? 2 : 4); i++)
                    {
                        float angle = turn + i * 2.4f;
                        Vector2 spread = Vector2.FromAngle(angle) * (i == 0 ? 1.2f : width * 0.39f);
                        float lift = height + (i == 0 ? 1.8f : -(i % 2) * 2.7f);
                        if (woodlandScale > 1f || meadow)
                        {
                            // Break the round outline in the outlying woods as well as in deep forest.
                            Scenery spray = leaf == Scenery.GoldenLeaf ? Scenery.CompactGold
                                : leaf == Scenery.Blossoms ? Scenery.CompactBlossoms : Scenery.CompactLeaf;
                            float layer = i == 0 ? 1f : 0.63f;
                            Place(spray, new Vector3(spread.X, lift - 4f * layer, spread.Y),
                                new Vector3(width * 1.85f, 14f, width * 1.74f) * layer, turn + i * 1.57f);
                        }
                        else
                        {
                            Place(leaf, new Vector3(spread.X, lift, spread.Y),
                                new Vector3(width * (1.12f - i * 0.07f), 8f - i * 0.45f, width * 0.94f));
                        }
                    }
                    CastTreeShade(height, width * 1.55f);
                    CastContact(0f, width * 1.12f, width);
                    break;
                case "willow":
                    RegisterTroopCover(piece.Feet, 31f);
                    Willow(23f + variation * 8f);
                    break;
                case "palm":
                    float canopy = 15f + variation * 7f;
                    RegisterTroopCover(piece.Feet, canopy);
                    Place(Scenery.Trunk, new Vector3(0f, canopy * 0.46f, 0f), new Vector3(1.7f, canopy, 1.7f));
                    for (int i = 0; i < (distantScenery ? 3 : 5); i++)
                    {
                        float angle = i * Mathf.Tau / 5f;
                        var arm = new Vector3(Mathf.Cos(angle) * 4.2f, canopy - (i % 2) * 1.5f, -Mathf.Sin(angle) * 4.2f);
                        Place(Scenery.Leaf, arm, new Vector3(13.4f, 2.6f, 3.1f), angle);
                    }
                    CastTreeShade(canopy, 11f);
                    break;
                case "pine":
                case "fir_snow":
                    float coniferHeight = (22f + variation * 9.5f) * woodlandScale;
                    RegisterTroopCover(piece.Feet, coniferHeight);
                    Conifer(coniferHeight, piece.Name == "fir_snow");
                    break;
                case "dead_tree":
                    Place(Scenery.Trunk, new Vector3(0f, 6.5f, 0f), new Vector3(3.7f, 13f, 3.2f));
                    break;
                case "stump":
                    Place(Scenery.Stump, Vector3.Zero, new Vector3(3.8f, 3.7f + variation, 3.3f));
                    CastContact(0f, 6f, 5f);
                    break;
                case "bush":
                case "berry_bush":
                case "thicket":
                    if (shrub != null)
                    {
                        Place(Scenery.Bramble, Vector3.Zero, Vector3.One * (.76f + variation * .41f));
                        CastContact(0f, 9f, 6f);
                        break;
                    }
                    Place(Scenery.Leaf, new Vector3(-2.7f, 2.3f, 0.3f), new Vector3(7f, 5.4f, 6f));
                    Place(Scenery.Leaf, new Vector3(2.9f, 2.1f, -0.6f), new Vector3(6f, 4.2f, 5.7f));
                    break;
                case "rock":
                case "boulder":
                case "scree":
                case "standing_stones":
                    float mass = piece.Name == "boulder" ? 1.65f : 0.76f + variation * 0.38f;
                    Scenery stone = piece.Name == "boulder" ? Scenery.Boulder : Scenery.Stone;
                    float rockHeight = piece.Name == "standing_stones" ? 8.2f : 4.7f;
                    Place(stone, Vector3.Zero, new Vector3(8.1f, rockHeight, 6.7f) * mass);
                    Place(Scenery.Stone, new Vector3(5.6f, 0f, 2.5f), new Vector3(4.2f, 2.35f, 3.3f) * mass, 1.4f);
                    CastContact(1.5f, 13f * mass, 8.6f * mass);
                    break;
                case "reeds":
                    for (int i = 0; i < 4; i++)
                    {
                        float rise = 3f + (i % 3) * 1.8f + variation;
                        Place(Scenery.Reed, new Vector3(i * 1.7f - 2.9f, rise * 0.5f, (i % 2) * 2.7f),
                            new Vector3(0.66f, rise, 0.72f));
                    }
                    break;
                case "cactus":
                    Place(Scenery.Cactus, new Vector3(0f, 4.35f, 0f), new Vector3(2.8f, 8.7f, 2.65f));
                    Place(Scenery.Cactus, new Vector3(1.8f, 3.4f, -0.5f), new Vector3(2.4f, 4.3f, 2.1f));
                    break;
                case "mossy_log":
                case "mushrooms":
                case "tall_grass":
                case "flowers":
                case "cactus_flower":
                case "dry_bush":
                case "lily":
                    SmallProp();
                    break;
                default:
                    return false;
            }
            return true;

            void SmallProp()
            {
                float size = 0.83f + variation * 0.29f;
                if (!compact && grass != null && piece.Name is "flowers" or "tall_grass")
                {
                    Place(Scenery.SwordGrass, Vector3.Zero, Vector3.One * (size * .76f));
                    CastContact(0f, size * 13f, size * 6f);
                    return;
                }
                switch (piece.Name)
                {
                    case "bush":
                    case "berry_bush":
                    case "thicket":
                        Place(Scenery.FieldShrub, Vector3.Up * (2.0f * size), new Vector3(10.1f, 5.1f, 7.8f) * size);
                        break;
                    case "rock":
                    case "scree":
                    case "boulder":
                    case "standing_stones":
                        float mass = piece.Name == "boulder" ? 1.5f : piece.Name == "scree" ? 0.76f : 1f;
                        float height = piece.Name == "standing_stones" ? 7.4f : 4.1f;
                        Place(field.Terrain == Terrain.Mountain ? Scenery.BlueSlate : Scenery.BankStone,
                            Vector3.Zero, new Vector3(7.2f, height, 6.2f) * (size * mass));
                        break;
                    case "mushrooms":
                        Place(Scenery.FieldMushrooms, Vector3.Zero, new Vector3(6.8f, 4.8f, 6.2f) * size);
                        break;
                    case "mossy_log":
                        PlaceOriented(Scenery.Trunk, Vector3.Up * 1.5f, new Vector3(4.4f, 12.2f, 4.2f) * size,
                            new Basis(Vector3.Forward, Mathf.Pi * 0.47f));
                        Place(Scenery.BankMoss, new Vector3(-1.0f, 3.2f, 0.1f) * size, new Vector3(7.1f, 1.4f, 3.1f) * size);
                        break;
                    case "dead_tree":
                    case "stump":
                        float woodHeight = piece.Name == "stump" ? 3.6f : 11f;
                        Place(Scenery.Trunk, Vector3.Up * (woodHeight * 0.4f), new Vector3(3.9f, woodHeight, 3.3f) * size);
                        break;
                    case "reeds":
                    case "tall_grass":
                        Place(Scenery.FieldGrass, Vector3.Zero, new Vector3(6.1f, piece.Name == "reeds" ? 7.6f : 4.8f, 5.6f) * size);
                        break;
                    case "flowers":
                    case "cactus_flower":
                        Place(Scenery.FieldFlowers, Vector3.Zero, new Vector3(4.8f, 3.3f, 4.2f) * size);
                        break;
                    case "dry_bush":
                        Place(Scenery.FieldDryGrass, Vector3.Zero, new Vector3(5.4f, 3.9f, 4.5f) * size);
                        break;
                    case "lily":
                        Place(Scenery.FieldLilies, new Vector3(0f, 0.34f, 0f), new Vector3(6.6f, 1f, 5.5f) * size);
                        break;
                    case "cactus":
                        Place(Scenery.Cactus, Vector3.Up * (3.6f * size), new Vector3(2.6f, 7.3f, 2.5f) * size);
                        break;
                }
            }

            void CompactTree()
            {
                float height = (16f + variation * 9f) * woodlandScale;
                Scenery bark = piece.Name switch
                {
                    "birch" => Scenery.Birch,
                    "willow" => Scenery.WillowTrunk,
                    "pine" or "fir_snow" => Scenery.ConiferTrunk,
                    _ => Scenery.Trunk,
                };
                RegisterTroopCover(piece.Feet, height);
                Place(bark, Vector3.Up * height * 0.41f, new Vector3(2f, height * 0.88f, 2f), turn);
                switch (piece.Name)
                {
                    case "pine":
                    case "fir_snow":
                        Scenery needles = piece.Name == "fir_snow" ? Scenery.FrostedPine : Scenery.Pine;
                        Scenery boughs = piece.Name == "fir_snow" ? Scenery.CompactFir : Scenery.CompactPine;
                        Place(needles, Vector3.Up * height * 0.85f, new Vector3(8.5f, height * 0.61f, 8.5f), turn);
                        Place(boughs, Vector3.Up * height * 0.73f, new Vector3(20f, height * 0.54f, 20f), turn);
                        break;
                    case "willow":
                        Place(Scenery.WillowCrown, Vector3.Up * height * 0.90f, new Vector3(13f, 7.5f, 11f), turn);
                        Place(Scenery.CompactWillow, Vector3.Up * height, new Vector3(21f, height * 0.62f, 21f), turn);
                        break;
                    case "palm":
                        for (int i = 0; i < 3; i++)
                        {
                            float yaw = turn + i * Mathf.Tau / 3f;
                            Vector2 tips = Vector2.FromAngle(-yaw) * 4f;
                            Place(Scenery.Leaf, new Vector3(tips.X, height * 0.90f, tips.Y),
                                new Vector3(12f, 2.8f, 3.6f), yaw);
                        }
                        break;
                    default:
                        Scenery leaves = piece.Name == "maple" ? Scenery.CompactGold
                            : piece.Name == "cherry" ? Scenery.CompactBlossoms : Scenery.CompactLeaf;
                        Scenery core = piece.Name == "maple" ? Scenery.GoldenLeaf
                            : piece.Name == "cherry" ? Scenery.Blossoms : Scenery.Leaf;
                        float coreScale = woodlandScale > 1f ? 0.57f : 1f;
                        Place(core, Vector3.Up * height * 0.91f,
                            new Vector3(13.5f, 7f, 11f) * coreScale, turn);
                        Place(leaves, Vector3.Up * height * 0.88f, new Vector3(27f, 16f, 26f), turn);
                        break;
                }
            }

            void Willow(float height)
            {
                Vector3 bend = new(height * 0.04f, height * 0.34f, -height * 0.03f);
                Vector3 fork = new(height * 0.09f, height * 0.68f, -height * 0.025f);
                Branch(Scenery.WillowTrunk, Vector3.Down * 0.7f, bend, height * 0.092f);
                Branch(Scenery.WillowTrunk, bend, fork, height * 0.074f);
                int arms = simpleCrowns ? 3 : 5;
                for (int i = 0; i < arms; i++)
                {
                    float yaw = i * 2.39996f;
                    Vector3 spread = new Basis(Vector3.Up, yaw).X;
                    Vector3 arch = fork + spread * height * 0.23f + Vector3.Up * height * (0.29f + i % 2 * 0.06f);
                    Vector3 tip = arch + spread * height * 0.16f - Vector3.Up * height * 0.085f;
                    Branch(Scenery.WillowTrunk, fork, arch, height * 0.043f);
                    Branch(Scenery.WillowTrunk, arch, tip, height * 0.023f);
                    Place(Scenery.WillowCrown, arch.Lerp(tip, 0.38f), new Vector3(0.30f, 0.12f, 0.26f) * height, yaw);
                    for (int j = 0; j < (simpleCrowns ? 2 : 3); j++)
                    {
                        float drop = height * (0.60f + (i + j) % 3 * 0.087f);
                        Vector3 at = arch.Lerp(tip, 0.28f + j * 0.28f) + Vector3.Up * height * 0.035f;
                        var orientation = new Basis(Vector3.Up, yaw + j * 1.15f) * new Basis(Vector3.Right, (j - 1) * 0.21f);
                        PlaceOriented(Scenery.WillowSpray, at, new Vector3(height * 0.34f, drop, height * 0.28f), orientation);
                    }
                    if (!simpleCrowns)
                    {
                        // Tip the same leaf spray across the crown to break up the rounded core from above.
                        var crown = new Basis(Vector3.Up, yaw + 0.34f) * new Basis(Vector3.Right, -0.88f);
                        PlaceOriented(Scenery.WillowSpray, arch + Vector3.Up * height * 0.13f,
                            new Vector3(0.42f, 0.37f, 0.30f) * height, crown);
                    }
                }
                CastTreeShade(height * 0.96f, height * 0.70f);
                CastContact(0f, height * 0.38f, height * 0.32f);
            }

            void Conifer(float height, bool snow)
            {
                // Vary crown spread while retaining each pine's surveyed feet and cover height.
                if (!snow && pine != null)
                {
                    float width = .134f - variation * .052f;
                    Place(Scenery.WindPine, Vector3.Zero, new Vector3(width, .171f, width) * height);
                    CastTreeShade(height * .94f, height * .66f);
                    CastContact(0f, height * .36f, height * .31f);
                    return;
                }
                Vector3 top = new(height * (0.06f + variation * 0.035f), height, 0f);
                Branch(Scenery.ConiferTrunk, Vector3.Down * 0.6f, top, height * 0.081f);
                Scenery core = snow ? Scenery.FrostedPine : Scenery.Pine;
                Scenery bough = snow ? Scenery.FirBough : Scenery.PineBough;
                int tiers = simpleCrowns ? 3 : 4;
                int spokes = simpleCrowns ? 3 : 4;
                for (int tier = 0; tier < tiers; tier++)
                {
                    float t = tier / (float)(tiers - 1);
                    Vector3 fork = top * Mathf.Lerp(snow ? 0.36f : 0.43f, 0.90f, t);
                    float reach = height * (snow ? 0.39f : 0.45f) * Mathf.Lerp(1f, 0.24f, t);
                    Place(core, fork + Vector3.Up * height * 0.055f, new Vector3(reach * 1.15f, height * 0.24f, reach * 1.15f), tier * 0.7f);
                    for (int i = 0; i < spokes; i++)
                    {
                        float yaw = tier * 0.71f + Mathf.Tau * i / spokes;
                        float bend = snow ? 0.16f : 0.23f - i * 0.08f;
                        var branch = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Back, bend)
                            * new Basis(Vector3.Right, (i & 1) == 0 ? 0.36f : -0.58f);
                        float spread = reach * (0.93f + 0.11f * Mathf.Sin(i * 2.7f + turn));
                        PlaceOriented(bough, fork, Vector3.One * spread, branch);
                    }
                }
                CastTreeShade(height * 0.94f, height * 0.50f);
                CastContact(0f, height * 0.36f, height * 0.31f);
            }

            void Branch(Scenery bark, Vector3 from, Vector3 to, float width)
            {
                Vector3 up = (to - from).Normalized();
                Vector3 right = up.Cross(Mathf.Abs(up.Z) > 0.92f ? Vector3.Right : Vector3.Back).Normalized();
                var basis = new Basis(right, up, right.Cross(up));
                PlaceOriented(bark, (from + to) * 0.5f, new Vector3(width, from.DistanceTo(to) + 0.2f, width), basis);
            }

            void CastTreeShade(float height, float width)
            {
                // Project the canopy along the same sun vector used for the terrain. Skip slopes where a flat decal would cut the ground.
                if (lighting.Strength < 0.44f)
                {
                    return;
                }

                float length = height * shadeLength * lighting.Strength;
                Vector2 shift = shadeDirection * (length * 0.62f);
                Vector2 at = piece.Feet + new Vector2(shift.X, shift.Y / MeshStretch);
                float elevation = HeightAt(at);
                if (Mathf.Abs(elevation - root.Y) <= 1f)
                {
                    var basis = new Basis(Vector3.Up, shadeYaw).ScaledLocal(new Vector3(length * 0.95f + width, 1f, width));
                    PlaceInstance(Scenery.Shadow, new GroundedTransform(
                        new Transform3D(basis, RestGroundPosition(at, elevation) + Vector3.Up * 0.20f), elevation));
                }
            }

            void CastContact(float x, float width, float depth)
            {
                if (!distantScenery)
                {
                    Place(Scenery.Shadow, new Vector3(x, 0.14f, 0.6f), new Vector3(width, 1f, depth));
                }
            }

            void Place(Scenery shape, Vector3 offset, Vector3 scale, float localYaw = 0f)
            {
                PlaceOriented(shape, offset, scale, new Basis(Vector3.Up, localYaw));
            }

            void PlaceOriented(Scenery shape, Vector3 offset, Vector3 scale, Basis orientation)
            {
                var basis = new Basis(Vector3.Up, turn);
                Basis facing = basis * orientation;
                PlaceInstance(shape, new GroundedTransform(new Transform3D(facing.ScaledLocal(scale), root + basis * offset), root.Y));
            }

            void PlaceInstance(Scenery shape, GroundedTransform instance)
            {
                var key = (column, row, shape);
                if (!batches.TryGetValue(key, out List<GroundedTransform>? instances))
                {
                    instances = new List<GroundedTransform>();
                    batches.Add(key, instances);
                }
                instances.Add(instance);
            }
        });

        AddBankScenery(field, batches, chunk);
        AddLowWalls(field, batches, chunk);
        AddCrags(field, batches, chunk);
        AddFordWaymarks(_scenery, field);

        var meshes = new Dictionary<Scenery, Mesh>();
        if (grass != null || shrub != null || pine != null)
        {
            // Linear Blender vertex colours, shared by the folded grass and the windward pines.
            // The battle already projects a shadow at each stem so hide the flat ground patch.
            var dyes = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type spatial;
                render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled;
                varying vec3 branch;
                void vertex() {
                    if (UV.x < .05) VERTEX = vec3(0.);
                    branch = VERTEX;
                }
                void fragment() {
                    vec3 dye = OUTPUT_IS_SRGB ? pow(COLOR.rgb, vec3(.454545)) : COLOR.rgb;
                    if (UV.x > .3 && UV.x < .4) {
                        vec2 point = floor((branch.xy + branch.z * vec2(.37, .75)) * 3.1);
                        float speck = fract(52.982 * fract(dot(point, vec2(.06711,.00584))));
                        dye *= .92 + .31 * speck;
                        dye += vec3(.14, .126, .02) * step(.78,speck);
                    }
                    ALBEDO = dye;
                    EMISSION = dye * (UV.x > .65 ? .22 : .105);
                    ROUGHNESS = 1.;
                }
                """ } };
            Dye(Scenery.SwordGrass, grass);
            Dye(Scenery.Bramble, shrub);
            Dye(Scenery.WindPine, pine);

            void Dye(Scenery kind, ArrayMesh? source)
            {
                if (source == null) return;
                var model = (ArrayMesh)source.Duplicate();
                model.SurfaceSetMaterial(0, dyes);
                meshes.Add(kind, model);
            }
        }
        foreach ((var key, List<GroundedTransform> copies) in batches)
        {
            if (!meshes.TryGetValue(key.Shape, out Mesh? mesh))
            {
                mesh = SceneryMesh(key.Shape);
                meshes.Add(key.Shape, mesh);
            }
            AddGroundedBatch(_scenery, mesh, copies);
        }
    }

    private static bool IsSceneryTree(string species) => species is "oak" or "maple" or "birch"
        or "cherry" or "mangrove" or "acacia" or "baobab" or "willow" or "palm" or "pine" or "fir_snow";

    private static bool IsSmallScenery(string name) => name is "bush" or "berry_bush" or "thicket"
        or "rock" or "boulder" or "scree" or "standing_stones" or "mossy_log" or "dead_tree" or "stump"
        or "reeds" or "tall_grass" or "flowers" or "cactus_flower" or "dry_bush" or "lily" or "cactus" or "mushrooms";

    private void AddBankScenery(Battlefield field,
        Dictionary<(int X, int Y, Scenery Shape), List<GroundedTransform>> batches, int chunk)
    {
        if (!field.Cells.Contains((byte)Ground.Water))
        {
            return;
        }

        const float tile = BattleScene.PixelsPerTile;
        bool distant = field.Size >= 320;
        bool sea = field.Terrain == Terrain.Coast;
        bool highland = field.Terrain == Terrain.Mountain;
        uint salt = unchecked((uint)field.Checksum);
        for (int y = 1; y < field.Size - 1; y++)
        {
            for (int x = 1; x < field.Size - 1; x++)
            {
                Ground land = field.At(x, y);
                if (land is not (Ground.Open or Ground.Marsh or Ground.Forest or Ground.Hill))
                {
                    continue;
                }

                Vector2 bank;
                if (field.At(x, y - 1) is Ground.Water or Ground.Ford)
                {
                    bank = Vector2.Up;
                }
                else if (field.At(x, y + 1) is Ground.Water or Ground.Ford)
                {
                    bank = Vector2.Down;
                }
                else if (field.At(x - 1, y) is Ground.Water or Ground.Ford)
                {
                    bank = Vector2.Left;
                }
                else if (field.At(x + 1, y) is Ground.Water or Ground.Ford)
                {
                    bank = Vector2.Right;
                }
                else
                {
                    continue;
                }

                uint chance = unchecked(((salt ^ (uint)x * 22229U) + (uint)y * 55711U) * 0x45d9f3bU);
                chance ^= chance >> 17;
                if (chance % (distant ? 11U : 6U) > 1)
                {
                    continue;
                }

                Vector2 tangent = bank.Orthogonal();
                float variation = (chance % 101U) / 100f;
                var foot = (new Vector2(x, y) + Vector2.One * 0.5f) * tile
                    + bank * (tile * 0.36f) + tangent * (variation - 0.5f) * 6f;
                var turn = new Basis(Vector3.Up, Mathf.Atan2(bank.X, bank.Y) + variation * 0.28f);
                bool openWater = field.At(x + (int)bank.X, y + (int)bank.Y) == Ground.Water;
                bool marsh = land == Ground.Marsh;
                bool shelf = sea && land != Ground.Hill;
                float height = marsh ? 2.5f + variation * 2.6f
                    : shelf ? 2.7f + variation * 3.2f : 4.1f + variation * 5.4f;
                float width = (shelf ? 13f : marsh ? 8.4f : 10.3f) + variation * 6.8f;
                if (highland) height *= 0.76f;
                if (!marsh || chance % 3U != 0)
                {
                    float skew = shelf ? 0.14f : (variation - 0.5f) * 0.48f;
                    Place(highland ? Scenery.BlueSlate : Scenery.BankStone,
                        Vector3.Up * (height * 0.23f),
                        new Vector3(width, height, shelf ? 11.2f : 7.6f), skew);
                    if (!distant && chance % 2U == 0)
                    {
                        Place(Scenery.Shadow, new Vector3(-0.8f, 0.15f, 1.5f), new Vector3(width * 1.35f, 1f, 12f));
                    }
                    if (!distant && (shelf || chance % 5U == 0))
                    {
                        float side = variation < 0.5f ? -1f : 1f;
                        Place(highland ? Scenery.BlueSlate : Scenery.Stone, new Vector3(side * width * 0.54f, 0.05f, 2.0f),
                            new Vector3(4.7f, 2.1f + variation, 3.3f), side * 0.39f);
                    }
                }
                if (highland)
                {
                    if (!distant && chance % 3U != 0)
                        Place(Scenery.FieldGrass, new Vector3(-5f, 0f, -2.5f), new Vector3(12f, 5f, 9f), variation);
                    continue;
                }
                if (!sea && !distant && chance % 3U == 0)
                {
                    Place(Scenery.BankMoss, new Vector3(3.4f, height * 0.48f, -0.6f), new Vector3(5.4f, 1.9f, 4.1f));
                }
                if (marsh || chance % (sea ? 6U : 4U) == 0)
                {
                    float tuft = marsh ? 1.12f : sea ? 0.64f : 0.92f;
                    Place(Scenery.Reed, new Vector3(-6.8f, 3.2f * tuft, -1.1f), new Vector3(1f, 6.4f * tuft, 1.2f));
                    Place(Scenery.Reed, new Vector3(-4.3f, 2.4f * tuft, -1.3f), new Vector3(0.8f, 4.9f * tuft, 0.92f));
                    if (marsh && !distant)
                    {
                        Place(Scenery.ShoreFan, new Vector3(-1.8f, 0f, -1.9f), new Vector3(3.8f, 5.6f, 3.8f), variation);
                    }
                }
                if (!sea && openWater && !distant && chance % 4U != 0 && (marsh || chance % 3U == 1))
                {
                    Place(Scenery.ShoreLeaves, new Vector3(-5.6f, 0f, 1.4f), new Vector3(5.1f, 4.6f, 5.2f));
                    Place(Scenery.ShoreFan, new Vector3(0.6f, 0f, 2.1f), new Vector3(4.2f, 6.4f, 4.2f), -variation);
                }

                void Place(Scenery shape, Vector3 offset, Vector3 scale, float yaw = 0f)
                {
                    var key = ((int)(foot.X / chunk), (int)(foot.Y / chunk), shape);
                    if (!batches.TryGetValue(key, out List<GroundedTransform>? instances))
                    {
                        instances = new List<GroundedTransform>();
                        batches.Add(key, instances);
                    }
                    Vector3 local = turn * offset;
                    Vector2 at = foot + new Vector2(local.X, local.Z / MeshStretch);
                    float elevation = HeightAt(at);
                    Basis orientation = turn * new Basis(Vector3.Up, yaw);
                    Vector3 point = RestGroundPosition(at, elevation) + Vector3.Up * local.Y;
                    instances.Add(new GroundedTransform(new Transform3D(orientation.ScaledLocal(scale), point), elevation));
                }
            }
        }
    }


    private void AddLowWalls(Battlefield field,
        Dictionary<(int X, int Y, Scenery Shape), List<GroundedTransform>> batches, int chunk)
    {
        foreach (Vector2 foot in BattleFieldFeatures.StoneBanks(field))
        {
            float elevation = HeightAt(foot);
            Vector3 origin = RestGroundPosition(foot, elevation);
            uint variation = unchecked((uint)(foot.X * 11 + foot.Y * 19));
            float height = 5.2f + ((variation >> 4) % 4) * 0.75f;
            var basis = new Basis(Vector3.Up, (variation % 2 == 0 ? 0f : Mathf.Pi) + ((variation >> 3) % 5 - 2f) * 0.018f);
            var scale = new Vector3(BattleScene.PixelsPerTile, height, 6.2f);
            var key = ((int)(foot.X / chunk), (int)(foot.Y / chunk), Scenery.LowWall);
            if (!batches.TryGetValue(key, out List<GroundedTransform>? instances))
            {
                instances = [];
                batches.Add(key, instances);
            }
            instances.Add(new GroundedTransform(new Transform3D(basis.ScaledLocal(scale), origin), elevation));
        }
    }

    private void AddCrags(Battlefield field,
        Dictionary<(int X, int Y, Scenery Shape), List<GroundedTransform>> batches, int chunk)
    {
        if (!field.HasCliffs)
        {
            return;
        }

        const float tile = BattleScene.PixelsPerTile;
        Scenery rock = field.Terrain == Hanul.Sim.Content.Terrain.Hills ? Scenery.HillCrag : Scenery.Crag;
        for (int y = 1; y < field.Size - 1; y++)
        {
            for (int x = 1; x < field.Size - 1; x++)
            {
                if (field.At(x, y) != Ground.Cliff || ((x + y) & 1) != 0)
                {
                    continue;
                }

                Vector2 centre = new((x + 0.5f) * tile, (y + 0.5f) * tile);
                Vector2 outward = CliffOutward(field, x, y, centre);
                if (outward == Vector2.Zero)
                {
                    continue;
                }

                Vector2 foot = centre + outward * (tile * 0.15f);
                uint strata = (uint)x * 73856093u ^ (uint)y * 19349663u;
                float variance = (strata & 255u) / 255f;
                Vector3 root = RestGroundPosition(foot, HeightAt(foot));
                var key = ((int)(foot.X / chunk), (int)(foot.Y / chunk), rock);
                if (!batches.TryGetValue(key, out List<GroundedTransform>? instances))
                {
                    instances = [];
                    batches.Add(key, instances);
                }

                float yaw = Mathf.Atan2(outward.X, outward.Y) + (variance - 0.5f) * 0.42f;
                float drop = Mathf.Max(0f, root.Y - HeightAt(centre + outward * tile));
                var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, 0.12f + variance * 0.19f);
                float height = field.Terrain == Terrain.Mountain
                    ? 9f + 6.5f * variance + Mathf.Min(drop, 12f) * 0.40f
                    : 16f + 11f * variance + Mathf.Min(drop, 12f) * 0.40f;
                Transform3D transform = new(basis.ScaledLocal(new Vector3(22f + 9f * variance, height, 15f + 6f * variance)),
                    root + Vector3.Up * (height * 0.08f));
                instances.Add(new GroundedTransform(transform, root.Y));
            }
        }
    }

    private Vector2 CliffOutward(Battlefield field, int x, int y, Vector2 centre)
    {
        ReadOnlySpan<Vector2I> directions = [Vector2I.Down, Vector2I.Left, Vector2I.Right, Vector2I.Up];
        float lowest = float.PositiveInfinity;
        Vector2 outward = Vector2.Zero;
        foreach (Vector2I direction in directions)
        {
            if (field.At(x + direction.X, y + direction.Y) == Ground.Cliff)
            {
                continue;
            }

            float height = HeightAt(centre + (Vector2)direction * BattleScene.PixelsPerTile);
            if (height < lowest)
            {
                lowest = height;
                outward = direction;
            }
        }
        return outward;
    }

    private Mesh SceneryMesh(Scenery shape) => shape switch
    {
        Scenery.Trunk => BarkTrunk(TreeBark.Broadleaf),
        Scenery.WillowTrunk => BarkTrunk(TreeBark.Willow),
        Scenery.ConiferTrunk => BarkTrunk(TreeBark.Conifer),
        Scenery.Birch => BirchTrunk(),
        Scenery.Leaf => Crown("#647d46", 7, 4),
        Scenery.GoldenLeaf => Crown("#a97d46", 7, 4),
        Scenery.Blossoms => Crown("#a07463", 7, 4),
        Scenery.Pine => new CylinderMesh { Height = 1f, TopRadius = 0.08f, BottomRadius = 0.5f, RadialSegments = 7, Material = Paint("#4b6a53") },
        Scenery.FrostedPine => new CylinderMesh { Height = 1f, TopRadius = 0.08f, BottomRadius = 0.5f, RadialSegments = 7, Material = Paint("#65796d") },
        Scenery.WillowCrown => Crown("#4d6a3a", 7, 4),
        Scenery.WillowSpray => WillowLeafSpray(),
        Scenery.PineBough => ConiferSpray(snow: false),
        Scenery.FirBough => ConiferSpray(snow: true),
        Scenery.CompactLeaf => CompactBroadleaf("#6b8143", 0f),
        Scenery.CompactGold => CompactBroadleaf("#b17e34", 0.82f),
        Scenery.CompactBlossoms => CompactBroadleaf("#c08b83", 0.85f),
        Scenery.CompactPine => CompactBoughs(ConiferSpray(snow: false), drape: false),
        Scenery.CompactFir => CompactBoughs(ConiferSpray(snow: true), drape: false),
        Scenery.CompactWillow => CompactBoughs(WillowLeafSpray(), drape: true),
        Scenery.BlueSlate or Scenery.FrostSlate or Scenery.Quartz or Scenery.MountainPine => HighlandShape(shape),
        Scenery.Stone => BattlefieldRock("slate", "#767d76"),
        Scenery.Boulder => BattlefieldRock("boulder", "#858276"),
        Scenery.Crag => StoneSlab("#abb1a4", 0.28f, 0.56f, fill: 0.14f),
        Scenery.HillCrag => StoneSlab("#bbab90", 0.33f, 0.55f, fill: 0.12f),
        Scenery.BankStone => StoneSlab("#a6ad9a", 0.33f, 0.61f),
        Scenery.LowWall => DryStoneBank(),
        Scenery.BankMoss => Crown("#6c7f46", 6, 3),
        Scenery.ShoreLeaves => GroundProp("kaykit-shore-leaves", "#64724b"),
        Scenery.ShoreFan => GroundProp("kaykit-shore-fan", "#8a8550"),
        Scenery.Stump => GroundProp("kaykit-stump", "#72543e"),
        Scenery.Reed => new CylinderMesh { Height = 1f, TopRadius = 0.28f, BottomRadius = 0.5f, RadialSegments = 5, Material = Paint("#827c43") },
        Scenery.Cactus => new CylinderMesh { Height = 1f, TopRadius = 0.42f, BottomRadius = 0.5f, RadialSegments = 6, Material = Paint("#63734d") },
        Scenery.FieldGrass => GroundSprigs(new Color(_terrainLook == Terrain.Mountain ? "#59866f" : "#7d9256"), flower: false),
        Scenery.FieldFlowers => GroundSprigs(new Color("#798752"), flower: true),
        Scenery.FieldDryGrass => GroundSprigs(new Color("#a49b68"), flower: false),
        Scenery.FieldLilies => LilyLeaves(),
        Scenery.FieldMushrooms => ForestMushrooms(),
        Scenery.FieldShrub => Crown("#829650", 6, 3),
        _ => new PlaneMesh
        {
            Size = Vector2.One,
            Material = new StandardMaterial3D
            {
                AlbedoTexture = WorldLight.Glow,
                AlbedoColor = new Color(0.045f, 0.054f, 0.065f, 0.36f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        },
    };

    private static Mesh DryStoneBank()
    {
        if (PropMeshes.LoadGlb("res://assets/hd2d/props/battlefield-stone-bank.glb") is { } mesh)
        {
            if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D stone)
            {
                stone.VertexColorUseAsAlbedo = true;
            }
            return mesh;
        }

        using var box = new BoxMesh();
        using var surface = new SurfaceTool();
        surface.AppendFrom(box, 0, new Transform3D(Basis.Identity, Vector3.Up * 0.5f));
        surface.SetMaterial(Paint("#808071"));
        return surface.Commit();
    }

    private static Mesh BattlefieldRock(string shape, string hue) => GroundProp($"battlefield-{shape}", hue);

    private static Mesh GroundProp(string shape, string hue)
    {
        Material paint = Paint(hue);
        if (PropMeshes.Load(shape, paint) is { } imported)
        {
            return imported;
        }
        using var cylinder = new CylinderMesh { Height = 1f, TopRadius = 0.3f, BottomRadius = 0.5f, RadialSegments = 5 };
        using var surface = new SurfaceTool();
        surface.AppendFrom(cylinder, 0, new Transform3D(Basis.Identity, Vector3.Up * 0.5f));
        surface.SetMaterial(paint);
        return surface.Commit();
    }

    private Mesh StoneSlab(string hue, float topRadius, float bottomRadius, float fill = 0f)
    {
        if (_stoneGrain is null)
        {
            byte[] pixels = Godot.FileAccess.GetFileAsBytes("res://assets/town/materials/rock_01_pixel.png");
            using var image = new Image();
            if (pixels.Length != 0 && image.LoadPngFromBuffer(pixels) == Error.Ok)
            {
                _stoneGrain = ImageTexture.CreateFromImage(image);
            }
        }

        Color stone = new(hue);
        var material = new StandardMaterial3D
        {
            AlbedoColor = stone,
            AlbedoTexture = _stoneGrain,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            EmissionEnabled = fill > 0f,
            Emission = stone,
            EmissionEnergyMultiplier = fill,
            Roughness = 1f,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
        };
        return new CylinderMesh { Height = 1f, TopRadius = topRadius, BottomRadius = bottomRadius, RadialSegments = 6, Material = material };
    }

    private static Mesh Crown(string hue, int segments, int rings) => new SphereMesh
    {
        Radius = 0.5f, Height = 1f, RadialSegments = segments, Rings = rings,
        Material = Paint(hue),
    };

    private static Mesh GroundSprigs(Color green, bool flower)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue);
        Color root = green.Darkened(0.38f);
        Color fresh = green.Lightened(0.28f);
        const int stems = 5;
        for (int i = 0; i < stems; i++)
        {
            float turn = i * Mathf.Tau / stems + 0.37f;
            Vector3 point = new(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
            Vector3 across = point.Cross(Vector3.Up) * 0.091f;
            Vector3 foot = point * 0.13f;
            Vector3 bend = point * (0.21f + (i % 3) * 0.041f) + Vector3.Up * 0.48f;
            Vector3 tip = point * (0.32f + (i % 3) * 0.052f) + Vector3.Up * (0.95f - i % 3 * 0.12f);
            AddColouredTriangle(surface, foot - across, foot + across, bend, root, green, green);
            AddColouredTriangle(surface, foot + across, bend + across * 0.78f, bend, root, green, green);
            AddColouredTriangle(surface, bend, bend + across * 0.78f, tip, green, green, fresh);
            if (flower && i % 2 == 0)
            {
                Color petal = new(i == 2 ? "#bda557" : "#e8d9a0");
                AddColouredTriangle(surface, tip - across * 1.5f, tip + across * 1.5f, tip + Vector3.Up * 0.13f,
                    petal.Darkened(0.13f), petal, petal.Lightened(0.12f));
            }
        }
        return FinishGroundPlant(surface);
    }

    private static Mesh ForestMushrooms()
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue);
        AddMushroom(new Vector3(-0.15f, 0f, -0.02f), 0.84f, new Color("#ac6342"));
        AddMushroom(new Vector3(0.23f, 0f, 0.21f), 0.56f, new Color("#9e774c"));
        return FinishGroundPlant(surface);

        void AddMushroom(Vector3 foot, float height, Color cap)
        {
            const int sides = 6;
            Color stemBase = new("#65533f");
            Color stemTop = new("#c9b28a");
            Color gills = new("#8f674a");
            Color crest = cap.Lightened(0.21f);
            Vector3 collar = foot + new Vector3(height * 0.048f, height * 0.70f, 0f);
            Vector3 crown = foot + new Vector3(height * 0.085f, height, -0.026f);
            for (int side = 0; side < sides; side++)
            {
                Vector3 a = Ring(side);
                Vector3 b = Ring(side + 1);
                Vector3 rimA = collar + a * height * 0.32f;
                Vector3 rimB = collar + b * height * 0.32f;
                AddColouredTriangle(surface, crown, rimB, rimA, crest, cap, cap);
                AddColouredTriangle(surface, collar - Vector3.Up * 0.06f, rimA, rimB, stemTop, gills, gills);
                if (side % 2 == 0)
                {
                    // A triangular stalk stays solid when the camera rotates about the group.
                    Vector3 next = Ring(side + 2);
                    Vector3 tailA = foot + a * height * 0.088f;
                    Vector3 tailB = foot + next * height * 0.088f;
                    Vector3 neckA = collar + a * height * 0.046f;
                    Vector3 neckB = collar + next * height * 0.046f;
                    AddColouredTriangle(surface, tailA, tailB, neckA, stemBase, stemBase, stemTop);
                    AddColouredTriangle(surface, tailB, neckB, neckA, stemBase, stemTop, stemTop);
                }
            }
        }

        static Vector3 Ring(int step)
        {
            float turn = step * Mathf.Tau / 6f;
            return new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
        }
    }

    private static Mesh LilyLeaves()
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue);
        Color center = new("#5d804a");
        Color edge = new("#82975a");
        for (int leaf = 0; leaf < 3; leaf++)
        {
            float angle = leaf * 2.39996f;
            Vector3 inward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 at = inward * 0.32f + Vector3.Up * (0.08f + leaf * 0.017f);
            float radius = 0.23f - leaf * 0.026f;
            for (int side = 0; side < 7; side++)
            {
                Vector3 left = LeafEdge(side);
                Vector3 right = LeafEdge(side + 1);
                AddColouredTriangle(surface, at, left, right, center, edge, edge.Darkened(0.13f));
            }

            Vector3 LeafEdge(int step)
            {
                float turn = angle + (0.52f + step * 0.74f);
                return at + new Vector3(Mathf.Cos(turn) * radius, -0.026f, Mathf.Sin(turn) * radius);
            }
        }
        return FinishGroundPlant(surface);
    }

    private static void AddColouredTriangle(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
    {
        surface.SetColor(ca);
        surface.AddVertex(a);
        surface.SetColor(cb);
        surface.AddVertex(b);
        surface.SetColor(cc);
        surface.AddVertex(c);
    }

    private static Mesh FinishGroundPlant(SurfaceTool surface)
    {
        surface.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1f,
        });
        surface.GenerateNormals();
        return surface.Commit();
    }

    private static Material Paint(string hue) => new StandardMaterial3D
    {
        AlbedoColor = new Color(hue), Roughness = 1f, DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
    };
}
