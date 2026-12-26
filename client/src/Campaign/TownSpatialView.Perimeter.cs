using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<Vector2> _gateSteps = new();

    // Clear a step of pavement on either side of a walker under the arch.
    // Measure from each open tile so wide and off-centre crossings work too.
    private float GateSight(Vector2 feet, float radius)
    {
        const float near = TownGround.Tile, far = 3 * TownGround.Tile;
        if (radius >= 34f) return radius;
        float distance = far * far;
        foreach (Vector2 step in _gateSteps)
            distance = Mathf.Min(distance, feet.DistanceSquaredTo(step));
        if (distance >= far * far) return radius;
        // Preserve fades on a destination coming into focus.
        return Mathf.Lerp(Mathf.Min(34f, radius * 1.5f), radius, Mathf.SmoothStep(near, far, Mathf.Sqrt(distance)));
    }

    private void AddTownPerimeter(TownPlan plan, int tile, TownStyleDef? style, Material stone, Material timber, Material cap)
    {
        _gateSteps.Clear();
        string tradition = style?.Wall ?? "stone";
        bool fenced = tradition is "hedge" or "thorn" or "palisade" or "reed" or "wagon";
        bool foliage = tradition is "hedge" or "thorn";
        bool shortWall = foliage || tradition == "wagon";
        bool thinReed = tradition == "reed";
        var walls = new List<Vector3>();
        var towers = new List<Vector3>();
        var caps = new List<Vector3>();
        var watchPosts = new List<Vector2>();
        var posts = new List<Transform3D>();
        var rails = new List<Transform3D>();
        var hedgeBase = new List<Transform3D>();
        var hedgeTips = new List<Transform3D>();
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile kind = plan[x, y];
                if (kind == TownTile.Gate)
                    _gateSteps.Add(new Vector2(x + .5f, y + .5f) * tile);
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
                            AddGate(entry, width * tile, stone, timber, cap);
                        }
                    }
                }
                if (kind is not (TownTile.Wall or TownTile.Tower))
                {
                    continue;
                }

                // As in LayWall, north-south walls frame the road with paired
                // towers. Use the existing wall cells, never the walkable gap.
                bool north = SideGate(x, y - 1), south = SideGate(x, y + 1);
                bool tall = kind == TownTile.Tower || north || south;
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f) * tile;
                if (!fenced || tall)
                {
                    // The tower mesh overhangs a wall tile by one unit.
                    if (north != south)
                    {
                        point.Y += (north ? 1f : -1f) / DepthScale;
                        watchPosts.Add(point);
                    }
                    (tall ? towers : walls).Add(Spatial(point, tall ? 9.5f : 6.5f));
                    caps.Add(Spatial(point, tall ? 20f : 14f));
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

        AddMasonry(new BoxMesh { Size = new Vector3(tile, 13f, tile * DepthScale), Material = stone }, walls);
        AddMasonry(new BoxMesh { Size = new Vector3(tile + 2f, 19f, tile * DepthScale + 2f), Material = stone }, towers);
        AddMasonry(new BoxMesh { Size = new Vector3(tile + 1f, 2f, tile * DepthScale + 1f), Material = cap }, caps);
        // Side gates are seen along the road. Split the lookout in two
        // so a player can still pick the paving between the towers.
        if (watchPosts.Count > 0)
        {
            var postsAt = new List<Vector3>();
            var beamsAt = new List<Vector3>();
            Mesh roof = GateRoof(12f, cap, curved: style?.Roof == "curved_tile");
            foreach (Vector2 foot in watchPosts)
            {
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector2 row = foot + Vector2.Down * (sign * 7f / DepthScale);
                    postsAt.Add(Spatial(row + Vector2.Left * 6f, 25f));
                    postsAt.Add(Spatial(row + Vector2.Right * 6f, 25f));
                    beamsAt.Add(Spatial(row, 29.5f));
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
            AddFieldInstances(new CylinderMesh { Height = 1f, TopRadius = 0.29f, BottomRadius = 0.5f,
                RadialSegments = 5, Material = timber }, posts);
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, rails);
            if (foliage)
            {
                bool thorn = tradition == "thorn";
                AddHedgeMasses(hedgeBase, hedgeTips, thorn, seasonal: true);
            }
        }

        bool IsWall(int x, int y) => x >= 0 && y >= 0 && x < plan.Width && y < plan.Height
            && plan[x, y] is (TownTile.Wall or TownTile.Tower);
        bool IsBoundary(int x, int y) => IsWall(x, y) || x >= 0 && y >= 0 && x < plan.Width && y < plan.Height
            && plan[x, y] == TownTile.Gate;
        bool SideGate(int x, int y) => plan.InBounds(x, y) && plan[x, y] == TownTile.Gate
            && !IsBoundary(x - 1, y) && !IsBoundary(x + 1, y);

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
