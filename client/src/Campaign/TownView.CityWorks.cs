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
    private Vector2? _pendingCityWorkSite;
    private bool _pickedWorkSite;
    private string? _cityWorkNotice;
    private CityWorkStage _yardStage;
    private int _yardProgress = -1;
    private CampaignEvent? _yardOpening;

    private void ObserveCityWorkOpening(CampaignEvent item)
    {
        if (item.Kind == CampaignEventKind.CityWorkDone && item.Region == _region)
        {
            _yardOpening = item;
            _yardProgress = -1;
        }
    }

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
        bool opening = _yardOpening is { } done && done.Region == _region && done.Tick <= world.Tick
            && world.Tick - done.Tick < CampaignWorld.TicksPerDay;
        if (!opening)
        {
            _yardOpening = null;
        }

        int progress = project is null ? 0 : (int)Math.Clamp(
            (((long)project.Days - project.DaysLeft) * 1000 + project.Done)
            / (10L * Math.Max(1, project.Days)), 0, 99);
        CityWorkStage stage = opening ? CityWorkStage.Opening
            : progress < 34 ? CityWorkStage.Foundation
            : progress < 75 ? CityWorkStage.Frame : CityWorkStage.Roof;
        bool rebuild = reset || !ReferenceEquals(_yardProject, project) || _yardLacking != lacking || _yardStage != stage;
        if (!rebuild && _yardProgress == progress)
        {
            return;
        }
        _yardProgress = progress;
        string? notice = opening && _yardOpening is { } completed
            ? Loc.F("{0} 준공 / 기념 등불을 밝혔습니다", WorkName((CityWorkKind)completed.Amount, completed.Value))
            : project is not null ? ProgressNotice(project) : null;
        _cityWorkNotice = notice is not null ? Loc.F("E 건설 장부 / {0}", notice) : null;
        if (!rebuild)
        {
            return;
        }

        _yardProject = project;
        _yardLacking = lacking;
        _yardStage = stage;
        foreach (Placed prop in _cityWorkProps)
        {
            _placed.Remove(prop);
        }
        _cityWorkProps.Clear();

        if (project is null && !opening)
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

        bool stocked = lacking < 0;
        _spatial?.ShowCityWorkYard(site, stage, stocked);
        StreetProps props = StreetProps.Load();
        if (stage != CityWorkStage.Foundation)
        {
            Add("bs_frame_house", site + new Vector2(0f, -4f));
        }
        if (!opening)
        {
            Add("bs_sawhorse", site + new Vector2(7f, 9f));
        }
        if (opening)
        {
            return;
        }
        if (stocked)
        {
            Add("bs_timber", site + new Vector2(-8f, 8f));
            Add("bs_stones", site + new Vector2(4f, 15f));
        }
        else
        {
            Add("bs_handcart", site + new Vector2(-7f, 9f));
        }

        string WorkName(CityWorkKind kind, int def) => kind == CityWorkKind.District
            ? world.DistrictList[def].Names.Local() : world.WorkshopList[def].Names.Local();

        string ProgressNotice(CityProject work)
        {
            string name = WorkName(work.Kind, work.Def);
            return lacking switch
            {
                -2 => Loc.F("{0} 공사 {1}% / 일손을 기다리는 중", name, progress),
                >= 0 when lacking < world.CommodityList.Count =>
                    Loc.F("{0} 공사 {1}% / {2} 부족", name, progress, world.CommodityList[lacking].Names.Local()),
                _ => Loc.F("{0} 공사 {1}%", name, progress),
            };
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

    private Vector2? PickCityWorkSite(TownPlan plan, Vector2I? anchor = null)
    {
        bool[] inside = plan.Inside();
        Vector2? site = null;
        int best = int.MinValue;
        Vector2I centreTile = anchor ?? new Vector2I(plan.CenterX, plan.CenterY);
        Vector2 foreground = _spatial?.ReliefForeground
            ?? (_spatialDetails is not null ? TownSpatialView.DefaultReliefForeground : new Vector2(0.5f, 0.87f));
        Vector2 square = (Vector2)centreTile * Tile;
        var nearby = new Rect2(square - Vector2.One * (14 * Tile), Vector2.One * (28 * Tile));
        Vector2[] props = _placed.Select(prop => new Vector2(prop.Position.X + prop.Sprite.Width * 0.5f, prop.FeetY))
            .Where(nearby.HasPoint).ToArray();
        for (int y = Math.Max(1, centreTile.Y - 12); y < Math.Min(plan.Height - 2, centreTile.Y + 12); y++)
        {
            for (int x = Math.Max(1, centreTile.X - 12); x < Math.Min(plan.Width - 2, centreTile.X + 12); x++)
            {
                if (!WorkClear(x, y) || !WorkClear(x + 1, y) || !WorkClear(x, y + 1) || !WorkClear(x + 1, y + 1)
                    || (plan.Walled && (!InsideAt(x, y) || !InsideAt(x + 1, y + 1)
                        || (anchor.HasValue && (!InsideAt(x - 2, y - 2) || !InsideAt(x + 3, y - 2)
                            || !InsideAt(x - 2, y + 3) || !InsideAt(x + 3, y + 3))))))
                {
                    continue;
                }
                int distance = Math.Abs(x - centreTile.X) + Math.Abs(y - centreTile.Y);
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
                int score = anchor.HasValue ? 4 * clearance - 2 * distance - 3 * ForegroundObstructions(x, y)
                    : 3 * clearance - distance + (plan[x, y] == TownTile.Plaza ? 15 : 0);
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
        bool InsideAt(int x, int y) => plan.InBounds(x, y) && inside[y * plan.Width + x];

        int ForegroundObstructions(int x, int y)
        {
            Vector2 lateral = new(foreground.Y, -foreground.X);
            int weight = 0;
            for (int depth = 1; depth <= 6; depth++)
            {
                for (int side = -1; side <= 1; side++)
                {
                    Vector2 sample = new Vector2(x + 0.5f, y + 0.5f) + foreground * depth + lateral * side;
                    int tx = Mathf.RoundToInt(sample.X);
                    int ty = Mathf.RoundToInt(sample.Y);
                    if (plan.InBounds(tx, ty) && _blocked[ty * plan.Width + tx])
                    {
                        weight += 7 - depth;
                    }
                }
            }
            return weight;
        }
    }

    private string? NearbyCityWork() =>
        _cityWorkSite is { } site && site.DistanceSquaredTo(_hero) < 38f * 38f ? _cityWorkNotice : null;

    private bool CityWorkAtPointer(Vector2 pointer)
    {
        if (_cityWorkNotice is null || _cityWorkSite is not { } site)
            return false;

        Vector2 ground = ToWorld(pointer);
        var yard = new Rect2(site - new Vector2(13f, 8f), new Vector2(26f, 28f));
        if (yard.HasPoint(ground))
            return true;

        if (!SpatialActive)
            return _cityWorkProps.Any(prop => new Rect2(prop.Position, prop.Sprite.Source.Size).HasPoint(ground));

        if (_yardStage == CityWorkStage.Foundation)
            return false;

        var frame = new Rect2(site - new Vector2(12f, 8f), new Vector2(24f, 16f));
        float height = _yardStage == CityWorkStage.Frame ? 17f : 20f;
        return frame.HasPoint(_spatial!.ViewToGround(pointer, height * 0.5f))
            || frame.HasPoint(_spatial.ViewToGround(pointer, height));
    }

    private void WalkToCityWork()
    {
        if (OpenNearbyCityWork())
            return;

        if (_cityWorkNotice is not null && _cityWorkSite is { } site)
        {
            _pendingCityWorkSite = site;
            WalkTo(site + new Vector2(0f, 14f));
        }
    }

    private bool OpenNearbyCityWork()
    {
        if (!AcceptsWorldInput || NearbyCityWork() is null)
            return false;

        ClearWalk();
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        VenueEntered?.Invoke("city_works");
        return true;
    }
}
