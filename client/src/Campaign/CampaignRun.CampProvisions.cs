using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void RequestCampProvisions(CampProvisionQuote quote)
    {
        if (!HeroMode)
        {
            return;
        }

        _simulation.Submit(new RequestCampProvisionsCommand
        {
            Tick = World.Tick,
            PlayerId = CampaignWorld.HeroPlayerId(HeroId),
            Sequence = _sequence++,
            Quote = quote,
        });
    }
}
