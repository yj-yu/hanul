using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial record GateSurvey
{
    internal Dictionary<uint, Vector2> GroveSites { get; } = new();
    internal List<Vector2> EdgeTrees { get; } = new();
    internal List<Transform3D> VergeStones { get; } = new();
    internal Mesh? VergeRock { get; set; }
}

public partial class FieldView
{
    private bool ClearGatePlanting(Vector2 at)
    {
        if (!Walkable(at) || IsWater(at) || TerrainRoadDistanceSquared(at) < 18f * 18f) return false;
        foreach (var site in _sites)
            if (site.Feet.DistanceSquaredTo(at) < (site.SaltMirror ? 84f * 84f : 49f * 49f)) return false;
        foreach (var exit in _exits)
            if (exit.Point.DistanceSquaredTo(at) < 38f * 38f) return false;
        foreach (var node in _nodes)
            if (node.Feet.DistanceSquaredTo(at) < 24f * 24f) return false;
        return true;
    }
}

internal sealed partial class TownSpatialView
{
    // Grow the town's verge in the field's existing tree batches. Resolve
    // obstacles once, before either camera starts following the traveller.
    internal void PlanGateGrove(Terrain terrain, int region, IReadOnlyList<GroundArt.Decoration> decor,
        List<(Vector2 Feet, float Height, uint Seed)> trees, Func<Vector2, bool> clear)
    {
        if (_fieldSurvey is not { } gate) return;
        gate.GroveSites.Clear();
        gate.EdgeTrees.Clear();
        gate.VergeStones.Clear();
        gate.VergeRock = null;
        var plan = gate.Plan;
        const int tile = TownGround.Tile;
        var size = new Vector2(plan.Width, plan.Height) * tile;
        int side = gate.Inward.X == 1 ? 3 : 1;
        bool wooded = terrain is Terrain.Forest or Terrain.Jungle;
        bool dry = terrain is Terrain.Desert or Terrain.Steppe;
        bool harbour = HasOpenHarbour(plan);
        float border = side == 1 ? size.X : 0f;
        float shore = harbour ? HarbourShore(plan, side == 1 ? plan.Width - 1 : 0, tile) : size.Y;
        var rocks = new List<Transform3D>();
        ReadOnlySpan<Vector2> offsets = [default, new(-13, 0), new(13, 0), new(0, -12), new(0, 12),
            new(-22, -9), new(22, 9), new(-22, 9), new(22, -9)];
        for (float along = 15f; along < size.Y; along += wooded ? 35f : 49f)
        {
            Vector2 root = SkirtSite(size, side, along, region, gate, out uint seed);
            bool tree = wooded || (!dry && seed % 3 == 0);
            bool rock = dry || seed % 3 == 1;
            if ((!tree && !rock) || Mathf.Abs(gate.ToField(root).X - gate.FieldFoot.X) > GateSurvey.ForkHalfWidth) continue;
            foreach (var offset in offsets)
            {
                var site = root + offset;
                if ((border - site.X) * gate.Inward.X < 19f || !Free(site)) continue;
                var pebble = site + SkirtRockOffset;
                if (rock && !Free(pebble)) continue;
                gate.GroveSites[seed] = site;
                if (tree) trees.Add((gate.ToField(site), 28f + seed % 23, seed));
                if (rock)
                {
                    Basis basis = SkirtRockBasis(seed, gate.Inward.X * Mathf.Pi * .5f);
                    rocks.Add(new Transform3D(basis, GroundSpatial(gate.ToField(pebble), basis.Y.Length() * .32f)));
                }
                break;
            }
        }
        if (rocks.Count > 0) AddFieldInstances(SkirtRock(dry), rocks);

        // The first public row can extend beyond the last complete brick bay.
        // Reserve only the tree's root on an open shoulder, never its whole lot.
        var ward = gate.GateWard;
        var across = Vector2.Right * (2f * tile * DepthScale);
        var margin = ward.Merge(gate.GateFrontage);
        Rect2 edge = new(margin.Position - across, margin.Size + across * 2f);
        foreach (var building in gate.Buildings)
        {
            if (building.Shape != StructureShape.Tree) continue;
            var site = building.Bounds.GetCenter();
            var at = gate.ToField(site);
            if (!edge.HasPoint(at) || ward.HasPoint(at) || !clear(at) || !ClearVerge(gate, site, 8f)
                || NearTownWater(plan, tile, site) || !LampGround(at, false)) continue;
            uint seed = TownGround.Hash((int)site.X, (int)site.Y, 873);
            gate.GroveSites[seed] = site;
            gate.EdgeTrees.Add(at);
            trees.Add((at, 24f + seed % 11, seed));
        }

        bool Free(Vector2 site)
        {
            if (harbour && site.Y > HarbourShoreAt(site.X, border, shore, region) - 9f) return false;
            var at = gate.ToField(site);
            if (!clear(at) || !ClearVerge(gate, site, 8f)) return false;
            foreach (var item in decor)
                if (item.Feet.DistanceSquaredTo(at) < 16f * 16f && HasFieldMesh(item)) return false;
            foreach (var tree in trees)
                if (tree.Feet.DistanceSquaredTo(at) < 16f * 16f) return false;
            return true;
        }
    }

    // Replace only decorative meshes touching an actual street tree. The
    // simulation, forage and sprite lists still use their original indices.
    private bool OverlapsEdgeTree(Vector2 at)
    {
        if (_fieldSurvey is not { } gate) return false;
        foreach (var root in gate.EdgeTrees)
            if (at.DistanceSquaredTo(root) < 22f * 22f) return true;
        return false;
    }

    private static readonly Vector2 SkirtRockOffset = new(3.5f, -6f);
    private static Basis SkirtRockBasis(uint seed, float turn) =>
        new Basis(Vector3.Up, seed % 19 * .32f + turn).ScaledLocal(new Vector3(5f + seed % 9, 2.4f + seed % 6 * 1.1f, 6f));

    private static bool BlockedVerge(GateSurvey gate, Vector2 site, float radius) =>
        gate.Fork.Overlaps(site, radius) || gate.NearGatePost(site, radius + 6f);

    private bool ClearVerge(GateSurvey gate, Vector2 site, float radius)
    {
        Rect2 band = new Rect2(site, Vector2.Zero).Grow(radius);
        if (!ClearForkGround(gate, band) || BlockedVerge(gate, site, radius)) return false;
        foreach (var stand in gate.GateStands)
            if (band.Grow(10f).HasPoint(stand.Feet + Vector2.Up * 9f)) return false;
        foreach (var crop in gate.Crops)
            if (crop.Bed.Intersects(band)) return false;
        return true;
    }

    // Carry only the immutable rock and the few poses beside the approach.
    // The two ground grids have different triangulations, so reseat each base.
    private void KeepGateRocks(Mesh stone, List<Transform3D> rocks)
    {
        if (_fieldSurvey is not { } gate) return;
        foreach (var rock in rocks)
        {
            var at = GroundOffset(rock.Origin);
            if (at.Y <= gate.Front.Y || at.Y > gate.FieldFoot.Y + GateSurvey.ForkDepth
                || Mathf.Abs(at.X - gate.FieldFoot.X) > GateSurvey.ForkHalfWidth) continue;
            var site = gate.ToTown(at);
            float radius = Mathf.Max(rock.Basis.X.Length(), rock.Basis.Z.Length()) * .5f;
            if (!ClearVerge(gate, site, radius)) continue;
            gate.VergeStones.Add(rock);
            gate.VergeRock = stone;
        }
    }

    private void AddGateRocks(GateSurvey gate, ForkRim rim)
    {
        if (gate.VergeRock is not { } stone) return;
        var rocks = new List<Transform3D>(gate.VergeStones.Count);
        foreach (var rock in gate.VergeStones)
        {
            var site = gate.ToTown(GroundOffset(rock.Origin));
            float radius = Mathf.Max(rock.Basis.X.Length(), rock.Basis.Z.Length()) * .5f;
            if (!rim.Clear(new Rect2(site, Vector2.Zero).Grow(radius))) continue;
            rocks.Add(new Transform3D(rim.Turn * rock.Basis, Spatial(site, rim.Height(site) + rock.Basis.Y.Length() * .18f)));
        }
        if (rocks.Count > 0) AddFieldInstances(stone, rocks);
    }
}
