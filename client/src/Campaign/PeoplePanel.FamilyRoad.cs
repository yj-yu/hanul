using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private readonly record struct FamilyRouteLocation(SavedFamilyVisit Visit, int Town, int Origin, int Junction, int Arrival);

    private FamilyRouteLocation? _builtPinnedFamilyVisit;

    private FamilyRouteLocation? PinnedFamilyVisit(CampaignRun run, Character hero, int here)
    {
        if (run.FamilyVisit is not { } visit || visit.Hero != hero.Id
            || PinnedRoad(run, hero, here) is not { } route || route.Stops[^1] != visit.Region
            || run.World.CharacterById(visit.Person) is not { IsAlive: true } relative)
        {
            return null;
        }

        return new FamilyRouteLocation(visit, run.StationaryTownOf(relative), here, hero.TravelTo, hero.ArriveTick);
    }

    private bool PinnedFamilyVisitChanged(CampaignRun run) =>
        (run.Hero is { IsAlive: true } hero ? PinnedFamilyVisit(run, hero, Here(run)) : null) != _builtPinnedFamilyVisit;

    private void AddFamilyRouteUpdate(VBoxContainer entry, CampaignRun run, Character hero, FamilyRouteLocation location)
    {
        int town = location.Town;
        if (town == location.Visit.Region)
        {
            return;
        }

        if (town < 0)
        {
            Add(Loc.T("지금은 방문할 수 있는 고을에 머물고 있지 않습니다."), UiPalette.GoldHi, wrap: true, entry: entry);
            return;
        }

        Add(Loc.F("현재 머무는 곳은 {0}입니다.", run.RegionName(town)), UiPalette.GoldHi, wrap: true, entry: entry);
        if (location.Junction >= 0)
        {
            AddFamilyRouteWhileTravelling(entry, run, hero, location);
            return;
        }

        bool sameTown = town == location.Origin;
        if (!sameTown && !CanOpenRoadDestination(run, town))
        {
            Add(Loc.F("{0}까지 알려진 길이 없습니다.", run.RegionName(town)), UiPalette.Muted, wrap: true, entry: entry);
            return;
        }

        Button action = Widgets.Button(sameTown ? Loc.T("가족 화면 열기") : Loc.T("새 경로 비교"),
            Vector2.Zero, new Vector2(0f, 17f), primary: true, icon: sameTown ? "book" : "map", small: true);
        action.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        action.Pressed += () =>
        {
            if (_run != run || !BookOpen || _page != RoadPage
                || PinnedFamilyVisit(run, hero, Here(run)) != location)
            {
                Rebuild();
                return;
            }

            if (sameTown)
            {
                ShowFamily(location.Visit.Person);
            }
            else if (!OpenRoadDestination(run, town, visitPerson: location.Visit.Person, changingFamilyRoute: true))
            {
                Rebuild();
            }
        };
        entry.AddChild(action);
    }

    private void AddFamilyRouteWhileTravelling(VBoxContainer entry, CampaignRun run, Character hero, FamilyRouteLocation location)
    {
        CampaignWorld world = run.World;
        if (world.RoadAfterCurrentLeg(hero, location.Town) is not { } fastest)
        {
            Add(Loc.F("{0}에서 이어 갈 길을 아직 모릅니다.", run.RegionName(location.Junction)),
                UiPalette.Muted, wrap: true, entry: entry);
            return;
        }

        RoadLead? deadline = run.ChildhoodVisitLead(location.Visit.Person, location.Town, _pinnedRoad?.Lead);
        bool meetOnArrival = location.Junction == location.Town;
        string next = run.RegionName(location.Junction);
        Add(meetOnArrival ? Loc.F("{0}에 도착하면 가족을 만날 수 있습니다.", next)
            : Loc.F("{0}까지는 그대로 갑니다. 새 경로는 그곳부터 시작합니다.", next),
            UiPalette.Muted, wrap: true, entry: entry);
        AddOption(fastest, RoadContinuationPreference.Fastest, Loc.T("도착 후 가장 빠른 길"));
        if (fastest.GateToll > 0
            && world.RoadAfterCurrentLeg(hero, location.Town, RoadContinuationPreference.LowestToll) is { } cheaper
            && cheaper.GateToll < fastest.GateToll)
        {
            AddOption(cheaper, RoadContinuationPreference.LowestToll, Loc.T("도착 후 통행세가 적은 길"));
        }
        if (fastest.ReportedLegs > 0
            && world.RoadAfterCurrentLeg(hero, location.Town, RoadContinuationPreference.FewerBanditReports) is { } quieter
            && quieter.ReportedLegs < fastest.ReportedLegs)
        {
            AddOption(quieter, RoadContinuationPreference.FewerBanditReports, Loc.T("도착 후 산적 제보가 적은 길"));
        }

        void AddOption(RoadItinerary route, RoadContinuationPreference preference, string title)
        {
            var arrival = RoadArrival(run, route.TravelTicks);
            Add(arrival.Text, arrival.Tint, wrap: true, entry: entry);
            if (JourneyDeadline(world, deadline, route.TravelTicks) is { } urgency)
                Add(urgency.Text, urgency.Tint, wrap: true, entry: entry);
            if (route.FirstSeasonalWait is { } wait)
                Add(SeasonalStopText(run, wait), UiPalette.GoldHi, wrap: true, entry: entry);
            if (BanditWarningLine(world, route) is { } warning)
                Add(warning, UiPalette.Vermilion, wrap: true, entry: entry);
            else if (fastest.ReportedLegs > 0)
                Add(Loc.T("이 경로의 남은 구간에는 최근 산적 제보가 없다."), UiPalette.Muted, wrap: true, entry: entry);

            string label = meetOnArrival ? Loc.T("다음 고을에서 만나기")
                : Loc.F("{0} 예약 (통행세 은 {1}푼)", title, route.GateToll);
            Button choose = HotkeyButtons.Make(label, "map");
            choose.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            choose.Pressed += () =>
            {
                if (_run != run || !BookOpen || _page != RoadPage || PinnedFamilyVisit(run, hero, Here(run)) != location
                    || world.RoadAfterCurrentLeg(hero, location.Town, preference) is not { } current
                    || current.GateToll != route.GateToll || current.ReportedLegs != route.ReportedLegs
                    || current.LatestReportDay != route.LatestReportDay || !current.Regions.SequenceEqual(route.Regions))
                {
                    Rebuild();
                    return;
                }

                PinRoad(run, hero, location.Origin, current.Regions.ToArray(), deadline,
                    visitPerson: location.Visit.Person, replacingPath: true);
                Rebuild();
            };
            entry.AddChild(choose);
        }
    }
}
