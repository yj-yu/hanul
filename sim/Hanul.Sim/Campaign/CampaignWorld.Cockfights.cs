using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A fighting cock a hero owns: its line, strength now and at most, and its record in the pit.</summary>
public sealed class Rooster
{
    public int Id { get; init; }

    public int Owner { get; init; }

    /// <summary>Index of the bird's line in <see cref="CampaignWorld.FowlDefs"/>.</summary>
    public int Fowl { get; init; }

    public int Power { get; set; }

    /// <summary>The strength feeding can raise the bird to.</summary>
    public int Cap { get; set; }

    public int Wins { get; set; }

    public int Losses { get; set; }

    /// <summary>Day the bird was last fed, or -1.</summary>
    public int FedDay { get; set; } = -1;

    /// <summary>Day the bird last fought, or -1.</summary>
    public int FoughtDay { get; set; } = -1;

    /// <summary>Day the bird last sired or laid a brood, or -1.</summary>
    public int BredDay { get; set; } = -1;

    /// <summary>Generations of pit winners behind the bird (0 for one bought at market).</summary>
    public int Lineage { get; set; }
}

/// <summary>
/// 투계: every town with a market holds a cockpit on its market days (every <see cref="CockpitEvery"/> days, shifted by
/// the region). A hero buys a bird of a line the town's culture breeds, feeds it between market days to raise it toward
/// its line's cap, and on market day sets it against the pit's champion for a stake. The bird's score is its strength
/// plus luck from the hero, the bird and the day; the champion's comes from the region and the day, so no draw of the
/// world's random stream is spent. A win doubles the stake (and every third win brings renown); a loss costs the stake
/// and wounds the bird, which may die of it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>A town's cockpit opens every this many days.</summary>
    public const int CockpitEvery = 4;

    /// <summary>Most birds a hero keeps at once.</summary>
    public const int MaxRoosters = 3;

    /// <summary>Silver a feeding costs.</summary>
    public const int RoosterFeedCost = 3;

    /// <summary>Strength a feeding adds (up to the bird's cap).</summary>
    public const int RoosterFeedGain = 2;

    /// <summary>Days between feedings.</summary>
    public const int RoosterFeedEvery = 2;

    /// <summary>The least and most silver a hero may stake on a fight.</summary>
    public const int CockStakeMin = 5;

    /// <summary>The most silver a hero may stake on a fight.</summary>
    public const int CockStakeMax = 200;

    /// <summary>Luck on the bird's side runs 0 to this.</summary>
    public const int CockLuck = 20;

    /// <summary>The champion's base strength; its own luck runs 0 to <see cref="ChampionLuck"/>.</summary>
    public const int ChampionBase = 32;

    /// <summary>Luck on the champion's side runs 0 to this.</summary>
    public const int ChampionLuck = 30;

    /// <summary>Strength a beaten bird loses to its wounds.</summary>
    public const int CockWound = 4;

    private readonly List<Rooster> _roosters = new();
    private int _nextRoosterId = 1;
    private FowlDef[]? _fowlDefs;

    /// <summary>The fighting-cock lines, in content id order.</summary>
    public IReadOnlyList<FowlDef> FowlDefs => _fowlDefs ??= Content.Fowls.ToArray();

    /// <summary>Every living bird, by id.</summary>
    public IReadOnlyList<Rooster> Roosters => _roosters;

    /// <summary>The birds the hero keeps, by id.</summary>
    public IReadOnlyList<Rooster> RoostersOf(int hero)
    {
        var birds = new List<Rooster>();
        for (int i = 0; i < _roosters.Count; i++)
        {
            if (_roosters[i].Owner == hero)
            {
                birds.Add(_roosters[i]);
            }
        }

        return birds;
    }

    /// <summary>The bird with the id, or null.</summary>
    public Rooster? RoosterById(int id)
    {
        for (int i = 0; i < _roosters.Count; i++)
        {
            if (_roosters[i].Id == id)
            {
                return _roosters[i];
            }
        }

        return null;
    }

    /// <summary>True when the region's cockpit is open on the day.</summary>
    public bool IsCockpitDay(int region, int day) => region >= 0 && ((day + region) % CockpitEvery) == 0;

    /// <summary>Days until the region's next market day (0 when today is one).</summary>
    public int DaysToCockpit(int region, int day)
    {
        int wait = 0;
        while (!IsCockpitDay(region, day + wait) && wait < CockpitEvery)
        {
            wait++;
        }

        return wait;
    }

    /// <summary>The lines sold at the region's cockpit (indices into <see cref="FowlDefs"/>); empty without a held town.</summary>
    public IReadOnlyList<int> FowlsAt(int region)
    {
        var lines = new List<int>();
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return lines;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        for (int i = 0; i < FowlDefs.Count; i++)
        {
            if (FowlDefs[i].Cultures.Count == 0 || FowlDefs[i].Cultures.Contains(culture))
            {
                lines.Add(i);
            }
        }

        return lines;
    }

    /// <summary>The line the hero would buy with <paramref name="fowl"/> (-1 for the strongest they can afford), or -1.</summary>
    public int FowlToBuy(Character hero, int fowl)
    {
        ArgumentNullException.ThrowIfNull(hero);
        IReadOnlyList<int> lines = FowlsAt(LocationOf(hero));
        if (fowl >= 0)
        {
            return lines.Contains(fowl) ? fowl : -1;
        }

        int best = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            FowlDef def = FowlDefs[lines[i]];
            if (def.Price <= hero.Silver && (best < 0 || def.Power + def.Growth > FowlDefs[best].Power + FowlDefs[best].Growth))
            {
                best = lines[i];
            }
        }

        return best >= 0 ? best : (lines.Count > 0 ? lines[0] : -1);
    }

    /// <summary>Why the hero cannot buy a bird of the line now ("dead", "place", "full", "silver"), or null.</summary>
    public string? BuyRoosterObstacle(Character hero, int fowl)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        // The departure region is retained during travel, but its market is not accessible.
        if (hero.TravelTo >= 0)
        {
            return "place";
        }

        int line = FowlToBuy(hero, fowl);
        if (line < 0)
        {
            return "place";
        }

        if (RoostersOf(hero.Id).Count >= MaxRoosters)
        {
            return "full";
        }

        return hero.Silver < FowlDefs[line].Price ? "silver" : null;
    }

    /// <summary>Why the hero cannot feed the bird now ("dead", "none", "fed", "full", "silver"), or null.</summary>
    public string? FeedRoosterObstacle(Character hero, int rooster)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        Rooster? bird = RoosterById(rooster);
        if (bird is null || bird.Owner != hero.Id)
        {
            return "none";
        }

        if (bird.FedDay >= 0 && Day - bird.FedDay < RoosterFeedEvery)
        {
            return "fed";
        }

        if (bird.Power >= bird.Cap)
        {
            return "full";
        }

        return hero.Silver < RoosterFeedCost ? "silver" : null;
    }

    /// <summary>Why the hero cannot set the bird into the pit now ("dead", "none", "place", "closed", "fought", "stake", "silver"), or null.</summary>
    public string? FightRoosterObstacle(Character hero, int rooster, int stake)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        Rooster? bird = RoosterById(rooster);
        if (bird is null || bird.Owner != hero.Id)
        {
            return "none";
        }

        int region = LocationOf(hero);
        if (hero.TravelTo >= 0 || FowlsAt(region).Count == 0)
        {
            return "place";
        }

        if (!IsCockpitDay(region, Day))
        {
            return "closed";
        }

        if (bird.FoughtDay == Day)
        {
            return "fought";
        }

        if (stake < CockStakeMin || stake > CockStakeMax)
        {
            return "stake";
        }

        return hero.Silver < stake ? "silver" : null;
    }

    /// <summary>The bird's score in the pit on the day.</summary>
    public int RoosterScore(Rooster bird, int hero, int day)
    {
        ArgumentNullException.ThrowIfNull(bird);
        return bird.Power + (int)((((long)hero * 3) + ((long)bird.Id * 11) + ((long)day * 7)) % (CockLuck + 1));
    }

    /// <summary>The region's champion's score on the day.</summary>
    public int ChampionScore(int region, int day) =>
        ChampionBase + (int)((((long)region * 7) + ((long)day * 3) + 5) % (ChampionLuck + 1));

    private void BuyRoosterCommanded(BuyRoosterCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && BuyRoosterObstacle(hero, command.Fowl) is null)
        {
            BuyRooster(hero, FowlToBuy(hero, command.Fowl));
        }
    }

    private void FeedRoosterCommanded(FeedRoosterCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && FeedRoosterObstacle(hero, command.Rooster) is null)
        {
            FeedRooster(hero, RoosterById(command.Rooster)!);
        }
    }

    private void FightRoosterCommanded(FightRoosterCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && FightRoosterObstacle(hero, command.Rooster, command.Stake) is null)
        {
            FightRooster(hero, RoosterById(command.Rooster)!, command.Stake);
        }
    }

    /// <summary>The hero buys a bird of the line (call only when <see cref="BuyRoosterObstacle"/> is null).</summary>
    internal Rooster BuyRooster(Character hero, int fowl)
    {
        FowlDef def = FowlDefs[fowl];
        hero.Silver -= def.Price;
        var bird = new Rooster { Id = _nextRoosterId++, Owner = hero.Id, Fowl = fowl, Power = def.Power, Cap = def.Power + def.Growth };
        _roosters.Add(bird);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoosterBought, LocationOf(hero), bird.Id, -1, hero.Faction, hero.Id, Value: fowl, Amount: def.Price));
        return bird;
    }

    /// <summary>The hero feeds the bird (call only when <see cref="FeedRoosterObstacle"/> is null).</summary>
    internal void FeedRooster(Character hero, Rooster bird)
    {
        hero.Silver -= RoosterFeedCost;
        bird.Power = Math.Min(bird.Cap, bird.Power + RoosterFeedGain);
        bird.FedDay = Day;
    }

    /// <summary>The bird fights the pit's champion for the stake (call only when <see cref="FightRoosterObstacle"/> is null); true on a win.</summary>
    internal bool FightRooster(Character hero, Rooster bird, int stake)
    {
        int region = LocationOf(hero);
        int mine = RoosterScore(bird, hero.Id, Day);
        int theirs = ChampionScore(region, Day);
        bird.FoughtDay = Day;
        if (mine > theirs)
        {
            hero.Silver += stake;
            bird.Wins++;
            if (bird.Wins % 3 == 0)
            {
                hero.Fame += 1;
            }

            AddStress(hero, -2);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CockfightWon, region, bird.Id, theirs, hero.Faction, hero.Id, Value: bird.Fowl, Amount: stake));
            return true;
        }

        hero.Silver -= stake;
        bird.Losses++;
        bird.Power = Math.Max(1, bird.Power - CockWound);
        AddStress(hero, 2);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CockfightLost, region, bird.Id, theirs, hero.Faction, hero.Id, Value: bird.Fowl, Amount: stake));
        if (((bird.Id * 5) + Day + bird.Losses) % 6 == 0 || bird.Power < FowlDefs[bird.Fowl].Power - 10)
        {
            _roosters.Remove(bird);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoosterDied, region, bird.Id, -1, hero.Faction, hero.Id, Value: bird.Fowl, Amount: bird.Wins));
        }

        return false;
    }

    /// <summary>A dead hero's birds go with them.</summary>
    private void DropDeadOwnersRoosters()
    {
        for (int i = _roosters.Count - 1; i >= 0; i--)
        {
            Character? owner = CharacterById(_roosters[i].Owner);
            if (owner is null || !owner.IsAlive)
            {
                _roosters.RemoveAt(i);
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteCockfightHash(StateHasher hasher)
    {
        hasher.Add(_nextRoosterId);
        hasher.Add(_roosters.Count);
        for (int i = 0; i < _roosters.Count; i++)
        {
            Rooster bird = _roosters[i];
            hasher.Add(bird.Id);
            hasher.Add(bird.Owner);
            hasher.Add(bird.Fowl);
            hasher.Add(bird.Power);
            hasher.Add(bird.Cap);
            hasher.Add(bird.Wins);
            hasher.Add(bird.Losses);
            hasher.Add(bird.FedDay);
            hasher.Add(bird.FoughtDay);
            hasher.Add(bird.BredDay);
            hasher.Add(bird.Lineage);
        }
    }

    private void SaveCockfights(SimWriter writer)
    {
        writer.WriteInt32(_nextRoosterId);
        writer.WriteInt32(_roosters.Count);
        for (int i = 0; i < _roosters.Count; i++)
        {
            Rooster bird = _roosters[i];
            writer.WriteInt32(bird.Id);
            writer.WriteInt32(bird.Owner);
            writer.WriteInt32(bird.Fowl);
            writer.WriteInt32(bird.Power);
            writer.WriteInt32(bird.Cap);
            writer.WriteInt32(bird.Wins);
            writer.WriteInt32(bird.Losses);
            writer.WriteInt32(bird.FedDay);
            writer.WriteInt32(bird.FoughtDay);
            writer.WriteInt32(bird.BredDay);
            writer.WriteInt32(bird.Lineage);
        }
    }

    private void LoadCockfights(SimReader reader)
    {
        _roosters.Clear();
        _nextRoosterId = reader.ReadInt32();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var bird = new Rooster { Id = reader.ReadInt32(), Owner = reader.ReadInt32(), Fowl = reader.ReadInt32() };
            bird.Power = reader.ReadInt32();
            bird.Cap = reader.ReadInt32();
            bird.Wins = reader.ReadInt32();
            bird.Losses = reader.ReadInt32();
            bird.FedDay = reader.ReadInt32();
            bird.FoughtDay = reader.ReadInt32();
            bird.BredDay = reader.ReadInt32();
            bird.Lineage = reader.ReadInt32();
            _roosters.Add(bird);
        }
    }
}
