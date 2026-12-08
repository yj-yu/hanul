using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public sealed record RevisitSiblingLessonCommand : SimCommand
{
    public required int Sibling { get; init; }
    public required SiblingReunionChoice Choice { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int SiblingReunionTrust = 15;
    public const int SiblingReunionHours = 2;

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
        if (lesson.Reunion != SiblingReunionChoice.None || LifeStateObstacle(first) is not null
            || LifeStateObstacle(second) is not null || IsAsleep(first) || IsAsleep(second))
            return false;

        int here = ChildhoodPlace(first);
        return here >= 0 && HasTown(here) && ChildhoodPlace(second) == here;
    }

    public bool CanRevisitSiblingLesson(Character first, Character second) =>
        SharedSiblingLesson(first, second) is { } lesson && CanMeetForSiblingLesson(first, second, lesson);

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

        if (command.Choice == SiblingReunionChoice.Remember
            || command.Choice == SiblingReunionChoice.WorkTogether && CanContinueSiblingWork(hero, other, _childhood[index]))
            ApplySiblingReunion(index, hero, other, command.Choice);
    }

    private void TryNpcSiblingReunion(Character first, Character second)
    {
        int index = SiblingLessonIndex(first, second);
        if (index < 0 || !CanMeetForSiblingLesson(first, second, _childhood[index]))
            return;

        SiblingReunionChoice choice = CanContinueSiblingWork(first, second, _childhood[index])
            ? SiblingReunionChoice.WorkTogether : SiblingReunionChoice.Remember;
        ApplySiblingReunion(index, first, second, choice);
    }

    private void ApplySiblingReunion(int index, Character first, Character second, SiblingReunionChoice choice)
    {
        ChildhoodEpisode lesson = _childhood[index];
        _childhood[index] = lesson with { Reunion = choice };
        Character learner = _people[lesson.Child];
        bool work = choice == SiblingReunionChoice.WorkTogether;
        int regard = work ? 2 : 6;
        if (work)
            AddPrestige(HouseOf(learner), 1);
        first.ChangeRelation(second.Id, regard);
        second.ChangeRelation(first.Id, regard);
        int busyUntil = Tick + SiblingReunionHours * TicksPerHour;
        Life(first).BusyUntil = Life(second).BusyUntil = busyUntil;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiblingLessonReunion, ChildhoodPlace(first), -1, -1,
            learner.Faction, lesson.Teacher, lesson.Child, Value: (int)lesson.Example, Amount: (int)choice));
    }
}
