using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private Node3D? _hamlets;
    private static ImageTexture? _hamletTiles;

    internal void PresentHamlets(Battlefield field, Vector2[] houses, Vector2[] courts, BattleLighting lighting)
    {
        if (_hamlets is not null)
        {
            RemoveGroundedRoot(_hamlets);
            _hamlets = null;
        }

        ClearHamletShadows();
        if (houses.Length == 0)
        {
            return;
        }

        _hamlets = CreateGroundedRoot();
        Terrain terrain = field.Terrain;
        (string plaster, string roofing) = terrain switch
        {
            Terrain.Mountain or Terrain.Hills => ("#cab18c", "#677a89"),
            Terrain.Coast => ("#ede0b8", "#b47a66"),
            Terrain.River => ("#debe87", "#92905a"),
            Terrain.Steppe => ("#deba89", "#927e63"),
            _ => ("#e2cca3", "#a56f57"),
        };
        Mesh body = new BoxMesh { Material = Paint(plaster) };
        Mesh stone = new BoxMesh { Material = Paint("#918570") };
        Mesh beam = new BoxMesh { Material = Paint("#56402d") };
        Mesh window = new BoxMesh { Material = Paint(terrain is Terrain.Mountain or Terrain.Hills ? "#aa8869" : "#b88e60") };
        Mesh doorIron = new BoxMesh { Material = Paint("#362e29") };
        Material timberGrain = HamletTimber();
        Mesh timber = new BoxMesh { Material = timberGrain };
        bool coastal = terrain == Terrain.Coast;
        Mesh shade = SceneryMesh(Scenery.Shadow);
        float hip = terrain is Terrain.Coast or Terrain.River ? 0.20f : terrain == Terrain.Steppe ? 0.04f : 0.10f;
        float curl = terrain is Terrain.Coast or Terrain.River ? 0.145f : 0.075f;
        const float BarnHip = 0.12f;
        Mesh roof = HamletRoof(new Color(roofing), hip, curl);
        Mesh barnRoof = HamletRoof(new Color(roofing).Darkened(0.12f), BarnHip, 0.09f);
        Mesh? wellMasonry = PropMeshes.LoadGlb("res://assets/hd2d/props/courtyard-stone-well.glb");
        if (wellMasonry?.SurfaceGetMaterial(0) is BaseMaterial3D stoneFaces)
        {
            stoneFaces.VertexColorUseAsAlbedo = true;
            stoneFaces.VertexColorIsSrgb = false;
            stoneFaces.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon;
        }
        Mesh basin = wellMasonry ?? new CylinderMesh { Height = 1f, RadialSegments = 10, Material = Paint("#a69e82") };
        Mesh water = new CylinderMesh { Height = 1f, RadialSegments = 12, Material = Paint("#335854") };
        Mesh rope = new CylinderMesh { Height = 1f, RadialSegments = 6, Material = Paint("#ad925f") };
        Mesh pail = new CylinderMesh { Height = 1f, TopRadius = 0.49f, BottomRadius = 0.38f, RadialSegments = 8, Material = timberGrain };
        Mesh pailBand = new CylinderMesh { Height = 1f, RadialSegments = 8, Material = Paint("#50483d") };
        bool riverTree = terrain == Terrain.River;
        bool uplandTree = terrain is Terrain.Mountain or Terrain.Hills;
        TreeBark courtyardBark = riverTree ? TreeBark.Willow : uplandTree ? TreeBark.Conifer : TreeBark.Broadleaf;
        Mesh trunk = BarkTrunk(courtyardBark);
        Mesh treeCore = riverTree ? SceneryMesh(Scenery.WillowCrown) : uplandTree
            ? SceneryMesh(Scenery.Pine) : Crown(coastal ? "#64774b" : "#647b49", 8, 4);
        Mesh treeSprays = riverTree ? SceneryMesh(Scenery.WillowSpray) : uplandTree
            ? SceneryMesh(Scenery.PineBough) : CompactBroadleaf("#6c824a", 0.22f);
        Mesh grass = Crown("#82965b", 7, 4);
        Mesh barrel = new CylinderMesh { Height = 1f, RadialSegments = 8, Material = Paint("#8f623a") };
        Mesh stool = new BoxMesh { Material = Paint("#9b794d") };
        var batches = new Dictionary<Mesh, List<GroundedTransform>>();
        using var castShadows = new SurfaceTool();
        castShadows.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < houses.Length; i++)
        {
            Vector2 foot = houses[i];
            Vector3 at = RestGroundPosition(foot, HeightAt(foot));
            bool storehouse = BattleHamletArt.IsStorehouse(foot, courts);
            float width = storehouse ? 38f : 29f + i % 3 * 2.5f;
            float deck = !coastal ? 0f : storehouse ? 7.2f : 5.4f;
            float baseY = storehouse ? 18f : 13f + i % 2 * 1.3f;
            float depth = storehouse ? 31f : 25f + i % 3 * 1.2f;
            float roofHeight = storehouse ? 10.5f : terrain is Terrain.Mountain or Terrain.Hills ? 11.5f : 9.2f;
            float faceAngle = BattleHamletArt.EntranceFacing(foot, courts) switch
            {
                Facing.North => Mathf.Pi,
                Facing.East => Mathf.Pi * 0.5f,
                Facing.West => -Mathf.Pi * 0.5f,
                _ => 0f,
            };
            float yaw = faceAngle + (storehouse ? 0.04f : (i % 4 - 1.5f) * 0.09f);
            Basis orientation = new(Vector3.Up, yaw);
            float footingBelow = 0f;
            if (!coastal)
            {
                float lowest = at.Y;
                float highest = at.Y;
                // Sample the corners and centre of each exposed wall in the masonry's frame.
                ReadOnlySpan<Vector2I> perimeter =
                [
                    new(-1, -1), new(0, -1), new(1, -1), new(1, 0),
                    new(1, 1), new(0, 1), new(-1, 1), new(-1, 0),
                ];
                foreach (Vector2I edge in perimeter)
                {
                    float ground = GroundBelow(new Vector3(edge.X * (width + 3f) * 0.5f, 0f, edge.Y * (depth + 3f) * 0.5f));
                    lowest = Mathf.Min(lowest, ground);
                    highest = Mathf.Max(highest, ground);
                }

                // Level the sill above the uphill ground and extend the retaining base into the downhill side.
                at.Y += Mathf.Clamp(highest - at.Y - 0.85f, 0f, 5f);
                footingBelow = lowest - at.Y - 0.65f;
            }
            RegisterTroopCover(foot, width * 0.5f + roofHeight + deck);
            AddHouseShadow(castShadows, foot, new Vector2(width + 1.8f, depth + 1.8f),
                baseY + roofHeight * 0.65f + deck, yaw, lighting.Direction);

            void Fit(Mesh mesh, Vector3 offset, Vector3 scale) =>
                Place(mesh, at, offset + Vector3.Up * deck, scale, orientation);
            if (coastal)
            {
                AddCoastalFoundation();
            }
            else
            {
                const float sill = 2f;
                Fit(stone, new Vector3(0f, (sill + footingBelow) * 0.5f, 0f),
                    new Vector3(width + 3f, sill - footingBelow, depth + 3f));
            }
            Fit(body, new Vector3(0f, baseY * 0.5f, 0f), new Vector3(width, baseY, depth));
            float eaves = width + 8.6f;
            Fit(storehouse ? barnRoof : roof, new Vector3(0f, baseY, 0f), new Vector3(eaves, roofHeight, depth + 9.4f));
            Fit(beam, new Vector3(0f, baseY + 0.28f, 0f), new Vector3(width + 0.9f, roofHeight * 0.20f, depth + 1.4f));
            float ridge = eaves * (1f - 2f * (storehouse ? BarnHip : hip));
            Fit(beam, new Vector3(0f, baseY + roofHeight + 0.25f, 0f), new Vector3(ridge + 1.8f, 1.45f, 2.0f));
            float face = depth * 0.5f;
            float jamb = storehouse ? 13.8f : 8.4f;
            float lintel = storehouse ? 13.4f : 10.8f;
            float doorY = lintel * 0.5f + 0.45f;
            Fit(beam, new Vector3(0f, doorY, face + 0.25f), new Vector3(jamb, lintel, 1.65f));
            Fit(timber, new Vector3(0f, doorY - 0.10f, face + 1.16f), new Vector3(jamb - 2f, lintel - 1.9f, 0.76f));
            Fit(beam, new Vector3(0f, doorY, face + 1.60f), new Vector3(0.69f, lintel - 2.3f, 0.48f));
            if (!coastal)
            {
                var lowerStep = new Vector3(0f, 0f, face + 5.4f);
                float lowerBase = Mathf.Min(GroundBelow(lowerStep) - at.Y - 0.3f, 0f);
                float upperBase = Mathf.Min(GroundBelow(new Vector3(0f, 0f, face + 2.2f)) - at.Y - 0.3f, 0f);
                float tread = (lowerBase + 2.45f) * 0.5f;
                Fit(stone, lowerStep + Vector3.Up * ((lowerBase + tread) * 0.5f),
                    new Vector3(jamb + 2.8f, tread - lowerBase, 2.95f));
                Fit(stone, new Vector3(0f, (upperBase + 2.45f) * 0.5f, face + 2.2f),
                    new Vector3(jamb + 1.8f, 2.45f - upperBase, 3.85f));
            }
            foreach (float sign in new[] { -1f, 1f })
            {
                float railY = baseY - 1.30f;
                Fit(beam, new Vector3(0f, railY, sign * (face + 0.58f)), new Vector3(width + 2.6f, 1.4f, 1.55f));
                Fit(beam, new Vector3(sign * (width * 0.5f + 0.34f), railY, 0f), new Vector3(1.55f, 1.4f, depth + 2f));
                foreach (float end in new[] { -1f, 1f })
                {
                    Fit(beam, new Vector3(sign * (width * 0.5f - 0.48f), baseY * 0.5f, end * (face - 0.38f)),
                        new Vector3(2.0f, baseY, 2.0f));
                }

                float windowY = storehouse ? baseY * 0.70f : baseY * 0.53f;
                float windowX = sign * width * 0.29f;
                AddOpening(new Vector3(windowX, windowY, face), 1f, 0f, storehouse);
                if (storehouse)
                {
                    Fit(doorIron, new Vector3(sign * 1.55f, doorY - 0.25f, face + 1.67f), new Vector3(0.85f, 1.16f, 0.48f));
                }
                else
                {
                    AddOpening(new Vector3(sign * width * 0.5f, windowY, sign * 2.1f), sign, Mathf.Pi * 0.5f, false);
                }
            }

            if (storehouse)
            {
                AddOpening(new Vector3(0f, baseY * 0.72f, -face), -1f, 0f, true);
            }
            else
            {
                float backX = (i % 2 == 0 ? -1f : 1f) * width * 0.19f;
                AddOpening(new Vector3(backX, baseY * 0.56f, -face), -1f, 0f, false);
            }

            float GroundBelow(Vector3 local)
            {
                Vector3 offset = orientation * local;
                return HeightAt(foot + new Vector2(offset.X, offset.Z / MeshStretch));
            }

            void AddOpening(Vector3 centre, float outward, float wallAngle, bool vent)
            {
                Basis wall = new(Vector3.Up, wallAngle + (outward < 0f ? Mathf.Pi : 0f));
                Basis aligned = orientation * wall;
                Vector3 anchor = at + orientation * (centre + Vector3.Up * deck);
                void Trim(Mesh mesh, Vector3 offset, Vector3 size) =>
                    Place(mesh, anchor, offset, size, aligned, elevation: at.Y);

                float openingWidth = vent ? 5.6f : 6.8f;
                float height = vent ? 2.95f : 4.95f;
                Trim(beam, new Vector3(0f, 0f, 0.38f), new Vector3(openingWidth, height, 1.38f));
                Trim(vent ? doorIron : window, new Vector3(0f, 0f, 1.08f), new Vector3(openingWidth - 1.28f, height - 1.0f, 0.30f));
                Trim(beam, new Vector3(0f, 0f, 1.31f), new Vector3(0.58f, height - 0.88f, 0.46f));
                Trim(beam, new Vector3(0f, 0f, 1.31f), new Vector3(openingWidth - 1.11f, 0.53f, 0.42f));
                Trim(stone, new Vector3(0f, -height * 0.49f, 0.98f), new Vector3(openingWidth + 0.76f, 0.82f, 1.92f));
            }

            void AddCoastalFoundation()
            {
                Place(shade, at, Vector3.Up * 0.18f,
                    new Vector3(width + 9f, 1f, depth + 8f), orientation);
                Place(timber, at, new Vector3(0f, deck - 0.55f, 1.2f),
                    new Vector3(width + 4.5f, 1.1f, depth + 5.4f), orientation);
                foreach (float edge in new[] { -1f, 1f })
                {
                    float x = edge * (width * 0.5f - 2f);
                    foreach (float end in new[] { -1f, 1f })
                    {
                        float z = end * (depth * 0.5f - 1.7f);
                        Place(stone, at, new Vector3(x, 0.55f, z), new Vector3(4.3f, 1.5f, 4.4f), orientation);
                        Place(beam, at, new Vector3(x, (deck + 0.6f) * 0.5f, z),
                            new Vector3(2.9f, deck - 0.2f, 2.7f), orientation);
                        Vector3 braceFoot = new(x, 1.55f, z);
                        Vector3 top = new(x - edge * 4.8f, deck - 0.58f, z);
                        Vector3 span = top - braceFoot;
                        float angle = Mathf.Atan2(-span.X, span.Y);
                        Basis brace = orientation * new Basis(Vector3.Back, angle);
                        // Rotate the brace about its centre as its ends meet the deck and piling.
                        Place(beam, at + orientation * ((braceFoot + top) * 0.5f), Vector3.Zero,
                            new Vector3(1.25f, span.Length(), 1.30f), brace, elevation: at.Y);
                    }

                    Place(beam, at, new Vector3(x, deck - 1.24f, 0f),
                        new Vector3(1.75f, 1.25f, depth + 1.2f), orientation);
                }

                const int steps = 4;
                for (int step = 1; step <= steps; step++)
                {
                    float rise = deck * step / steps;
                    float z = depth * 0.5f + 3.2f + (steps - step) * 2.35f;
                    Place(timber, at, new Vector3(0f, rise - 0.46f, z),
                        new Vector3(storehouse ? 11.5f : 9.4f, 0.92f, 2.65f), orientation);
                }
            }
        }

        foreach (Vector2 court in courts)
        {
            AddLaneEntry(court);
            Vector2 treeFoot = court + new Vector2(-55f, -4f / MeshStretch);
            RegisterTroopCover(treeFoot, 23f);
            Vector3 treeAt = RestGroundPosition(treeFoot, HeightAt(treeFoot));
            Vector3 at = RestGroundPosition(court, HeightAt(court));
            Vector3 well = new(37f, 0f, -4f);
            Place(basin, at, well + Vector3.Up * (wellMasonry is null ? 3f : 0f), new Vector3(16.8f, 6.1f, 16.8f));
            float waterLevel = wellMasonry is null ? 6.12f : 4.05f;
            Place(water, at, well + Vector3.Up * waterLevel, new Vector3(10.8f, 0.38f, 10.8f));
            Place(beam, at, well + Vector3.Up * 14.2f, new Vector3(20.2f, 1.5f, 2.2f));
            foreach (float side in new[] { -1f, 1f })
            {
                Place(stone, at, well + new Vector3(side * 8.9f, 0.54f, 0f), new Vector3(3.5f, 1.08f, 3.2f));
                Place(timber, at, well + new Vector3(side * 8.9f, 7.6f, 0f), new Vector3(1.8f, 13.1f, 1.8f));
                Place(beam, at, well + new Vector3(side * 1.45f, 9.3f, 0f), new Vector3(0.35f, 1.9f, 0.45f));
            }
            var axle = new Basis(Vector3.Back, Mathf.Pi * 0.5f);
            Place(pailBand, at, well + Vector3.Up * 13f, new Vector3(2.7f, 3.9f, 2.7f), axle);
            Place(rope, at, well + Vector3.Up * 11.02f, new Vector3(0.39f, 3.7f, 0.39f));
            Place(pail, at, well + Vector3.Up * 7.5f, new Vector3(3.95f, 2.7f, 3.95f));
            Place(pailBand, at, well + Vector3.Up * 8.4f, new Vector3(3.75f, 0.42f, 3.75f));
            Place(pailBand, at, well + Vector3.Up * 6.8f, new Vector3(3.35f, 0.34f, 3.35f));

            float turn = (court.X + court.Y * 0.37f) * 0.019f;
            Basis yaw = new(Vector3.Up, court.X * 0.016f + court.Y * 0.008f);
            Place(shade, treeAt, new Vector3(1.8f, 0.18f, 1.5f), new Vector3(14f, 1f, 12f), yaw);
            Place(trunk, treeAt, new Vector3(0f, 12.2f, 0f), new Vector3(4.5f, 26f, 4.5f),
                yaw * new Basis(Vector3.Back, -0.10f));
            if (riverTree)
            {
                for (int i = 0; i < 5; i++)
                {
                    float angle = i * 2.39996f;
                    Basis facing = yaw * new Basis(Vector3.Up, angle);
                    float rise = 26.0f + i % 3 * 1.7f;
                    Vector3 origin = new(1f, rise, 0.5f);
                    Vector3 tip = origin + facing.X * (6.0f + (i % 2) * 2.5f);
                    Place(treeCore, treeAt, tip, new Vector3(14.5f, 7.2f, 13.0f), facing);
                    Place(treeSprays, treeAt, tip + facing.X * 2.4f,
                        new Vector3(11.4f, 18f + i % 3 * 2f, 9.2f), facing * new Basis(Vector3.Right, (i % 2 - 0.5f) * 0.45f));
                    Place(treeSprays, treeAt, tip + Vector3.Up * 2.5f,
                        new Vector3(10.8f, 11.4f, 10f), facing * new Basis(Vector3.Right, -0.93f));
                }
            }
            else if (uplandTree)
            {
                for (int tier = 0; tier < 3; tier++)
                {
                    float spread = 22f - tier * 5.5f;
                    var crown = new Vector3(1f, 19f + tier * 6.4f, 0f);
                    Place(treeCore, treeAt, crown, new Vector3(spread * 0.70f, 16f, spread * 0.70f), yaw);
                    for (int branch = 0; branch < 4; branch++)
                    {
                        Basis branchYaw = yaw * new Basis(Vector3.Up, tier * 0.72f + branch * Mathf.Pi * 0.5f);
                        Basis bough = branchYaw * new Basis(Vector3.Back, -0.16f)
                            * new Basis(Vector3.Right, branch % 2 == 0 ? -0.38f : 0.52f);
                        Place(treeSprays, treeAt, crown - Vector3.Up * 5.1f, Vector3.One * (spread * 0.56f), bough);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    Basis branch = yaw * new Basis(Vector3.Up, i * 2.39996f);
                    Vector3 crown = branch.X * (4.5f + i * 0.65f) + Vector3.Up * (26f + i * 2.8f);
                    Place(treeCore, treeAt, crown, new Vector3(14f, 8f, 12f), branch);
                    Place(treeSprays, treeAt, crown - Vector3.Up * 1.6f, new Vector3(22f, 14f, 21f), branch);
                }
            }
            Place(grass, at, new Vector3(-62f, 3.4f, 3f), new Vector3(12f, 6.8f, 10f));
            Place(barrel, at, new Vector3(54f, 3.5f, 4f), new Vector3(7f, 7f, 7f));
            Place(barrel, at, new Vector3(63f, 2.7f, 6f), new Vector3(6f, 5.4f, 6f));
            Place(timber, at, new Vector3(-36f, 4.25f, 9f), new Vector3(14f, 1.25f, 5f));
            Place(stool, at, new Vector3(-40.8f, 1.85f, 9f), new Vector3(1.7f, 3.7f, 3.7f));
            Place(stool, at, new Vector3(-31.2f, 1.85f, 9f), new Vector3(1.7f, 3.7f, 3.7f));

            foreach (float sign in new[] { -1f, 1f })
            {
                float x = sign * 79f;
                Place(stone, at, new Vector3(x, 2.3f, 1.5f), new Vector3(3.8f, 4.6f, 26f));
                Place(beam, at, new Vector3(x, 7f, 1.5f), new Vector3(2.2f, 2f, 26f));
                Place(beam, at, new Vector3(x, 5.2f, -10.5f), new Vector3(2.5f, 10.4f, 2.5f));
                Place(beam, at, new Vector3(x, 5.2f, 13.5f), new Vector3(2.5f, 10.4f, 2.5f));
            }
        }

        void AddLaneEntry(Vector2 court)
        {
            float tile = BattleScene.PixelsPerTile;
            int x = Mathf.FloorToInt(court.X / tile);
            int y = Mathf.FloorToInt(court.Y / tile);
            int entrance = field.At(x, y - 2) == Ground.Road ? -1 : field.At(x, y + 2) == Ground.Road ? 1 : 0;
            if (entrance == 0)
            {
                return;
            }

            Vector2 lane = court + Vector2.Down * (entrance * 1.82f * tile);
            float deck = HeightAt(lane);
            Vector3 origin = RestGroundPosition(lane, deck);
            RegisterTroopCover(lane, 35f);
            const float postSide = 22f;
            const float beamBase = 26f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 foot = lane + Vector2.Right * (side * postSide);
                float elevation = HeightAt(foot);
                Vector3 at = RestGroundPosition(foot, elevation);
                float height = Mathf.Max(16f, deck - elevation + beamBase);
                Place(stone, at, Vector3.Up * 1.7f, new Vector3(7.4f, 3.5f, 7.3f));
                Place(timber, at, Vector3.Up * (height * 0.5f + 0.64f), new Vector3(3.4f, height, 3.7f));
                Place(beam, at, Vector3.Up * 3.3f, new Vector3(4.3f, 1.8f, 4.2f));
                Place(stone, at, new Vector3(side * 8.1f, 1.4f, 0.3f),
                    new Vector3(9.1f, 3.1f, 5.8f), new Basis(Vector3.Up, side * 0.16f));
                Basis brace = new(Vector3.Back, -side * 0.61f);
                Vector3 braceAt = origin + new Vector3(side * (postSide - 3.6f), beamBase - 3.6f, 0f);
                Place(beam, braceAt, Vector3.Zero, new Vector3(1.75f, 10.1f, 2.0f), brace, elevation: deck);
            }
            Place(timber, origin, new Vector3(0f, beamBase + 1.3f, 0f), new Vector3(48.3f, 3.1f, 4.8f));
            Place(roof, origin, new Vector3(0f, beamBase + 2.5f, 0f), new Vector3(51f, 5.5f, 11f));
            Place(beam, origin, new Vector3(0f, beamBase + 8.1f, 0f), new Vector3(45.8f, 0.95f, 1.7f));
            AddHouseShadow(castShadows, lane, new Vector2(51f, 11f), beamBase + 5.5f, 0f, lighting.Direction);
        }

        void Place(Mesh mesh, Vector3 origin, Vector3 offset, Vector3 scale, Basis? rotated = null, float? elevation = null)
        {
            if (!batches.TryGetValue(mesh, out List<GroundedTransform>? instances))
            {
                instances = [];
                batches.Add(mesh, instances);
            }

            Basis alignment = rotated ?? Basis.Identity;
            instances.Add(new GroundedTransform(new Transform3D(alignment.ScaledLocal(scale), origin + alignment * offset), elevation ?? origin.Y));
        }

        foreach ((Mesh mesh, List<GroundedTransform> instances) in batches)
        {
            AddGroundedBatch(_hamlets, mesh, instances);
        }

        PresentHamletShadows(castShadows, lighting);
        RefreshTerrain();
    }

    private static Material HamletTimber()
    {
        using Image? planks = TownSpatialView.LoadTownTimber();
        return new StandardMaterial3D
        {
            AlbedoTexture = planks is null ? null : ImageTexture.CreateFromImage(planks),
            AlbedoColor = new Color("#ab8156"),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Roughness = 0.98f,
        };
    }

    private static Mesh HamletRoof(Color hue, float hip, float curl)
    {
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        var paint = new StandardMaterial3D
        {
            AlbedoColor = hue,
            AlbedoTexture = _hamletTiles ??= PaintHamletTiles(),
            EmissionEnabled = true,
            Emission = hue,
            EmissionEnergyMultiplier = 0.17f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1f,
        };
        mesh.SetMaterial(paint);
        const int strips = 4;
        foreach (float sign in new[] { -1f, 1f })
        {
            for (int row = 0; row < strips; row++)
            {
                float t = row / (float)strips;
                float next = (row + 1) / (float)strips;
                for (int column = 0; column < strips; column++)
                {
                    float u = column / (float)strips;
                    float right = (column + 1) / (float)strips;
                    Quad(Slope(u, t, sign), Slope(right, t, sign), Slope(u, next, sign), Slope(right, next, sign), Vector3.Back * sign);
                    Quad(HipEnd(u, t, sign), HipEnd(right, t, sign), HipEnd(u, next, sign), HipEnd(right, next, sign), Vector3.Right * sign);
                }
            }
        }
        return mesh.Commit();

        (Vector3, Vector2) Slope(float u, float t, float sign)
        {
            float x = u * 2f - 1f;
            float corner = x * x;
            return (new Vector3(x * (0.5f - hip * t), Rise(t, corner * corner), sign * 0.5f * (1f - t)), new Vector2(u, t));
        }

        (Vector3, Vector2) HipEnd(float u, float t, float sign) =>
            (new Vector3(sign * (0.5f - hip * t), Rise(t, 1f), (u - 0.5f) * (1f - t)), new Vector2(u, t));

        float Rise(float t, float corner)
        {
            float lip = 1f - t;
            return t * (0.72f + 0.28f * t) + curl * (0.42f * lip * lip * lip + corner * lip * lip);
        }

        void Quad((Vector3, Vector2) a, (Vector3, Vector2) b, (Vector3, Vector2) c, (Vector3, Vector2) d, Vector3 outward)
        {
            Triangle(a, b, c, outward);
            Triangle(c, b, d, outward);
        }

        void Triangle((Vector3 Point, Vector2 UV) a, (Vector3 Point, Vector2 UV) b, (Vector3 Point, Vector2 UV) c, Vector3 outward)
        {
            Vector3 normal = (b.Point - a.Point).Cross(c.Point - a.Point);
            if (normal.LengthSquared() < 1e-8f)
            {
                return;
            }
            if (normal.Y < 0f || (normal.Y == 0f && normal.Dot(outward) < 0f))
            {
                normal = -normal;
                (b, c) = (c, b);
            }
            normal = normal.Normalized();
            Vertex(a);
            Vertex(c);
            Vertex(b);

            void Vertex((Vector3 Point, Vector2 UV) vertex)
            {
                mesh.SetUV(vertex.UV);
                mesh.SetNormal(normal);
                mesh.AddVertex(vertex.Point);
            }
        }
    }

    private static ImageTexture PaintHamletTiles()
    {
        const int width = 48, height = 32;
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        for (int y = 0; y < height; y++)
        {
            int row = y / 5;
            for (int x = 0; x < width; x++)
            {
                int shift = x + row * 3;
                float pigment = (shift / 7 + row * 19) % 5 * 0.033f;
                float sun = (y % 5) switch { 0 => 0.94f, 4 => 0.57f, _ => 0.76f };
                if (shift % 7 == 0)
                {
                    sun *= 0.82f;
                }

                float value = Mathf.Min(1f, sun + pigment);
                image.SetPixel(x, y, new Color(value, value, value));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
