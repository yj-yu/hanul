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
        float fade = Mathf.SmoothStep(0f, 148f, outside.Length());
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
        return Deck + fade * rolling * relief;
    }

    private void AddTownSkirts(TownPlan plan, int tile, Terrain terrain, int region)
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
        var rock = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1f,
            RadialSegments = 7,
            Rings = 3,
            Material = FieldMaterial(new Color(dry ? "#927054" : "#687062")),
        };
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
                uint hash = TownGround.Hash((int)along, side, (ulong)region);
                float outer = 24f + hash % 61;
                float offset = along + (int)(hash % 19) - 9f;
                Vector2 at = side switch
                {
                    0 => new Vector2(offset, -outer),
                    1 => new Vector2(size.X + outer, offset),
                    2 => new Vector2(offset, size.Y + outer),
                    _ => new Vector2(-outer, offset),
                };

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
                    float height = 2.4f + hash % 6 * 1.1f;
                    var turn = new Basis(Vector3.Up, hash % 19 * 0.32f);
                    rocks.Add(new Transform3D(turn.ScaledLocal(new Vector3(5f + hash % 9, height, 6f)),
                        Spatial(at + new Vector2(3.5f, -6f), HeightAt(at) + height * 0.32f)));
                }
            }
            AddBroadleafTrees(trees, bark, onField: false, heightAt: HeightAt);
            AddFieldInstances(rock, rocks);
        }

        float HeightAt(Vector2 at) => OutskirtsHeight(at, size, terrain, region);
    }
}
