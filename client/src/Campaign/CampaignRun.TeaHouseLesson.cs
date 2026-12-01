using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void TakeTeaHouseLesson(TeaHouseLessonQuote quote)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TeaHouseLessonCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = quote });
        }
    }
}
