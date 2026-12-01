using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class TownView
{
    private readonly List<Placed> _cityWorkProps = new();
    private CityProject? _yardProject;
    private int _yardLacking = -1;
    private Vector2? _cityWorkSite;
    private bool _pickedWorkSite;
    private string? _cityWorkNotice;

    private void UpdateCityWorkYard(TownPlan plan, bool reset)
    {
        if (reset)
        {
            _cityWorkSite = null;
            _pickedWorkSite = false;
        }

        CampaignWorld world = _run!.World;
        City? city = world.CityAt(_region);
        CityProject? project = city is { Projects.Count: > 0 } ? city.Projects[0] : null;
        int lacking = project?.Lacking ?? -1;
        if (!reset && ReferenceEquals(_yardProject, project) && _yardLacking == lacking)
        {
            return;
        }

        _yardProject = project;
        _yardLacking = lacking;
        foreach (Placed prop in _cityWorkProps)
        {
            _placed.Remove(prop);
        }
        _cityWorkProps.Clear();
        _cityWorkNotice = null;

        if (project is null)
        {
            _spatial?.ShowCityWorkYard(null);
            return;
        }

        if (!_pickedWorkSite)
        {
            _cityWorkSite = PickCityWorkSite(plan);
            _pickedWorkSite = true;
        }
        if (_cityWorkSite is not { } site)
        {
            _spatial?.ShowCityWorkYard(null);
            return;
        }

        string name = project.Kind == CityWorkKind.District
            ? world.DistrictList[project.Def].Names.Local() : world.WorkshopList[project.Def].Names.Local();
        _cityWorkNotice = lacking switch
        {
            -2 => Loc.F("{0} 공사 · 일손을 기다리는 중", name),
            >= 0 when lacking < world.CommodityList.Count =>
                Loc.F("{0} 공사 · {1} 부족", name, world.CommodityList[lacking].Names.Local()),
            _ => Loc.F("{0} 공사 중", name),
        };

        bool stocked = lacking < 0;
        _spatial?.ShowCityWorkYard(site, stocked);
        StreetProps props = StreetProps.Load();
        Add("bs_frame_house", site + new Vector2(0f, -4f));
        Add("bs_sawhorse", site + new Vector2(7f, 9f));
        if (stocked)
        {
            Add("bs_timber", site + new Vector2(-8f, 8f));
            Add("bs_stones", site + new Vector2(4f, 15f));
        }
        else
        {
            Add("bs_handcart", site + new Vector2(-7f, 9f));
        }

        void Add(string id, Vector2 feet)
        {
            if (props.Sprite(id) is not { } sprite)
            {
                return;
            }
            var placed = new Placed(sprite, new Vector2(Mathf.Round(feet.X - sprite.Width * 0.5f), feet.Y - sprite.Feet), feet.Y)
            {
                SpatialProp = id,
            };
            _cityWorkProps.Add(placed);
            _placed.Add(placed);
        }
    }

    private Vector2? PickCityWorkSite(TownPlan plan)
    {
        bool[] inside = plan.Inside();
        Vector2? site = null;
        int best = int.MinValue;
        Vector2 square = new Vector2(plan.CenterX, plan.CenterY) * Tile;
        var nearby = new Rect2(square - Vector2.One * (14 * Tile), Vector2.One * (28 * Tile));
        Vector2[] props = _placed.Select(prop => new Vector2(prop.Position.X + prop.Sprite.Width * 0.5f, prop.FeetY))
            .Where(nearby.HasPoint).ToArray();
        for (int y = Math.Max(1, plan.CenterY - 12); y < Math.Min(plan.Height - 2, plan.CenterY + 12); y++)
        {
            for (int x = Math.Max(1, plan.CenterX - 12); x < Math.Min(plan.Width - 2, plan.CenterX + 12); x++)
            {
                if (!WorkClear(x, y) || !WorkClear(x + 1, y) || !WorkClear(x, y + 1) || !WorkClear(x + 1, y + 1)
                    || (plan.Walled && (!inside[y * plan.Width + x] || !inside[(y + 1) * plan.Width + x + 1])))
                {
                    continue;
                }
                int distance = Math.Abs(x - plan.CenterX) + Math.Abs(y - plan.CenterY);
                if (distance < 4)
                {
                    continue;
                }
                Vector2 centre = new Vector2(x + 1f, y + 0.75f) * Tile;
                if (props.Any(feet => feet.DistanceSquaredTo(centre) < 25f * 25f))
                {
                    continue;
                }

                // A roof can loom over an empty yard. Favour a clearing with visible space on every side.
                int clearance = 0;
                for (int dy = -2; dy <= 3; dy++)
                {
                    for (int dx = -2; dx <= 3; dx++)
                    {
                        int tx = x + dx;
                        int ty = y + dy;
                        if (plan.InBounds(tx, ty) && !_blocked[ty * plan.Width + tx])
                        {
                            clearance++;
                        }
                    }
                }
                int score = 3 * clearance - distance + (plan[x, y] == TownTile.Plaza ? 15 : 0);
                if (score > best)
                {
                    best = score;
                    site = centre;
                }
            }
        }
        return site;

        bool WorkClear(int x, int y) => plan.InBounds(x, y) && plan[x, y] is TownTile.Open or TownTile.Plaza
            && _occupancy[y * plan.Width + x] == 0 && !_dressed.Contains((x, y));
    }

    private string? NearbyCityWork() =>
        _cityWorkSite is { } site && site.DistanceSquaredTo(_hero) < 38f * 38f ? _cityWorkNotice : null;
}
