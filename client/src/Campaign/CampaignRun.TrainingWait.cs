using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct PracticeAppointment(int Hero, int Region, int Until, int Lesson, ContentId Skill);

    private DojoCourse? _trainingWait;
    private PracticeAppointment? _practiceWait;
    private PracticeAppointment? _readyPractice;

    internal bool WaitingForTraining => _trainingWait is not null;
    internal ActivityDef? WaitingForPractice => _practiceWait is { } wait ? World.ActivityList[wait.Lesson] : null;
    internal int? PracticeStartsAt => _practiceWait?.Until;

    internal PracticeAppointment? ReadyPractice =>
        _readyPractice is { } ready && Hero is { } hero && SamePracticeTown(ready, hero)
        && AwaitingBattle is null && AutoResolvingBattle is null
        && World.ActivityObstacle(hero, World.ActivityList[ready.Lesson]) is null
        && PracticeSkillOf(hero, ready.Lesson)?.Id == ready.Skill ? ready : null;

    internal SkillDef? PracticeSkillOf(Character hero, int lesson) => PracticeSkillOf(hero, World.ActivityList[lesson]);

    internal string? PlannedTechniqueFor(int lesson) =>
        Hero is { } hero ? PlannedTrainingFor(hero, World.ActivityList[lesson])?.Signature.Id : null;

    private SkillDef? PracticeSkillOf(Character hero, ActivityDef lesson) =>
        (PlannedTrainingFor(hero, lesson) ?? World.GeneralTrainingForLesson(hero, lesson))?.PracticeSkill;

    private GeneralTraining? PlannedTrainingFor(Character hero, ActivityDef lesson) =>
        TrainingVisit is { Technique: { } technique } visit && visit.Hero == hero.Id && visit.Activity == lesson.Id
        && StationaryTownOf(hero) == visit.Region
            ? World.GeneralTrainingOptionsOf(hero).FirstOrDefault(training => training.Signature.Id == technique
                && training.NextPracticeLevel > 0 && lesson.PracticeGain(training.PracticeSkill.Id).Max > 0)
            : null;

    internal int TrainingVisitLesson(SavedTrainingVisit visit)
    {
        for (int index = 0; index < World.ActivityList.Count; index++)
        {
            if (World.ActivityList[index].Id == visit.Activity)
                return index;
        }
        return -1;
    }

    internal int TrainingVisitHere() =>
        TrainingVisit is { } visit && Hero is { IsAlive: true } hero && hero.Id == visit.Hero
        && AwaitingBattle is null && AutoResolvingBattle is null && StationaryTownOf(hero) == visit.Region
        && TrainingVisitLesson(visit) is >= 0 and var lesson && PracticeSkillOf(hero, lesson) is not null ? lesson : -1;

    internal bool CancelTrainingVisitHere(int lesson)
    {
        if (lesson < 0 || TrainingVisitHere() != lesson || TrainingVisit is not { } visit)
            return false;

        TrainingVisit = null;
        if (_practiceWait is { } waiting && Matches(waiting))
            StopPracticeWait();
        if (_readyPractice is { } ready && Matches(ready))
            _readyPractice = null;
        return true;

        bool Matches(PracticeAppointment appointment) =>
            appointment.Hero == visit.Hero && appointment.Region == visit.Region && appointment.Lesson == lesson;
    }

    private void CheckTrainingVisit()
    {
        if (TrainingVisit is not { } plan)
            return;
        int lesson = TrainingVisitLesson(plan);
        if (lesson < 0 || !plan.FitsJourney(World, HeroId, RoadPlan)
            || PracticeSkillOf(Hero!, lesson) is null)
        {
            TrainingVisit = null;
            return;
        }

        IReadOnlyList<LifeNote> notes = World.LifeNotes;
        for (int i = notes.Count - 1; i >= 0 && notes[i].Tick >= World.Tick - 1; i--)
        {
            LifeNote note = notes[i];
            if (note.Person == plan.Hero && note.Region == plan.Region && note.Kind == LifeNoteKind.Activity && note.Def == lesson)
            {
                TrainingVisit = null;
                return;
            }
        }
    }

    internal bool CanWaitForPractice(ActivityDef lesson) =>
        Hero is { IsAlive: true, TravelTo: < 0 } hero && AwaitingBattle is null && AutoResolvingBattle is null
        && StationaryTownOf(hero) >= 0
        && World.ActivityObstacle(hero, lesson) == "busy"
        && World.ActivityOffered(hero, lesson)
        && World.RequireObstacle(hero, lesson.Requires, lesson.Cost) is null
        && PracticeSkillOf(hero, lesson) is not null;

    internal bool WaitForPractice(int lesson)
    {
        if (_practiceWait is not null || (uint)lesson >= (uint)World.ActivityList.Count
            || !CanWaitForPractice(World.ActivityList[lesson]) || Hero is not { } hero
            || World.LifeOf(hero.Id) is not { } life || PracticeSkillOf(hero, lesson) is not { } skill)
        {
            return false;
        }

        StopTideWait();
        StopSeasonalRoadWait();
        StopBanditDusk();
        StopRoadWakeWait();
        StopTrainingWait();
        _readyPractice = null;
        _practiceWait = new PracticeAppointment(hero.Id, World.LocationOf(hero), life.BusyUntil, lesson, skill.Id);
        Time.Resume();
        return true;
    }

    internal void StopPracticeWait()
    {
        if (_practiceWait is not null)
        {
            _practiceWait = null;
            Time.Pause();
        }
    }

    private void CheckPracticeWait()
    {
        Character? hero = Hero;
        if (_readyPractice is { } ready && (hero is null || !SamePracticeTown(ready, hero) || PractisedSince(ready)
            || PracticeSkillOf(hero, ready.Lesson)?.Id != ready.Skill))
        {
            _readyPractice = null;
        }
        if (_practiceWait is not { } wait)
        {
            return;
        }

        if (hero is null || !SamePracticeTown(wait, hero) || World.LifeOf(hero.Id)?.BusyUntil != wait.Until)
        {
            StopPracticeWait();
        }
        else if (World.Tick >= wait.Until)
        {
            StopPracticeWait();
            if (PracticeSkillOf(hero, wait.Lesson)?.Id == wait.Skill)
            {
                _readyPractice = wait;
            }
        }
        else if (World.ActivityObstacle(hero, World.ActivityList[wait.Lesson]) != "busy")
        {
            StopPracticeWait();
        }
    }

    private bool SamePracticeTown(PracticeAppointment appointment, Character hero) =>
        hero is { IsAlive: true, TravelTo: < 0 } && hero.Id == appointment.Hero
        && StationaryTownOf(hero) == appointment.Region;

    private bool PractisedSince(PracticeAppointment appointment)
    {
        IReadOnlyList<LifeNote> notes = World.LifeNotes;
        for (int i = notes.Count - 1; i >= 0 && notes[i].Tick >= appointment.Until; i--)
        {
            LifeNote note = notes[i];
            if (note.Person == appointment.Hero && note.Kind == LifeNoteKind.Activity && note.Def == appointment.Lesson)
            {
                return true;
            }
        }
        return false;
    }

    internal Action<DojoCourse, int, Func<bool>, Action?>? TrainingDepartureRequested { get; set; }

    /// <summary>Requests a player-directed departure, with the view's follow-up deferred until departure is accepted.</summary>
    internal void RequestTravel(int region, bool cliffPath = false, Action? afterSubmit = null,
        ReliefEscortDeparture? reliefEscort = null, BanditHuntOffer? banditHunt = null, FoxRoadOffer? foxRoad = null,
        GateTraveller? fellow = null, bool marketGuide = false, int markedCrossing = -1)
    {
        if (Hero is not { } hero || !CanDepart())
            return;

        int origin = hero.Region;
        int previousDestination = hero.TravelTo;
        DojoCourse? course = previousDestination < 0 && region != origin && World.CourseOf(hero.Id) is { } active
            && active.Region == World.LocationOf(hero) ? active : null;
        if (course is not null && TrainingDepartureRequested is { } confirm)
            confirm(course, region, SubmitDeparture, afterSubmit);
        else if (SubmitDeparture())
            afterSubmit?.Invoke();

        bool CanDepart() => AwaitingBattle is null && AutoResolvingBattle is null
            && World.TravelObstacle(hero, region) is null
            && (!cliffPath || World.QuoteRoadDeparture(hero, region, cliffPath: true) is not null)
            && (reliefEscort is not { } escort || World.QuoteReliefEscortDeparture(hero, escort.Wagon) == escort)
            && (fellow is not { } partner || (HeroMode && !cliffPath && reliefEscort == null && banditHunt == null
                && foxRoad == null && partner.To == region && World.GateTravellerFor(hero) == partner
                && World.GateTravellerReady(partner)))
            && (foxRoad is not { } fox || (HeroMode && !cliffPath && reliefEscort == null && banditHunt == null
                && World.QuoteFoxRoad(hero, region) == fox))
            && (banditHunt is not { } hunt || World.QuoteBanditHunt(hero, hunt.Way) == hunt);

        bool SubmitDeparture()
        {
            if (Hero != hero || hero.Region != origin || hero.TravelTo != previousDestination || !CanDepart()
                || (course is not null && World.CourseOf(hero.Id) != course))
            {
                return false;
            }

            if (foxRoad != null || fellow != null)
            {
                _simulation.Submit(new TravelCommand
                {
                    Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                    Region = region, AbandonTraining = course is not null, FoxRoad = foxRoad, Fellow = fellow,
                });
            }
            else Travel(region, cliffPath, abandonTraining: course is not null, reliefEscort: reliefEscort,
                banditHunt: banditHunt, marketGuide: marketGuide, markedCrossing: markedCrossing);
            return true;
        }
    }

    internal void WaitForTraining()
    {
        if (Hero is not { IsAlive: true, TravelTo: < 0 } hero || World.CourseOf(hero.Id) is not { } course ||
            World.LocationOf(hero) != course.Region)
        {
            return;
        }

        StopTideWait();
        StopSeasonalRoadWait();
        StopBanditDusk();
        StopRoadWakeWait();
        StopPracticeWait();
        _trainingWait = course;
        Time.Resume();
    }

    internal void StopTrainingWait()
    {
        if (_trainingWait is not null)
        {
            _trainingWait = null;
            Time.Pause();
        }
    }

    private void CheckTrainingWait()
    {
        if (_trainingWait is { } course &&
            (Hero is not { IsAlive: true, TravelTo: < 0 } hero || hero.Id != course.Hero ||
                World.LocationOf(hero) != course.Region || World.CourseOf(hero.Id) != course))
        {
            StopTrainingWait();
        }
    }
}
