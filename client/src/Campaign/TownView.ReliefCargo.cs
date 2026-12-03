using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int ReliefDisplayDays = 2;
    private readonly List<Placed> _reliefProps = new();
    private int _reliefHour = -1;
    private Mission? _recentRelief;
    private CampaignEvent? _lastFrontierPosting;
    private CampaignEvent? _recentFrontierRelief;
    private Vector2? _reliefSite;
    private string? _reliefNotice;
    private bool _reliefEnglish;
    private string? ReliefSceneCrisis => _recentFrontierRelief is null ? _recentRelief?.ReliefCrisis?.Name : null;

    private void UpdateReliefCargo(TownPlan plan, bool layoutChanged)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        int hour = world.Tick / CampaignWorld.TicksPerHour;
        CampaignEvent? frontier = run.RecentFrontierReliefAt(_region);
        if (!layoutChanged && _reliefHour == hour && _reliefEnglish == Loc.IsEnglish
            && ReferenceEquals(_lastFrontierPosting, frontier))
        {
            return;
        }
        _reliefHour = hour;
        _lastFrontierPosting = frontier;

        Mission? recent = null;
        foreach (Mission mission in world.Missions)
        {
            if (mission is { Kind: MissionKind.DeliverRelief, State: MissionState.Done, Assignee: >= 0, ClosedDay: >= 0 }
                && mission.Region == _region && world.Day - mission.ClosedDay < ReliefDisplayDays
                && (recent is null || mission.ClosedDay >= recent.ClosedDay))
            {
                recent = mission;
            }
        }

        if (frontier is not null && (recent is null || (frontier.Tick + 1) / CampaignWorld.TicksPerDay >= recent.ClosedDay))
        {
            recent = null;
        }
        else
        {
            frontier = null;
        }

        if (!layoutChanged && ReferenceEquals(_recentRelief, recent) && ReferenceEquals(_recentFrontierRelief, frontier))
        {
            if (_reliefEnglish != Loc.IsEnglish && _reliefSite.HasValue)
            {
                _reliefNotice = ReliefCargoNotice(run);
            }
            _reliefEnglish = Loc.IsEnglish;
            return;
        }

        _recentRelief = recent;
        _recentFrontierRelief = frontier;
        _reliefEnglish = Loc.IsEnglish;
        foreach (Placed prop in _reliefProps)
        {
            _placed.Remove(prop);
        }
        _reliefProps.Clear();
        _reliefSite = null;
        _reliefNotice = null;

        if ((recent is null && frontier is null)
            || (PickCityWorkSite(plan, TileOf(StartPoint())) ?? PickCityWorkSite(plan)) is not { } site)
        {
            _spatial?.ShowReliefCargo(null);
            return;
        }

        _reliefSite = site;
        _reliefNotice = ReliefCargoNotice(run);
        string? crisis = ReliefSceneCrisis;
        _spatial?.ShowReliefCargo(site, crisis);
        StreetProps props = StreetProps.Load();
        Add("bs_tent", site + new Vector2(1f, -5f));
        Add("bs_handcart", site + new Vector2(-10f, 9f));
        Add(crisis == "flood" ? "bs_timber" : crisis == "plague" ? "st_barrels" : "ir_sacks",
            site + new Vector2(8f, 12f));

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
            _reliefProps.Add(placed);
            _placed.Add(placed);
        }
    }

    private string? ReliefCargoNotice(CampaignRun run)
    {
        if (_recentFrontierRelief is { ReliefCargo: { } cargoInfo } frontier)
        {
            string food = run.World.CommodityList[cargoInfo.Commodity].Names.Local();
            return Loc.F("{0}의 구호 수레가 {1} {2}짐을 들여왔다", run.RegionName(cargoInfo.Origin), food, frontier.Amount);
        }
        if (_recentRelief is not { } mission)
        {
            return null;
        }
        string cargo = run.World.ReliefDefinitionOf(mission)?.Delivery?.Cargo?.Local() ?? Loc.T("구호 물자");
        return Loc.F("구호 수레, {0}, {1}", cargo, run.PersonName(mission.Assignee));
    }

    private string? NearbyReliefCargo() =>
        _reliefSite is { } site && site.DistanceSquaredTo(_hero) < 32f * 32f ? _reliefNotice : null;
}
