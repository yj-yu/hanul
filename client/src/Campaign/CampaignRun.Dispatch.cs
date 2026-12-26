using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal FirstLetterOffer? LetterFrom(int region) =>
        !Autoplay && !RulesCourt && AwaitingBattle == null && Hero is { } hero && World.LocationOf(hero) == region
            ? World.FirstLetter(hero, AwaitingInitialClaim) : null;

    internal Mission? LetterForOffice(int region) =>
        Hero is { } hero && World.LocationOf(hero) == region ? World.LetterToHandIn(hero) : null;

    // Submit in the same order as a regular mission, including the first claim
    // on a paused game. Do not move the hero until the world confirms acceptance.
    internal bool AcceptDispatch(FirstLetterOffer offer)
    {
        if (LetterFrom(offer.From) != offer) return false;
        _simulation.Submit(new AcceptLetterCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Offer = offer,
        });
        StepOnce();
        return World.MissionOf(HeroId) is { Kind: MissionKind.Courier } letter
            && letter.Region == offer.To && letter.Faction == offer.Faction;
    }

    internal bool DeliverDispatch(Mission letter)
    {
        if (AwaitingBattle != null || LetterForOffice(letter.Region) != letter) return false;
        _simulation.Submit(new HandInLetterCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, MissionId = letter.Id,
        });
        StepOnce();
        return letter.State == MissionState.Done;
    }
}
