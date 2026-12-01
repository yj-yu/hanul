using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>Give one regular unit type first use of the army's next normal reinforcement, or cancel the choice.</summary>
public sealed record ArmyReinforcementPriorityCommand : SimCommand
{
    public required int ArmyId { get; init; }
    public required int Region { get; init; }
    public ContentId? Unit { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int ReinforcementPriorityTag = 0x50524652; // RFRP

    private readonly record struct ReinforcementPriority(int Player, int Region, int Faction, ContentId Unit);

    private readonly SortedDictionary<int, ReinforcementPriority> _reinforcementPriorities = new();
    private readonly List<int> _invalidReinforcementPriorities = new();

    public ContentId? ReinforcementPriorityOf(int armyId) =>
        _reinforcementPriorities.TryGetValue(armyId, out var priority) ? priority.Unit : null;

    public bool CanPrioritizeReinforcements(int armyId, int playerId) =>
        CommandedArmy(armyId, playerId) is { } army && CanPrioritizeReinforcements(army);

    public IReadOnlyList<ArmySquad> ReinforcementCandidates(Army army) =>
        army.Squads.Where(CanRefill).ToArray();

    private bool CanPrioritizeReinforcements(Army army) =>
        army is { State: ArmyState.Idle, Militia: false, Battles: > 0 } && AtHome(army);

    private bool CanRefill(ArmySquad squad) =>
        squad.Count < squad.Full && !squad.Mercenary && !IsWonder(squad.Unit);

    private bool HasRefillableType(Army army, ContentId unit)
    {
        foreach (ArmySquad squad in army.Squads)
        {
            if (squad.Unit == unit && CanRefill(squad))
            {
                return true;
            }
        }

        return false;
    }

    private void SetReinforcementPriority(ArmyReinforcementPriorityCommand command)
    {
        Army? army = CommandedArmy(command.ArmyId, command.PlayerId);
        if (army is null || army.Node != command.Region || !CanPrioritizeReinforcements(army))
        {
            return;
        }

        if (command.Unit is not { } unit)
        {
            if (_reinforcementPriorities.TryGetValue(army.Id, out var selected))
            {
                FinishReinforcementPriority(army.Id, selected, 0);
            }
        }
        else if (HasRefillableType(army, unit))
        {
            _reinforcementPriorities[army.Id] = new ReinforcementPriority(command.PlayerId, army.Node, army.Faction, unit);
        }
    }

    private bool PriorityStillApplies(Army? army, int id, ReinforcementPriority priority) =>
        army is not null && army.Node == priority.Region && army.Faction == priority.Faction
        && CanPrioritizeReinforcements(army) && CommandedArmy(id, priority.Player) is not null
        && HasRefillableType(army, priority.Unit);

    private void RevalidateReinforcementPriorities()
    {
        if (_reinforcementPriorities.Count == 0)
        {
            return;
        }

        foreach (var (id, priority) in _reinforcementPriorities)
        {
            if (!PriorityStillApplies(ArmyById(id), id, priority))
            {
                _invalidReinforcementPriorities.Add(id);
            }
        }

        foreach (int id in _invalidReinforcementPriorities)
        {
            FinishReinforcementPriority(id, _reinforcementPriorities[id], 0);
        }

        _invalidReinforcementPriorities.Clear();
    }

    private void ReinforcePriorityFirst(Army army, RegionState region)
    {
        if (!_reinforcementPriorities.TryGetValue(army.Id, out var priority))
        {
            return;
        }

        if (!PriorityStillApplies(army, army.Id, priority))
        {
            FinishReinforcementPriority(army.Id, priority, 0);
            return;
        }

        int assigned = 0;
        for (int s = 0; s < army.Squads.Count && region.Recruits > 0; s++)
        {
            if (army.Squads[s].Unit == priority.Unit)
            {
                assigned += FillRegularSquad(army, s, region);
            }
        }

        if (assigned > 0)
        {
            FinishReinforcementPriority(army.Id, priority, assigned);
        }
    }

    private void FinishReinforcementPriority(int army, ReinforcementPriority priority, int assigned)
    {
        _reinforcementPriorities.Remove(army);
        var outcome = assigned > 0 ? CampaignEventKind.ReinforcementPriorityApplied : CampaignEventKind.ReinforcementPriorityCancelled;
        _events.Add(new CampaignEvent(Tick, outcome, priority.Region, army, -1, priority.Faction, Amount: assigned));
    }

    private void WriteReinforcementPriorityHash(StateHasher hasher)
    {
        if (_reinforcementPriorities.Count == 0)
        {
            return;
        }

        hasher.Add(ReinforcementPriorityTag);
        hasher.Add(_reinforcementPriorities.Count);
        foreach (var (army, priority) in _reinforcementPriorities)
        {
            hasher.Add(army);
            hasher.Add(priority.Player);
            hasher.Add(priority.Region);
            hasher.Add(priority.Faction);
            hasher.Add(priority.Unit.Value);
        }
    }

    private void SaveReinforcementPriorities(SimWriter writer)
    {
        if (_reinforcementPriorities.Count == 0)
        {
            return;
        }

        writer.WriteInt32(ReinforcementPriorityTag);
        writer.WriteInt32(_reinforcementPriorities.Count);
        foreach (var (army, priority) in _reinforcementPriorities)
        {
            writer.WriteInt32(army);
            writer.WriteInt32(priority.Player);
            writer.WriteInt32(priority.Region);
            writer.WriteInt32(priority.Faction);
            writer.WriteString(priority.Unit.Value);
        }
    }

    private void LoadReinforcementPriorities(SimReader reader)
    {
        _reinforcementPriorities.Clear();
        if (!reader.TryReadTag(ReinforcementPriorityTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count <= 0 || count > _armies.Count)
        {
            throw new InvalidDataException("Invalid reinforcement priority count.");
        }

        for (int i = 0; i < count; i++)
        {
            int army = reader.ReadInt32();
            var priority = new ReinforcementPriority(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                ContentId.Parse(reader.ReadString()));
            if ((uint)priority.Region >= _regions.Length || !ValidFaction(priority.Faction)
                || !Content.TryGetUnit(priority.Unit, out _) || !PriorityStillApplies(ArmyById(army), army, priority)
                || !_reinforcementPriorities.TryAdd(army, priority))
            {
                throw new InvalidDataException("Invalid reinforcement priority.");
            }
        }
    }
}