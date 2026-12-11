using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Hero, int From, int Tick) _familyJourneySnapshot = (-1, -1, -1);
    private readonly Dictionary<int, int?> _familyJourneyTimes = new();

    internal int? FamilyJourneyTicks(int town)
    {
        if (Hero is not { IsAlive: true, TravelTo: < 0 } hero || AwaitingBattle is not null || AutoResolvingBattle is not null
            || town < 0)
            return null;

        int here = World.LocationOf(hero);
        if (here < 0 || town == here)
            return null;

        var snapshot = (hero.Id, here, World.Tick);
        if (snapshot != _familyJourneySnapshot)
        {
            _familyJourneySnapshot = snapshot;
            _familyJourneyTimes.Clear();
        }

        if (_familyJourneyTimes.TryGetValue(town, out int? known))
            return known;

        int? travel = World.RoadContinuation(hero, here, town)?.TravelTicks;
        if (World.ForecastSeasonalDeparture(hero, town) is int opens
            && World.EstimateRoadLegTicks(hero, here, town, opens) is int crossing)
        {
            long viaSeasonalRoad = (long)opens - World.Tick + crossing;
            if (viaSeasonalRoad <= int.MaxValue && (travel is null || viaSeasonalRoad < travel))
                travel = (int)viaSeasonalRoad;
        }
        _familyJourneyTimes.Add(town, travel);
        return travel;
    }

    internal ChildhoodEpisode? PendingSiblingReunion(Character relative) =>
        Hero is { IsAlive: true } hero && relative.IsAlive && hero.IsAdultAt(World.Day, World.DaysPerYear)
        && relative.IsAdultAt(World.Day, World.DaysPerYear)
        && World.SharedSiblingLesson(hero, relative) is { } lesson && World.HasPendingSiblingReunion(hero, relative, lesson)
            ? lesson : null;

    internal bool BeforeChildhoodDeadline(Character child, int travelTicks) =>
        (long)World.Tick + travelTicks < (long)World.ChildhoodStageEndDay(child) * CampaignWorld.TicksPerDay;

    internal RoadLead? ChildhoodVisitLead(int person, int town, RoadLead? previous = null)
    {
        if (town < 0 || Hero is not { IsAlive: true } parent
            || World.CharacterById(person) is not { IsAlive: true } child
            || child.Father != parent.Id && child.Mother != parent.Id)
            return null;

        if (previous is { Kind: RoadLeadKind.ChildhoodLesson, Id: var recorded, DueDay: int due } lead && recorded == person)
        {
            // The original lesson keeps its deadline while the family moves. Another parent may have answered it in the meantime.
            return World.ChildhoodOf(person).Any(episode => episode.Response == ChildhoodResponse.Unresolved
                && ChildhoodDeadline(child, episode.Stage) == due) ? lead with { Region = town } : null;
        }

        int stage = World.ChildhoodStageOf(child);
        return stage >= 0 && World.ChildhoodOf(person).Any(episode => episode.Stage == stage
            && episode.Response == ChildhoodResponse.Unresolved)
            ? new RoadLead(RoadLeadKind.ChildhoodLesson, person, town, null, -1, ChildhoodDeadline(child, stage))
            : null;
    }

    private int ChildhoodDeadline(Character child, int stage) =>
        World.ChildhoodStageEndDay(child, stage) - 1;

    public void TeachChildhood(ChildhoodEpisode episode, ChildhoodResponse response, SiblingChildhoodLesson? sibling = null) =>
        _simulation.Submit(new ChildhoodLessonCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++,
            Child = episode.Child, Stage = episode.Stage, ExpectedExample = episode.Example, Response = response,
            SiblingLesson = sibling,
        });

    internal void AskSiblingRoad(int sibling, int destination) =>
        _simulation.Submit(new AskSiblingRoadCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Sibling = sibling, Destination = destination,
        });

    internal void RememberSiblingOnRoad(RoadGreeting meeting) =>
        _simulation.Submit(new RememberSiblingOnRoadCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Meeting = meeting,
        });

    public void RevisitSiblingLesson(int sibling, SiblingReunionChoice choice) =>
        _simulation.Submit(new RevisitSiblingLessonCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Sibling = sibling, Choice = choice,
        });

    private bool IsSiblingLesson(CampaignEvent e) => World.CharacterById(e.CharacterB) is { } child
        && child.Father != e.CharacterA && child.Mother != e.CharacterA;

    private bool KnowsSiblingHousehold(CampaignEvent e) =>
        IsSiblingLesson(e) && Hero is { IsAlive: true, TravelTo: < 0 } hero && World.LocationOf(hero) == e.Region
        && (hero.RelationWith(e.CharacterA) > 0 || hero.RelationWith(e.CharacterB) > 0);

    private string? DescribeChildhood(CampaignEvent e, string when) => e.Kind switch
    {
        CampaignEventKind.SiblingRoadDirections => Loc.F("{0} {1} {2}까지 길을 물어 지도에 고을 {3}곳을 표시했다.",
            when, PeopleText.Subject(PersonName(e.CharacterA)), RegionName(e.Value), e.Amount),
        CampaignEventKind.SiblingLessonReunionOnRoad => Loc.F("{0} {1} {2} {3}에서 어릴 적 이야기를 나눴다.", when,
            PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB)), WayName(e.Value)),
        CampaignEventKind.SiblingLessonReunion => Loc.F("{0} {1} {2} {3}에서 다시 만났다. {4}", when,
            PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region),
            SoulText.SiblingReunionResult((SiblingReunionChoice)e.Amount)),
        CampaignEventKind.ChildhoodWitnessed when e.Value == (int)ChildhoodExample.HouseholdLedger =>
            Loc.F("{0} {1} {2}에서 부모와 함께 가계 장부를 들여다봤다.",
                when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        CampaignEventKind.ChildhoodWitnessed when e.Value == (int)ChildhoodExample.WaterJourney =>
            Loc.F("{0} {1} {2}에서 부모에게 물길을 건넌 이야기를 들었다.",
                when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        CampaignEventKind.ChildhoodWitnessed when e.Value == (int)ChildhoodExample.HousePeace =>
            Loc.F("{0} {1} {2}에서 같은 화해를 두고 부모가 서로 다르게 기억하는 이야기를 들었다.",
                when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        CampaignEventKind.ChildhoodWitnessed => Loc.F("{0} {1} {2}에서 부모가 하는 일을 지켜봤다. {3}.",
            when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region), PeoplePanel.ExampleName((ChildhoodExample)e.Value)),
        CampaignEventKind.ChildhoodDiscussed when IsSiblingLesson(e) =>
            Loc.F("{0} {1} 어린 형제자매 {2}에게 어릴 적 배운 것을 전했다.",
                when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
        CampaignEventKind.ChildhoodDiscussed => Loc.F("{0} {1} {2} 그날 본 일을 되짚었다",
            when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.With(PersonName(e.CharacterB))),
        CampaignEventKind.ChildhoodApplied => Loc.F("{0} {1} 성년이 되어 {2}에서의 가르침을 기억했다",
            when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        _ => null,
    };
}
