using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private PendingFieldDeparture? _pendingDeparture;

    private Army? ExitBand(CampaignWorld world, Character hero) =>
        hero.Army >= 0 && world.ArmyById(hero.Army) is { IsAlive: true } band ? band : null;

    private string? ExitObstacle(CampaignRun run, Character hero, int destination)
    {
        CampaignWorld world = run.World;
        if (hero.TravelTo >= 0 || run.AwaitingBattle is not null || world.LocationOf(hero) != _region)
        {
            return "state";
        }

        if (ExitBand(world, hero) is not { } band)
        {
            return world.TravelObstacle(hero, destination);
        }

        if (!run.Commands(band) || band.Militia || band.State == ArmyState.InBattle || world.IsDazed(band))
        {
            return "state";
        }
        if (!world.CanMarchSeasonalCrossing(band, _region, destination))
        {
            return "seasonal_crossing";
        }

        return world.CanEnter(band, _region, destination) ? null : "state";
    }

    private WildDef? ExitTerrain(CampaignWorld world, Exit exit)
    {
        int way = world.WayBetween(_region, exit.Region);
        return way >= 0 ? world.WildOf(world.Ways[way]) : null;
    }

    private FieldDepartureFeedback DepartureFeedback(CampaignWorld world, Exit exit)
    {
        WildDef? terrain = _sea || exit.ToSea ? null : ExitTerrain(world, exit);
        return FieldDepartureFeedback.ForExit(_sea, exit.ToSea, terrain is { Sea: true }, terrain is { Tidal: true });
    }

    private bool IsSailingExit(CampaignWorld world, Exit exit) => DepartureFeedback(world, exit).Sailing;

    private string? FieldExitPrompt(Exit exit)
    {
        if (_run?.Hero is not { } hero)
        {
            return null;
        }

        CampaignRun run = _run;
        CampaignWorld world = run.World;
        int destination = exit.Region;
        string name = run.RegionName(destination);
        if (ExitObstacle(run, hero, destination) is { } why)
        {
            if (why == "seasonal_crossing" && SeasonalFieldPlan(run, hero, destination) is int opens)
            {
                string forecast = PeoplePanel.SeasonalDepartureText(run, opens, world.IsIceRoad(_region, destination));
                return Loc.F("E {0} 가는 길 확인", name) + "\n" + forecast;
            }
            if (why == "seasonal_crossing" && SeasonBypass(run, hero, exit) is { } via)
            {
                string road = run.RegionName(via.Region);
                string walk = Loc.IsEnglish ? $"E Walk to the {road} road" : $"E {road} 쪽 우회로로 걷기";
                return walk + "\n" + FieldExitNotice(world, destination, why);
            }
            return Loc.F("{0} 방면", name) + "\n" + FieldExitNotice(world, destination, why);
        }

        if (ExitBand(world, hero) is not null)
        {
            return Loc.F("E {0} 방면으로 행군", name);
        }
        if (world.QuoteRoadDeparture(hero, destination) is not { } quote)
        {
            return FieldExitNotice(world, destination, "state");
        }

        if (world.QuoteRoadDeparture(hero, destination, cliffPath: true) is not null)
        {
            string title = Loc.F("E {0} 방면 해안길 고르기", name);
            string detail = world.IsHighTide(world.Tick)
                ? Loc.T("만조에는 절벽길로 돌아갈 수 있다")
                : QuoteText(quote, null);
            return $"{title}\n{detail}";
        }

        string departure = _sea ? Loc.F("E {0} 방면으로 항해", name)
            : IsSailingExit(world, exit)
            ? Loc.F("E {0}행 배를 탄다", name)
            : Loc.F("E {0} 방면으로 출발", name);
        string text = $"{departure}\n{QuoteText(quote, null)}";
        return PeoplePanel.SeasonalDeadlineText(run, _region, destination, world.Tick) is { } deadline
            ? text + "\n" + deadline : text;
    }

    private int? SeasonalFieldPlan(CampaignRun run, Character hero, int destination) =>
        OpenFieldRoadPlan is not null && hero.Army < 0 ? run.World.ForecastSeasonalDeparture(hero, destination) : null;

    private string FieldExitNotice(CampaignWorld world, int destination, string why) => why switch
    {
        "seasonal_crossing" => CampaignScene.SeasonalCrossingNotice(world, _region, destination),
        "busy" => Loc.T("하던 일을 마친 뒤 떠날 수 있다."),
        "asleep" => Loc.T("잠에서 깨야 떠날 수 있다."),
        _ => Loc.T("지금은 길을 떠날 수 없다"),
    };

    // A restored walk can be within reach of the sign before the guide
    // actually lands. Finishing that last step must still be free.
    private RoadGuide? GuideToSign(Exit exit) =>
        _guide is { Returning: false, Directions: { Sortie: null, Mission: null, Watch: null, Contact: null } tip } road
        && road.Exit == exit && tip.WalkToSign && TownWalkAllowed ? road : null;

    private bool ApproachingSign => _nearExit is { } post && GuideToSign(post) is { Landed: false };

    private void ApproachExit(Exit exit)
    {
        // Keep this walk on the bearer's lane. Once at the sign, commit
        // on the input frame just like E, before the guide is dismissed.
        if (GuideToSign(exit) is { } road)
        {
            if (!road.Landed)
            {
                if (!_followingSwallow) ToggleSwallowWalk();
                return;
            }
            if (_nearExit == exit)
            {
                StartDirectRide(exit, () => Depart(exit));
                return;
            }
        }
        if (TownWalkAllowed && SeasonClosed(exit) && _nearExit != exit && _guide?.Directions == null)
        {
            BeginSwallowRoad(exit.Region, personal: true);
            return;
        }
        if (_nearExit == exit && (BeyondPost(exit) >= 0 || AtPlannedPost(exit)))
        {
            StartDirectRide(exit, () => Depart(exit));
            return;
        }
        CancelFieldWalk();
        if (_run?.Hero is not { } hero || ExitObstacle(_run, hero, exit.Region) is not null)
        {
            Depart(exit);
            return;
        }
        if (_sea)
        {
            // Draw alongside the float. Stopping short also keeps the mast off the passenger.
            if (_nearExit == exit || exit.Point.DistanceSquaredTo(_hero) <= 18f * 18f) Depart(exit);
            else if (WalkToFieldPoint(exit.Point + (_hero - exit.Point).Normalized() * 16f, () => Depart(exit)))
                _chosenMooring = exit;
            return;
        }
        WalkToFieldPoint(exit.Point, () => Depart(exit), approach: true);
    }

    private void Depart(Exit exit)
    {
        if (_run?.Hero is not { } hero)
        {
            return;
        }

        CampaignRun run = _run;
        CampaignWorld world = run.World;
        int destination = exit.Region;
        if (ExitObstacle(run, hero, destination) is { } why)
        {
            if (why == "seasonal_crossing" && SeasonalFieldPlan(run, hero, destination) is not null
                && OpenFieldRoadPlan?.Invoke(destination) == true)
            {
                CancelFieldWalk();
                return;
            }

            if (why == "seasonal_crossing" && exit == _nearExit && TownWalkAllowed
                && SeasonBypass(run, hero, exit) is { } via)
            {
                BeginSwallowRoad(via.Region, destination, personal: true);
                return;
            }
            Toast(FieldExitNotice(world, destination, why));
            return;
        }

        if (ExitBand(world, hero) is { } army)
        {
            run.March(army.Id, world.RegionData(destination).Id);
            StepPausedField(run);
            Toast(Loc.F("무리를 이끌고 {0} 방면으로 행군한다", run.RegionName(destination)));
            return;
        }
        if (world.QuoteRoadDeparture(hero, destination, cliffPath: true) is not null)
        {
            OpenShoreDeparture(exit);
            return;
        }

        StartFieldRide(run, hero, exit, cliffPath: false);
    }

    private void StartFieldRide(CampaignRun run, Character hero, Exit exit, bool cliffPath)
    {
        bool market = _guide is { Landed: true, Returning: false, Directions: { Market: true } tip } guide
            && guide.Exit == exit && tip.To == exit.Region && run.CanLeadMarketRoad(tip);
        int beyond = BeyondPost(exit);
        if (beyond >= 0 && !run.World.CanMarkCrossingBypass(hero, exit.Region, beyond)) beyond = -1;
        run.RequestTravel(exit.Region, cliffPath, () => AwaitFieldDeparture(run, hero, exit, beyond),
            marketGuide: market, markedCrossing: beyond);
    }

    private void AwaitFieldDeparture(CampaignRun run, Character hero, Exit exit, int beyond = -1)
    {
        // The callback confirms submission, not acceptance. Capture the terrain before the road replaces it.
        _pendingDeparture = new(hero, hero.Region, exit.Region, run.World.Tick, DepartureFeedback(run.World, exit), beyond);
        // A paused departure can be saved before the first road frame. The
        // run and save both require this very tick's accepted outward leg.
        if (SearchRoad is { Landed: true, Directions: { } tip } guide && guide.Exit == exit
            && _searchLead is { Homeward: false } walker && walker.Id == tip.Searcher
            && tip.Hero == hero.Id && tip.From == hero.Region && tip.To == exit.Region
            && run.RoadPlan == null && AvailableSearcher(run.World, hero.Region, tip.Searcher)
            && (tip.Searcher < 0 || run.DayPay(tip.Searcher) is not { Left: true }))
            run.SearchLeg = new(hero.Id, run.World.WayBetween(hero.Region, exit.Region), run.World.Tick, tip.Searcher);
        StepPausedField(run);
    }

    private void ConfirmFieldDeparture(CampaignWorld world, Character hero)
    {
        var sent = _pendingDeparture;
        if (PendingFieldDeparture.Take(ref _pendingDeparture, hero, world.Tick) is not { } feedback
            || world.IsFollowingCliffDetour(hero)) return;

        if (world.OnFoxRoad(hero))
        {
            ConfirmFoxRoad(world, hero);
            return;
        }

        if (sent is { Beyond: >= 0 } request) KeepBypass(world, hero, request);
        string destination = _run!.RegionName(hero.TravelTo);
        int hours = world.TravelHoursLeft(hero);
        string notice = feedback.Sailing
            ? Loc.F("{0} 방면으로 배를 타고 떠났다. 약 {1}시간 남았다.", destination, hours)
            : Loc.F("{0} 방면으로 길을 떠났다. 약 {1}시간 남았다.", destination, hours);
        AddDepartureNotice(notice);
        if (feedback.PlayUiConfirm) GameAudio.UiConfirm();
    }

    private void AddDepartureNotice(string notice) =>
        _fieldReceipt = _fieldReceipt == null ? notice : $"{_fieldReceipt}\n{notice}";

    private static void StepPausedField(CampaignRun run)
    {
        if (!run.Time.Running)
        {
            run.StepOnce(wait: false);
        }
    }
}
