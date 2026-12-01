using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void HearPilgrimAccount(PilgrimAccountOffer offer)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HearPilgrimAccountCommand
            {
                Tick = World.Tick,
                PlayerId = HeroPlayer,
                Sequence = _sequence++,
                Offer = offer,
            });
        }
    }
}
