using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public sealed record RevisitSiblingLessonCommand : SimCommand
{
    public required int Sibling { get; init; }
    public required SiblingReunionChoice Choice { get; init; }
}

public sealed record RememberSiblingOnRoadCommand : SimCommand
{
    public required RoadGreeting Meeting { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int SiblingReunionTrust = 15;
    public const int SiblingReunionHours = 2;
    public const int SiblingWorkPractice = 6;
    public const int SiblingWorkGovernance = 1;
    public const int RoadSiblingReunionRegard = 4;
    public const int SiblingCounselStressThreshold = 12;
    public const int SiblingCounselStressRelief = 8;
    public const int SiblingCounselRegard = 3;

    /// <summary>The latest lesson this pair shared, whether or not the reunion has already taken place.</summary>
    public ChildhoodEpisode? SharedSiblingLesson(Character first, Character second)
    {
        int index = SiblingLessonIndex(first, second);
        return index >= 0 ? _childhood[index] : null;
    }

    private int SiblingLessonIndex(Character first, Character second)
    {
        if (!SharesParent(first, second))
            return -1;

        for (int i = _childhood.Count - 1; i >= 0; i--)
        {
            ChildhoodEpisode lesson = _childhood[i];
            if (lesson.Response != ChildhoodResponse.Unresolved
                && (lesson.Child == first.Id && lesson.Teacher == second.Id
                    || lesson.Child == second.Id && lesson.Teacher == first.Id))
                return i;
        }
        return -1;
    }

    private bool CanMeetForSiblingLesson(Character first, Character second, ChildhoodEpisode lesson)
    {
        if (!HasPendingSiblingReunion(first, second, lesson) || LifeStateObstacle(first) is not null
            || LifeStateObstacle(second) is not null || IsAsleep(first) || IsAsleep(second))
            return false;

        int here = ChildhoodPlace(first);
        return here >= 0 && HasTown(here) && ChildhoodPlace(second) == here;
    }

    public bool CanRevisitSiblingLesson(Character first, Character second) =>
        SharedSiblingLesson(first, second) is { } lesson && CanMeetForSiblingLesson(first, second, lesson);

    /// <summary>A brief roadside reunion is only possible while both siblings can speak on the same journey.</summary>
    public RoadGreeting? QuoteSiblingReunionOnRoad(Character hero, Character sibling) =>
        AdultSiblingPair(hero, sibling) && QuoteRoadContact(hero, sibling) is { } meeting && !IsAsleep(hero) && !IsAsleep(sibling)
        && SharedSiblingLesson(hero, sibling) is { Reunion: SiblingReunionChoice.None }
            ? meeting : null;

    private void RememberSiblingOnRoad(RememberSiblingOnRoadCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(command.Meeting.Person) is not { } sibling
            || QuoteSiblingReunionOnRoad(hero, sibling) != command.Meeting)
            return;

        ApplySiblingReunion(SiblingLessonIndex(hero, sibling), hero, sibling,
            SiblingReunionChoice.RememberOnRoad, command.Meeting.Way);
    }

    public bool HasPendingSiblingReunion(Character first, Character second, ChildhoodEpisode lesson) =>
        AdultSiblingPair(first, second) && (lesson.Reunion == SiblingReunionChoice.None
            || lesson.Reunion == SiblingReunionChoice.RememberOnRoad && CanContinueSiblingWork(first, second, lesson)
            || CanSeekSiblingCounsel(first, second, lesson));

    private bool AdultSiblingPair(Character first, Character second) =>
        first.IsAlive && second.IsAlive && first.IsAdultAt(Day, DaysPerYear) && second.IsAdultAt(Day, DaysPerYear);

    public bool CanSeekSiblingCounsel(Character first, Character second, ChildhoodEpisode lesson) =>
        lesson.Response == ChildhoodResponse.HearThem
        && lesson.Reunion is SiblingReunionChoice.None or SiblingReunionChoice.Remember or SiblingReunionChoice.RememberOnRoad
        && first.RelationWith(second.Id) >= SiblingReunionTrust && second.RelationWith(first.Id) >= SiblingReunionTrust
        && Math.Max(first.Stress, second.Stress) >= SiblingCounselStressThreshold;

    public bool CanContinueSiblingWork(Character first, Character second, ChildhoodEpisode lesson) =>
        lesson.Response == ChildhoodResponse.GiveResponsibility
        && first.RelationWith(second.Id) >= SiblingReunionTrust && second.RelationWith(first.Id) >= SiblingReunionTrust
        && CharacterById(lesson.Child) is { } learner && HouseOf(learner) is not null;

    private void RevisitSiblingLesson(RevisitSiblingLessonCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !IsHero(hero.Id)
            || CharacterById(command.Sibling) is not { } other)
            return;

        int index = SiblingLessonIndex(hero, other);
        if (index < 0 || !CanMeetForSiblingLesson(hero, other, _childhood[index]))
            return;

        ChildhoodEpisode lesson = _childhood[index];
        if (command.Choice == SiblingReunionChoice.Remember && lesson.Reunion == SiblingReunionChoice.None
            || command.Choice == SiblingReunionChoice.WorkTogether && CanContinueSiblingWork(hero, other, lesson)
            || command.Choice == SiblingReunionChoice.SeekCounsel && CanSeekSiblingCounsel(hero, other, lesson))
            ApplySiblingReunion(index, hero, other, command.Choice);
    }

    private void TryNpcSiblingReunion(Character first, Character second)
    {
        int index = SiblingLessonIndex(first, second);
        if (index < 0 || !CanMeetForSiblingLesson(first, second, _childhood[index]))
            return;

        ChildhoodEpisode lesson = _childhood[index];
        SiblingReunionChoice choice = CanSeekSiblingCounsel(first, second, lesson) ? SiblingReunionChoice.SeekCounsel
            : CanContinueSiblingWork(first, second, lesson) ? SiblingReunionChoice.WorkTogether : SiblingReunionChoice.Remember;
        ApplySiblingReunion(index, first, second, choice);
    }

    private void ApplySiblingReunion(int index, Character first, Character second, SiblingReunionChoice choice, int road = -1)
    {
        ChildhoodEpisode lesson = _childhood[index];
        _childhood[index] = lesson with { Reunion = choice };
        Character learner = _people[lesson.Child];
        bool work = choice == SiblingReunionChoice.WorkTogether;
        int regard = choice switch
        {
            SiblingReunionChoice.WorkTogether => 2,
            SiblingReunionChoice.RememberOnRoad => RoadSiblingReunionRegard,
            SiblingReunionChoice.SeekCounsel => SiblingCounselRegard,
            _ => 6,
        };
        if (work)
        {
            AddPrestige(HouseOf(learner), 1);
            if (lesson.Example == ChildhoodExample.Relief)
                learner.Raise(Ability.Governance, SiblingWorkGovernance);
            else
                Practise(learner, ChildhoodPracticeSkill(lesson.Example), SiblingWorkPractice);
        }
        if (choice == SiblingReunionChoice.SeekCounsel)
        {
            if (first.Stress >= SiblingCounselStressThreshold)
                first.Stress -= SiblingCounselStressRelief;
            if (second.Stress >= SiblingCounselStressThreshold)
                second.Stress -= SiblingCounselStressRelief;
        }
        first.ChangeRelation(second.Id, regard);
        second.ChangeRelation(first.Id, regard);
        if (road >= 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiblingLessonReunionOnRoad, first.Region, -1, -1,
                learner.Faction, first.Id, second.Id, Value: road));
            return;
        }

        int busyUntil = Tick + SiblingReunionHours * TicksPerHour;
        Life(first).BusyUntil = Life(second).BusyUntil = busyUntil;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiblingLessonReunion, ChildhoodPlace(first), -1, -1,
            learner.Faction, lesson.Teacher, lesson.Child, Value: (int)lesson.Example, Amount: (int)choice));
    }
}
