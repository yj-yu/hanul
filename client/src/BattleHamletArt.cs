using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;

namespace Hanul.Client;

public partial class BattleHamletArt : Node2D
{
    private readonly Vector2[] _houses;
    private readonly Vector2[] _courts;
    private readonly Facing[] _entrances;
    private readonly TownSheets? _sheets;

    public BattleHamletArt(Vector2[] houses, Vector2[] courts, string culture)
    {
        _houses = houses;
        _courts = courts;
        _entrances = houses.Select(house => EntranceFacing(house, courts)).ToArray();
        _sheets = TownSheets.For(culture);
    }

    internal static Vector2[] HousesOn(Battlefield field) =>
        FindCenters(field, Ground.Hamlet, Battlefield.HamletPlotSize, Battlefield.HamletPlotSize);

    internal static Vector2[] CourtyardsOn(Battlefield field) => FindCenters(field, Ground.Courtyard, 11, 3);

    private static Vector2[] FindCenters(Battlefield field, Ground kind, int width, int depth)
    {
        if (!field.Cells.Contains((byte)kind))
        {
            return [];
        }

        List<Vector2> centers = [];
        for (int y = 1; y < field.Size; y++)
        {
            for (int x = 1; x < field.Size; x++)
            {
                if (field.At(x, y) == kind && field.At(x - 1, y) != kind && field.At(x, y - 1) != kind)
                {
                    centers.Add(new Vector2(x + width * 0.5f, y + depth * 0.5f) * BattleScene.PixelsPerTile);
                }
            }
        }

        return centers.ToArray();
    }

    internal static bool IsStorehouse(Vector2 house, Vector2[] courts) =>
        courts.Any(court => house.X == court.X && Mathf.Abs(house.Y - court.Y) <= 4f * BattleScene.PixelsPerTile);

    internal static Facing EntranceFacing(Vector2 house, Vector2[] courts)
    {
        if (courts.Length == 0)
        {
            return Facing.South;
        }

        Vector2 towardCourt = courts.MinBy(house.DistanceSquaredTo) - house;
        if (Mathf.Abs(towardCourt.X) > Mathf.Abs(towardCourt.Y))
        {
            return towardCourt.X < 0f ? Facing.West : Facing.East;
        }
        return towardCourt.Y < 0f ? Facing.North : Facing.South;
    }

    public override void _Draw()
    {
        if (_sheets is null)
        {
            return;
        }

        foreach (Vector2 court in _courts)
        {
            Vector2 well = court + new Vector2(37f, -3f);
            DrawCircle(well + new Vector2(1f, 1f), 8f, new Color("#575246"));
            DrawCircle(well, 6f, new Color("#b3ac91"));
            DrawCircle(well - Vector2.One, 4f, new Color("#3b6462"));
        }

        for (int i = 0; i < _houses.Length; i++)
        {
            string building = IsStorehouse(_houses[i], _courts) ? "warehouse" : "cottage";
            Facing facing = _entrances[i];
            TownSprite? sprite = _sheets.Structure(building, facing) ?? _sheets.Structure(building, Facing.South)
                ?? _sheets.Structure("cottage", Facing.South);
            if (sprite is null)
            {
                continue;
            }

            float scale = Mathf.Min(1f, 42f / sprite.Width);
            Vector2 at = _houses[i] - new Vector2(sprite.Width * scale * 0.5f, (sprite.Feet - 11) * scale);
            var rectangle = new Rect2(at.Round(), new Vector2(sprite.Width, sprite.Height) * scale);
            DrawTextureRectRegion(sprite.Sheet, rectangle, sprite.Source);
        }
    }
}
