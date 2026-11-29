using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>What a match would give: the children's likely gifts and the blood traits they may show.</summary>
public sealed record BloodForecast
{
    /// <summary>How close the two are in blood, per ten thousand (siblings 2500, first cousins 625).</summary>
    public required int Kinship { get; init; }

    /// <summary>The lowest inborn aptitude a child may have for each ability.</summary>
    public required int[] AptitudeLow { get; init; }

    public required int[] AptitudeHigh { get; init; }

    /// <summary>The expected inborn aptitude for each ability, times ten.</summary>
    public required int[] AptitudeMean { get; init; }

    /// <summary>Blood traits a child may show, with the percent chance, in trait index order.</summary>
    public required IReadOnlyList<(int Trait, int Percent)> Traits { get; init; }

    /// <summary>Percent chance that a birth brings twins.</summary>
    public required int Twins { get; init; }
}

// The blood (혈통): aptitudes and congenital traits passed from parents to children. Each parent gives one of two
// copies of every trait at random, a dominant trait shows with one copy and a recessive one with two, two parents who
// both show a gift may have a child with its higher form, and close kin breed the taints. Aptitudes are drawn from
// either parent and drift a step now and then; they set how fast a child grows into their abilities.
public sealed partial class CampaignWorld
{
    /// <summary>Percent chance an inherited aptitude slips a step, and the base chance it climbs one.</summary>
    public const int AptitudeDriftPercent = 12;

    /// <summary>Each step of the house's 혈통 legacy adds this to the chance an aptitude climbs.</summary>
    public const int BloodLegacyDriftPercent = 4;

    /// <summary>Percent chance (of a hundred) of a wild leap of two steps up or down.</summary>
    public const int AptitudeLeapPercent = 2;

    public const int MinAptitude = 1;

    public const int MaxAptitude = 10;

    private List<BloodTraitDef>? _bloodDefs;
    private Dictionary<ContentId, int>? _bloodIndex;

    /// <summary>Blood traits in id order; genes name them by index into this list.</summary>
    public IReadOnlyList<BloodTraitDef> BloodTraitDefs => _bloodDefs ??= _content.BloodTraits.ToList();

    public int BloodTraitIndex(ContentId id)
    {
        if (_bloodIndex is null)
        {
            _bloodIndex = new Dictionary<ContentId, int>();
            for (int i = 0; i < BloodTraitDefs.Count; i++)
            {
                _bloodIndex[BloodTraitDefs[i].Id] = i;
            }
        }

        return _bloodIndex.TryGetValue(id, out int index) ? index : -1;
    }

    // ---------------------------------------------------------------- queries

    /// <summary>Whether the copies a person carries of the trait would show, before the group decides.</summary>
    private bool Shows(int trait, int copies) =>
        copies >= (BloodTraitDefs[trait].Inheritance == BloodInheritance.Dominant ? 1 : 2);

    /// <summary>The blood traits the person shows, in index order: of each group only the strongest (by tier, then copies).</summary>
    public List<int> ShownBlood(Character person)
    {
        var shown = new List<int>();
        IReadOnlyList<BloodTraitDef> defs = BloodTraitDefs;
        for (int i = 0; i < person.Genes.Count; i++)
        {
            Gene gene = person.Genes[i];
            if (!Shows(gene.Trait, gene.Copies))
            {
                continue;
            }

            BloodTraitDef def = defs[gene.Trait];
            bool beaten = false;
            for (int j = 0; j < person.Genes.Count && !beaten; j++)
            {
                Gene other = person.Genes[j];
                if (j == i || !Shows(other.Trait, other.Copies) || defs[other.Trait].Group != def.Group)
                {
                    continue;
                }

                int mine = Math.Abs(def.Tier);
                int theirs = Math.Abs(defs[other.Trait].Tier);
                beaten = theirs > mine || (theirs == mine && (other.Copies > gene.Copies || (other.Copies == gene.Copies && other.Trait < gene.Trait)));
            }

            if (!beaten)
            {
                shown.Add(gene.Trait);
            }
        }

        return shown;
    }

    public bool ShowsBlood(Character person, int trait) => trait >= 0 && ShownBlood(person).Contains(trait);

    /// <summary>Blood traits carried in one hidden copy: they do not show, but a child may get them.</summary>
    public List<int> CarriedBlood(Character person)
    {
        var carried = new List<int>();
        for (int i = 0; i < person.Genes.Count; i++)
        {
            Gene gene = person.Genes[i];
            if (!Shows(gene.Trait, gene.Copies))
            {
                carried.Add(gene.Trait);
            }
        }

        return carried;
    }

    /// <summary>The aptitude (1..10) the person lives with: the inborn one plus what their blood traits add.</summary>
    public int EffectiveAptitude(Character person, Ability ability)
    {
        int value = person.Aptitudes[(int)ability];
        List<int> shown = ShownBlood(person);
        for (int i = 0; i < shown.Count; i++)
        {
            value += BloodNumber(BloodTraitDefs[shown[i]].Aptitudes, ability);
        }

        return Math.Clamp(value, MinAptitude, MaxAptitude);
    }

    /// <summary>The sum of what the blood traits the person shows give to a number (lifespan, fertility, twins, stress).</summary>
    private int BloodSum(Character person, Func<BloodTraitDef, int> number)
    {
        int sum = 0;
        List<int> shown = ShownBlood(person);
        for (int i = 0; i < shown.Count; i++)
        {
            sum += number(BloodTraitDefs[shown[i]]);
        }

        return sum;
    }

    public int BloodLifespan(Character person) => BloodSum(person, d => d.Lifespan);

    private static readonly string[] AbilityKeys = { "valour", "wisdom", "command", "governance", "charm" };

    private static int BloodNumber(IReadOnlyDictionary<string, int> map, Ability ability) =>
        map.TryGetValue(AbilityKeys[(int)ability], out int value) ? value : 0;

    /// <summary>
    /// How close two people are in blood, per ten thousand: every ancestor they share (up to great-grandparents, or one
    /// of them being the other's ancestor) adds half to the power of the steps between them, plus one.
    /// </summary>
    public int Kinship(Character a, Character b)
    {
        var mine = new List<(int Id, int Depth)>();
        var theirs = new List<(int Id, int Depth)>();
        Ancestors(a, 0, mine);
        Ancestors(b, 0, theirs);
        int sum = 0;
        for (int i = 0; i < mine.Count; i++)
        {
            for (int j = 0; j < theirs.Count; j++)
            {
                if (mine[i].Id == theirs[j].Id)
                {
                    sum += 10000 >> (mine[i].Depth + theirs[j].Depth + 1);
                }
            }
        }

        return Math.Min(sum, 5000);
    }

    private void Ancestors(Character person, int depth, List<(int Id, int Depth)> into)
    {
        into.Add((person.Id, depth));
        if (depth >= 3)
        {
            return;
        }

        if (CharacterById(person.Father) is { } father)
        {
            Ancestors(father, depth + 1, into);
        }

        if (CharacterById(person.Mother) is { } mother)
        {
            Ancestors(mother, depth + 1, into);
        }
    }

    /// <summary>The children two people would have, as far as the blood tells it (fresh mutations aside).</summary>
    public BloodForecast Forecast(Character a, Character b)
    {
        int kinship = Kinship(a, b);
        int legacy = Math.Max(LegacyOf(a, LegacyTrack.Blood), LegacyOf(b, LegacyTrack.Blood));
        int up = AptitudeDriftPercent + BloodLegacyDriftPercent * legacy;
        int down = AptitudeDriftPercent;
        var low = new int[Character.AbilityCount];
        var high = new int[Character.AbilityCount];
        var mean = new int[Character.AbilityCount];
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            int pa = a.Aptitudes[x];
            int pb = b.Aptitudes[x];
            low[x] = Math.Clamp(Math.Min(pa, pb) - 2, MinAptitude, MaxAptitude);
            high[x] = Math.Clamp(Math.Max(pa, pb) + 2, MinAptitude, MaxAptitude);
            mean[x] = Math.Clamp(5 * (pa + pb) + (up - down) / 10, MinAptitude * 10, MaxAptitude * 10);
        }

        IReadOnlyList<BloodTraitDef> defs = BloodTraitDefs;
        var percent = new int[defs.Count];
        List<int> shownA = ShownBlood(a);
        List<int> shownB = ShownBlood(b);
        for (int t = 0; t < defs.Count; t++)
        {
            int pa = a.CopiesOf(t) * 50;
            int pb = b.CopiesOf(t) * 50;
            percent[t] = defs[t].Inheritance == BloodInheritance.Dominant ? 100 - (100 - pa) * (100 - pb) / 100 : pa * pb / 100;
            if (defs[t].Inbred && kinship > 0)
            {
                percent[t] = Math.Max(percent[t], (kinship + 99) / 100);
            }
        }

        for (int t = 0; t < defs.Count; t++)
        {
            if (defs[t].Upgrade is { } upgrade && shownA.Contains(t) && shownB.Contains(t))
            {
                int u = BloodTraitIndex(upgrade);
                percent[u] += (100 - percent[u]) * defs[t].UpgradeOdds / 100;
            }
        }

        var traits = new List<(int, int)>();
        for (int t = 0; t < defs.Count; t++)
        {
            if (percent[t] > 0)
            {
                traits.Add((t, percent[t]));
            }
        }

        int twins = Math.Min(100, BloodSum(a, d => d.Twins) + BloodSum(b, d => d.Twins));
        return new BloodForecast { Kinship = kinship, AptitudeLow = low, AptitudeHigh = high, AptitudeMean = mean, Traits = traits, Twins = twins };
    }

    /// <summary>One number for how good a match is for the children: expected aptitudes and the worth of the traits, less the kinship.</summary>
    public int BloodScore(Character a, Character b)
    {
        BloodForecast forecast = Forecast(a, b);
        int score = 0;
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            score += forecast.AptitudeMean[x];
        }

        for (int i = 0; i < forecast.Traits.Count; i++)
        {
            (int trait, int chance) = forecast.Traits[i];
            score += BloodTraitDefs[trait].Tier * chance;
        }

        return score - forecast.Kinship / 10;
    }

    // ---------------------------------------------------------------- rules

    /// <summary>The first generation: aptitudes read from the person's abilities, blood traits drawn by their odds, and what they show added to the abilities.</summary>
    private void FounderBlood(Character person)
    {
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            person.Aptitudes[x] = Math.Clamp(person.Get((Ability)x) / 10 + Random.NextInt(3) - 1, MinAptitude, MaxAptitude);
        }

        IReadOnlyList<BloodTraitDef> defs = BloodTraitDefs;
        for (int t = 0; t < defs.Count; t++)
        {
            BloodTraitDef def = defs[t];
            if (def.BirthOdds == 0 && def.CarrierOdds == 0)
            {
                continue;
            }

            int roll = Random.NextInt(1000);
            if (roll < def.BirthOdds)
            {
                person.SetCopies(t, def.Inheritance == BloodInheritance.Dominant ? 1 : 2);
            }
            else if (roll < def.BirthOdds + def.CarrierOdds)
            {
                person.SetCopies(t, 1);
            }
        }

        AddBloodAbilities(person);
    }

    /// <summary>A child's blood: an aptitude from either parent for each ability, a copy of each trait from each parent, the higher forms, mutations and the taints of kin.</summary>
    private void InheritBlood(Character child, Character father, Character mother)
    {
        int legacy = Math.Max(LegacyOf(father, LegacyTrack.Blood), LegacyOf(mother, LegacyTrack.Blood));
        int up = AptitudeDriftPercent + BloodLegacyDriftPercent * legacy;
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            int value = Random.NextBool() ? father.Aptitudes[x] : mother.Aptitudes[x];
            int roll = Random.NextInt(100);
            if (roll < AptitudeDriftPercent)
            {
                value--;
            }
            else if (roll < AptitudeDriftPercent + up)
            {
                value++;
            }
            else if (roll >= 100 - AptitudeLeapPercent)
            {
                value += Random.NextBool() ? 2 : -2;
            }

            child.Aptitudes[x] = Math.Clamp(value, MinAptitude, MaxAptitude);
        }

        IReadOnlyList<BloodTraitDef> defs = BloodTraitDefs;
        for (int t = 0; t < defs.Count; t++)
        {
            int copies = Passes(father.CopiesOf(t)) + Passes(mother.CopiesOf(t));
            child.SetCopies(t, copies);
        }

        List<int> shownFather = ShownBlood(father);
        List<int> shownMother = ShownBlood(mother);
        for (int t = 0; t < defs.Count; t++)
        {
            if (defs[t].Upgrade is { } upgrade && shownFather.Contains(t) && shownMother.Contains(t) && Random.NextInt(100) < defs[t].UpgradeOdds)
            {
                child.SetCopies(BloodTraitIndex(upgrade), 2);
            }
        }

        int kinship = Kinship(father, mother);
        for (int t = 0; t < defs.Count; t++)
        {
            BloodTraitDef def = defs[t];
            if (def.MutationOdds > 0 && Random.NextInt(10000) < def.MutationOdds)
            {
                child.SetCopies(t, child.CopiesOf(t) + 1);
            }

            if (def.Inbred && kinship > 0 && Random.NextInt(10000) < kinship)
            {
                child.SetCopies(t, 2);
            }
        }
    }

    /// <summary>One copy passes from a parent with two, and from a parent with one half the time.</summary>
    private int Passes(int copies) => copies switch
    {
        >= 2 => 1,
        1 => Random.NextBool() ? 1 : 0,
        _ => 0,
    };

    private void AddBloodAbilities(Character person)
    {
        List<int> shown = ShownBlood(person);
        for (int i = 0; i < shown.Count; i++)
        {
            BloodTraitDef def = BloodTraitDefs[shown[i]];
            for (int x = 0; x < Character.AbilityCount; x++)
            {
                int delta = BloodNumber(def.Abilities, (Ability)x);
                if (delta != 0)
                {
                    person.Raise((Ability)x, delta);
                }
            }
        }
    }

    /// <summary>A year of a child's growth in one ability: 1..3, and half a step more or less for each step of aptitude above or below five.</summary>
    private int ChildGrowth(Character child, Ability ability) =>
        Math.Max(0, 1 + Random.NextInt(3) + (EffectiveAptitude(child, ability) - 5) / 2);

    /// <summary>The yearly odds against dying, stretched or shrunk by a quarter for each step of lifespan in the blood.</summary>
    private int BloodDeathOdds(Character person, int odds)
    {
        int lifespan = Math.Clamp(BloodLifespan(person), -3, 4);
        return lifespan == 0 ? odds : Math.Max(2, odds * (8 + 2 * lifespan) / 8);
    }

    /// <summary>The daily odds against a birth, shortened by the parents' fertility.</summary>
    private int BloodBirthOdds(Character father, Character mother, int odds)
    {
        int fertility = BloodSum(father, d => d.Fertility) + BloodSum(mother, d => d.Fertility);
        return fertility == 0 ? odds : Math.Max(20, odds * 100 / Math.Max(10, 100 + fertility));
    }

    /// <summary>Stress taken, made heavier or lighter by the blood.</summary>
    private int BloodStress(Character person, int amount)
    {
        int stress = BloodSum(person, d => d.Stress);
        return stress == 0 ? amount : Math.Max(0, amount * (100 + stress) / 100);
    }

    /// <summary>After a birth: perhaps a twin, and word of any rare gift the child was born with.</summary>
    private void AfterBirth(Character child, Character father, Character mother, int day, int region)
    {
        IReadOnlyList<BloodTraitDef> defs = BloodTraitDefs;
        List<int> shown = ShownBlood(child);
        for (int i = 0; i < shown.Count; i++)
        {
            if (defs[shown[i]].Rare)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BloodTraitBorn, child.Region, -1, -1, mother.Faction, child.Id, mother.Id, Value: shown[i]));
            }
        }

        int twins = Math.Min(100, BloodSum(father, d => d.Twins) + BloodSum(mother, d => d.Twins));
        if (twins > 0 && mother.Children < MaxChildren && Random.NextInt(100) < twins)
        {
            Character twin = NewChild(father, mother, day, mother.Faction, region);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Birth, twin.Region, -1, -1, mother.Faction, twin.Id, mother.Id));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TwinsBorn, twin.Region, -1, -1, mother.Faction, child.Id, twin.Id, People: mother.Id));
            List<int> twinShown = ShownBlood(twin);
            for (int i = 0; i < twinShown.Count; i++)
            {
                if (defs[twinShown[i]].Rare)
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.BloodTraitBorn, twin.Region, -1, -1, mother.Faction, twin.Id, mother.Id, Value: twinShown[i]));
                }
            }
        }
    }

    /// <summary>Tests: a child of the two born today (twins and word of rare gifts included), as a birth at court would be.</summary>
    internal Character BearChild(Character father, Character mother, int birthDay = int.MinValue)
    {
        int day = birthDay == int.MinValue ? Day : birthDay;
        int where = Math.Max(0, LocationOf(mother));
        Character child = NewChild(father, mother, day, mother.Faction, where);
        if (day == Day)
        {
            AfterBirth(child, father, mother, day, where);
        }

        return child;
    }

    // ---------------------------------------------------------------- state

    private void WriteBloodHash(StateHasher hasher)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            for (int x = 0; x < Character.AbilityCount; x++)
            {
                hasher.Add(person.Aptitudes[x]);
            }

            hasher.Add(person.Genes.Count);
            for (int g = 0; g < person.Genes.Count; g++)
            {
                hasher.Add(person.Genes[g].Trait);
                hasher.Add(person.Genes[g].Copies);
            }
        }
    }

    private void SaveBlood(SimWriter writer)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            for (int x = 0; x < Character.AbilityCount; x++)
            {
                writer.WriteInt32(person.Aptitudes[x]);
            }

            writer.WriteInt32(person.Genes.Count);
            for (int g = 0; g < person.Genes.Count; g++)
            {
                writer.WriteString(BloodTraitDefs[person.Genes[g].Trait].Id.Value);
                writer.WriteInt32(person.Genes[g].Copies);
            }
        }
    }

    private void LoadBlood(SimReader reader)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            for (int x = 0; x < Character.AbilityCount; x++)
            {
                person.Aptitudes[x] = reader.ReadInt32();
            }

            person.Genes.Clear();
            int count = reader.ReadInt32();
            for (int g = 0; g < count; g++)
            {
                int trait = BloodTraitIndex(ContentId.Parse(reader.ReadString()));
                int copies = reader.ReadInt32();
                if (trait >= 0)
                {
                    person.SetCopies(trait, copies);
                }
            }
        }
    }
}
