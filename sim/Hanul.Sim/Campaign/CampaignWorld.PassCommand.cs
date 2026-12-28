using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public enum PassOrder { Deciding, Pursue, Hold }
public enum PassReason { None, Advantage, Grudge, Fatigue, Outnumbered, Grain, Caution, Remembered }
public enum PassFinish { None, Clash, Arrived, Recalled, Lost, Secured }

/// <summary>The victor knows the first road the column took, not its subsequent orders.
/// Record the first force met on that road, even if the hero is elsewhere.</summary>
public readonly record struct PassCommand(int Battle, int Winner, int General, int Loser, int Commander,
    int Region, int Refuge, int Started, int Until, int Returning, PassOrder Order = PassOrder.Deciding,
    PassReason Reason = PassReason.None, int Grain = 0, PassFinish Finish = PassFinish.None, int Opponent = -1,
    int Opposed = 0, int Clash = -1, int Remaining = -1, bool AtGate = false, int Exile = -1, int Shelter = -1)
{
    public bool Active => Finish == PassFinish.None || (Finish == PassFinish.Clash && AtGate);
    public int Target => Order == PassOrder.Pursue ? Refuge : Region;
}

public sealed record PassDecisionCommand : SimCommand
{
    public required int ArmyId { get; init; }
    public required int Battle { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint PassCommandTag = 0x31535350; // PSS1
    private const int PassMemoryTicks = 7 * TicksPerDay;
    private readonly List<PassCommand> _passCommands = new();

    public PassCommand? PassCommandFor(int winnerArmy)
    {
        foreach (var p in _passCommands)
            if (p.Winner == winnerArmy && p.Active)
                return p;
        return null;
    }

    public PassCommand? PassCommandAgainst(int heroId)
    {
        for (int i = _passCommands.Count - 1; i >= 0; --i)
            if (_passCommands[i] is { Active: true } p && p.Commander == heroId)
                return p;
        return null;
    }

    public PassCommand? LastPassCommand(int heroId)
    {
        for (int i = _passCommands.Count - 1; i >= 0; --i)
            if (_passCommands[i] is { } p && p.Commander == heroId && Tick - p.Started < PassMemoryTicks)
                return p;
        return null;
    }

    private bool CanLeadAtPass(Army army) =>
        army is { IsAlive: true, Faction: >= 0, AtSea: false, Militia: false, Outlaw: false, Free: false }
        && army.Strength >= MinCaptureStrength && army.Food >= Fix64.FromInt(2)
        && CharacterById(army.General) is { IsAlive: true, HeldBy: < 0 } general && !IsHero(general.Id)
        && !IsJailed(general) && !IsDazed(army) && MissionOf(general.Id) is null
        && (army.Delegated || RulerOf(army.Faction) is not { } ruler || !IsHero(ruler.Id));

    private void OfferPassCommand(PendingBattle battle, Army winner, Army beaten, int refuge)
    {
        if (refuge < 0 || refuge == battle.Region || IsSea(refuge) || !IsLinked(battle.Region, refuge)
            || !IsHero(beaten.General) || !beaten.IsAlive || !CanLeadAtPass(winner) || !Hostile(winner, beaten)
            || !OnPassRoad(winner, battle.Region, refuge) || !HasTown(battle.Region)
            || PassCommandFor(winner.Id) is not null)
            return;

        // Only a court AI can issue the decision. Its window closes shortly after the field kitchen.
        _passCommands.Add(new PassCommand(battle.Id, winner.Id, winner.General, beaten.Id, beaten.General,
            battle.Region, refuge, Tick, Tick + TicksPerHour + 2, beaten.Strength));
    }

    private static bool OnPassRoad(Army army, int region, int refuge) =>
        army.Node >= 0 ? army.Node == region :
        (army.EdgeFrom == region && army.EdgeTo == refuge || army.EdgeTo == region && army.EdgeFrom == refuge);

    private void WitnessPassMeal(FieldKitchenOffer meal)
    {
        for (int i = _passCommands.Count - 1; i >= 0; i--)
        {
            var p = _passCommands[i];
            if (p.Active && p.Order == PassOrder.Deciding && p.Battle == meal.Battle && p.Region == meal.Region
                && p.Loser == meal.Army && p.Commander == meal.Commander
                && ArmyById(p.Winner) is { } victor && OnPassRoad(victor, p.Region, p.Refuge))
            {
                _passCommands[i] = p with { Grain = meal.Portions };
                return;
            }
        }
    }

    private (PassOrder Order, PassReason Reason) ChoosePassOrder(PassCommand p, Army army)
    {
        var general = CharacterById(p.General)!;
        var nature = PersonalityOf(general);
        int resentment = nature.Vengefulness - general.RelationWith(p.Commander);
        int bold = nature.Boldness + resentment / 3 - nature.Rationality / 4;
        if (army.Fatigue >= Fix64.FromInt(40) || army.Morale < Fix64.FromInt(35) || army.Food < Fix64.FromInt(3))
            return (PassOrder.Hold, PassReason.Fatigue);
        if (army.Strength * 5L < p.Returning * 4L)
            return (PassOrder.Hold, PassReason.Outnumbered);

        // A previous failed chase matters only to the same general, facing the same commander.
        foreach (var old in _passCommands)
            if (old.General == p.General && old.Commander == p.Commander && old.Order == PassOrder.Pursue
                && old.Finish == PassFinish.Lost && Tick - old.Started < PassMemoryTicks && bold < 50)
                return (PassOrder.Hold, PassReason.Remembered);

        if (resentment >= 80 && nature.Boldness > 0)
            return (PassOrder.Pursue, PassReason.Grudge);
        if (p.Grain > 0 && nature.Honor + nature.Compassion / 2 > resentment)
            return (PassOrder.Hold, PassReason.Grain);
        long edge = 100L * (army.Strength - p.Returning) / Math.Max(1, p.Returning);
        return edge + bold >= 15
            ? (PassOrder.Pursue, PassReason.Advantage) : (PassOrder.Hold, PassReason.Caution);
    }

    private void DecideAtPass(PassDecisionCommand command)
    {
        if (command.PlayerId < 0 || PassCommandFor(command.ArmyId) is not { Order: PassOrder.Deciding } p
            || command.Battle != p.Battle || Tick >= p.Until || FieldKitchenFor(p.Commander) is not null
            || CommandedArmy(p.Winner, command.PlayerId) is not { } army || army.Faction != command.PlayerId
            || !CanLeadAtPass(army) || army.General != p.General || !OnPassRoad(army, p.Region, p.Refuge)
            || ArmyById(p.Loser) is not { IsAlive: true } other || !Hostile(army, other))
            return;

        var (order, reason) = ChoosePassOrder(p, army);
        int target = order == PassOrder.Hold ? p.Region : p.Refuge;
        int origin = army.Node < 0 ? army.EdgeTo : army.Node;
        // Do not install a permanent tracking order. The player can double back or change course.
        army.Pursuing = -1;
        army.Raiding = false;
        _armyWithdrawals.Remove(army.Id);
        SetPath(army, origin == target ? [] : [target]);
        _passCommands[_passCommands.IndexOf(p)] = p with { Order = order, Reason = reason, Until = Tick + TicksPerDay };
    }

    private void RecallPassCommand(int armyId)
    {
        for (int i = _passCommands.Count - 1; i >= 0; i--)
            if (_passCommands[i] is { Active: true } p && p.Winner == armyId)
            {
                if (p.Order == PassOrder.Deciding)
                    _passCommands.RemoveAt(i);
                else
                    _passCommands[i] = p with { Finish = PassFinish.Recalled };
            }
    }

    private void ResolvePassClash(PendingBattle battle, Army? loser)
    {
        for (int i = 0; i < _passCommands.Count; i++)
        {
            var p = _passCommands[i];
            if (p.Clash != battle.Id && !(p.Active && p.AtGate &&
                ((battle.ArmyA == p.Winner && battle.ArmyB == p.Opponent)
                || (battle.ArmyB == p.Winner && battle.ArmyA == p.Opponent))))
                continue;
            var army = ArmyById(p.Winner)!;
            bool lost = loser == army || !army.IsAlive;
            _passCommands[i] = p with { Remaining = army.Strength, Finish = lost ? PassFinish.Lost : p.Finish };
        }
    }

    private void StepPassCommands()
    {
        for (int i = _passCommands.Count - 1; i >= 0; --i)
        {
            var p = _passCommands[i];
            if (Tick + 1 - p.Started >= PassMemoryTicks)
            {
                _passCommands.RemoveAt(i);
                continue;
            }
            if (!p.Active)
                continue;
            var army = ArmyById(p.Winner);
            if (army is null || army.General != p.General || !CanLeadAtPass(army) || Tick + 1 >= p.Until)
            {
                RecallPassCommand(p.Winner);
                continue;
            }
            if (p.Order == PassOrder.Deciding)
            {
                if (army.State == ArmyState.InBattle || !OnPassRoad(army, p.Region, p.Refuge)
                    || ArmyById(p.Loser) is not { IsAlive: true } beaten || !Hostile(army, beaten))
                    _passCommands.RemoveAt(i);
                continue;
            }
            // A closed road, a truce or a different fight ends this assignment. A second
            // engagement against the same gate militia continues the first report.
            if ((army.State == ArmyState.Idle && army.Node != p.Target)
                || ArmyById(p.Loser) is not { } column || !Hostile(army, column))
            {
                RecallPassCommand(p.Winner);
                continue;
            }
            if (army.State == ArmyState.InBattle)
            {
                foreach (var b in _battles)
                {
                    if (b.ArmyA != army.Id && b.ArmyB != army.Id)
                        continue;
                    var rival = ArmyById(b.ArmyA == army.Id ? b.ArmyB : b.ArmyA)!;
                    if (p.Clash >= 0)
                    {
                        if (rival.Id != p.Opponent)
                            RecallPassCommand(p.Winner);
                        break;
                    }
                    _passCommands[i] = p with { Finish = PassFinish.Clash, Clash = b.Id, Opponent = rival.Id,
                        Opposed = rival.Strength, AtGate = p.Order == PassOrder.Hold && army.Node == p.Region && rival.Militia };
                    break;
                }
            }
            else if (army.Node == p.Target && army.State == ArmyState.Idle)
            {
                if (p.Order == PassOrder.Pursue)
                    _passCommands[i] = p with { Finish = PassFinish.Arrived };
                else if (_regions[p.Region].Owner == army.Faction)
                    _passCommands[i] = p with { Finish = PassFinish.Secured };
            }
        }
    }
}
