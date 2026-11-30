using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A poem a hero recited at a court gathering: the theme, the court, the day and whether it won.</summary>
public sealed record PoemRecited(int Hero, ContentId Poem, int Faction, int Day, bool Won);

/// <summary>
/// 궁정 시회: every court with a living ruler holds a poetry gathering at its seat every <see cref="PoetryEvery"/>
/// days (shifted by the court). A played hero standing in the seat that day recites on a theme the court sets; each
/// theme is theirs to use once. The hero's score is the mean of their wisdom and charm plus the day's luck, the court
/// poets' is <see cref="CourtPoetBase"/> plus the theme's difficulty plus their own luck, both fixed by who, where
/// and when, so no random draw is spent. A win brings renown and a purse from the court's treasury, and the mood of
/// the theme adds its own gift: a war poem stirs the army the poet leads (morale, bounded at 100), a court poem adds
/// renown, a nature or love poem eases the heart.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>A court's gathering comes every this many days.</summary>
    public const int PoetryEvery = 10;

    /// <summary>The court poets' base score.</summary>
    public const int CourtPoetBase = 30;

    /// <summary>Luck on either side runs 0 to this.</summary>
    public const int PoetryLuck = 30;

    /// <summary>Renown a winning poem brings.</summary>
    public const int PoemFame = 3;

    /// <summary>Silver the court gives a winning poet, when its treasury holds it.</summary>
    public const int PoemPurse = 30;

    /// <summary>Morale a winning war poem gives the army its poet leads.</summary>
    public const int WarPoemMorale = 10;

    private readonly List<PoemRecited> _poemsRecited = new();
    private PoemDef[]? _poemDefs;

    /// <summary>The poetry themes, in content id order.</summary>
    public IReadOnlyList<PoemDef> PoemDefs => _poemDefs ??= Content.Poems.ToArray();

    /// <summary>Every poem recited, by hero then theme id.</summary>
    public IReadOnlyList<PoemRecited> PoemsRecited => _poemsRecited;

    /// <summary>True when the court holds its gathering on the day.</summary>
    public bool IsPoetryDay(int faction, int day) => faction >= 0 && ((day + (faction * 3)) % PoetryEvery) == 0;

    /// <summary>Days until the court's next gathering (0 when today is one).</summary>
    public int DaysToPoetry(int faction, int day)
    {
        int wait = 0;
        while (!IsPoetryDay(faction, day + wait) && wait < PoetryEvery)
        {
            wait++;
        }

        return wait;
    }

    /// <summary>The court whose seat the region is, with a living ruler, or -1.</summary>
    public int CourtSeatedAt(int region)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            if (CapitalOf(f) == region && RulerOf(f) is not null)
            {
                return f;
            }
        }

        return -1;
    }

    /// <summary>The themes the court sets (indices into <see cref="PoemDefs"/>).</summary>
    public IReadOnlyList<int> PoemsSetBy(int faction)
    {
        var themes = new List<int>();
        if (faction < 0 || faction >= _factions.Length)
        {
            return themes;
        }

        ContentId culture = _factions[faction].Culture;
        for (int i = 0; i < PoemDefs.Count; i++)
        {
            if (PoemDefs[i].Cultures.Count == 0 || PoemDefs[i].Cultures.Contains(culture))
            {
                themes.Add(i);
            }
        }

        return themes;
    }

    /// <summary>The hero's poem on the theme, or null when they have not used it.</summary>
    public PoemRecited? PoemOf(int hero, ContentId poem)
    {
        for (int i = 0; i < _poemsRecited.Count; i++)
        {
            if (_poemsRecited[i].Hero == hero && _poemsRecited[i].Poem == poem)
            {
                return _poemsRecited[i];
            }
        }

        return null;
    }

    /// <summary>The poems of the hero that won.</summary>
    public int WinningPoemsOf(int hero)
    {
        int count = 0;
        for (int i = 0; i < _poemsRecited.Count; i++)
        {
            if (_poemsRecited[i].Hero == hero && _poemsRecited[i].Won)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The hero's score on the theme on the day.</summary>
    public int PoetScore(Character hero, int poem, int day)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int craft = (EffectiveAbility(hero, Ability.Wisdom) + EffectiveAbility(hero, Ability.Charm)) / 2;
        return craft + (int)((((long)hero.Id * 11) + ((long)poem * 5) + ((long)day * 7)) % (PoetryLuck + 1));
    }

    /// <summary>The court poets' score on the theme on the day.</summary>
    public int CourtPoetScore(int faction, int poem, int day) =>
        CourtPoetBase + PoemDefs[poem].Difficulty + (int)((((long)faction * 13) + ((long)poem * 3) + ((long)day * 5) + 7) % (PoetryLuck + 1));

    /// <summary>Why the hero cannot recite on the theme now ("dead", "place", "closed", "done", "theme", "used"), or null.</summary>
    public string? PoemObstacle(Character hero, int poem)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int court = CourtSeatedAt(LocationOf(hero));
        if (court < 0 || (hero.Faction >= 0 && hero.Faction != court && AtWar(hero.Faction, court)))
        {
            return "place";
        }

        if (!IsPoetryDay(court, Day))
        {
            return "closed";
        }

        for (int i = 0; i < _poemsRecited.Count; i++)
        {
            if (_poemsRecited[i].Hero == hero.Id && _poemsRecited[i].Day == Day)
            {
                return "done";
            }
        }

        if (poem < 0 || poem >= PoemDefs.Count || !PoemsSetBy(court).Contains(poem))
        {
            return "theme";
        }

        return PoemOf(hero.Id, PoemDefs[poem].Id) is not null ? "used" : null;
    }

    private void ComposePoemCommanded(ComposePoemCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && PoemObstacle(hero, command.Poem) is null)
        {
            ComposePoem(hero, command.Poem);
        }
    }

    /// <summary>The hero recites on the theme (call only when <see cref="PoemObstacle"/> is null); true when the poem wins.</summary>
    internal bool ComposePoem(Character hero, int poem)
    {
        PoemDef def = PoemDefs[poem];
        int region = LocationOf(hero);
        int court = CourtSeatedAt(region);
        int mine = PoetScore(hero, poem, Day);
        int theirs = CourtPoetScore(court, poem, Day);
        bool won = mine > theirs;
        int purse = 0;
        if (won)
        {
            hero.Fame += PoemFame;
            if (_factions[court].Silver >= PoemPurse)
            {
                _factions[court].Silver -= PoemPurse;
                hero.Silver += PoemPurse;
                purse = PoemPurse;
            }

            switch (def.Mood)
            {
                case "war":
                    if (ArmyLedBy(hero.Id) is { } army)
                    {
                        army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(WarPoemMorale));
                    }

                    break;
                case "court":
                    hero.Fame += 2;
                    break;
                default:
                    AddStress(hero, -5);
                    break;
            }
        }
        else
        {
            AddStress(hero, 2);
        }

        _poemsRecited.Add(new PoemRecited(hero.Id, def.Id, court, Day, won));
        _poemsRecited.Sort((a, b) => a.Hero != b.Hero ? a.Hero.CompareTo(b.Hero) : string.CompareOrdinal(a.Poem.Value, b.Poem.Value));
        _events.Add(new CampaignEvent(Tick, won ? CampaignEventKind.PoemWon : CampaignEventKind.PoemLost, region, mine, theirs, court, hero.Id, Value: poem, Amount: purse));
        return won;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WritePoetryHash(StateHasher hasher)
    {
        hasher.Add(_poemsRecited.Count);
        for (int i = 0; i < _poemsRecited.Count; i++)
        {
            PoemRecited poem = _poemsRecited[i];
            hasher.Add(poem.Hero);
            hasher.Add(poem.Poem.Value);
            hasher.Add(poem.Faction);
            hasher.Add(poem.Day);
            hasher.Add(poem.Won ? 1 : 0);
        }
    }

    private void SavePoetry(SimWriter writer)
    {
        writer.WriteInt32(_poemsRecited.Count);
        for (int i = 0; i < _poemsRecited.Count; i++)
        {
            PoemRecited poem = _poemsRecited[i];
            writer.WriteInt32(poem.Hero);
            writer.WriteString(poem.Poem.Value);
            writer.WriteInt32(poem.Faction);
            writer.WriteInt32(poem.Day);
            writer.WriteInt32(poem.Won ? 1 : 0);
        }
    }

    private void LoadPoetry(SimReader reader)
    {
        _poemsRecited.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var poem = ContentId.Parse(reader.ReadString());
            int faction = reader.ReadInt32();
            int day = reader.ReadInt32();
            bool won = reader.ReadInt32() != 0;
            _poemsRecited.Add(new PoemRecited(hero, poem, faction, day, won));
        }
    }
}
