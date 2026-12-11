using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How a played hero's story passed to the next generation.</summary>
public enum LineagePassing : byte
{
    /// <summary>The line began with this hero.</summary>
    Founded,

    /// <summary>The hero died and the heir took the story up.</summary>
    Death,

    /// <summary>The hero stepped back while alive and handed the story over.</summary>
    Retired,
}

/// <summary>
/// One generation of a played line: the hero, the line they belong to (the id of its founder), their place in it,
/// the days their story ran (ToDay -1 while it still does) and how it came to them.
/// </summary>
public sealed record LineageEntry(int Hero, int Line, int Generation, int FromDay, int ToDay, LineagePassing How);

/// <summary>
/// The generations of a played line (세대 교대): the story passes from a hero to their heir at death, or while they
/// live once they are old or have named a successor; the heir takes up the purse, the house, the companions, and
/// with them what the elder was — a grudge, a vow of vengeance, a trained talent, a bent of temper and a share of the
/// name. The lineage keeps every generation so the saga can be told.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Age from which a hero may hand the story over without naming anyone (the custom chooses the heir).</summary>
    public const int RetireAge = 50;

    /// <summary>Share of the elder's renown that carries to the heir, as a divisor.</summary>
    public const int InheritedFameDivisor = 4;

    /// <summary>How far the heir's temper bends toward the elder's strongest facet, as a divisor of the gap.</summary>
    public const int InheritedTemperDivisor = 4;

    /// <summary>How much the heir thinks of the elder's nemesis, on taking up the grudge.</summary>
    public const int InheritedGrudge = -30;

    /// <summary>Inheritance flags on the <see cref="CampaignEventKind.StoryInherited"/> event's Amount.</summary>
    public const int InheritedNemesis = 1;
    public const int InheritedOath = 2;
    public const int InheritedTalent = 4;
    public const int InheritedTemper = 8;
    public const int InheritedFame = 16;
    public const int InheritedRelief = 32;
    public const int InheritedTravelNotes = 64;

    private readonly List<LineageEntry> _lineage = new();

    /// <summary>Every generation of every played line, in the order the stories began.</summary>
    public IReadOnlyList<LineageEntry> Lineage => _lineage;

    /// <summary>The hero's place in their line (1 for a founder), or 0 for someone who never played.</summary>
    public int GenerationOf(int heroId)
    {
        for (int i = _lineage.Count - 1; i >= 0; i--)
        {
            if (_lineage[i].Hero == heroId)
            {
                return _lineage[i].Generation;
            }
        }

        return 0;
    }

    /// <summary>The generations of the line the hero belongs to, eldest first; empty for someone who never played.</summary>
    public List<LineageEntry> LineOf(int heroId)
    {
        var line = new List<LineageEntry>();
        int founder = -1;
        for (int i = _lineage.Count - 1; i >= 0; i--)
        {
            if (_lineage[i].Hero == heroId)
            {
                founder = _lineage[i].Line;
                break;
            }
        }

        if (founder < 0)
        {
            return line;
        }

        for (int i = 0; i < _lineage.Count; i++)
        {
            if (_lineage[i].Line == founder)
            {
                line.Add(_lineage[i]);
            }
        }

        return line;
    }

    private ChildhoodEpisode? InheritedChildhoodLessonOf(int heir, ChildhoodExample example)
    {
        int index = _lineage.FindLastIndex(entry => entry.Hero == heir && entry.ToDay < 0);
        if (index < 1 || _lineage[index] is not { Generation: > 1 } succession)
        {
            return null;
        }

        for (int i = index - 1; i >= 0; i--)
        {
            LineageEntry previous = _lineage[i];
            if (previous.Line == succession.Line && previous.Generation == succession.Generation - 1)
            {
                return ChildhoodOf(heir)
                    .Where(episode => episode.Teacher == previous.Hero && episode.Example == example)
                    .OrderByDescending(episode => episode.Stage)
                    .Select(episode => (ChildhoodEpisode?)episode)
                    .FirstOrDefault();
            }
        }

        return null;
    }

    /// <summary>A newly played hero founds a line, unless they already stand in one.</summary>
    private void BeginLine(Character hero)
    {
        if (GenerationOf(hero.Id) == 0)
        {
            _lineage.Add(new LineageEntry(hero.Id, hero.Id, 1, Day, -1, LineagePassing.Founded));
        }
    }

    /// <summary>Closes the elder's generation and opens the heir's in the same line.</summary>
    private void PassLine(Character elder, Character heir, LineagePassing how)
    {
        int founder = elder.Id;
        int generation = 1;
        for (int i = _lineage.Count - 1; i >= 0; i--)
        {
            if (_lineage[i].Hero == elder.Id)
            {
                founder = _lineage[i].Line;
                generation = _lineage[i].Generation + 1;
                if (_lineage[i].ToDay < 0)
                {
                    _lineage[i] = _lineage[i] with { ToDay = Day };
                }

                break;
            }
        }

        _lineage.Add(new LineageEntry(heir.Id, founder, generation, Day, -1, how));
    }

    /// <summary>
    /// What the heir takes from the elder besides the purse: the elder's living nemesis (if the heir has none), a
    /// standing vow of vengeance (if the heir swore none), a point of aptitude in the elder's best ability, a bend of
    /// temper toward the elder's strongest facet, and a share of the renown. Returns the inheritance flags.
    /// </summary>
    private int Inherit(Character elder, Character heir)
    {
        int flags = 0;
        if (elder.Nemesis >= 0 && heir.Nemesis < 0 && elder.Nemesis != heir.Id && CharacterById(elder.Nemesis) is { IsAlive: true } foe)
        {
            heir.Nemesis = foe.Id;
            heir.ChangeRelation(foe.Id, InheritedGrudge);
            flags |= InheritedNemesis;
        }

        if (OathOf(heir.Id) is null)
        {
            for (int i = 0; i < _oaths.Count; i++)
            {
                SwornOath oath = _oaths[i];
                if (oath.Person == elder.Id && _content.TryGetOath(oath.Oath, out OathDef? def) && def!.Kind == OathKind.Vengeance && oath.Target != heir.Id && CharacterById(oath.Target) is { IsAlive: true })
                {
                    _oaths[i] = oath with { Person = heir.Id };
                    flags |= InheritedOath;
                    break;
                }
            }
        }

        int best = 0;
        for (int a = 1; a < Character.AbilityCount; a++)
        {
            if (elder.Get((Ability)a) > elder.Get((Ability)best))
            {
                best = a;
            }
        }

        if (heir.Aptitudes[best] < MaxAptitude)
        {
            heir.Aptitudes[best]++;
            flags |= InheritedTalent;
        }

        if (Strongest(elder) is { } strongest && SoulOf(heir.Id) is { Tempered: true } soul)
        {
            int f = (int)strongest.Facet;
            int gap = strongest.Value - soul.Facets[f];
            int step = gap / InheritedTemperDivisor;
            if (step != 0)
            {
                soul.Facets[f] = (sbyte)Math.Clamp(soul.Facets[f] + step, sbyte.MinValue, sbyte.MaxValue);
                flags |= InheritedTemper;
            }
        }

        int fame = elder.Fame / InheritedFameDivisor;
        if (fame > 0)
        {
            heir.Fame += fame;
            flags |= InheritedFame;
        }

        Record(heir, DeedKind.TookUpStory, elder.Id);
        return flags;
    }

    /// <summary>The heir takes up the elder's story: the line passes, the inheritance is drawn and told.</summary>
    private void PassStory(Character elder, Character heir, LineagePassing how, int extraFlags = 0)
    {
        PassLine(elder, heir, how);
        int flags = Inherit(elder, heir) | extraFlags;
        if (PassTravelNotes(elder, heir))
            flags |= InheritedTravelNotes;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StoryInherited, LocationOf(heir), -1, -1, heir.Faction, heir.Id, elder.Id, Value: GenerationOf(heir.Id), Amount: flags));
    }

    /// <summary>
    /// Why the hero cannot hand the story over now: "self" (dead), "state" (child, prisoner, held), "army" (still
    /// leading men), "heir" (nobody to follow), "age" (younger than <see cref="RetireAge"/> with no successor named).
    /// </summary>
    public string? RetireObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner || hero.HeldBy >= 0)
        {
            return "state";
        }

        if (hero.Army >= 0)
        {
            return "army";
        }

        if (HeirOf(hero) < 0)
        {
            return "heir";
        }

        return NamedSuccessorOf(hero.Id) >= 0 || hero.AgeAt(Day, DaysPerYear) >= RetireAge ? null : "age";
    }

    /// <summary>What would pass to the eligible successor if the hero retired now.</summary>
    public RetirementQuote? QuoteRetirement(Character elder, bool transferRelief = false)
    {
        if (!IsHero(elder.Id) || RetireObstacle(elder) is not null || CharacterById(HeirOf(elder)) is not { } heir)
        {
            return null;
        }

        Mission? mission = MissionOf(elder.Id);
        if (transferRelief && (mission is null || ReliefHandoffOf(elder) != (mission.Id, heir.Id)))
        {
            return null;
        }

        int follows = CompanionHandoffCount(elder, heir);
        int rations = Math.Min((DailyOf(elder.Id)?.Rations ?? 0) / 2,
            Math.Max(0, MaxRations - (DailyOf(heir.Id)?.Rations ?? 0)));
        return new RetirementQuote(elder.Id, heir.Id, elder.Silver / 2, rations, follows,
            CompanionsAvailableToPass(elder, heir) - follows, mission?.Id ?? -1, mission?.Region ?? -1,
            mission?.DueDay ?? -1, transferRelief);
    }

    private void Retire(RetireCommand command)
    {
        Character? elder = CharacterById(HeroOf(command.PlayerId));
        bool transferRelief = command.ReliefMissionId >= 0;
        if (elder is null || QuoteRetirement(elder, transferRelief) is not { } quote
            || (command.Expected is { } expected && quote != expected)
            || (transferRelief && (quote.Mission != command.ReliefMissionId || quote.Successor != command.SuccessorId)))
        {
            return;
        }

        Character heir = CharacterById(quote.Successor)!;
        Mission? delivery = transferRelief ? MissionById(quote.Mission) : null;

        int at = _heroes.BinarySearch(elder.Id);
        if (at >= 0)
        {
            _heroes.RemoveAt(at);
        }

        int slot = _heroes.BinarySearch(heir.Id);
        if (slot < 0)
        {
            _heroes.Insert(~slot, heir.Id);
        }

        int followed = PassCompanions(elder, heir.Id);
        elder.Silver -= quote.Silver;
        heir.Silver += quote.Silver;
        DailyRecord elderDays = Daily(elder);
        DailyRecord days = Daily(heir);
        Agenda(heir);
        if (days.Home < 0)
        {
            days.Home = elderDays.Home;
        }

        elderDays.Rations -= quote.Rations;
        days.Rations += quote.Rations;
        elderDays.Heir = -1;
        if (delivery is not null)
        {
            FinishReliefAim(delivery);
            delivery.Assignee = heir.Id;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeroRetired, LocationOf(heir), -1, -1, heir.Faction, heir.Id, elder.Id, Amount: followed));
        PassStory(elder, heir, LineagePassing.Retired, delivery is null ? 0 : InheritedRelief);
    }

    private void WriteLineageHash(StateHasher hasher)
    {
        hasher.Add(_lineage.Count);
        for (int i = 0; i < _lineage.Count; i++)
        {
            LineageEntry entry = _lineage[i];
            hasher.Add(entry.Hero);
            hasher.Add(entry.Line);
            hasher.Add(entry.Generation);
            hasher.Add(entry.FromDay);
            hasher.Add(entry.ToDay);
            hasher.Add((int)entry.How);
        }
    }

    private void SaveLineage(SimWriter writer)
    {
        writer.WriteInt32(_lineage.Count);
        for (int i = 0; i < _lineage.Count; i++)
        {
            LineageEntry entry = _lineage[i];
            writer.WriteInt32(entry.Hero);
            writer.WriteInt32(entry.Line);
            writer.WriteInt32(entry.Generation);
            writer.WriteInt32(entry.FromDay);
            writer.WriteInt32(entry.ToDay);
            writer.WriteInt32((int)entry.How);
        }
    }

    private void LoadLineage(SimReader reader)
    {
        _lineage.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _lineage.Add(new LineageEntry(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), (LineagePassing)reader.ReadInt32()));
        }
    }
}
