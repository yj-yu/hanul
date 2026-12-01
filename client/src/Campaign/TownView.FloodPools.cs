using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class TownView
{
    private const int FloodPoolLimit = 6;
    private static readonly Color FloodRim = new("#545043");
    private static readonly Color FloodWater = new("#648894");
    private static readonly Color FloodReflection = new("#b9ced6");
    private readonly List<Rect2> _floodPools = new(FloodPoolLimit);
    private int _floodCheckedHour = -1;
    private bool _floodActive;

    private void UpdateFloodPools(TownPlan plan, bool layoutChanged)
    {
        CampaignWorld world = _run!.World;
        int hour = world.Tick / CampaignWorld.TicksPerHour;
        if (!layoutChanged && hour == _floodCheckedHour)
        {
            return;
        }
        _floodCheckedHour = hour;

        bool flood = world.HardshipsIn(_region).Any(hardship => hardship.Until > world.Day
            && world.HardshipList[hardship.Def].Id.Name == "flood");
        if (!layoutChanged && flood == _floodActive)
        {
            return;
        }

        _floodActive = flood;
        _floodPools.Clear();
        if (flood)
        {
            CollectFloodPools(plan, world.Seed);
        }
        _spatial?.ShowTownFloodPools(_floodPools);
    }

    private void CollectFloodPools(TownPlan plan, ulong seed)
    {
        var candidates = new List<(int Score, Rect2 Pool)>();
        for (int y = 1; y < plan.Height - 2; y++)
        {
            for (int x = 1; x < plan.Width - 2; x++)
            {
                if (!Unoccupied(x, y) || !Unoccupied(x + 1, y) || !Unoccupied(x, y + 1) || !Unoccupied(x + 1, y + 1))
                {
                    continue;
                }

                int score = 0;
                for (int i = 0; i < 2; i++)
                {
                    score += Border(x - 1, y + i) + Border(x + 2, y + i) + Border(x + i, y - 1) + Border(x + i, y + 2);
                }

                if (score == 0)
                {
                    continue;
                }

                ulong grain = (seed + (ulong)(x * 73_721 + y * 57_031)) % 43;
                int distance = Math.Abs(x - plan.CenterX) + Math.Abs(y - plan.CenterY);
                Vector2 size = new(25f + grain % 7, 20f + grain % 9);
                if ((grain & 1) == 0)
                {
                    size = new Vector2(size.Y, size.X);
                }
                Vector2 centre = new((x + 1) * Tile, (y + 1) * Tile);
                candidates.Add((score * 12 - distance + (int)(grain % 5), new Rect2(centre - size * 0.5f, size)));
            }
        }

        foreach (var (_, pool) in candidates.OrderByDescending(candidate => candidate.Score))
        {
            if (_floodPools.Any(existing => existing.GetCenter().DistanceSquaredTo(pool.GetCenter()) < 42f * 42f))
            {
                continue;
            }

            _floodPools.Add(pool);
            if (_floodPools.Count == FloodPoolLimit)
            {
                break;
            }
        }

        bool Unoccupied(int x, int y) => plan[x, y] == TownTile.Open && _occupancy[y * plan.Width + x] == 0;
        int Border(int x, int y) => plan[x, y] switch
        {
            TownTile.Water => 3,
            TownTile.Lane or TownTile.Road or TownTile.Bridge => 2,
            TownTile.Plaza => 1,
            _ => 0,
        };
    }

    private void PaintFloodPools(Node2D canvas, Rect2 view)
    {
        foreach (Rect2 pool in _floodPools)
        {
            if (!view.Intersects(pool))
            {
                continue;
            }

            canvas.DrawSetTransform(pool.GetCenter(), 0f, pool.Size * 0.5f);
            canvas.DrawCircle(Vector2.Zero, 1f, new Color(FloodRim, 0.66f));
            canvas.DrawCircle(new Vector2(0.03f, -0.05f), 0.87f, new Color(FloodWater, 0.77f));
            canvas.DrawRect(new Rect2(-0.55f, -0.27f, 0.70f, 0.06f), new Color(FloodReflection, 0.54f));
            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }
}
