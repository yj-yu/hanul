using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

internal sealed record SettleNpcSpoilsCommand : SimCommand
{
    public required int ArmyId { get; init; }
}

public sealed partial class CampaignWorld
{
    internal bool CanSettleNpcSpoils(Army army) => PlanNpcSpoils(army) is not null;

    private (Character Commander, SpoilsRationOffer? Rations, SpoilsShareQuote? Share)? PlanNpcSpoils(Army army)
    {
        if (_spoils.Count == 0 || !army.IsAlive || army.Militia || army.Outlaw
            || army is not { Node: >= 0, State: ArmyState.Idle, Pursuing: < 0, GraceTicks: 0 } || IsSea(army.Node)
            || CharacterById(army.General) is not { IsAlive: true, HeldBy: < 0 } commander
            || commander.Post is CharacterPost.Child or CharacterPost.Prisoner || IsHero(commander.Id)
            || SpoilsOf(army.Id) is null || HostileArmyAt(army.Node, army))
        {
            return null;
        }

        if (army.Food < Fix64.One)
        {
            // Keep the silver for a market that can help when this camp cannot feed the army.
            return SpoilsRationsFor(commander, army) is { } offer ? (commander, offer, null) : null;
        }

        AiPersonality nature = PersonalityOf(commander);
        int moraleWeight = 3 + (MaxMorale - army.Morale.FloorToInt()) / 8;
        int fatigueWeight = 2 + army.Fatigue.FloorToInt() / 8;
        int purseWeight = 1 + Math.Max(0, nature.Greed) / 8;
        int troopsWeight = Math.Max(0, nature.Compassion + nature.Honor) / 20;
        int bestScore = int.MinValue;
        SpoilsShareQuote? best = null;
        foreach (int custom in RevelsFor(army))
        {
            SpoilsShareQuote quote = SpoilsShareFor(army, custom);
            int score = (quote.MoraleAfter - quote.MoraleBefore).FloorToInt() * moraleWeight
                + (quote.FatigueBefore - quote.FatigueAfter).FloorToInt() * fatigueWeight
                + (quote.Kept * purseWeight + quote.SoldiersShare * troopsWeight) / 4;
            if (score > bestScore)
            {
                best = quote;
                bestScore = score;
            }
        }

        return best is { } share ? (commander, null, share) : null;
    }

    private void SettleNpcSpoils(SettleNpcSpoilsCommand command)
    {
        if (CommandedArmy(command.ArmyId, command.PlayerId) is not { } army || PlanNpcSpoils(army) is not { } plan)
            return;

        if (plan.Rations is { } rations)
            ApplySpoilsRations(plan.Commander, army, rations);
        else if (plan.Share is { } share)
            ApplySpoilsShare(plan.Commander, share);
    }
}
