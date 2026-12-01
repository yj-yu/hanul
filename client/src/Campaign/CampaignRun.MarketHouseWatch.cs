using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void RecordMarketHouse(int region, int house)
    {
        if (HeroMode)
        {
            _simulation.Submit(new RecordMarketHouseCommand
            {
                Tick = World.Tick,
                PlayerId = HeroPlayer,
                Sequence = _sequence++,
                Region = region,
                House = house,
            });
        }
    }
}
