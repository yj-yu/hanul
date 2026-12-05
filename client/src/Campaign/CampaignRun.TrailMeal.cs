using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void CookTrailMeal(int way, int ingredient, int shareWith = -1)
    {
        if (HeroMode)
        {
            _simulation.Submit(new CookTrailMealCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                Way = way, Commodity = ingredient, ShareWith = shareWith,
            });
            if (!Time.Running)
            {
                StepOnce(wait: false);
            }
        }
    }
}
