using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A place at the table is free. Only the explicit, priced dinner
    // submits a command, and the world checks the offer again on that tick.
    internal string? ShareDinner(TableMeal offer)
    {
        if (HeroId != offer.Hero || AwaitingBattle != null || FightingElsewhere
            || AutoResolvingBattle != null || World.PendingBattles.Count != 0
            || _simulation.Commands.Snapshot().Any(c => c is DineCommand && c.PlayerId == HeroPlayer))
            return "busy";
        if (World.TableMealObstacle(offer) is { } reason) return reason;

        ResumeInitialClaim();
        _simulation.Submit(new DineCommand
        {
            PlayerId = HeroPlayer, Sequence = _sequence++, Tick = World.Tick, Table = offer,
        });
        return StepOnce(wait: false) && World.SharedTable(offer)
            ? null : "busy";
    }
}
