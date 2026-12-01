using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void StoreManorFish(ManorFishStorage offer)
    {
        if (HeroMode)
        {
            _simulation.Submit(new StoreManorFishCommand
            {
                Tick = World.Tick,
                PlayerId = HeroPlayer,
                Sequence = _sequence++,
                Offer = offer,
            });
        }
    }
}
