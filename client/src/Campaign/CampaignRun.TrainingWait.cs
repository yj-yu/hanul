using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private DojoCourse? _trainingWait;
    private (int Hero, int Region, int Until, ActivityDef Lesson)? _practiceWait;

    internal bool WaitingForTraining => _trainingWait is not null;
    internal ActivityDef? WaitingForPractice => _practiceWait?.Lesson;

    internal bool CanWaitForPractice(ActivityDef lesson) =>
        Hero is { IsAlive: true, TravelTo: < 0 } hero && AwaitingBattle is null && AutoResolvingBattle is null
        && World.ActivityObstacle(hero, lesson) == "busy"
        && World.ActivityOffered(hero, lesson)
        && World.RequireObstacle(hero, lesson.Requires, lesson.Cost) is null;

    internal bool WaitForPractice(ActivityDef lesson)
    {
        if (_practiceWait is not null || !CanWaitForPractice(lesson) || Hero is not { } hero
            || World.LifeOf(hero.Id) is not { } life)
        {
            return false;
        }

        StopTideWait();
        StopBanditDusk();
        StopRoadWakeWait();
        StopTrainingWait();
        _practiceWait = (hero.Id, World.LocationOf(hero), life.BusyUntil, lesson);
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
        if (_practiceWait is { } wait &&
            (World.Tick >= wait.Until || Hero is not { IsAlive: true, TravelTo: < 0 } hero || hero.Id != wait.Hero
                || World.LocationOf(hero) != wait.Region || World.LifeOf(hero.Id)?.BusyUntil != wait.Until
                || World.ActivityObstacle(hero, wait.Lesson) != "busy"))
        {
            StopPracticeWait();
        }
    }

    internal Action<DojoCourse, int, Func<bool>, Action?>? TrainingDepartureRequested { get; set; }

    /// <summary>Requests a player-directed departure, with the view's follow-up deferred until departure is accepted.</summary>
    internal void RequestTravel(int region, bool cliffPath = false, Action? afterSubmit = null)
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
            && (!cliffPath || World.QuoteRoadDeparture(hero, region, cliffPath: true) is not null);

        bool SubmitDeparture()
        {
            if (Hero != hero || hero.Region != origin || hero.TravelTo != previousDestination || !CanDepart()
                || (course is not null && World.CourseOf(hero.Id) != course))
            {
                return false;
            }

            Travel(region, cliffPath, abandonTraining: course is not null);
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
