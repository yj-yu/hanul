using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Hero, int Way, int OpensAt)? _banditDusk;

    internal int? BanditDuskDue(int way) => _banditDusk is { } wait && wait.Way == way ? wait.OpensAt : null;

    internal void WaitForBanditDusk(int way)
    {
        if (Hero is not { } hero || World.ForecastBanditDusk(hero, way) is not { } window)
        {
            return;
        }
        StopPracticeWait();
        StopSeasonalRoadWait();
        _banditDusk = (hero.Id, way, window.OpensAt);
        Time.Resume();
    }

    internal void StopBanditDusk(bool pause = true)
    {
        if (_banditDusk is not null)
        {
            _banditDusk = null;
            if (pause)
            {
                Time.Pause();
            }
        }
    }

    private void CheckBanditDusk()
    {
        if (_banditDusk is { } wait && (World.Tick >= wait.OpensAt || Hero is not { IsAlive: true } hero
            || hero.Id != wait.Hero || World.BanditObstacle(hero, wait.Way, BanditAnswer.Sneak) is not null))
        {
            StopBanditDusk();
        }
    }
}
