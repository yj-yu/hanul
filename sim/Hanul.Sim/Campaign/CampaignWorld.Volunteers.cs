using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How much a town remembers a hero's good turns, and the last day the hero did one there.</summary>
public sealed record Gratitude(int Hero, int Region, int Points, int LastDay);

/// <summary>
/// 은혜와 의병: a hero who does good turns for a town (mending roofs, a well, medicine ...) is remembered there; the
/// gratitude builds up to <see cref="MaxGratitude"/>. When that hero later leads an army into the town while their
/// court is at war, they may call on the townsfolk: volunteers (a quarter of the gratitude, at most
/// <see cref="MaxGratefulVolunteers"/>) come out to be raised and the army takes heart, and half the gratitude is spent. Peace
/// and kindness in one season become men and morale in the next war, so every town the hero helped is a place to
/// fall back to.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between good turns of one hero in one town.</summary>
    public const int KindnessEvery = 4;

    /// <summary>Most gratitude a town keeps for one hero.</summary>
    public const int MaxGratitude = 100;

    /// <summary>Gratitude a town needs before its people come out as volunteers.</summary>
    public const int VolunteerGratitude = 20;

    /// <summary>Most volunteers one call brings.</summary>
    public const int MaxGratefulVolunteers = 25;

    private readonly List<Gratitude> _gratitude = new();
    private KindnessDef[]? _kindnessDefs;

    /// <summary>The good turns, in content id order.</summary>
    public IReadOnlyList<KindnessDef> KindnessDefs => _kindnessDefs ??= Content.Kindnesses.ToArray();

    /// <summary>Every town's gratitude to every hero, by hero then region.</summary>
    public IReadOnlyList<Gratitude> GratitudeLedger => _gratitude;

    /// <summary>The town's gratitude to the hero (0 when none).</summary>
    public int GratitudeOf(int hero, int region)
    {
        int at = GratitudeIndex(hero, region);
        return at >= 0 ? _gratitude[at].Points : 0;
    }

    /// <summary>The good turns the town at <paramref name="region"/> knows (indices into <see cref="KindnessDefs"/>).</summary>
    public IReadOnlyList<int> KindnessesAt(int region)
    {
        var found = new List<int>();
        if (region < 0 || region >= _regionData.Length || IsSea(region))
        {
            return found;
        }

        ContentId culture = _regionData[region].Culture;
        for (int i = 0; i < KindnessDefs.Count; i++)
        {
            if (KindnessDefs[i].Cultures.Count == 0 || KindnessDefs[i].Cultures.Contains(culture))
            {
                found.Add(i);
            }
        }

        return found;
    }

    /// <summary>Why the hero cannot do good turn <paramref name="kindness"/> here now ("dead", "place", "kindness", "soon", "silver"), or null.</summary>
    public string? KindnessObstacle(Character hero, int kindness)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int region = LocationOf(hero);
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return "place";
        }

        if (kindness < 0 || kindness >= KindnessDefs.Count || !KindnessesAt(region).Contains(kindness))
        {
            return "kindness";
        }

        int at = GratitudeIndex(hero.Id, region);
        if (at >= 0 && Day - _gratitude[at].LastDay < KindnessEvery)
        {
            return "soon";
        }

        return hero.Silver < KindnessDefs[kindness].Cost ? "silver" : null;
    }

    /// <summary>Why the hero cannot call volunteers now ("dead", "army", "battle", "peace", "place", "grateful"), or null.</summary>
    public string? VolunteerObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (ArmyLedBy(hero.Id) is not { } army)
        {
            return "army";
        }

        if (army.State == ArmyState.InBattle)
        {
            return "battle";
        }

        if (army.Faction < 0 || !AtWarWithAnyone(army.Faction))
        {
            return "peace";
        }

        if (army.Node < 0 || army.Node >= _regions.Length || IsSea(army.Node))
        {
            return "place";
        }

        return GratitudeOf(hero.Id, army.Node) < VolunteerGratitude ? "grateful" : null;
    }

    /// <summary>Volunteers a town with <paramref name="gratitude"/> sends to one call.</summary>
    public static int VolunteersFor(int gratitude) => Math.Min(MaxGratefulVolunteers, gratitude / 4);

    private void DoKindnessCommanded(DoKindnessCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && KindnessObstacle(hero, command.Kindness) is null)
        {
            DoKindness(hero, command.Kindness);
        }
    }

    private void CallVolunteersCommanded(CallVolunteersCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && VolunteerObstacle(hero) is null)
        {
            CallVolunteers(hero);
        }
    }

    /// <summary>The hero does the good turn in the town they stand in (call only when <see cref="KindnessObstacle"/> is null).</summary>
    internal void DoKindness(Character hero, int kindness)
    {
        int region = LocationOf(hero);
        KindnessDef def = KindnessDefs[kindness];
        hero.Silver -= def.Cost;
        hero.Fame += 1;
        AddStress(hero, -1);
        int points = Math.Min(MaxGratitude, GratitudeOf(hero.Id, region) + def.Gratitude);
        SetGratitude(new Gratitude(hero.Id, region, points, Day));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.KindnessDone, region, -1, points, _regions[region].Owner, hero.Id, Value: kindness, Amount: def.Cost));
    }

    /// <summary>The hero calls the grateful town's people to arms (call only when <see cref="VolunteerObstacle"/> is null).</summary>
    internal void CallVolunteers(Character hero)
    {
        Army army = ArmyLedBy(hero.Id)!;
        int region = army.Node;
        int at = GratitudeIndex(hero.Id, region);
        Gratitude owed = _gratitude[at];
        int volunteers = VolunteersFor(owed.Points);
        _regions[region].Recruits += volunteers;
        Fix64 before = army.Morale;
        army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(owed.Points / 10));
        _gratitude[at] = owed with { Points = owed.Points / 2 };
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.VolunteersCame, region, army.Id, (army.Morale - before).FloorToInt(), army.Faction, hero.Id,
            Value: owed.Points / 2, Amount: volunteers));
    }

    private int GratitudeIndex(int hero, int region)
    {
        for (int i = 0; i < _gratitude.Count; i++)
        {
            if (_gratitude[i].Hero == hero && _gratitude[i].Region == region)
            {
                return i;
            }
        }

        return -1;
    }

    private void SetGratitude(Gratitude entry)
    {
        int at = GratitudeIndex(entry.Hero, entry.Region);
        if (at >= 0)
        {
            _gratitude[at] = entry;
            return;
        }

        _gratitude.Add(entry);
        _gratitude.Sort((a, b) => a.Hero != b.Hero ? a.Hero.CompareTo(b.Hero) : a.Region.CompareTo(b.Region));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteGratitudeHash(StateHasher hasher)
    {
        hasher.Add(_gratitude.Count);
        for (int i = 0; i < _gratitude.Count; i++)
        {
            hasher.Add(_gratitude[i].Hero);
            hasher.Add(_gratitude[i].Region);
            hasher.Add(_gratitude[i].Points);
            hasher.Add(_gratitude[i].LastDay);
        }
    }

    private void SaveGratitude(SimWriter writer)
    {
        writer.WriteInt32(_gratitude.Count);
        for (int i = 0; i < _gratitude.Count; i++)
        {
            writer.WriteInt32(_gratitude[i].Hero);
            writer.WriteInt32(_gratitude[i].Region);
            writer.WriteInt32(_gratitude[i].Points);
            writer.WriteInt32(_gratitude[i].LastDay);
        }
    }

    private void LoadGratitude(SimReader reader)
    {
        _gratitude.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            int region = reader.ReadInt32();
            int points = reader.ReadInt32();
            int day = reader.ReadInt32();
            _gratitude.Add(new Gratitude(hero, region, points, day));
        }
    }
}
