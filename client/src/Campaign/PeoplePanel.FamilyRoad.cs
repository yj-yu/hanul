using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private readonly record struct FamilyRouteLocation(SavedFamilyVisit Visit, int Town, int Origin, bool Moving);

    private FamilyRouteLocation? _builtPinnedFamilyVisit;

    private FamilyRouteLocation? PinnedFamilyVisit(CampaignRun run, Character hero, int here)
    {
        if (run.FamilyVisit is not { } visit || visit.Hero != hero.Id
            || PinnedRoad(run, hero, here) is not { } route || route.Stops[^1] != visit.Region
            || run.World.CharacterById(visit.Person) is not { IsAlive: true } relative)
        {
            return null;
        }

        return new FamilyRouteLocation(visit, run.StationaryTownOf(relative), here, hero.TravelTo >= 0);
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
        if (location.Moving)
        {
            Add(Loc.T("지금 가는 구간을 마치면 새 경로를 비교할 수 있습니다."), UiPalette.Muted, wrap: true, entry: entry);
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
}
