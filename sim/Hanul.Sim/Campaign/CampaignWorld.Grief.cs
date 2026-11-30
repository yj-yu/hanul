using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Grief: when someone dies, the living who were bound to them remember it. Spouses, close kin, sworn kin and
/// friends mourn; a nemesis or rival outlives a foe. The memory drifts their temperament, may draw a remark, and
/// colours what they say for weeks after. No randomness is drawn here.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>A friend is someone whose regard for the dead had reached this much.</summary>
    public const int MournFriendRelation = 50;

    /// <summary>A rival is someone whose regard for the dead had sunk this low.</summary>
    public const int RivalRelation = -40;

    /// <summary>Has everyone bound to <paramref name="late"/> remember the death, in id order.</summary>
    private void Mourn(Character late, int where)
    {
        for (int i = 0; i < _people.Count && i < _souls.Count; i++)
        {
            Character living = _people[i];
            if (living.Id == late.Id || !living.IsAlive)
            {
                continue;
            }

            BondKind bond = GriefBond(living, late);
            if (bond == BondKind.None)
            {
                continue;
            }

            MemoryKind kind = bond is BondKind.Nemesis or BondKind.Rival ? MemoryKind.OutlivedFoe : MemoryKind.Mourned;
            _souls[i].Remember(new Memory(Day, kind, late.Id, where, (int)bond));
        }
    }

    /// <summary>What the dead was to the living, as far as grief goes: the closest tie first, then a strong feeling either way.</summary>
    private BondKind GriefBond(Character living, Character late)
    {
        if (living.Spouse == late.Id)
        {
            return BondKind.Spouse;
        }

        if (living.IsSwornTo(late.Id))
        {
            return BondKind.Sworn;
        }

        if (IsCloseKin(living, late))
        {
            return BondKind.Kin;
        }

        if (living.Nemesis == late.Id || late.Nemesis == living.Id)
        {
            return BondKind.Nemesis;
        }

        int regard = living.RelationWith(late.Id);
        if (regard >= MournFriendRelation)
        {
            return BondKind.Friend;
        }

        return regard <= RivalRelation ? BondKind.Rival : BondKind.None;
    }

    /// <summary>The person lost someone dear within <paramref name="days"/> days (the latest such memory), or null.</summary>
    public Memory? FreshGrief(Character person, int days = 48)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (SoulOf(person.Id) is not { } soul)
        {
            return null;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > days)
            {
                break;
            }

            if (memory.Kind == MemoryKind.Mourned)
            {
                return memory;
            }
        }

        return null;
    }
}
