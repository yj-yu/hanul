using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Offsets from the outer lane of the gate. The field's first fork lies
    // 27 units out, so only the first row can carry a continuous kerb.
    private static readonly Vector2[] GateVergeOffsets =
    {
        new(11.5f, 16f), new(20f, 16f), new(48f, 48f), new(32f, 96f),
    };

    private void AddFieldGateVerges(SurfaceTool mesh, Vector2 gate, bool paved, Func<Vector2, bool> clear)
    {
        for (int side = -1; side <= 1; side += 2)
        for (int i = 0; i < GateVergeOffsets.Length; i++)
        {
            Vector2 offset = GateVergeOffsets[i];
            // Beyond the fork try the neighbouring strip before giving up.
            // Place at most one clump per station, irrespective of road count.
            for (int step = 0; step < (i >= 2 ? 3 : 1); step++)
            {
                Vector2 at = gate + new Vector2(side * (offset.X + TownGround.Tile * step), offset.Y);
                float half = i >= 2 ? 7f : 4f;
                if (i != 0 && (!Dry(at) || !Dry(at + new Vector2(-half, -5.5f)) || !Dry(at + new Vector2(half, -5.5f))
                    || !Dry(at + new Vector2(-half, 5.5f)) || !Dry(at + new Vector2(half, 5.5f)))) continue;
                GateVerge(mesh, Spatial(at), Vector3.Back, side, i, _fieldBiome, paved);
                break;
            }
        }

        bool Dry(Vector2 at) => Mathf.Abs(FieldSurfaceLevel(at)) <= .05f && clear(at);
    }

    private void AddTownGateVerges(ArrayMesh ground, TownPlan plan, int tile, Terrain terrain, bool paved,
        IReadOnlyList<Building> buildings, Prop[] props)
    {
        if (!plan.Walled) return;
        using var mesh = FieldSurface();
        mesh.SetMaterial(_streetMaterial);
        bool any = false;
        for (int y = 1; y < plan.Height - 1; y++)
        for (int x = 1; x < plan.Width - 1; x++)
        {
            if (plan[x, y] != TownTile.Gate) continue;
            bool lateral = !Boundary(plan[x - 1, y]) && !Boundary(plan[x + 1, y]);
            Vector2 outward = lateral ? (x < plan.CenterX ? Vector2.Left : Vector2.Right)
                : (y < plan.CenterY ? Vector2.Up : Vector2.Down);
            Vector2 gate = new Vector2(x + .5f, y + .5f) * tile;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 across = outward.Orthogonal() * side;
                // A second gate or road tile is the other half of a wide
                // crossing. Only its outside edges may carry a shoulder.
                if (!Is(gate + outward * tile, TownTile.Road)
                    || !Is(gate + (outward + across) * tile, TownTile.Open)) continue;
                for (int i = 0; i < GateVergeOffsets.Length; i++)
                {
                    Vector2 offset = GateVergeOffsets[i];
                    Vector2 axis = gate + outward * offset.Y;
                    if (!Is(axis, TownTile.Road)) break;
                    for (int step = 0; step < (i >= 2 ? 3 : 1); step++)
                    {
                        Vector2 at = axis + across * (offset.X + tile * step);
                        if (!Is(at, TownTile.Open)) break;
                        if (!Free(at, i == 0 ? 2f : 7.5f)) continue;
                        GateVerge(mesh, Spatial(at, Deck), Spatial(outward).Normalized(), side, i, terrain, paved);
                        any = true;
                        break;
                    }
                }
            }
        }
        if (any) mesh.Commit(ground);

        static bool Boundary(TownTile kind) => kind is TownTile.Wall or TownTile.Tower or TownTile.Gate;
        bool Is(Vector2 at, TownTile kind)
        {
            int x = Mathf.FloorToInt(at.X / tile), y = Mathf.FloorToInt(at.Y / tile);
            return plan.InBounds(x, y) && plan[x, y] == kind;
        }

        bool Free(Vector2 at, float margin)
        {
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i].Bounds.Grow(margin).HasPoint(at)) return false;
            foreach (Prop prop in props)
            {
                if (prop.Lot is { } lot && lot.Grow(margin).HasPoint(at)) return false;
                if (prop.Feet.DistanceSquaredTo(at) < (7f + margin) * (7f + margin)) return false;
                // A free-standing field occupies a two-tile patch behind its feet.
                if (prop.Name.StartsWith("ok_", StringComparison.Ordinal)
                    && new Rect2(prop.Feet - new Vector2(13f, 24f), new Vector2(26f, 21f)).Grow(margin).HasPoint(at))
                    return false;
            }
            return true;
        }
    }

    // Build in the physical XZ frame so a side gate turns the same facets
    // towards the sun. All shapes are opaque and open only on the underside.
    private static void GateVerge(SurfaceTool mesh, Vector3 origin, Vector3 forward, int side, int patch,
        Terrain terrain, bool paved)
    {
        Vector3 across = new Vector3(forward.Z, 0f, -forward.X) * side;
        uint seed = TownGround.Hash(patch, side, 7369ul + (ulong)terrain);
        // The outer stations each have a full tile. Vary the shoulder and
        // direction of the tuft without changing any simulation state.
        if (patch >= 2)
        {
            float flip = (seed & 64) == 0 ? 1f : -1f;
            across *= flip * (1.65f + seed % 7 * .04f);
            forward *= flip * 1.14f;
        }
        bool dry = terrain is Terrain.Desert or Terrain.Steppe;
        var (edge, surface, _) = RegionalRoadPalette(terrain, highway: true);
        Color soil = new Color(edge).Lerp(new Color(surface), .42f);
        Color stone = soil.Lerp(new Color(dry ? "#d5b37d" : paved ? "#a9a99d" : "#a1957d"), .78f);
        Color leaf = new(dry ? "#b89e58" : terrain is Terrain.Forest or Terrain.Jungle ? "#619640" : "#84a445");
        float shift = (seed % 9 - 4f) * .27f;
        if (patch == 0)
        {
            Mound(0f, 0f, 1.46f, 6.8f, .94f, paved ? stone.Darkened(.21f) : soil);
            Mound(-.34f, -3.2f + shift, 1.08f, 2.1f, 1.62f, stone);
            Mound(.43f, .34f + shift, .94f, 1.45f, 1.29f, stone.Lightened(.11f));
            Tuft(.48f, 3.14f + shift, 2.9f);
            return;
        }

        float scale = patch >= 2 ? 1.56f : 1f;
        Color turf = dry ? soil : soil.Lerp(leaf.Darkened(.24f), .68f);
        Mound(.56f, shift, 2.88f, 5.1f, .96f * scale, turf);
        Mound(-2.23f, -1.9f + shift, 1.32f, 1.74f, 1.66f * scale, stone);
        Mound(-2.83f, .8f + shift, .74f, .92f, .85f, stone.Darkened(.13f));
        Tuft(-.19f, 2.54f + shift, 3.7f * scale);
        if (terrain != Terrain.Desert)
        {
            Tuft(1.4f, -.49f + shift, 4.3f * scale);
            if (!GameOptions.LowGraphics) Tuft(.25f, -3.5f + shift, 3.23f * scale);
        }

        Vector3 Point(float x, float z, float h = -.05f) => origin + across * x + forward * z + Vector3.Up * h;

        void Mound(float x, float z, float w, float l, float h, Color tint)
        {
            Vector3 a = Point(x - w, z - l * .72f), b = Point(x + w * .71f, z - l);
            Vector3 c = Point(x + w, z + l * .85f), d = Point(x - w * .72f, z + l);
            Vector3 e = Point(x + w * .15f, z - l * .52f, h), f = Point(x - w * .17f, z + l * .41f, h * .81f);
            Face(a, b, e, tint);
            Face(b, c, e, tint);
            Face(e, c, f, tint);
            Face(c, d, f, tint);
            Face(d, a, f, tint);
            Face(f, a, e, tint);
        }

        void Tuft(float x, float z, float height)
        {
            float spread = patch >= 2 ? 1.65f : 1f;
            for (int n = -1; n <= 1; n++)
            {
                float root = x + n * .39f * spread;
                Vector3 a = Point(root - .4f * spread, z - .41f * spread);
                Vector3 b = Point(root + .45f * spread, z - .31f * spread);
                Vector3 c = Point(root, z + .62f * spread);
                Vector3 tip = Point(x + n * .97f * spread, z + (n * .66f - .45f) * spread,
                    height * (n == 0 ? 1f : .76f) * (dry ? .76f : 1f));
                Color tint = leaf.Lightened((seed >> (n + 1) * 3) % 7 * .034f);
                Face(a, b, tip, tint, leafTip: true);
                Face(b, c, tip, tint, leafTip: true);
                Face(c, a, tip, tint, leafTip: true);
            }
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Color tint, bool leafTip = false)
        {
            if (side < 0) (a, b) = (b, a);
            // The field paving casts no shadows. Shade the soil contact
            // directly on the lower vertices, leaving its direction unbaked.
            Color root = tint.Darkened(leafTip ? .09f : .38f);
            mesh.SetNormal((c - a).Cross(b - a).Normalized());
            Vertex(a, a.Y < origin.Y ? root : tint);
            Vertex(b, b.Y < origin.Y ? root : tint);
            Vertex(c, leafTip ? tint.Lightened(.25f) : tint);
        }

        void Vertex(Vector3 at, Color tint)
        {
            mesh.SetColor(tint);
            mesh.SetUV(new Vector2(at.X, at.Z / DepthScale));
            mesh.AddVertex(at);
        }
    }
}
