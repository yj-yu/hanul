using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 유물 세트: items made to be worn together (a culture's hunting gear, a knightly order's kit) add bonuses once enough
/// of their pieces are worn. Sets carry no state of their own; they are read from what a person wears.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The sets the person wears pieces of, with how many, in set id order.</summary>
    public IReadOnlyList<(ItemSetDef Set, int Pieces)> SetsWorn(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var counts = new SortedDictionary<ContentId, int>();
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner == person.Id && item.Equipped && _content.GetItem(item.Def).Set is { } set)
            {
                counts[set] = counts.TryGetValue(set, out int n) ? n + 1 : 1;
            }
        }

        var worn = new List<(ItemSetDef, int)>(counts.Count);
        foreach (KeyValuePair<ContentId, int> entry in counts)
        {
            if (_content.TryGetItemSet(entry.Key, out ItemSetDef? def))
            {
                worn.Add((def!, entry.Value));
            }
        }

        return worn;
    }

    /// <summary>Every set bonus the person's worn pieces reach.</summary>
    public IEnumerable<ItemSetBonus> SetBonuses(Character person)
    {
        foreach ((ItemSetDef set, int pieces) in SetsWorn(person))
        {
            for (int i = 0; i < set.Bonuses.Count; i++)
            {
                if (pieces >= set.Bonuses[i].Count)
                {
                    yield return set.Bonuses[i];
                }
            }
        }
    }

    private int SetAbilityBonus(Character person, string key)
    {
        int bonus = 0;
        foreach (ItemSetBonus set in SetBonuses(person))
        {
            if (set.Abilities.TryGetValue(key, out int shift))
            {
                bonus += shift;
            }
        }

        return bonus;
    }
}
