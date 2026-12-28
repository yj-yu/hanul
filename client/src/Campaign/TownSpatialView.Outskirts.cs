using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static float OutskirtsHeight(Vector2 point, Vector2 size, Terrain terrain, int region)
    {
        var outside = new Vector2(Mathf.Max(0f, Mathf.Max(-point.X, point.X - size.X)),
            Mathf.Max(0f, Mathf.Max(-point.Y, point.Y - size.Y)));
        float distance = outside.Length();
        float fade = Mathf.SmoothStep(0f, 148f, distance);
        float relief = terrain switch
        {
            Terrain.Coast or Terrain.River => 5f,
            Terrain.Mountain or Terrain.Hills => 29f,
            Terrain.Forest or Terrain.Jungle => 15f,
            _ => 9f,
        };
        float phase = region * 0.33f;
        float rolling = Mathf.Sin(point.X * 0.022f + phase) * Mathf.Cos(point.Y * 0.018f - phase) * 0.65f
            + Mathf.Sin((point.X + point.Y) * 0.012f - phase) * 0.35f;
        float height = Deck + fade * rolling * relief;
        if (terrain == Terrain.River)
        {
            // Low floodplain near town, with broader hills behind it to break up the outer silhouette.
            float farBank = Mathf.SmoothStep(155f, 610f, distance);
            float ridge = 0.5f + 0.5f * Mathf.Sin(point.X * 0.011f + phase)
                * Mathf.Cos(point.Y * 0.0085f - phase);
            return height + farBank * (5f + 34f * ridge * ridge);
        }
        if (terrain != Terrain.Coast)
        {
            return height;
        }

        // Coastal slopes start outside the town grid and continue through the bank mesh.
        float inland = 1f - Mathf.SmoothStep(size.Y * 0.32f, size.Y * 0.95f, point.Y);
        float swell = 0.5f + 0.5f * Mathf.Sin(point.X * 0.008f + point.Y * 0.015f + phase);
        return height + inland * fade * (12f + 37f * swell * swell);
    }

    private static SphereMesh SkirtRock(bool dry) => FieldOrb(dry ? "#927054" : "#687062");

    private static Vector2 SkirtSite(Vector2 size, int side, float along, int region, GateSurvey? approach, out uint hash)
    {
        hash = TownGround.Hash((int)along, side, (ulong)region);
        float outer = 24f + hash % 61;
        float offset = along + (int)(hash % 19) - 9f;
        Vector2 at = side switch
        {
            0 => new Vector2(offset, -outer),
            1 => new Vector2(size.X + outer, offset),
            2 => new Vector2(offset, size.Y + outer),
            _ => new Vector2(-outer, offset),
        };

        // Give the entire fan of roads a common verge. Preserve the
        // same tree and stone seeds, and move them to the far bank
        // of the approach instead of growing a trunk on a junction.
        if ((side & 1) != 0 && approach != null && (side == 1 ? -1 : 1) == approach.Inward.X)
        {
            if (approach.Fork.Overlaps(at, 26f) || approach.NearGatePost(at, 14f))
                at.X -= approach.Inward.X * (164f - outer);
        }
        return at;
    }

    private void AddTownSkirts(TownPlan plan, int tile, Terrain terrain, int region, GateSurvey? approach)
    {
        var size = new Vector2(plan.Width * tile, plan.Height * tile);
        Material bark = FieldMaterial(new Color("#5e4e38"));
        bool wooded = terrain is Terrain.Forest or Terrain.Jungle;
        bool dry = terrain is Terrain.Desert or Terrain.Steppe;
        bool harbour = HasOpenHarbour(plan);
        float westShore = harbour ? HarbourShore(plan, 0, tile) : size.Y;
        float eastShore = harbour ? HarbourShore(plan, plan.Width - 1, tile) : size.Y;
        ChannelOutlet? north = FindChannel(plan, tile, north: true, region);
        ChannelOutlet? south = harbour ? null : FindChannel(plan, tile, north: false, region);
        float spacing = wooded ? 35f : 49f;
        var rock = SkirtRock(dry);
        var rim = approach != null && _streetBuild is { } build ? new ForkRim(approach, build.Street) : null;
        for (int side = 0; side < 4; side++)
        {
            if (harbour && side == 2)
            {
                continue;
            }
            var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
            var rocks = new List<Transform3D>();
            bool horizontal = (side & 1) == 0;
            float length = horizontal ? size.X : size.Y;
            for (float along = 15f; along < length; along += spacing)
            {
                Vector2 at = SkirtSite(size, side, along, region, approach, out uint hash);
                if (!horizontal && approach != null && (side == 1 ? -1 : 1) == approach.Inward.X)
                {
                    if (approach.GroveSites.TryGetValue(hash, out var shared)) at = shared;
                    // A longer bend can reach even the second bank. Do not
                    // restore a blocked trunk if all nearby sites failed.
                    else if (BlockedVerge(approach, at, 8f)) continue;
                }
                if (harbour && side is 1 or 3
                    && at.Y > HarbourShoreAt(at.X, side == 1 ? size.X : 0f, side == 1 ? eastShore : westShore, region) - 7f)
                {
                    continue;
                }
                ChannelOutlet? outlet = side == 0 ? north : side == 2 ? south : null;
                if (outlet is { } channel && channel.Banks(at.Y) is var banks && at.X > banks.X - 7f && at.X < banks.Y + 7f)
                {
                    continue;
                }
                if (wooded || (!dry && hash % 3 == 0))
                {
                    trees.Add((at, 28f + hash % 23, hash));
                }
                if (hash % 3 == 1 || dry)
                {
                    var basis = SkirtRockBasis(hash, 0f);
                    var foot = at + SkirtRockOffset;
                    if (approach != null && BlockedVerge(approach, foot, 7f)) continue;
                    float ground = approach != null && approach.GroveSites.ContainsKey(hash) ? HeightAt(foot) : HeightAt(at);
                    rocks.Add(new Transform3D(basis, Spatial(foot, ground + basis.Y.Length() * .32f)));
                }
            }
            AddBroadleafTrees(trees, bark, onField: false, heightAt: HeightAt);
            AddFieldInstances(rock, rocks);
        }

        if (approach != null && rim != null) AddGateRocks(approach, rim);
        if (harbour)
        {
            AddHarbourGroves(size, westShore, eastShore, region, bark, HeightAt, approach);
        }

        float HeightAt(Vector2 at) => ApproachHeight(at, size, terrain, region, approach,
            at.X < 0 ? westShore : eastShore);
    }

    private void AddHarbourGroves(Vector2 size, float westShore, float eastShore, int region,
        Material bark, Func<Vector2, float> heightAt, GateSurvey? approach)
    {
        Mesh cliff = CliffRock("#73766b");
        for (int side = 0; side < 2; side++)
        {
            var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
            var outcrops = new List<Transform3D>();
            float direction = side == 0 ? -1f : 1f;
            float border = side == 0 ? 0f : size.X;
            float shore = side == 0 ? westShore : eastShore;
            for (int grove = 0; grove < 4; grove++)
            {
                uint seed = TownGround.Hash(grove, side, (ulong)region + 313UL);
                float x = border + direction * (105f + grove * 77f + seed % 25);
                float beach = HarbourShoreAt(x, border, shore, region);
                var centre = new Vector2(x, beach - (44f + seed % 46));
                for (int tree = 0; tree < 7; tree++)
                {
                    uint hash = TownGround.Hash(grove * 7 + tree, side, seed);
                    float radius = 8f + hash % 29;
                    Vector2 at = centre + Vector2.FromAngle(tree * 2.4f) * radius;
                    if (approach != null && BlockedVerge(approach, at, 8f)) continue;
                    trees.Add((at, 17f + hash % 23, hash));
                }

                for (int i = 0; i < 3; i++)
                {
                    float atX = x + (i - 1) * 15f;
                    float edge = HarbourShoreAt(atX, border, shore, region);
                    var at = new Vector2(atX, edge - (7f + (seed + i) % 9));
                    var turn = new Basis(Vector3.Up, (seed % 29) * 0.20f + i * 1.3f);
                    var scale = new Vector3(22f + seed % 9, 11f + (seed + i) % 8, 15f + i * 5f);
                    if (approach != null && BlockedVerge(approach, at, 15f)) continue;
                    outcrops.Add(new Transform3D(turn.ScaledLocal(scale), Spatial(at, heightAt(at) + 1.8f)));
                }
            }

            // A MultiMesh is culled as one object. Keep each shore's bounds on its own side of town.
            AddBroadleafTrees(trees, bark, onField: false, heightAt: heightAt);
            AddFieldInstances(cliff, outcrops);
        }
    }
}
