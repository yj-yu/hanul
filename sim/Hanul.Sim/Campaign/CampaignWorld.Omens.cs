using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 점괘와 운세: in any town on held land a teller reads fortunes. A hero pays <see cref="FortuneFee"/> and hears one of
/// the fortunes the land's culture tells, picked by the day, the hero and the place, at most once every
/// <see cref="FortuneEvery"/> days. For the fortune's days it bends the hero's luck: their edge at the card table,
/// their horse's score in a court race and their score in a companion's trial; hearing it eases or weighs on the heart
/// at once. A new reading replaces the old. Nothing here draws from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Silver a reading costs.</summary>
    public const int FortuneFee = 8;

    /// <summary>Days a hero waits between readings.</summary>
    public const int FortuneEvery = 10;

    private readonly List<(int Hero, ContentId Omen, int Day)> _fortunes = new();
    private OmenDef[]? _omenDefs;

    /// <summary>The fortunes of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<OmenDef> OmenDefs => _omenDefs ??= Content.Omens.ToArray();

    /// <summary>Index of a fortune in <see cref="OmenDefs"/>, or -1.</summary>
    public int OmenIndexOf(ContentId id)
    {
        for (int i = 0; i < OmenDefs.Count; i++)
        {
            if (OmenDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The day the hero last heard a fortune, or -1.</summary>
    public int LastFortuneDay(int hero)
    {
        for (int i = 0; i < _fortunes.Count; i++)
        {
            if (_fortunes[i].Hero == hero)
            {
                return _fortunes[i].Day;
            }
        }

        return -1;
    }

    /// <summary>The fortune holding over the person today, or null.</summary>
    public OmenDef? OmenOf(int person)
    {
        for (int i = 0; i < _fortunes.Count; i++)
        {
            if (_fortunes[i].Hero == person)
            {
                int index = OmenIndexOf(_fortunes[i].Omen);
                return index >= 0 && Day - _fortunes[i].Day < OmenDefs[index].Days ? OmenDefs[index] : null;
            }
        }

        return null;
    }

    /// <summary>Days the person's fortune still holds, counting today; 0 when none does.</summary>
    public int OmenDaysLeft(int person)
    {
        OmenDef? omen = OmenOf(person);
        return omen is null ? 0 : omen.Days - (Day - LastFortuneDay(person));
    }

    /// <summary>The fortune the teller of the region would read the hero on the day, or -1 when there is no teller.</summary>
    public int FortuneFor(int hero, int region, int day)
    {
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return -1;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        var told = new List<int>();
        for (int i = 0; i < OmenDefs.Count; i++)
        {
            if (OmenDefs[i].Cultures.Count == 0 || OmenDefs[i].Cultures.Contains(culture))
            {
                told.Add(i);
            }
        }

        if (told.Count == 0)
        {
            return -1;
        }

        long pick = ((long)day * 7) + ((long)hero * 3) + region;
        return told[(int)(pick % told.Count)];
    }

    /// <summary>Why the hero cannot hear a fortune now ("dead", "place", "soon", "silver"), or null when they can.</summary>
    public string? FortuneObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (FortuneFor(hero.Id, LocationOf(hero), Day) < 0)
        {
            return "place";
        }

        int last = LastFortuneDay(hero.Id);
        if (last >= 0 && Day - last < FortuneEvery)
        {
            return "soon";
        }

        return hero.Silver < FortuneFee ? "silver" : null;
    }

    private void AskFortuneCommanded(AskFortuneCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && FortuneObstacle(hero) is null)
        {
            HearFortune(hero);
        }
    }

    /// <summary>The hero hears the teller where they stand (call only when <see cref="FortuneObstacle"/> is null).</summary>
    internal OmenDef HearFortune(Character hero)
    {
        int region = LocationOf(hero);
        int index = FortuneFor(hero.Id, region, Day);
        OmenDef omen = OmenDefs[index];
        hero.Silver -= FortuneFee;
        if (omen.Stress != 0)
        {
            AddStress(hero, omen.Stress);
        }

        bool found = false;
        for (int i = 0; i < _fortunes.Count; i++)
        {
            if (_fortunes[i].Hero == hero.Id)
            {
                _fortunes[i] = (hero.Id, omen.Id, Day);
                found = true;
                break;
            }
        }

        if (!found)
        {
            _fortunes.Add((hero.Id, omen.Id, Day));
            _fortunes.Sort((a, b) => a.Hero.CompareTo(b.Hero));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FortuneTold, region, -1, -1, hero.Faction, hero.Id, Value: index, Amount: omen.Days));
        return omen;
    }

    /// <summary>The fortune's bend on the person's card edge today.</summary>
    private int OmenCardEdge(int person) => OmenOf(person)?.CardEdge ?? 0;

    /// <summary>The fortune's bend on the person's horse in a race today.</summary>
    public int OmenRace(int person) => OmenOf(person)?.Race ?? 0;

    /// <summary>The fortune's bend on the person's trial in a companion's story today.</summary>
    private int OmenStory(int person) => OmenOf(person)?.Story ?? 0;

    // ---------------------------------------------------------------- hash, save, load

    private void WriteFortuneHash(StateHasher hasher)
    {
        hasher.Add(_fortunes.Count);
        for (int i = 0; i < _fortunes.Count; i++)
        {
            hasher.Add(_fortunes[i].Hero);
            hasher.Add(_fortunes[i].Omen.Value);
            hasher.Add(_fortunes[i].Day);
        }
    }

    private void SaveFortunes(SimWriter writer)
    {
        writer.WriteInt32(_fortunes.Count);
        for (int i = 0; i < _fortunes.Count; i++)
        {
            writer.WriteInt32(_fortunes[i].Hero);
            writer.WriteString(_fortunes[i].Omen.Value);
            writer.WriteInt32(_fortunes[i].Day);
        }
    }

    private void LoadFortunes(SimReader reader)
    {
        _fortunes.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var omen = ContentId.Parse(reader.ReadString());
            int day = reader.ReadInt32();
            _fortunes.Add((hero, omen, day));
        }
    }
}
