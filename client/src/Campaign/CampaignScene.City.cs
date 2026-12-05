using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>The campaign map's hook for the town screen (고을 살림): Shift+N opens the town the player runs or points at.</summary>
public partial class CampaignScene
{
    private CityPanel? _city;
    private int _openCity = -1;
    private (int Region, int Viewer, bool Local, string Language)? _mapMarketSubject;
    private ulong _mapMarketRefresh;
    private string _mapMarketBrief = string.Empty;

    private string MapMarketBrief(CampaignRun run, int region)
    {
        if (!MapKnowsRegion(region) || World.CityAt(region) is null)
        {
            return string.Empty;
        }

        Character? hero = run.Hero;
        bool local = run.HeroMode
            ? hero is { IsAlive: true, TravelTo: < 0 } && World.LocationOf(hero) == region
            : World.Regions[region].Owner == run.PlayerFaction;
        var subject = (region, run.HeroMode ? run.HeroId : run.PlayerFaction, local, Loc.Language);
        ulong now = Time.GetTicksMsec();
        if (_mapMarketSubject == subject && now < _mapMarketRefresh)
        {
            return _mapMarketBrief;
        }

        _mapMarketSubject = subject;
        _mapMarketRefresh = now + 250;
        if (local)
        {
            var supply = World.MarketFoodAt(region);
            return _mapMarketBrief = supply.Demand > 0
                ? Loc.F("식량 재고 {0}%, 전쟁으로 막힌 교역로 {1}곳", supply.Coverage, supply.BlockedRoads)
                : string.Empty;
        }

        if (run.Explorer is { } explorer)
        {
            for (int i = explorer.Journal.Count - 1; i >= 0; i--)
            {
                JournalEntry entry = explorer.Journal[i];
                if (entry.Region == region && entry.Kind == JournalKind.MarketShortageReport)
                {
                    return _mapMarketBrief = Loc.F("들은 소식, {0} 장터 식량 재고 {1}%",
                        run.DayOf(entry.Day * CampaignWorld.TicksPerDay), entry.Value);
                }
            }
        }

        return _mapMarketBrief = string.Empty;
    }

    /// <summary>Screenshot tooling: --city=N opens the town screen on page N (0 overview .. 7 roads) without a keypress.</summary>
    private void OpenCityForScreenshot()
    {
        if (_openCity < 0 || _city is null || _run is null)
        {
            return;
        }

        int page = _openCity;
        _openCity = -1;
        _city.Open(_run, _run.CityRegion(-1));
        _city.ShowPage(page);
    }

    /// <summary>The governor's office in the walkable town: opens the town screen on its town.</summary>
    partial void OpenCityPanel(int region, ref bool opened)
    {
        if (_city is null || _run is null || World.CityAt(region) is null)
        {
            return;
        }

        if (!(_city.Visible && _city.Region == region))
        {
            OpenCity(region);
        }

        opened = true;
    }

    private void OpenReportedMarket(int region)
    {
        if (_run?.Explorer is not { } explorer || (uint)region >= (uint)explorer.Regions.Length
            || explorer.Regions[region] == RegionKnowledge.Unknown)
        {
            return;
        }

        bool opened = false;
        OpenCityPanel(region, ref opened);
        if (opened)
        {
            _city!.ShowMarket();
        }
    }

    private void OpenConsignmentCity(int region)
    {
        _manorView?.Close();
        bool opened = false;
        OpenCityPanel(region, ref opened);
        if (opened)
        {
            _city!.ShowPage(2);
        }
    }

    /// <summary>Opens the town screen on a region's town, closing the other books first.</summary>
    private void OpenCity(int region, bool showConstruction = false)
    {
        if (_city is null || _run is null)
        {
            return;
        }

        if (_city.Visible && _city.Region == region)
        {
            _city.Close();
            GameAudio.Play("bookClose", -8f, 100);
            return;
        }

        _court?.Close();
        _realm?.Close();
        _manorView?.Close();
        _town?.Close();
        _city.Open(_run, region, showConstruction);
        GameAudio.Play("bookOpen", -8f, 100);
    }
}
