using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The town-life commands of a campaign run: activities, encounter answers, interactions, games of chance and ventures.</summary>
public sealed partial class CampaignRun
{
    private int HeroPlayer => CampaignWorld.HeroPlayerId(HeroId);

    public void ShareMarketShift(MarketShiftQuote offer) => DoActivity(CampaignWorld.MarketShiftActivity, offer);

    public void DoActivity(ContentId activity) => DoActivity(activity, null);

    private void DoActivity(ContentId activity, MarketShiftQuote? offer)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DoActivityCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Activity = activity, MarketShift = offer });
        }
    }

    public void AnswerEncounter(int option)
    {
        if (HeroMode)
        {
            _simulation.Submit(new AnswerEncounterCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Option = option });
        }
    }

    /// <summary>The hero searches a hidden spot of the town they stand in.</summary>
    public void SearchTownSpot(int region, int x, int y)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SearchTownSpotCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Region = region, X = x, Y = y });
        }
    }

    public void Interact(int target, ContentId interaction)
    {
        if (HeroMode)
        {
            _simulation.Submit(new InteractCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Target = target, Interaction = interaction });
        }
    }

    public void Gamble(GambleGame game, int stake, int pick, bool cheat)
    {
        if (HeroMode)
        {
            _simulation.Submit(new GambleCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Game = game, Stake = stake, Pick = pick, Cheat = cheat });
        }
    }

    public void FoundVenture(ContentId venture)
    {
        if (HeroMode)
        {
            _simulation.Submit(new FoundVentureCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Venture = venture });
        }
    }

    public void RaiseVenture(int ventureId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new RaiseVentureCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, VentureId = ventureId });
        }
    }

    public void SellVenture(int ventureId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SellVentureCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, VentureId = ventureId });
        }
    }

    public void WelcomeInnGuest(int venture, int guest)
    {
        if (HeroMode)
        {
            _simulation.Submit(new WelcomeInnGuestCommand
            {
                Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, VentureId = venture, Guest = guest,
            });
        }
    }

    public void TakeCalling(ContentId calling)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TakeCallingCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Calling = calling });
        }
    }

    public void SitCallingExam()
    {
        if (HeroMode)
        {
            _simulation.Submit(new CallingExamCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++ });
        }
    }

    public void LeaveCalling()
    {
        if (HeroMode)
        {
            _simulation.Submit(new LeaveCallingCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++ });
        }
    }
}
