using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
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
            return FieldExitNotice(world, destination, why);
        }

        if (ExitBand(world, hero) is not null)
        {
            return Loc.F("E {0} 방면으로 행군", name);
        }
        if (world.QuoteRoadDeparture(hero, destination, cliffPath: true) is not null)
        {
            return Loc.F("E {0} 방면 해안길 고르기", name);
        }

        int hours = JourneyHours(world.RideTicks(hero, _region, destination));
        return Loc.F("E {0} 방면으로 출발, 약 {1}시간", name, hours);
    }

    private int? SeasonalFieldPlan(CampaignRun run, Character hero, int destination) =>
        OpenFieldRoadPlan is not null && hero.Army < 0 ? run.World.ForecastSeasonalDeparture(hero, destination) : null;

    private string FieldExitNotice(CampaignWorld world, int destination, string why) => why switch
    {
        "seasonal_crossing" => CampaignScene.SeasonalCrossingNotice(world, _region, destination),
        "busy" => Loc.T("하던 일을 마친 뒤 떠날 수 있다."),
        _ => Loc.T("지금은 길을 떠날 수 없다"),
    };

    private void ApproachExit(Exit exit)
    {
        CancelFieldWalk();
        _resuming = false;
        if (_run?.Hero is not { } hero || ExitObstacle(_run, hero, exit.Region) is not null)
        {
            Depart(exit);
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

            Toast(FieldExitNotice(world, destination, why));
            return;
        }

        if (ExitBand(world, hero) is { } army)
        {
            run.March(army.Id, world.RegionData(destination).Id);
            ApplyFieldDeparture(run);
            Toast(Loc.F("무리를 이끌고 {0} 방면으로 행군한다", run.RegionName(destination)));
            return;
        }
        if (world.QuoteRoadDeparture(hero, destination, cliffPath: true) is not null)
        {
            OpenShoreDeparture(exit);
            return;
        }

        int hours = JourneyHours(world.RideTicks(hero, _region, destination));
        run.Travel(destination);
        ApplyFieldDeparture(run);
        Toast(Loc.F("{0} 방면으로 출발했다. 약 {1}시간 걸린다.", run.RegionName(destination), hours));
        GameAudio.PlayOneOf("footstep0", 4, -6f, 120, 0.1f, first: 0);
    }

    private static int JourneyHours(int ticks) => Math.Max(1,
        (int)(((long)ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour));

    private static void ApplyFieldDeparture(CampaignRun run)
    {
        if (!run.Time.Running)
        {
            run.StepOnce(wait: false);
        }
    }
}
