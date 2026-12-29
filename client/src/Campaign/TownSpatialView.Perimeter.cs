using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<(Vector2 Feet, bool Tiled)> _gateSteps = new();
    private readonly List<ShaderMaterial> _sideGateSurfaces = new();

    // A tall gallery crosses much more of the screen than a wall. Open just
    // around a single costume, retaining more space for a standard or party.
    private static Vector4 SideGateSight(Vector4 focus)
    {
        focus.W = TiledSight(focus.W);
        return focus;
    }

    private static float TiledSight(float radius) =>
        radius * Mathf.Lerp(.745f, .84f, Mathf.SmoothStep(27f, 45f, radius));

    // Keep the lintel and posts on both sides of an entrance. A clear
    // circle around the walker is enough under a low tiled roof. Fenced
    // openings still need the extra space to show the road under the arch.
    private float GateSight(Vector2 feet, float radius)
    {
        const float near = TownGround.Tile, far = 3 * TownGround.Tile;
        if (radius >= 34f) return radius;
        float distance = far * far;
        bool tiled = false;
        foreach (var step in _gateSteps)
        {
            float d = feet.DistanceSquaredTo(step.Feet);
            if (d >= distance) continue;
            distance = d;
            tiled = step.Tiled;
        }
        if (distance >= far * far) return radius;
        float atGate = tiled ? TiledSight(radius) : Mathf.Min(34f, radius * 1.5f);
        return Mathf.Lerp(atGate, radius, Mathf.SmoothStep(near, far, Mathf.Sqrt(distance)));
    }

    // In gate coordinates X runs along the wall. In the street these
    // dimensions are exchanged when the box mesh is made.
    private static Vector3 CurtainSize(int tile) => new(tile * DepthScale, 13f, tile);

    private static (Vector2 Point, bool Tall, int GateStep) PerimeterCell(TownPlan plan, int x, int y, int tile)
    {
        bool north = GateSurvey.IsSideOpening(plan, x, y - 1), south = GateSurvey.IsSideOpening(plan, x, y + 1);
        int step = north == south ? 0 : north ? -1 : 1;
        Vector2 point = new Vector2(x + .5f, y + .5f) * tile;
        // A tower overhangs by one unit. Move its base away from the opening.
        point.Y -= step / DepthScale;
        return (point, plan[x, y] == TownTile.Tower || north || south, step);
    }

    private void AddTownPerimeter(TownPlan plan, int tile, TownStyleDef? style, Material stone, Material timber, Material cap)
    {
        _gateSteps.Clear();
        _sideGateSurfaces.Clear();
        _sideGateArms = null;
        string tradition = style?.Wall ?? "stone";
        bool openGate = tradition is "wagon" or "wreck";
        bool fenced = tradition is "hedge" or "thorn" or "palisade" or "reed" or "wagon";
        bool tiled = !fenced && !openGate && style?.Roof == "curved_tile";
        bool foliage = tradition is "hedge" or "thorn";
        bool shortWall = foliage || tradition == "wagon";
        bool thinReed = tradition == "reed";
        var walls = new List<Transform3D>();
        var towers = new List<Transform3D>();
        var caps = new List<Transform3D>();
        var watchPosts = new List<Vector2>();
        var sideGates = new List<(Vector2 Centre, float Span)>();
        var posts = new List<Transform3D>();
        var rails = new List<Transform3D>();
        var hedgeBase = new List<Transform3D>();
        var hedgeTips = new List<Transform3D>();
        Vector3 curtain = CurtainSize(tile), pier = GatePierSize(tile), coping = GateCopingSize(tile);
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile kind = plan[x, y];
                // Only a low front arch adjusts the pavement opening.
                if (kind == TownTile.Gate && !SideGate(x, y))
                    _gateSteps.Add((new Vector2(x + .5f, y + .5f) * tile, tiled));
                if (kind == TownTile.Gate && (x == 0 || plan[x - 1, y] != TownTile.Gate))
                {
                    int width = 1;
                    while (x + width < plan.Width && plan[x + width, y] == TownTile.Gate)
                    {
                        width++;
                    }
                    if (IsWall(x - 1, y) || IsWall(x + width, y))
                    {
                        Vector2 entry = new Vector2(x + width * 0.5f, y + 0.5f) * tile;
                        if (tradition == "wagon")
                        {
                            AddWagonGate(entry, width * tile, timber, style?.Colors.Accent);
                        }
                        else
                        {
                            AddGate(entry, width * tile, stone, timber, cap,
                                clearMasonry: tiled);
                        }
                    }
                }
                if (kind is not (TownTile.Wall or TownTile.Tower))
                {
                    continue;
                }

                var (point, tall, step) = PerimeterCell(plan, x, y, tile);
                if (!fenced || tall)
                {
                    if (step != 0)
                    {
                        int width = 1;
                        while (width < 4 && SideGate(x, y + step * (width + 1))) width++;
                        if (width <= 3 && IsWall(x, y + step * (width + 1)) && !SideGate(x, y + step * (width + 2)))
                        {
                            if (step > 0)
                                sideGates.Add((new Vector2(x + .5f, y + 1f + width * .5f) * tile, width * tile * DepthScale));
                            if (openGate) watchPosts.Add(point);
                        }
                        else watchPosts.Add(point);
                    }
                    float height = tall ? pier.Y : curtain.Y;
                    (tall ? towers : walls).Add(Upright(point, height * .5f));
                    caps.Add(Upright(point, height + coping.Y * .5f));
                    continue;
                }

                bool alongX = IsBoundary(x - 1, y) || IsBoundary(x + 1, y);
                bool alongY = IsBoundary(x, y - 1) || IsBoundary(x, y + 1);
                if (alongX || !alongY)
                {
                    AddFenceSpan(point, Vector2.Right);
                }
                if (alongY)
                {
                    AddFenceSpan(point, Vector2.Down);
                }
            }
        }

        AddMasonry(new BoxMesh { Size = new Vector3(curtain.Z, curtain.Y, curtain.X), Material = stone }, walls);
        AddMasonry(new BoxMesh { Size = new Vector3(pier.Z, pier.Y, pier.X), Material = stone }, towers);
        AddMasonry(new BoxMesh { Size = new Vector3(coping.Z, coping.Y, coping.X), Material = cap }, caps);
        if (sideGates.Count > 0)
            AddSideGatehouses(sideGates, pier, timber, cap, style, openGate);
        // Like the open wagon and wreck approaches outside, leave the sky clear between posts.
        if (watchPosts.Count > 0)
        {
            var postsAt = new List<Transform3D>();
            var beamsAt = new List<Transform3D>();
            Mesh roof = GateRoof(12f, cap, curved: style?.Roof == "curved_tile");
            foreach (Vector2 foot in watchPosts)
            {
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector2 row = foot + Vector2.Down * (sign * 7f / DepthScale);
                    postsAt.Add(Upright(row + Vector2.Left * 6f, 25f));
                    postsAt.Add(Upright(row + Vector2.Right * 6f, 25f));
                    beamsAt.Add(Upright(row, 29.5f));
                }
                GatePiece(foot, 25f, new Vector3(6f, 7f, 6f), _lanternPaper);
                _fortifications.AddChild(new MeshInstance3D
                {
                    Mesh = roof,
                    Position = Spatial(foot, 14.5f),
                    Scale = new Vector3(1f, .56f, .67f),
                });
            }
            AddMasonry(new BoxMesh { Size = new Vector3(2.4f, 9f, 2.4f), Material = timber }, postsAt);
            AddMasonry(new BoxMesh { Size = new Vector3(20f, 2f, 3f), Material = timber }, beamsAt);
        }
        if (fenced)
        {
            AddMasonry(new CylinderMesh { Height = 1f, TopRadius = 0.29f, BottomRadius = 0.5f,
                RadialSegments = 5, Rings = StraightRings, Material = timber }, posts);
            AddMasonry(new BoxMesh { Size = Vector3.One, Material = timber }, rails);
            if (foliage)
            {
                bool thorn = tradition == "thorn";
                AddHedgeMasses(hedgeBase, hedgeTips, thorn, seasonal: true);
            }
        }

        static Transform3D Upright(Vector2 point, float height) => new(Basis.Identity, Spatial(point, height));
        bool IsWall(int x, int y) => x >= 0 && y >= 0 && x < plan.Width && y < plan.Height
            && plan[x, y] is (TownTile.Wall or TownTile.Tower);
        bool IsBoundary(int x, int y) => IsWall(x, y) || x >= 0 && y >= 0 && x < plan.Width && y < plan.Height
            && plan[x, y] == TownTile.Gate;
        bool SideGate(int x, int y) => GateSurvey.IsSideOpening(plan, x, y);

        void AddFenceSpan(Vector2 point, Vector2 axis)
        {
            float board = thinReed ? 2.4f : 3.7f;
            int count = thinReed ? 6 : 4;
            float height = shortWall ? 7.8f : 14f;
            bool horizontal = axis.X != 0f;
            for (int n = 0; n < count; n++)
            {
                Vector2 at = point + axis * (((n + 0.5f) / count - 0.5f) * tile);
                float sway = Mathf.Sin(at.X * 0.43f + at.Y * 0.61f);
                float lift = height + sway * 1.85f;
                Place(posts, at, lift * 0.5f, new Vector3(board, lift, board * 0.88f),
                    new Basis(Vector3.Back, sway * 0.07f));
                if (foliage && n % 2 == 0)
                {
                    float yaw = (horizontal ? 0f : -Mathf.Pi * 0.5f) + sway * 0.24f;
                    var lean = new Basis(Vector3.Up, yaw);
                    float across = sway * 1.3f;
                    Vector2 shoulder = axis.Orthogonal();
                    Place(hedgeBase, at + shoulder * across, 3.91f + sway * 0.37f,
                        new Vector3(11.5f + sway * 1.2f, 7.8f + sway * 0.71f, 7.1f), lean);
                    Place(hedgeTips, at + axis * (1.6f + sway) - shoulder * across * 0.65f, 5.30f - sway * 0.79f,
                        new Vector3(7.6f, 5.5f + sway, 6.2f - sway), lean);
                }
            }
            Vector3 beam = horizontal ? new Vector3(tile + 0.6f, 1.45f, 2.25f)
                : new Vector3(2.25f, 1.45f, tile * DepthScale + 0.6f);
            Place(rails, point, height * 0.38f, beam, Basis.Identity);
            if (!shortWall)
            {
                Place(rails, point, height * 0.68f, beam, Basis.Identity);
            }
        }

        void Place(List<Transform3D> batch, Vector2 at, float height, Vector3 size, Basis basis) =>
            batch.Add(new Transform3D(basis.ScaledLocal(size), Spatial(at, height)));
    }

    private void AddSideGatehouses(List<(Vector2 Centre, float Span)> gates, Vector3 pier, Material timber,
        Material cap, TownStyleDef? style, bool open)
    {
        var gate = new Gatehouse();
        var shields = new List<Transform3D>();
        var turn = new Basis(Vector3.Up, Mathf.Pi * .5f);
        bool tiled = style?.Roof == "curved_tile";
        string wall = style?.Wall ?? "stone";
        bool masonry = wall is "mud" or "brick" or "coral" or "rock" or "lava";
        bool domed = masonry && style?.Roof is "dome" or "shell";
        bool fenced = wall is "hedge" or "thorn" or "palisade" or "reed";
        foreach (var (centre, span) in gates)
        {
            var frame = new Transform3D(turn, Spatial(centre));
            for (int side = -1; side <= 1; side += 2)
            for (int front = -1; front <= 1; front += 2)
            {
                float across = side * (span + pier.X) * .5f;
                var facing = new Basis(Vector3.Up, front * Mathf.Pi * .5f);
                shields.Add(new Transform3D(facing, frame * new Vector3(across, 10f, front * (pier.Z * .5f + .2f))));
                if (!open)
                    gate.Lantern(frame, side * (span * .5f + 3.5f), front * (pier.Z * .5f + 2.4f), _fixedLamps);
            }
            if (open) continue;
            if (tiled)
            {
                gate.TiledArch(frame, span);
                continue;
            }

            // Follow the local silhouette of the outer approach. A domed
            // or terraced parapet replaces the pitched mesh in the same batch.
            Gatehouse.Place(gate.Wood, frame, new(0, 22f, 0), new(span + 17f, 5f, 18f));
            if (masonry)
            {
                Gatehouse.Place(gate.Wood, frame, new(0, 25.8f, 0), new(span + 21f, 3.2f, 20f));
                if (domed)
                    Gatehouse.Place(gate.Roofs, frame, new(0, 27.4f, 0), new(span * .5f + 7f, DomeRise(style?.Roof), 9.5f));
                else
                {
                    Gatehouse.Place(gate.Roofs, frame, new(0, 28.6f, 0), new(span + 24f, 2.8f, 22f));
                    Gatehouse.Place(gate.Roofs, frame, new(0, 31f, 0), new(span + 11f, 2.3f, 17f));
                }
            }
            else
            {
                float depth = fenced ? (wall == "reed" ? .69f : .51f) : wall == "snow" ? .68f : 1f;
                float slope = fenced ? .48f : wall == "snow" ? .75f : 1f;
                Gatehouse.Place(gate.Wood, frame, new(0, 24.5f, 0), new(span + 20f, 2.5f, depth * 32f));
                Gatehouse.Place(gate.Roofs, frame, new(0, 25f - 27f * slope, 0), new((span + 24f) / 60f, slope, depth));
            }
        }
        var cloth = StreetFitting(Colors.White);
        var signs = AddFieldInstances(new QuadMesh { Size = GateShieldSize, Material = cloth }, shields, castShadows: false)!;
        signs.Visible = false;
        _sideGateArms = (signs, cloth, int.MinValue);
        if (open) return;

        // The three batches retain the gallery opening. Pier shields stay with the wall.
        var lacquer = (ShaderMaterial)timber.Duplicate();
        var paper = StreetFitting(_lanternPaper.AlbedoColor);
        paper.SetShaderParameter("light_color", _lanternPaper.Emission);
        var tiles = tiled ? GateTiles(cap, style!, turned: true) : (ShaderMaterial)cap.Duplicate();
        if (!tiled) _seasonRoofs.Add(tiles);
        _streetSurfaces.Add(lacquer);
        _sideGateSurfaces.Add(lacquer);
        _sideGateSurfaces.Add(paper);
        _sideGateSurfaces.Add(tiles);
        AddFieldInstances(new BoxMesh { Material = lacquer }, gate.Wood);
        AddFieldInstances(new BoxMesh { Material = paper }, gate.Lamps, castShadows: false);
        Mesh roof = tiled ? GateRoof(30f, tiles, ridgeCap: true)
            : domed ? new SphereMesh { Radius = 1f, Height = 2f, IsHemisphere = true, RadialSegments = 8, Rings = 4, Material = tiles }
            : masonry ? new BoxMesh { Material = tiles }
            : GateRoof(30f, tiles, curved: !fenced && wall != "snow");
        AddFieldInstances(roof, gate.Roofs);
    }

    private void AddHedgeMasses(List<Transform3D> lower, List<Transform3D> upper, bool thorn, bool seasonal)
    {
        Material shade = FoliageMaterial(new Color(thorn ? "#515435" : "#425e38"), seasonal);
        Material growth = FoliageMaterial(new Color(thorn ? "#75814a" : "#627d46"), seasonal);
        AddFieldInstances(CanopyVolume(shade), lower);
        AddFieldInstances(CanopyVolume(growth), upper);
    }

    private void AddWagonGate(Vector2 entry, float clearSpan, Material timber, string? accent)
    {
        Material cloth = StreetFitting(MaterialColor(accent ?? "#98563f"));
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 post = entry + Vector2.Right * ((clearSpan * 0.5f + 2.1f) * side);
            GatePiece(post, 9.3f, new Vector3(4f, 19f, 4.8f), timber);
            GatePiece(post + Vector2.Right * (4.1f * side), 16.8f, new Vector3(12.5f, 1f, 1.6f), timber);
            GatePiece(post + new Vector2(4.9f * side, 0.8f), 13f, new Vector3(7.6f, 5.7f, 0.62f), cloth);
            GatePiece(post + new Vector2(0f, 3f), 11.1f, new Vector3(3.1f, 4f, 2.8f), _lanternPaper);
        }
    }
}
