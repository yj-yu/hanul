using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private DojoCourse? _trainingWait;

    internal bool WaitingForTraining => _trainingWait is not null;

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
