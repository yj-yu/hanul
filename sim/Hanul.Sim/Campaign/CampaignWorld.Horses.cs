using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>One horse of someone's stable: its line, its gifts, its parents and whether a foal is on the way.</summary>
public sealed class Horse
{
    public int Id { get; init; }

    public int Owner { get; set; }

    public ContentId Breed { get; init; }

    public bool Mare { get; init; }

    public int Speed { get; init; }

    public int Stamina { get; init; }

    public int BornDay { get; init; }

    /// <summary>The sire's id, or -1 for a horse bought at a fair.</summary>
    public int Sire { get; init; } = -1;

    /// <summary>The dam's id, or -1 for a horse bought at a fair.</summary>
    public int Dam { get; init; } = -1;

    /// <summary>Generations bred in the stable: 0 for a horse bought at a fair.</summary>
    public int Generation { get; init; }

    /// <summary>The day a mare in foal gives birth, or -1.</summary>
    public int FoalDue { get; set; } = -1;

    /// <summary>The stallion that sired the foal on the way, or -1.</summary>
    public int FoalSire { get; set; } = -1;

    /// <summary>Speed and half the stamina: how a horse is ranked in a stable and on the course.</summary>
    public int Worth => Speed + (Stamina / 2);
}

/// <summary>
/// 명마 기르기: a hero buys horses of the lines the local fair sells (the culture of the land's holder), keeps up to
/// <see cref="MaxHorses"/>, and pairs their best grown stallion and mare for a fee; the foal comes after
/// <see cref="FoalDays"/> days with the mean of its parents' gifts and a little luck, so a line bred with care outruns
/// anything sold at a fair. The best grown horse carries its owner: a lone rider's ride over land is shortened by its
/// speed. Every <see cref="RaceEvery"/> days, on a day of its own, each court runs a race at its seat; a hero standing
/// there with a grown horse rides against local horses for the court's prize. Only a birth draws from the world's
/// random stream; buying, riding and racing are settled by the gifts, the day and the horses.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Horses one person keeps at most.</summary>
    public const int MaxHorses = 4;

    /// <summary>Days from pairing to the foal.</summary>
    public const int FoalDays = 24;

    /// <summary>Days until a foal is grown and can be ridden, raced or bred.</summary>
    public const int HorseGrowDays = 40;

    /// <summary>Silver to pair a stallion and a mare.</summary>
    public const int BreedFee = 15;

    /// <summary>Highest gift a horse can be born with.</summary>
    public const int MaxHorseGift = 120;

    /// <summary>Days between one court's races.</summary>
    public const int RaceEvery = 30;

    /// <summary>Local horses in a race besides the hero's.</summary>
    public const int RaceField = 3;

    /// <summary>Highest bonus the day's luck adds to a runner.</summary>
    public const int RaceLuck = 24;

    /// <summary>The winner's prize, paid by the court.</summary>
    public const int RacePrize = 50;

    /// <summary>The runner-up's prize, paid by the court.</summary>
    public const int RaceSecondPrize = 15;

    /// <summary>Renown for winning a race.</summary>
    public const int RaceFame = 4;

    private readonly List<Horse> _horses = new();
    private int _nextHorseId;
    private BreedDef[]? _breedDefs;

    /// <summary>The horse lines of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<BreedDef> BreedDefs => _breedDefs ??= Content.Breeds.ToArray();

    /// <summary>Every horse ever foaled or sold, in id order (a sold-off horse has no owner).</summary>
    public IReadOnlyList<Horse> Horses => _horses;

    /// <summary>Index of a line in <see cref="BreedDefs"/>, or -1.</summary>
    public int BreedIndexOf(ContentId id)
    {
        for (int i = 0; i < BreedDefs.Count; i++)
        {
            if (BreedDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The horse with the id, or null.</summary>
    public Horse? HorseById(int id) => id >= 0 && id < _horses.Count ? _horses[id] : null;

    /// <summary>True when the horse is old enough to ride, race and breed on the day.</summary>
    public bool IsGrown(Horse horse, int day) => day - horse.BornDay >= HorseGrowDays;

    /// <summary>The person's horses, in id order.</summary>
    public List<Horse> StableOf(int person)
    {
        var stable = new List<Horse>();
        for (int i = 0; i < _horses.Count; i++)
        {
            if (_horses[i].Owner == person)
            {
                stable.Add(_horses[i]);
            }
        }

        return stable;
    }

    /// <summary>The horse the person rides: their best grown one (ties to the lower id), or null.</summary>
    public Horse? MountOf(int person)
    {
        Horse? best = null;
        for (int i = 0; i < _horses.Count; i++)
        {
            Horse horse = _horses[i];
            if (horse.Owner == person && IsGrown(horse, Day) && (best is null || horse.Worth > best.Worth))
            {
                best = horse;
            }
        }

        return best;
    }

    /// <summary>The lines the fair of the region sells: those of its holder's culture and those sold everywhere, in id order.</summary>
    public List<int> BreedsSoldAt(int region)
    {
        var sold = new List<int>();
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return sold;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        for (int i = 0; i < BreedDefs.Count; i++)
        {
            if (BreedDefs[i].Cultures.Count == 0 || BreedDefs[i].Cultures.Contains(culture))
            {
                sold.Add(i);
            }
        }

        return sold;
    }

    /// <summary>The best line the person can afford at the fair where they stand, or -1.</summary>
    public int BestBreedFor(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int best = -1;
        foreach (int index in BreedsSoldAt(LocationOf(person)))
        {
            BreedDef def = BreedDefs[index];
            if (def.Price <= person.Silver && (best < 0 || def.Speed + (def.Stamina / 2) > BreedDefs[best].Speed + (BreedDefs[best].Stamina / 2)))
            {
                best = index;
            }
        }

        return best;
    }

    /// <summary>Why the person cannot buy a horse of the line ("dead", "place", "full", "silver"), or null when they can.</summary>
    public string? HorseBuyObstacle(Character person, int breed)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive || person.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (breed < 0 || breed >= BreedDefs.Count || !BreedsSoldAt(LocationOf(person)).Contains(breed))
        {
            return "place";
        }

        if (StableOf(person.Id).Count >= MaxHorses)
        {
            return "full";
        }

        return person.Silver < BreedDefs[breed].Price ? "silver" : null;
    }

    /// <summary>The pair the person would breed: their best grown stallion and best grown mare not in foal, or nulls.</summary>
    public (Horse? Stallion, Horse? Mare) BreedingPairOf(int person)
    {
        Horse? stallion = null;
        Horse? mare = null;
        for (int i = 0; i < _horses.Count; i++)
        {
            Horse horse = _horses[i];
            if (horse.Owner != person || !IsGrown(horse, Day))
            {
                continue;
            }

            if (horse.Mare)
            {
                if (horse.FoalDue < 0 && (mare is null || horse.Worth > mare.Worth))
                {
                    mare = horse;
                }
            }
            else if (stallion is null || horse.Worth > stallion.Worth)
            {
                stallion = horse;
            }
        }

        return (stallion, mare);
    }

    /// <summary>Why the person cannot pair horses now ("dead", "pair", "full", "silver"), or null when they can.</summary>
    public string? BreedObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive || person.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        (Horse? stallion, Horse? mare) = BreedingPairOf(person.Id);
        if (stallion is null || mare is null)
        {
            return "pair";
        }

        int expected = 0;
        foreach (Horse horse in StableOf(person.Id))
        {
            expected += horse.FoalDue >= 0 ? 2 : 1;
        }

        if (expected >= MaxHorses)
        {
            return "full";
        }

        return person.Silver < BreedFee ? "silver" : null;
    }

    /// <summary>Ticks a lone rider needs for a link once their horse carries them: shortened by its speed over land.</summary>
    public int MountedTicks(Character rider, int from, int to, int ticks)
    {
        ArgumentNullException.ThrowIfNull(rider);
        if (_sea[from] || _sea[to] || MountOf(rider.Id) is not { } horse)
        {
            return ticks;
        }

        return Math.Max(TicksPerHour, ticks * 100 / (100 + (horse.Speed / 2)));
    }

    private void BuyHorseCommanded(BuyHorseCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null)
        {
            return;
        }

        int breed = command.Breed >= 0 ? command.Breed : BestBreedFor(hero);
        if (HorseBuyObstacle(hero, breed) is null)
        {
            BuyHorse(hero, breed, command.Mare);
        }
    }

    /// <summary>The person buys a grown horse of the line at the fair (call only when <see cref="HorseBuyObstacle"/> is null).</summary>
    internal Horse BuyHorse(Character person, int breed, bool mare)
    {
        BreedDef def = BreedDefs[breed];
        person.Silver -= def.Price;
        var horse = new Horse
        {
            Id = _nextHorseId++, Owner = person.Id, Breed = def.Id, Mare = mare, Speed = def.Speed, Stamina = def.Stamina,
            BornDay = Day - (HorseGrowDays * 2),
        };
        _horses.Add(horse);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HorseBought, LocationOf(person), horse.Id, -1, person.Faction, person.Id, Value: breed, Amount: def.Price));
        return horse;
    }

    private void BreedHorsesCommanded(BreedHorsesCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && BreedObstacle(hero) is null)
        {
            PairHorses(hero);
        }
    }

    /// <summary>The person pairs their best stallion and mare (call only when <see cref="BreedObstacle"/> is null).</summary>
    internal Horse PairHorses(Character person)
    {
        (Horse? stallion, Horse? mare) = BreedingPairOf(person.Id);
        person.Silver -= BreedFee;
        mare!.FoalDue = Day + FoalDays;
        mare.FoalSire = stallion!.Id;
        return mare;
    }

    private void HorsesDaily()
    {
        for (int i = 0; i < _horses.Count; i++)
        {
            Horse dam = _horses[i];
            if (dam.FoalDue < 0 || dam.FoalDue > Day)
            {
                continue;
            }

            Horse? sire = HorseById(dam.FoalSire);
            dam.FoalDue = -1;
            dam.FoalSire = -1;
            Character? owner = CharacterById(dam.Owner);
            if (sire is null || owner is null || !owner.IsAlive)
            {
                continue;
            }

            int speed = Math.Clamp(((sire.Speed + dam.Speed) / 2) + Random.NextInt(13) - 4, 0, MaxHorseGift);
            int stamina = Math.Clamp(((sire.Stamina + dam.Stamina) / 2) + Random.NextInt(13) - 4, 0, MaxHorseGift);
            bool filly = Random.NextInt(2) == 0;
            var foal = new Horse
            {
                Id = _nextHorseId++, Owner = owner.Id, Breed = dam.Breed, Mare = filly, Speed = speed, Stamina = stamina, BornDay = Day,
                Sire = sire.Id, Dam = dam.Id, Generation = Math.Max(sire.Generation, dam.Generation) + 1,
            };
            _horses.Add(foal);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FoalBorn, LocationOf(owner), foal.Id, -1, owner.Faction, owner.Id, Value: BreedIndexOf(dam.Breed), Amount: foal.Worth));
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            if (IsRaceDay(f, Day))
            {
                RunRaces(f);
            }
        }

        RefundStaleRaceBets();
    }

    /// <summary>True when the court runs a race at its seat on the day.</summary>
    public bool IsRaceDay(int faction, int day) => faction >= 0 && day >= HorseGrowDays / 4 && (day + (faction * 11)) % RaceEvery == 0;

    /// <summary>The local runners of the court's race on the day: (line, speed, stamina) of each.</summary>
    public List<(int Breed, int Speed, int Stamina)> RaceFieldOf(int faction, int day)
    {
        var field = new List<(int, int, int)>();
        int seat = CapitalOf(faction);
        List<int> sold = BreedsSoldAt(seat);
        if (sold.Count == 0)
        {
            return field;
        }

        for (int i = 0; i < RaceField; i++)
        {
            int breed = sold[(day + faction + (i * 5)) % sold.Count];
            BreedDef def = BreedDefs[breed];
            field.Add((breed, def.Speed + (((day * 7) + (i * 13) + faction) % 16), def.Stamina + (((day * 3) + (i * 11) + faction) % 16)));
        }

        return field;
    }

    /// <summary>A runner's score in the race: speed, half the stamina and the day's luck for that runner.</summary>
    public static int RaceScore(int speed, int stamina, int day, int key) => speed + (stamina / 2) + ((((day * 13) + (key * 7)) % (RaceLuck + 1) + (RaceLuck + 1)) % (RaceLuck + 1));

    private void RunRaces(int f)
    {
        int seat = CapitalOf(f);
        if (seat < 0)
        {
            return;
        }

        List<(int Breed, int Speed, int Stamina)> field = RaceFieldOf(f, Day);
        if (field.Count == 0)
        {
            return;
        }

        int bestRider = int.MinValue;
        for (int p = 0; p < _people.Count; p++)
        {
            Character rider = _people[p];
            if (!rider.IsAlive || !IsHero(rider.Id) || LocationOf(rider) != seat || rider.Post is CharacterPost.Prisoner
                || (rider.Faction >= 0 && rider.Faction != f && AtWar(rider.Faction, f)) || MountOf(rider.Id) is not { } horse)
            {
                continue;
            }

            int score = RaceScore(horse.Speed, horse.Stamina, Day, horse.Id) + OmenRace(rider.Id);
            bestRider = Math.Max(bestRider, score);
            int place = 1;
            for (int i = 0; i < field.Count; i++)
            {
                if (RaceScore(field[i].Speed, field[i].Stamina, Day, 1000 + i) > score)
                {
                    place++;
                }
            }

            int prize = place switch
            {
                1 => RacePrize,
                2 => RaceSecondPrize,
                _ => 0,
            };
            prize = Math.Min(prize, Math.Max(0, _factions[f].Silver));
            _factions[f].Silver -= prize;
            rider.Silver += prize;
            if (place == 1)
            {
                rider.Fame += RaceFame;
                AddStress(rider, -3);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HorseRaceRun, seat, horse.Id, -1, f, rider.Id, Value: place, Amount: prize));
        }

        SettleRaceBets(f, field, bestRider);
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteHorseHash(StateHasher hasher)
    {
        hasher.Add(_nextHorseId);
        hasher.Add(_horses.Count);
        for (int i = 0; i < _horses.Count; i++)
        {
            Horse h = _horses[i];
            hasher.Add(h.Id);
            hasher.Add(h.Owner);
            hasher.Add(h.Breed.Value);
            hasher.Add(h.Mare ? 1 : 0);
            hasher.Add(h.Speed);
            hasher.Add(h.Stamina);
            hasher.Add(h.BornDay);
            hasher.Add(h.Sire);
            hasher.Add(h.Dam);
            hasher.Add(h.Generation);
            hasher.Add(h.FoalDue);
            hasher.Add(h.FoalSire);
        }
    }

    private void SaveHorses(SimWriter writer)
    {
        writer.WriteInt32(_nextHorseId);
        writer.WriteInt32(_horses.Count);
        for (int i = 0; i < _horses.Count; i++)
        {
            Horse h = _horses[i];
            writer.WriteInt32(h.Id);
            writer.WriteInt32(h.Owner);
            writer.WriteString(h.Breed.Value);
            writer.WriteInt32(h.Mare ? 1 : 0);
            writer.WriteInt32(h.Speed);
            writer.WriteInt32(h.Stamina);
            writer.WriteInt32(h.BornDay);
            writer.WriteInt32(h.Sire);
            writer.WriteInt32(h.Dam);
            writer.WriteInt32(h.Generation);
            writer.WriteInt32(h.FoalDue);
            writer.WriteInt32(h.FoalSire);
        }
    }

    private void LoadHorses(SimReader reader)
    {
        _horses.Clear();
        _nextHorseId = reader.ReadInt32();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int owner = reader.ReadInt32();
            var breed = ContentId.Parse(reader.ReadString());
            bool mare = reader.ReadInt32() != 0;
            int speed = reader.ReadInt32();
            int stamina = reader.ReadInt32();
            int born = reader.ReadInt32();
            int sire = reader.ReadInt32();
            int dam = reader.ReadInt32();
            int generation = reader.ReadInt32();
            int due = reader.ReadInt32();
            int foalSire = reader.ReadInt32();
            _horses.Add(new Horse
            {
                Id = id, Owner = owner, Breed = breed, Mare = mare, Speed = speed, Stamina = stamina, BornDay = born, Sire = sire, Dam = dam,
                Generation = generation, FoalDue = due, FoalSire = foalSire,
            });
        }
    }
}
