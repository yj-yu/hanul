using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private DoorCard? _shoreDepartureCard;

    internal bool ShoreDepartureOpen => _shoreDepartureCard is { IsOpen: true };

    private void OpenShoreDeparture(Exit exit)
    {
        if (_shoreDepartureCard is null)
        {
            _shoreDepartureCard = new DoorCard
            {
                Name = "ShoreDepartureCard",
                Position = new Vector2((Width - 320f) * 0.5f, 12f),
                ZIndex = 5,
            };
            AddChild(_shoreDepartureCard);
        }
        CancelFieldWalk();
        _moving = false;
        _shoreDepartureCard.Open(() => ShoreDepartureChoices(exit));
    }

    private (string, string, IReadOnlyList<DoorChoice>) ShoreDepartureChoices(Exit exit)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        string destination = run.RegionName(exit.Region);
        string title = Loc.F("{0} 방면, 해안길", destination);
        string body = Loc.T("해안길은 물때에 따라 소요 시간이 달라진다. 절벽길은 조수에 잠기지 않는다.");
        if (run.Hero is not { IsAlive: true } hero || ExitObstacle(run, hero, exit.Region) is not null
            || world.QuoteRoadDeparture(hero, exit.Region) is not { } straight
            || world.QuoteRoadDeparture(hero, exit.Region, cliffPath: true) is not { } detour)
        {
            return (title, Loc.T("지금은 길을 떠날 수 없다"), new[]
            {
                new DoorChoice(Loc.T("닫기"), null, () => { }),
            });
        }

        var choices = new List<DoorChoice>();
        bool high = world.IsHighTide(world.Tick);
        if (high)
        {
            body = Loc.F("만조라 해안길이 잠겼다. 다음 썰물은 {0} 무렵이다.",
                run.Clock(world.NextLowTideChange(world.Tick)));
        }
        else
        {
            int way = world.WayBetween(_region, exit.Region);
            bool floods = world.FloodOvertakes(world.Ways[way], world.Tick, world.Tick + straight.TravelTicks);
            choices.Add(new DoorChoice(Loc.T("해안길로 간다"), null, () => StartShoreRide(exit, cliffPath: false),
                QuoteText(straight, floods ? Loc.T("도중 밀물 가능") : null)));
        }
        choices.Add(new DoorChoice(Loc.T("절벽길로 돌아간다"), null, () => StartShoreRide(exit, cliffPath: true), QuoteText(detour, null)));
        if (high && OpenFieldRoadPlan is { } openPlan
            && run.Explorer?.Regions[exit.Region] is { } known && known != RegionKnowledge.Unknown)
        {
            choices.Add(new DoorChoice(Loc.T("썰물에 떠나는 길 살피기"), null, () => openPlan(exit.Region)));
        }
        choices.Add(new DoorChoice(Loc.T("물러난다"), null, () => { }));
        return (title, body, choices);
    }

    private static string QuoteText(RoadDepartureQuote quote, string? risk)
    {
        long minutes = ((long)quote.TravelTicks * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        string details = minutes < 60 ? Loc.F("약 {0}분", minutes) : minutes % 60 == 0
            ? Loc.F("약 {0}시간", minutes / 60) : Loc.F("약 {0}시간 {1}분", minutes / 60, minutes % 60);
        if (quote.RationSilver > 0)
        {
            details += ", " + Loc.F("식량값 은 {0}", quote.RationSilver);
        }
        if (quote.GateSilver > 0)
        {
            details += ", " + Loc.F("통행료 은 {0}", quote.GateSilver);
        }
        if (quote.GivenRations > 0)
        {
            details += ", " + LifeText.GivenRoadMeal(quote);
        }

        if (quote.RouteMarking is { } marking)
        {
            details += ", " + LifeText.MarkedRoad(marking);
        }
        return risk is null ? details : details + ", " + risk;
    }

    private void StartShoreRide(Exit exit, bool cliffPath)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        if (run.Hero is not { IsAlive: true } hero || ExitObstacle(run, hero, exit.Region) is not null
            || world.QuoteRoadDeparture(hero, exit.Region, cliffPath) is null ||
            (!cliffPath && world.IsHighTide(world.Tick)))
        {
            Toast(Loc.T("지금은 길을 떠날 수 없다"));
            return;
        }

        StartFieldRide(run, hero, exit, cliffPath);
    }
}
