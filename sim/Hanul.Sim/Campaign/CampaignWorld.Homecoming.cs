using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct HomecomingOffer(ContentId Unit, int Count);

/// <summary>Exchange soldiers with the town's actual levy while the commander is still in residence.</summary>
public sealed record HomecomingCommand : SimCommand
{
    public required int ArmyId { get; init; }
    public required int Region { get; init; }
    public required int ExpectedStrength { get; init; }
    public required int ExpectedRecruits { get; init; }
    public required bool GuardTown { get; init; }
    public required ContentId Unit { get; init; }
}

public sealed partial class CampaignWorld
{
    public HomecomingOffer? QuoteHomecoming(int armyId, int region, int playerId, bool guardTown)
    {
        // Midnight upkeep would immediately redraw from these same recruits.
        if ((Tick + 1) % TicksPerDay == 0) return null;

        int general = HeroOf(playerId);
        if (!IsHero(general) || CharacterById(general) is not { IsAlive: true } hero || hero.Army != armyId
            || CommandedArmy(armyId, playerId) is not { AtSea: false, Outlaw: false, Delegated: false, Raiding: false } army
            || army.Faction != hero.Faction || army.Node != region || !CanPrioritizeReinforcements(army))
            return null;

        int recruits = _regions[region].Recruits;
        // An empty town cannot supply soldiers, but the returning army can
        // rebuild its watch. Once full, the same levy cannot be drawn again.
        if (recruits < 0 || (!guardTown && recruits == 0) || recruits == MilitiaMinimum) return null;
        int shortfall = MilitiaMinimum - recruits;
        if (guardTown && (shortfall <= 0 || army.Strength - shortfall < MinCaptureStrength)) return null;

        // Once the town can raise a militia, only its surplus is available.
        // Ties follow roster order. Merged armies can have several blocks of the same type.
        int available = recruits < MilitiaMinimum ? recruits : recruits - MilitiaMinimum;
        ContentId? priority = ReinforcementPriorityOf(armyId);
        HomecomingOffer? best = null;
        int largest = 0;
        foreach (var unit in army.Squads.Where(s => !s.Mercenary && !IsWonder(s.Unit)).GroupBy(s => s.Unit))
        {
            if (guardTown)
            {
                int count = unit.Sum(s => s.Count);
                if (count > largest && count - unit.Count() >= shortfall)
                {
                    largest = count;
                    best = new HomecomingOffer(unit.Key, shortfall);
                }
            }
            else
            {
                int vacancies = unit.Sum(s => s.Full - s.Count);
                if (vacancies <= 0) continue;
                var offer = new HomecomingOffer(unit.Key, Math.Min(vacancies, available));
                if (priority == unit.Key) return offer;
                if (vacancies > largest)
                {
                    largest = vacancies;
                    best = offer;
                }
            }
        }
        return best;
    }

    private void MusterHomecoming(HomecomingCommand command)
    {
        if (QuoteHomecoming(command.ArmyId, command.Region, command.PlayerId, command.GuardTown) is not { } offer
            || command.Unit != offer.Unit || ArmyById(command.ArmyId) is not { } army
            || army.Strength != command.ExpectedStrength || _regions[command.Region].Recruits != command.ExpectedRecruits)
            return;

        int left = offer.Count;
        for (int i = 0; i < army.Squads.Count && left > 0; i++)
        {
            ArmySquad squad = army.Squads[i];
            if (squad.Unit != offer.Unit || squad.Mercenary) continue;
            int amount = Math.Min(left, command.GuardTown ? squad.Count - 1 : squad.Full - squad.Count);
            if (amount <= 0) continue;
            army.Squads[i] = command.GuardTown
                ? squad.Shrunk(squad.Count - amount)
                : squad with { Count = squad.Count + amount };
            _regions[command.Region].Recruits += command.GuardTown ? amount : -amount;
            left -= amount;
        }

        // If the levy filled the requested unit, its priority was fulfilled, not cancelled.
        if (!command.GuardTown && _reinforcementPriorities.TryGetValue(army.Id, out var priority)
            && priority.Unit == offer.Unit && !HasRefillableType(army, offer.Unit))
            FinishReinforcementPriority(army.Id, priority, offer.Count);
    }
}
