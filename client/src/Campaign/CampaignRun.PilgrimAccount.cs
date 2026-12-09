using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal PilgrimAccountOffer? PilgrimAccountHere(int witness = -1) =>
        Hero is { } hero && InFields?.Invoke() != true && AwaitingBattle is null && AutoResolvingBattle is null
            ? World.PilgrimAccountOf(hero, witness)
            : null;

    internal bool TryHearPilgrimAccount(PilgrimAccountOffer offer)
    {
        if (PilgrimAccountHere(offer.Witness) != offer)
            return false;

        _simulation.Submit(new HearPilgrimAccountCommand
        {
            Tick = World.Tick,
            PlayerId = HeroPlayer,
            Sequence = _sequence++,
            Offer = offer,
        });
        if (!Time.Running)
            StepOnce();
        return true;
    }
}
