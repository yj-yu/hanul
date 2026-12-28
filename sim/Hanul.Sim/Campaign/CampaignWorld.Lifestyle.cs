using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Lifestyles: every grown person of note (rulers, generals, governors, courtiers and heroes) walks one path at a time,
/// chosen by their nature and gifts or by their player. Every fourth day brings experience, more for the able; each
/// step unlocks the path's next perk. Perks won on an earlier path are kept when a person turns to another.
/// No randomness is drawn, so no other system's draws shift.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Experience for the first perk; each further perk on the same path costs <see cref="PerkStep"/> more.</summary>
    public const int FirstPerkCost = 60;

    /// <summary>What each further perk on one path costs over the one before.</summary>
    public const int PerkStep = 30;

    private int[] _lifestyle = Array.Empty<int>();
    private int[] _lifestyleXp = Array.Empty<int>();
    private ushort[] _perks = Array.Empty<ushort>();
    private LifestyleDef[]? _lifestyleDefs;

    /// <summary>The loaded lifestyles, in id order.</summary>
    public IReadOnlyList<LifestyleDef> LifestyleDefs => _lifestyleDefs ??= _content.Lifestyles.ToArray();

    /// <summary>The path the person walks, or -1.</summary>
    public int LifestyleOf(int person) => person >= 0 && person < _lifestyle.Length ? _lifestyle[person] : -1;

    /// <summary>Whether the person walks one of the named lifestyles (the name parts of their ids).</summary>
    public bool WalksOneOf(Character person, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(names);
        int path = LifestyleOf(person.Id);
        if (path < 0 || path >= LifestyleDefs.Count)
        {
            return false;
        }

        string name = LifestyleDefs[path].Id.Name;
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Experience gathered toward the next perk on the present path.</summary>
    public int LifestyleXpOf(int person) => person >= 0 && person < _lifestyleXp.Length ? _lifestyleXp[person] : 0;

    /// <summary>Whether the person has won perk <paramref name="perk"/> of lifestyle <paramref name="lifestyle"/>.</summary>
    public bool HasPerk(int person, int lifestyle, int perk)
    {
        int at = person * Math.Max(1, LifestyleDefs.Count) + lifestyle;
        return person >= 0 && lifestyle >= 0 && perk is >= 0 and < 16 && at < _perks.Length && (_perks[at] & (1 << perk)) != 0;
    }

    /// <summary>How many perks of the path the person has won.</summary>
    public int PerksWon(int person, int lifestyle)
    {
        int count = 0;
        for (int p = 0; p < 16; p++)
        {
            count += HasPerk(person, lifestyle, p) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Experience the next perk on the path costs.</summary>
    public int NextPerkCost(int person, int lifestyle) => FirstPerkCost + PerkStep * PerksWon(person, lifestyle);

    /// <summary>Whether the person walks a lifestyle at all: the grown, not children or prisoners.</summary>
    public bool WalksLifestyle(Character person) =>
        person.IsAlive && person.IsAdultAt(Day, DaysPerYear) && person.Post is not (CharacterPost.Prisoner or CharacterPost.Child);

    /// <summary>The path a person's nature and gifts draw them to most.</summary>
    public int NaturalLifestyle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        IReadOnlyList<LifestyleDef> defs = LifestyleDefs;
        Soul? soul = SoulOf(person.Id) is { Tempered: true } s ? s : null;
        int best = -1;
        int bestScore = int.MinValue;
        for (int l = 0; l < defs.Count; l++)
        {
            int score = Enum.TryParse(defs[l].Ability, ignoreCase: true, out Ability ability) ? person.Get(ability) * 2 : 0;
            if (soul is not null)
            {
                for (int k = 0; k < defs[l].Leans.Count; k++)
                {
                    score += defs[l].Leans[k].Weight * soul.FacetOf(defs[l].Leans[k].Facet) / 25;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = l;
            }
        }

        return best;
    }

    /// <summary>What the ruler's perks add to one of the realm's numbers.</summary>
    internal int LifestyleStat(int faction, RealmStat stat)
    {
        if (RulerOf(faction) is not { } ruler)
        {
            return 0;
        }

        int sum = 0;
        IReadOnlyList<LifestyleDef> defs = LifestyleDefs;
        for (int l = 0; l < defs.Count; l++)
        {
            for (int p = 0; p < defs[l].Perks.Count; p++)
            {
                if (!HasPerk(ruler.Id, l, p))
                {
                    continue;
                }

                foreach (PerkEffect effect in defs[l].Perks[p].Effects)
                {
                    if (effect.Kind == PerkEffectKind.Realm && effect.Stat == stat)
                    {
                        sum += effect.Amount;
                    }
                }
            }
        }

        return sum;
    }

    private void EnsureLifestyles()
    {
        int n = _people.Count;
        int paths = Math.Max(1, LifestyleDefs.Count);
        if (_lifestyle.Length >= n)
        {
            return;
        }

        int old = _lifestyle.Length;
        // Length is also the serialized and hashed count. Spare capacity allowed a
        // later recruit to enter the hash one day earlier after uninterrupted play.
        Array.Resize(ref _lifestyle, n);
        Array.Resize(ref _lifestyleXp, n);
        Array.Resize(ref _perks, n * paths);
        for (int i = old; i < n; i++)
        {
            _lifestyle[i] = -1;
        }
    }

    /// <summary>The person turns to a path (their player's choice, or their nature's); the experience toward the next perk starts over.</summary>
    internal void TakeUpLifestyle(Character person, int lifestyle)
    {
        EnsureLifestyles();
        if (lifestyle < 0 || lifestyle >= LifestyleDefs.Count || _lifestyle[person.Id] == lifestyle)
        {
            return;
        }

        _lifestyle[person.Id] = lifestyle;
        _lifestyleXp[person.Id] = 0;
    }

    private void LifestylesDaily()
    {
        if (LifestyleDefs.Count == 0)
        {
            return;
        }

        EnsureLifestyles();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if ((Day + i) % 4 != 0 || !WalksLifestyle(person))
            {
                continue;
            }

            if (_lifestyle[i] < 0)
            {
                // Played heroes and rulers choose for themselves once a player speaks for them; until then nature chooses.
                _lifestyle[i] = NaturalLifestyle(person);
                continue;
            }

            LifestyleDef def = LifestyleDefs[_lifestyle[i]];
            int ability = Enum.TryParse(def.Ability, ignoreCase: true, out Ability a) ? person.Get(a) : 0;
            _lifestyleXp[i] += 2 + Math.Clamp(ability, 0, 20) / 5;
            int cost = NextPerkCost(i, _lifestyle[i]);
            if (_lifestyleXp[i] >= cost && PerksWon(i, _lifestyle[i]) < def.Perks.Count)
            {
                _lifestyleXp[i] -= cost;
                WinPerk(person, _lifestyle[i]);
            }

            if ((Day + i) % 32 == 0)
            {
                Monthly(person);
            }
        }
    }

    /// <summary>Wins the next perk of the path at once (tests and tools).</summary>
    internal void WinPerkNow(Character person, int lifestyle)
    {
        EnsureLifestyles();
        WinPerk(person, lifestyle);
    }

    private void WinPerk(Character person, int lifestyle)
    {
        LifestyleDef def = LifestyleDefs[lifestyle];
        int perk = -1;
        for (int p = 0; p < def.Perks.Count && perk < 0; p++)
        {
            if (!HasPerk(person.Id, lifestyle, p))
            {
                perk = p;
            }
        }

        if (perk < 0)
        {
            return;
        }

        _perks[person.Id * LifestyleDefs.Count + lifestyle] |= (ushort)(1 << perk);
        foreach (PerkEffect effect in def.Perks[perk].Effects)
        {
            if (effect.Kind == PerkEffectKind.Ability && Enum.TryParse(effect.Ability, ignoreCase: true, out Ability ability))
            {
                person.Raise(ability, effect.Amount);
            }
            else if (effect.Kind == PerkEffectKind.Dread)
            {
                AddDread(person, effect.Amount);
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PerkWon, LocationOf(person), -1, -1, person.Faction, person.Id, Value: lifestyle, Amount: perk));
    }

    /// <summary>The month's due from the perks won: calm and renown.</summary>
    private void Monthly(Character person)
    {
        int calm = 0;
        int renown = 0;
        IReadOnlyList<LifestyleDef> defs = LifestyleDefs;
        for (int l = 0; l < defs.Count; l++)
        {
            for (int p = 0; p < defs[l].Perks.Count; p++)
            {
                if (!HasPerk(person.Id, l, p))
                {
                    continue;
                }

                foreach (PerkEffect effect in defs[l].Perks[p].Effects)
                {
                    calm += effect.Kind == PerkEffectKind.Calm ? effect.Amount : 0;
                    renown += effect.Kind == PerkEffectKind.Renown ? effect.Amount : 0;
                }
            }
        }

        if (calm > 0 && person.Stress > 0)
        {
            AddStress(person, -calm);
        }

        if (renown > 0)
        {
            person.Fame += renown;
        }
    }

    private void ChooseLifestyle(ChooseLifestyleCommand command)
    {
        Character? person = CharacterById(command.CharacterId);
        if (person is null || !WalksLifestyle(person) || !ActsAs(command.PlayerId, person))
        {
            return;
        }

        TakeUpLifestyle(person, command.Lifestyle);
    }

    private void WriteLifestyleHash(StateHasher hasher)
    {
        int n = Math.Min(_lifestyle.Length, _people.Count);
        int paths = LifestyleDefs.Count;
        hasher.Add(n);
        for (int i = 0; i < n; i++)
        {
            hasher.Add(_lifestyle[i]);
            hasher.Add(_lifestyleXp[i]);
            for (int l = 0; l < paths; l++)
            {
                hasher.Add((int)_perks[i * paths + l]);
            }
        }
    }

    private void SaveLifestyles(SimWriter writer)
    {
        int n = Math.Min(_lifestyle.Length, _people.Count);
        int paths = LifestyleDefs.Count;
        writer.WriteInt32(n);
        writer.WriteInt32(paths);
        for (int i = 0; i < n; i++)
        {
            writer.WriteInt32(_lifestyle[i]);
            writer.WriteInt32(_lifestyleXp[i]);
            for (int l = 0; l < paths; l++)
            {
                writer.WriteInt32(_perks[i * paths + l]);
            }
        }
    }

    private void LoadLifestyles(SimReader reader)
    {
        int n = reader.ReadInt32();
        int paths = reader.ReadInt32();
        int ours = Math.Max(1, LifestyleDefs.Count);
        _lifestyle = new int[n];
        _lifestyleXp = new int[n];
        _perks = new ushort[n * ours];
        for (int i = 0; i < n; i++)
        {
            _lifestyle[i] = reader.ReadInt32();
            _lifestyleXp[i] = reader.ReadInt32();
            for (int l = 0; l < paths; l++)
            {
                int bits = reader.ReadInt32();
                if (l < ours)
                {
                    _perks[i * ours + l] = (ushort)bits;
                }
            }
        }
    }
}
