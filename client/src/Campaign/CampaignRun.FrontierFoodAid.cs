using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void DonateFrontierFood(FrontierFoodAidQuote offer)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DonateFrontierFoodCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer });
        }
    }
}
