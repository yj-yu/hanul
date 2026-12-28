using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (FishSupper Meal, int Level)? _fishFire;

    internal bool AtFishFire => _fishFire.HasValue;

    internal void WatchFishFire(FishSupper meal)
    {
        if (AtFishFire || !HeroMode || Sleeping || meal.Served || World.FishSupperAt(meal.Region) != meal
            || !CanWaitAtSettlement(meal.Region) || !CanActAtTea || _campWait != null) return;
        _fishFire = (meal, Time.Level);
        Time.SetLevel(2);
    }

    internal void StopFishFire()
    {
        if (_fishFire is not { } fire) return;
        _fishFire = null;
        if (Time.Level != 2) return;
        if (fire.Level != 2) Time.SetLevel(fire.Level);
        Time.Pause();
    }

    private void CheckFishFire()
    {
        if (_fishFire is { } fire && (Time.Level != 2 || Sleeping || World.Tick >= fire.Meal.ServeTick
            || World.FishSupperAt(fire.Meal.Region) != fire.Meal || !CanWaitAtSettlement(fire.Meal.Region)))
            StopFishFire();
    }
}
