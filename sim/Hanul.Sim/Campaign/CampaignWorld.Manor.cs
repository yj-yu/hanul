using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Manors (장원): the lord's own estate as a grid of placed buildings, the named commoners who live and work there,
/// the chains that turn grain into cakes and ore into blades, the mood that brings people in or drives them away,
/// soldiers raised from the households and officers raised from the talented, and a ring of walls that holds the
/// region. Manors draw from their own random stream so they never shift the draws of the rest of the world.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>People each soldier stands for when the manor goes to war.</summary>
    public const int MenPerSoldier = 5;

    /// <summary>Silver a hero pays for a holding of their own.</summary>
    public const int HoldingPrice = 300;

    /// <summary>Silver a court pays to lay out a manor on crown land.</summary>
    public const int CrownManorPrice = 150;

    /// <summary>Silver it costs to raise a commoner into the court.</summary>
    public const int PromotionPrice = 60;

    /// <summary>A commoner is fit for office with one talent this high, or talents this high together.</summary>
    public const int PromotionTalent = 14;

    public const int PromotionTalents = 33;

    /// <summary>Most commoners a manor can hold, whatever its houses.</summary>
    public const int MaxManorPeople = 240;

    private const ulong ManorStream = 0x4D414E4F525F4C41UL;

    private EstateDef[] _estateDefs = Array.Empty<EstateDef>();
    private WareDef[] _wareDefs = Array.Empty<WareDef>();
    private readonly Dictionary<ContentId, int> _estateIndex = new();
    private readonly Dictionary<ContentId, int> _wareIndex = new();
    private readonly List<Manor> _manors = new();
    private int[] _manorAt = Array.Empty<int>();
    private readonly Dictionary<int, ManorDefense> _defenseCache = new();
    private DeterministicRandom _manorRandom = new(ManorStream);

    public IReadOnlyList<EstateDef> EstateList => _estateDefs;

    public IReadOnlyList<WareDef> WareList => _wareDefs;

    public IReadOnlyList<Manor> Manors => _manors;

    public int EstateIndexOf(ContentId id) => _estateIndex.TryGetValue(id, out int i) ? i : -1;

    public int WareIndexOf(ContentId id) => _wareIndex.TryGetValue(id, out int i) ? i : -1;

    /// <summary>The manor in a region, or null.</summary>
    public Manor? ManorAt(int region) =>
        region >= 0 && region < _manorAt.Length && _manorAt[region] >= 0 ? _manors[_manorAt[region]] : null;

    public Manor? ManorById(int id) => id >= 0 && id < _manors.Count ? _manors[id] : null;

    /// <summary>Manors a person is lord of, in id order.</summary>
    public IEnumerable<Manor> ManorsOf(int person)
    {
        for (int i = 0; i < _manors.Count; i++)
        {
            if (_manors[i].Lord == person && person >= 0)
            {
                yield return _manors[i];
            }
        }
    }

    // ---------------------------------------------------------------- setup

    private void InitManors()
    {
        _estateDefs = _content.Estates.ToArray();
        _wareDefs = _content.Wares.ToArray();
        for (int i = 0; i < _estateDefs.Length; i++)
        {
            _estateIndex[_estateDefs[i].Id] = i;
        }

        for (int i = 0; i < _wareDefs.Length; i++)
        {
            _wareIndex[_wareDefs[i].Id] = i;
        }

        InitManorHarmony();
        _manorRandom = new DeterministicRandom(Seed ^ ManorStream);
        _manorAt = new int[_regions.Length];
        Array.Fill(_manorAt, -1);
        if (HallIndex < 0)
        {
            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            int seat = CapitalOf(f);
            if (seat >= 0 && _manorAt[seat] < 0 && _regionData[seat].Kind == RegionKind.Land)
            {
                Manor manor = NewManor(seat, ManorKind.Seat, -1);
                manor.Steward = true;
                LayOutSeat(manor);
            }
        }
    }

    /// <summary>Index of the lord's hall among the estates, -1 when the content has none.</summary>
    public int HallIndex
    {
        get
        {
            for (int i = 0; i < _estateDefs.Length; i++)
            {
                if (_estateDefs[i].Category == EstateCategory.Hall)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    private Manor NewManor(int region, ManorKind kind, int holder)
    {
        string culture = _regions[region].Owner >= 0 ? _factions[_regions[region].Owner].Culture.Value : _regionData[region].Culture.Value;
        if (holder >= 0 && CharacterById(holder) is Character person)
        {
            culture = person.Culture.Value;
        }

        var manor = new Manor(_manors.Count, region, kind, culture, _wareDefs.Length)
        {
            Holder = holder,
            FoundedDay = Day,
        };
        _manors.Add(manor);
        _manorAt[region] = manor.Id;
        int hallX = Math.Max(2, UsableWidth(manor) / 2 - 2);
        StandUp(manor, HallIndex, hallX, 6);
        manor.Lord = ResolveLord(manor);
        _defenseCache.Remove(manor.Id);
        return manor;
    }

    /// <summary>The start of a court's seat: houses, a field and an orchard, a granary, timber, and a dozen people at work.</summary>
    private void LayOutSeat(Manor manor)
    {
        void Put(string name, int x, int y)
        {
            int e = EstateIndexOf(ContentId.Parse("core:estate/" + name));
            if (e >= 0 && FitObstacle(manor, e, x, y) is null)
            {
                StandUp(manor, e, x, y);
            }
        }

        Put("house", 2, 2);
        Put("house", 4, 2);
        Put("granary", 7, 2);
        Put("woodcutter", 10, 5);
        Put("grain_farm", 2, 10);
        Put("orchard", 7, 10);
        Put("well", 10, 9);
        AddWare(manor, "core:ware/fruit", 30);
        AddWare(manor, "core:ware/bread", 20);
        AddWare(manor, "core:ware/wood", 30);
        AddWare(manor, "core:ware/stone", 10);
        for (int i = 0; i < 12; i++)
        {
            Arrive(manor);
        }

        StaffVacancies(manor);
    }

    private void AddWare(Manor manor, string id, int amount)
    {
        int w = WareIndexOf(ContentId.Parse(id));
        if (w >= 0)
        {
            manor.Stores[w] += amount;
        }
    }

    private ManorBuilding StandUp(Manor manor, int estate, int x, int y)
    {
        var building = new ManorBuilding(manor.NextBuilding++, estate, x, y);
        manor.Buildings.Add(building);
        _defenseCache.Remove(manor.Id);
        return building;
    }

    // ---------------------------------------------------------------- the grid

    /// <summary>Columns of the grid the manor may build on: fourteen in a hamlet, two more a level, all of them in a city.</summary>
    public int UsableWidth(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int development = _regionRealm.Length == 0 ? 1 : _regionRealm[manor.Region].Development;
        return Math.Clamp(12 + development * 2, 14, Manor.GridWidth);
    }

    /// <summary>Building id on every tile of the grid (row by row), -1 where it is free.</summary>
    public int[] ManorCells(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        var cells = new int[Manor.GridWidth * Manor.GridHeight];
        Array.Fill(cells, -1);
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            EstateDef def = _estateDefs[b.Estate];
            for (int y = b.Y; y < b.Y + def.Height; y++)
            {
                for (int x = b.X; x < b.X + def.Width; x++)
                {
                    cells[y * Manor.GridWidth + x] = b.Id;
                }
            }
        }

        return cells;
    }

    /// <summary>Whether a building of the kind fits at (x, y): on the usable grid, on free tiles, on fitting ground; null when it does.</summary>
    public string? FitObstacle(Manor manor, int estate, int x, int y, int[]? cells = null)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (estate < 0 || estate >= _estateDefs.Length)
        {
            return ManorObstacle.Place;
        }

        EstateDef def = _estateDefs[estate];
        int width = UsableWidth(manor);
        if (x < 0 || y < 0 || x + def.Width > width || y + def.Height > Manor.GridHeight)
        {
            return ManorObstacle.Place;
        }

        cells ??= ManorCells(manor);
        for (int cy = y; cy < y + def.Height; cy++)
        {
            for (int cx = x; cx < x + def.Width; cx++)
            {
                if (cells[cy * Manor.GridWidth + cx] >= 0)
                {
                    return ManorObstacle.Taken;
                }
            }
        }

        Region data = _regionData[manor.Region];
        if (def.Needs.Count > 0 && !def.Needs.Contains(data.Terrain) && !(def.Port && data.Port))
        {
            return ManorObstacle.Ground;
        }

        if (_regionRealm.Length > 0 && _regionRealm[manor.Region].Development < def.MinDevelopment)
        {
            return ManorObstacle.Development;
        }

        if (def.Unique && CountOf(manor, estate, standingOnly: false) > 0)
        {
            return ManorObstacle.Unique;
        }

        return null;
    }

    /// <summary>Whether the lord could place the building now: it fits and they can pay; null when they can.</summary>
    public string? PlaceObstacle(Manor manor, int estate, int x, int y)
    {
        string? fit = FitObstacle(manor, estate, x, y);
        if (fit is not null)
        {
            return fit;
        }

        EstateDef def = _estateDefs[estate];
        if (PurseOf(manor) < def.Silver)
        {
            return ManorObstacle.Silver;
        }

        foreach (WareAmount cost in def.Wares)
        {
            if (manor.Stores[WareIndexOf(cost.Ware)] < cost.Amount)
            {
                return ManorObstacle.Wares;
            }
        }

        return null;
    }

    public int CountOf(Manor manor, int estate, bool standingOnly = true)
    {
        int n = 0;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            if (manor.Buildings[i].Estate == estate && (!standingOnly || manor.Buildings[i].Standing))
            {
                n++;
            }
        }

        return n;
    }

    // ---------------------------------------------------------------- numbers the screens and the world read

    public int HousingOf(Manor manor) => Sum(manor, d => d.Housing);

    public int GarrisonCapOf(Manor manor) => Sum(manor, d => d.Garrison);

    /// <summary>Most of each store the manor can keep: granary food, storehouse goods, armoury arms.</summary>
    public int StoreCapOf(Manor manor, WareStore store) => store switch
    {
        WareStore.Food => Sum(manor, d => d.StoreFood),
        WareStore.Goods => Sum(manor, d => d.StoreGoods),
        _ => Sum(manor, d => d.StoreArms),
    };

    public int StoredIn(Manor manor, WareStore store)
    {
        int n = 0;
        for (int w = 0; w < _wareDefs.Length; w++)
        {
            if (_wareDefs[w].Store == store)
            {
                n += manor.Stores[w];
            }
        }

        return n;
    }

    private int Sum(Manor manor, Func<EstateDef, int> stat)
    {
        int n = 0;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            if (manor.Buildings[i].Standing)
            {
                n += stat(_estateDefs[manor.Buildings[i].Estate]);
            }
        }

        return n;
    }

    public int WorkersAt(Manor manor, int building)
    {
        int n = 0;
        for (int i = 0; i < manor.People.Count; i++)
        {
            if (manor.People[i].Job == CommonerJob.Worker && manor.People[i].Work == building)
            {
                n++;
            }
        }

        return n;
    }

    public int SoldiersOf(Manor manor)
    {
        int n = 0;
        for (int i = 0; i < manor.People.Count; i++)
        {
            if (manor.People[i].Job == CommonerJob.Soldier)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>Food the people want a day at the manor's ration: a quarter unit each at half, half at normal, three quarters at extra.</summary>
    public int FoodNeedOf(Manor manor) => (manor.People.Count * (int)manor.Ration + 3) / 4;

    public int FoodStoredOf(Manor manor)
    {
        int n = 0;
        for (int w = 0; w < _wareDefs.Length; w++)
        {
            if (_wareDefs[w].Kind == WareKind.Food)
            {
                n += manor.Stores[w];
            }
        }

        return n;
    }

    /// <summary>The silver the lord pays from: the treasury for a seat or crown land, their own purse for a fief or holding.</summary>
    public int PurseOf(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (manor.Kind is ManorKind.Seat or ManorKind.Crown)
        {
            int owner = _regions[manor.Region].Owner;
            return owner >= 0 ? _factions[owner].Silver : 0;
        }

        return CharacterById(manor.Lord)?.Silver ?? 0;
    }

    /// <summary>Net silver the seat and crown manors of a court paid into its treasury today.</summary>
    public int ManorSilverOf(int faction)
    {
        int net = 0;
        for (int m = 0; m < _manors.Count; m++)
        {
            Manor manor = _manors[m];
            if (manor.Kind is ManorKind.Seat or ManorKind.Crown && _regions[manor.Region].Owner == faction)
            {
                net += manor.LastSilver;
            }
        }

        return net;
    }

    private void Pay(Manor manor, int silver)
    {
        manor.LastSilver += silver;
        if (manor.Kind is ManorKind.Seat or ManorKind.Crown)
        {
            int owner = _regions[manor.Region].Owner;
            if (owner >= 0)
            {
                _factions[owner].Silver += silver;
            }

            return;
        }

        if (CharacterById(manor.Lord) is Character lord)
        {
            lord.Silver += silver;
        }
    }

    /// <summary>Mood points that hold the people's mood where it is going, part by part.</summary>
    public ManorMood MoodOf(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int civic = 0;
        int drink = 0;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            if (!b.Standing)
            {
                continue;
            }

            EstateDef def = _estateDefs[b.Estate];
            civic += def.Happiness;
            if (def.Mood > 0 && b.Supplied && WorkersAt(manor, b.Id) > 0 && manor.People.Count > 0)
            {
                drink += def.Mood * Math.Min(manor.People.Count, def.Serves) / manor.People.Count;
            }
        }

        int homeless = 0;
        for (int i = 0; i < manor.People.Count; i++)
        {
            if (manor.People[i].Home < 0)
            {
                homeless++;
            }
        }

        bool fed = manor.LastEaten >= manor.LastNeed;
        int order = _regionRealm.Length == 0 ? 50 : _regionRealm[manor.Region].Order;
        return new ManorMood
        {
            Base = 50,
            Food = !fed && manor.LastNeed > 0 ? -40 : manor.Ration switch
            {
                Ration.None => -40,
                Ration.Half => -15,
                Ration.Extra => 10,
                _ => 0,
            },
            Variety = Math.Min(9, Math.Max(0, manor.LastVariety - 1) * 3),
            Levy = manor.Levy switch
            {
                Levy.None => 10,
                Levy.Normal => -8,
                Levy.Heavy => -20,
                _ => 0,
            },
            Works = Math.Min(25, civic),
            Drink = Math.Min(10, drink),
            Crowding = -Math.Min(20, homeless * 2),
            Order = (order - 50) / 5,
            Harm = Day - manor.HarmDay < 20 ? -15 : 0,
            Harmony = ManorHarmonyMood(manor),
        };
    }

    /// <summary>What a manor's ring of walls amounts to, reckoned from the standing pieces.</summary>
    public ManorDefense DefenseOf(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (_defenseCache.TryGetValue(manor.Id, out ManorDefense cached))
        {
            return cached;
        }

        ManorDefense defense = ReckonDefense(manor);
        _defenseCache[manor.Id] = defense;
        return defense;
    }

    private ManorDefense ReckonDefense(Manor manor)
    {
        const int w = Manor.GridWidth;
        const int h = Manor.GridHeight;
        int usable = UsableWidth(manor);
        var piece = new EstateDef?[w * h];
        var hall = new List<int>();
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            EstateDef def = _estateDefs[b.Estate];
            for (int y = b.Y; y < b.Y + def.Height; y++)
            {
                for (int x = b.X; x < b.X + def.Width; x++)
                {
                    if (def.Defense != EstateDefense.None && b.Standing)
                    {
                        piece[y * w + x] = def;
                    }

                    if (def.Category == EstateCategory.Hall)
                    {
                        hall.Add(y * w + x);
                    }
                }
            }
        }

        int soldiers = SoldiersOf(manor);
        int men = 0;
        for (int i = 0; i < manor.People.Count; i++)
        {
            if (manor.People[i].Job == CommonerJob.Soldier)
            {
                men += MenPerSoldier;
            }
        }

        // Flood out from the hall through open tiles, the eight ways a man can slip through a gap; reaching the edge of
        // the land means the ring is open.
        var inside = new bool[w * h];
        var queue = new Queue<int>();
        foreach (int c in hall)
        {
            inside[c] = true;
            queue.Enqueue(c);
        }

        bool open = hall.Count == 0;
        while (queue.Count > 0 && !open)
        {
            int c = queue.Dequeue();
            int cx = c % w;
            int cy = c / w;
            if (cx == 0 || cy == 0 || cx >= usable - 1 || cy == h - 1)
            {
                open = true;
                break;
            }

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    int ny = cy + dy;
                    if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= w || ny >= h)
                    {
                        continue;
                    }

                    int n = ny * w + nx;
                    if (!inside[n] && piece[n] is null)
                    {
                        inside[n] = true;
                        queue.Enqueue(n);
                    }
                }
            }
        }

        if (open)
        {
            return new ManorDefense(false, 0, false, 0, 0, 0, 0, soldiers, men);
        }

        int ring = 0;
        int stone = 0;
        int towers = 0;
        int gates = 0;
        int gate = 0;
        for (int c = 0; c < w * h; c++)
        {
            EstateDef? def = piece[c];
            if (def is null || !TouchesInside(c))
            {
                continue;
            }

            ring++;
            if (def.Stone)
            {
                stone++;
            }

            if (def.Defense == EstateDefense.Tower)
            {
                towers += def.Strength;
            }
            else if (def.Defense == EstateDefense.Gate)
            {
                gates++;
                gate = Math.Max(gate, def.Strength);
            }
        }

        int within = 0;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            if (_estateDefs[b.Estate].Defense == EstateDefense.None && inside[b.Y * w + b.X])
            {
                within++;
            }
        }

        return new ManorDefense(true, ring, stone * 2 >= ring, towers, gates, gate, within, soldiers, men);

        bool TouchesInside(int c)
        {
            int cx = c % w;
            int cy = c / w;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    int ny = cy + dy;
                    if (nx >= 0 && ny >= 0 && nx < w && ny < h && inside[ny * w + nx])
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>Wall levels a region's manor adds to it.</summary>
    private int ManorWalls(int region) => ManorAt(region) is Manor manor ? DefenseOf(manor).Walls : 0;

    /// <summary>Points a region's manor adds to its order: a tenth of how far its people's mood stands from even.</summary>
    private int ManorOrder(int region) => ManorAt(region) is Manor manor && manor.People.Count > 0 ? (manor.Happiness - 50) / 10 : 0;

    /// <summary>Growth a region's manor adds a day: one for every twenty-five of its people.</summary>
    private int ManorGrowth(int region) => ManorAt(region) is Manor manor ? manor.People.Count / 25 : 0;

    // ---------------------------------------------------------------- who holds it

    private int ResolveLord(Manor manor)
    {
        int owner = _regions[manor.Region].Owner;
        if (manor.Kind == ManorKind.Holding)
        {
            Character? holder = CharacterById(manor.Holder);
            if (holder is not null && holder.IsAlive)
            {
                return holder.Id;
            }

            manor.Kind = ManorKind.Crown;
            manor.Holder = -1;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Fief == manor.Region && person.Faction == owner && owner >= 0)
            {
                manor.Kind = ManorKind.Fief;
                manor.Holder = person.Id;
                return person.Id;
            }
        }

        manor.Holder = -1;
        manor.Kind = owner >= 0 && IsSeat(manor.Region) ? ManorKind.Seat : ManorKind.Crown;
        return owner >= 0 ? RulerOf(owner)?.Id ?? -1 : -1;
    }

    /// <summary>A hero acts for their own manors; a court for the manors of its people who are not heroes, its seat and its crown land.</summary>
    public bool MayManage(int playerId, Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            return manor.Lord == hero;
        }

        if (!ValidFaction(playerId))
        {
            return false;
        }

        if (manor.Kind is ManorKind.Seat or ManorKind.Crown)
        {
            return _regions[manor.Region].Owner == playerId && !(IsHero(manor.Lord));
        }

        Character? lord = CharacterById(manor.Lord);
        return lord is not null && lord.Faction == playerId && !IsHero(lord.Id);
    }

    /// <summary>Why a manor cannot be founded in the region by the player now; null when it can.</summary>
    public string? FoundObstacle(int playerId, int region)
    {
        if (region < 0 || region >= _regions.Length || HallIndex < 0 || _regionData[region].Kind != RegionKind.Land)
        {
            return ManorObstacle.Place;
        }

        if (_manorAt[region] >= 0)
        {
            return ManorObstacle.Taken;
        }

        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            Character? person = CharacterById(hero);
            if (person is null || !person.IsAlive || LocationOf(person) != region)
            {
                return ManorObstacle.Here;
            }

            if (IsSeat(region))
            {
                return ManorObstacle.Place;
            }

            return person.Silver < HoldingPrice ? ManorObstacle.Silver : null;
        }

        if (!ValidFaction(playerId) || _regions[region].Owner != playerId)
        {
            return ManorObstacle.Lord;
        }

        return _factions[playerId].Silver < CrownManorPrice ? ManorObstacle.Silver : null;
    }

    // ---------------------------------------------------------------- commands

    private void FoundManor(FoundManorCommand command)
    {
        if (FoundObstacle(command.PlayerId, command.Region) is not null)
        {
            return;
        }

        int hero = HeroOf(command.PlayerId);
        Manor manor;
        if (hero >= 0)
        {
            Character person = CharacterById(hero)!;
            person.Silver -= HoldingPrice;
            manor = NewManor(command.Region, ManorKind.Holding, hero);
        }
        else
        {
            _factions[command.PlayerId].Silver -= CrownManorPrice;
            manor = NewManor(command.Region, ManorKind.Crown, -1);
        }

        AddWare(manor, "core:ware/wood", 20);
        AddWare(manor, "core:ware/fruit", 15);
        for (int i = 0; i < 4; i++)
        {
            Arrive(manor);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ManorFounded, command.Region, -1, -1, _regions[command.Region].Owner, manor.Lord, Value: manor.Id));
    }

    /// <summary>A fief granted where no manor stands yet gets one: the hall and a handful of people.</summary>
    private void ManorFiefGranted(int region)
    {
        if (HallIndex < 0 || region < 0 || region >= _manorAt.Length || _manorAt[region] >= 0)
        {
            return;
        }

        Manor manor = NewManor(region, ManorKind.Fief, -1);
        manor.Steward = true;
        AddWare(manor, "core:ware/wood", 20);
        AddWare(manor, "core:ware/fruit", 15);
        for (int i = 0; i < 5; i++)
        {
            Arrive(manor);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ManorFounded, region, -1, -1, _regions[region].Owner, manor.Lord, Value: manor.Id));
    }

    private Manor? Managed(int playerId, int manorId)
    {
        Manor? manor = ManorById(manorId);
        return manor is not null && MayManage(playerId, manor) ? manor : null;
    }

    private void PlaceEstate(PlaceEstateCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        int estate = EstateIndexOf(command.Estate);
        if (manor is null || estate < 0 || PlaceObstacle(manor, estate, command.X, command.Y) is not null)
        {
            return;
        }

        Place(manor, estate, command.X, command.Y);
    }

    private void Place(Manor manor, int estate, int x, int y)
    {
        EstateDef def = _estateDefs[estate];
        Pay(manor, -def.Silver);
        foreach (WareAmount cost in def.Wares)
        {
            manor.Stores[WareIndexOf(cost.Ware)] -= cost.Amount;
        }

        ManorBuilding building = StandUp(manor, estate, x, y);
        building.BuildDays = def.Days;
    }

    private void DemolishEstate(DemolishEstateCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        ManorBuilding? building = manor?.BuildingById(command.Building);
        if (manor is null || building is null || _estateDefs[building.Estate].Category == EstateCategory.Hall)
        {
            return;
        }

        EstateDef def = _estateDefs[building.Estate];
        foreach (WareAmount cost in def.Wares)
        {
            int w = WareIndexOf(cost.Ware);
            manor.Stores[w] += cost.Amount / 2;
        }

        manor.Buildings.Remove(building);
        for (int i = 0; i < manor.People.Count; i++)
        {
            Commoner c = manor.People[i];
            if (c.Work == building.Id)
            {
                c.Work = -1;
                c.Job = CommonerJob.Idle;
            }

            if (c.Home == building.Id)
            {
                c.Home = -1;
            }
        }

        _defenseCache.Remove(manor.Id);
        Rehouse(manor);
        ClampStores(manor);
    }

    /// <summary>Why the commoner cannot take the job now; null when they can.</summary>
    public string? AssignObstacle(Manor manor, Commoner commoner, CommonerJob job, int building, ContentId? arms)
    {
        ArgumentNullException.ThrowIfNull(manor);
        ArgumentNullException.ThrowIfNull(commoner);
        switch (job)
        {
            case CommonerJob.Worker:
            {
                ManorBuilding? b = manor.BuildingById(building);
                if (b is null || !b.Standing || _estateDefs[b.Estate].Workers <= 0)
                {
                    return ManorObstacle.Place;
                }

                return commoner.Work != b.Id && WorkersAt(manor, b.Id) >= _estateDefs[b.Estate].Workers ? ManorObstacle.Full : null;
            }

            case CommonerJob.Soldier:
                if (commoner.Job != CommonerJob.Soldier && SoldiersOf(manor) >= GarrisonCapOf(manor))
                {
                    return ManorObstacle.Full;
                }

                return commoner.Job == CommonerJob.Soldier || PickArms(manor, arms) >= 0 ? null : ManorObstacle.Arms;
            default:
                return null;
        }
    }

    private int PickArms(Manor manor, ContentId? arms)
    {
        if (arms is ContentId named)
        {
            int w = WareIndexOf(named);
            return w >= 0 && _wareDefs[w].Arms is not null && manor.Stores[w] > 0 ? w : -1;
        }

        int best = -1;
        for (int w = 0; w < _wareDefs.Length; w++)
        {
            if (_wareDefs[w].Arms is not null && manor.Stores[w] > 0 && (best < 0 || _wareDefs[w].Value > _wareDefs[best].Value))
            {
                best = w;
            }
        }

        return best;
    }

    private void AssignCommoner(AssignCommonerCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        Commoner? commoner = manor?.CommonerById(command.Commoner);
        if (manor is null || commoner is null || AssignObstacle(manor, commoner, command.Job, command.Building, command.Arms) is not null)
        {
            return;
        }

        SetJob(manor, commoner, command.Job, command.Building, command.Arms);
    }

    private void SetJob(Manor manor, Commoner commoner, CommonerJob job, int building, ContentId? arms)
    {
        if (job == CommonerJob.Soldier && commoner.Job == CommonerJob.Soldier)
        {
            return;
        }

        Discharge(manor, commoner);
        commoner.Job = job;
        commoner.Work = -1;
        commoner.Practice = 0;
        if (job == CommonerJob.Worker)
        {
            commoner.Work = building;
        }
        else if (job == CommonerJob.Soldier)
        {
            int w = PickArms(manor, arms);
            manor.Stores[w]--;
            commoner.Arms = w;
            int armour = WareIndexOf(ContentId.Parse("core:ware/armour"));
            if (armour >= 0 && manor.Stores[armour] > 0)
            {
                manor.Stores[armour]--;
                commoner.Armour = true;
            }
        }

        _defenseCache.Remove(manor.Id);
    }

    /// <summary>A soldier who leaves the garrison hands their arms back to the armoury.</summary>
    private void Discharge(Manor manor, Commoner commoner)
    {
        if (commoner.Job != CommonerJob.Soldier)
        {
            return;
        }

        if (commoner.Arms >= 0)
        {
            manor.Stores[commoner.Arms]++;
        }

        if (commoner.Armour)
        {
            int armour = WareIndexOf(ContentId.Parse("core:ware/armour"));
            if (armour >= 0)
            {
                manor.Stores[armour]++;
            }
        }

        commoner.Arms = -1;
        commoner.Armour = false;
        commoner.Job = CommonerJob.Idle;
        _defenseCache.Remove(manor.Id);
    }

    private void ManorPolicy(ManorPolicyCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        if (manor is null)
        {
            return;
        }

        if (command.Ration is Ration ration)
        {
            manor.Ration = ration;
        }

        if (command.Levy is Levy levy)
        {
            manor.Levy = levy;
        }

        if (command.Steward is bool steward)
        {
            manor.Steward = steward;
        }
    }

    /// <summary>Whether the ware can be traded now at the manor's market; null when it can.</summary>
    public string? TradeObstacle(Manor manor, int ware, int amount)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (ware < 0 || ware >= _wareDefs.Length || amount == 0)
        {
            return ManorObstacle.Wares;
        }

        if (!HasMarket(manor))
        {
            return ManorObstacle.Market;
        }

        if (amount < 0)
        {
            return manor.Stores[ware] < -amount ? ManorObstacle.Wares : null;
        }

        if (PurseOf(manor) < BuyPrice(manor, ware) * amount)
        {
            return ManorObstacle.Silver;
        }

        WareStore store = _wareDefs[ware].Store;
        return StoredIn(manor, store) + amount > StoreCapOf(manor, store) ? ManorObstacle.Store : null;
    }

    public int BuyPrice(int ware) => _wareDefs[ware].Value * 2;

    public int SellPrice(int ware) => _wareDefs[ware].Value;

    /// <summary>Silver a unit costs the manor at its market: twice its worth, dearer or cheaper with the town's price.</summary>
    public int BuyPrice(Manor manor, int ware) => Math.Max(1, BuyPrice(ware) * MarketIndex(manor, ware) / 100);

    /// <summary>Silver a unit fetches the manor at its market, with the town's price for the same thing.</summary>
    public int SellPrice(Manor manor, int ware) => Math.Max(1, SellPrice(ware) * MarketIndex(manor, ware) / 100);

    /// <summary>The town commodity a manor ware is the same thing as, or -1.</summary>
    public int TownCommodityOf(int ware)
    {
        if (_wareCommodity is null)
        {
            var map = new int[_wareDefs.Length];
            Array.Fill(map, -1);
            for (int c = 0; c < _commodityDefs.Length; c++)
            {
                foreach (ContentId id in _commodityDefs[c].Wares)
                {
                    int w = WareIndexOf(id);
                    if (w >= 0)
                    {
                        map[w] = c;
                    }
                }
            }

            _wareCommodity = map;
        }

        return ware >= 0 && ware < _wareCommodity.Length ? _wareCommodity[ware] : -1;
    }

    /// <summary>The region town's price index for the ware (50 to 200), or 100 when there is no town or no such good.</summary>
    public int MarketIndex(Manor manor, int ware)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int c = TownCommodityOf(ware);
        return c >= 0 && CityAt(manor.Region) is City city ? Math.Clamp(city.Price[c], 50, 200) : 100;
    }

    public bool HasMarket(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            if (b.Standing && _estateDefs[b.Estate].Market && WorkersAt(manor, b.Id) > 0)
            {
                return true;
            }
        }

        return false;
    }

    private int[]? _wareCommodity;

    private void TradeWare(TradeWareCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        int ware = WareIndexOf(command.Ware);
        if (manor is null || TradeObstacle(manor, ware, command.Amount) is not null)
        {
            return;
        }

        Trade(manor, ware, command.Amount);
    }

    internal void Trade(Manor manor, int ware, int amount)
    {
        int price = amount > 0 ? BuyPrice(manor, ware) : SellPrice(manor, ware);
        manor.Stores[ware] += amount;
        Pay(manor, -price * amount);

        // What a manor sells comes onto the town's market; what it buys comes off it.
        if (TownCommodityOf(ware) is int c && c >= 0 && CityAt(manor.Region) is City city)
        {
            city.Stock[c] = Math.Max(0, city.Stock[c] - amount * 1000L);
            city.Carried[c] -= amount * 1000L;
            _cityDirty = true;
        }
    }

    /// <summary>Where the manor's soldiers would go if mustered now: the lord's army id, or -1 for the region's levy.</summary>
    public int MusterTarget(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        Character? lord = CharacterById(manor.Lord);
        Army? army = lord is null ? null : ArmyById(lord.Army);
        if (army is null || !army.IsAlive || army.Node != manor.Region || army.State != ArmyState.Idle || army.Militia || army.Outlaw)
        {
            return -1;
        }

        return army.Id;
    }

    private void Muster(MusterCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        if (manor is null || SoldiersOf(manor) == 0)
        {
            return;
        }

        int target = MusterTarget(manor);
        if (target < 0 && _regions[manor.Region].Owner < 0)
        {
            return;
        }

        (int spear, int archer, int infantry) = MenByRole(manor);
        int men = spear + archer + infantry;
        if (target >= 0)
        {
            Army army = ArmyById(target)!;
            Join(army, UnitRole.Spear, spear);
            Join(army, UnitRole.Archer, archer);
            Join(army, UnitRole.Infantry, infantry);
        }
        else
        {
            _regions[manor.Region].Recruits += men;
        }

        manor.People.RemoveAll(c => c.Job == CommonerJob.Soldier);
        manor.Mustered += men / MenPerSoldier;
        _defenseCache.Remove(manor.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ManorMustered, manor.Region, target, -1, _regions[manor.Region].Owner, manor.Lord, Value: manor.Id, Amount: men));

        void Join(Army army, UnitRole role, int count)
        {
            if (count <= 0)
            {
                return;
            }

            ContentId? unit = UnitFor(manor, army.Culture, role);
            if (unit is not ContentId id)
            {
                _regions[manor.Region].Recruits += count;
                return;
            }

            for (int s = 0; s < army.Squads.Count; s++)
            {
                ArmySquad squad = army.Squads[s];
                if (squad.Unit == id && !squad.Mercenary)
                {
                    army.Squads[s] = squad with { Count = squad.Count + count, Full = squad.Full + count };
                    return;
                }
            }

            army.Squads.Add(new ArmySquad(id, count));
        }
    }

    /// <summary>Men of the garrison by the role their arms give them: spears, bows, blades.</summary>
    public (int Spear, int Archer, int Infantry) MenByRole(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int spear = 0;
        int archer = 0;
        int infantry = 0;
        for (int i = 0; i < manor.People.Count; i++)
        {
            Commoner c = manor.People[i];
            if (c.Job != CommonerJob.Soldier)
            {
                continue;
            }

            switch (GarrisonRole(c))
            {
                case UnitRole.Archer:
                    archer += MenPerSoldier;
                    break;
                case UnitRole.Infantry:
                    infantry += MenPerSoldier;
                    break;
                default:
                    spear += MenPerSoldier;
                    break;
            }
        }

        return (spear, archer, infantry);
    }

    /// <summary>
    /// The garrison as unit blocks for the field of a siege: spearmen, archers and footmen, in that order, each only
    /// when there are any; a fought siege reads its survivors back in the same order.
    /// </summary>
    public IReadOnlyList<(ContentId Unit, int Count)> GarrisonBlocks(Manor manor, ContentId fallbackCulture)
    {
        ArgumentNullException.ThrowIfNull(manor);
        (int spear, int archer, int infantry) = MenByRole(manor);
        var blocks = new List<(ContentId, int)>(3);
        Add(UnitRole.Spear, spear);
        Add(UnitRole.Archer, archer);
        Add(UnitRole.Infantry, infantry);
        return blocks;

        void Add(UnitRole role, int men)
        {
            if (men <= 0)
            {
                return;
            }

            if (GarrisonUnitFor(manor, fallbackCulture, role) is ContentId id)
            {
                blocks.Add((id, men));
            }
        }
    }

    /// <summary>The guard's role from the same arms that determine the siege garrison.</summary>
    public UnitRole GarrisonRole(Commoner guard) =>
        (guard.Arms >= 0 ? _wareDefs[guard.Arms].Arms : null) switch
        {
            "archer" => UnitRole.Archer,
            "infantry" => UnitRole.Infantry,
            _ => UnitRole.Spear,
        };

    /// <summary>The unit type that represents a garrison role, using the same fallbacks in siege and estate views.</summary>
    public ContentId? GarrisonUnitFor(Manor manor, ContentId fallbackCulture, UnitRole role)
    {
        if ((UnitFor(manor, fallbackCulture, role) ?? UnitFor(manor, fallbackCulture, UnitRole.Infantry)) is ContentId unit)
        {
            return unit;
        }

        IReadOnlyList<UnitType> any = _content.UnitsOf(fallbackCulture);
        return any.Count > 0 ? any[0].Id : null;
    }

    private ContentId? UnitFor(Manor manor, ContentId fallbackCulture, UnitRole role)
    {
        IReadOnlyList<UnitType> units = _content.UnitsOf(ContentId.Parse(manor.Culture));
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Role == role)
                {
                    return units[i].Id;
                }
            }

            units = _content.UnitsOf(fallbackCulture);
        }

        return null;
    }

    /// <summary>Why the commoner cannot be raised into the court now; null when they can.</summary>
    public string? PromoteObstacle(Manor manor, Commoner commoner)
    {
        ArgumentNullException.ThrowIfNull(manor);
        ArgumentNullException.ThrowIfNull(commoner);
        Character? lord = CharacterById(manor.Lord);
        if (lord is null || !lord.IsAlive || (lord.Faction < 0 && !IsHero(lord.Id)))
        {
            return ManorObstacle.Lord;
        }

        if (commoner.BestTalent < PromotionTalent && commoner.Talents < PromotionTalents)
        {
            return ManorObstacle.Talent;
        }

        return PurseOf(manor) < PromotionPrice ? ManorObstacle.Silver : null;
    }

    private void SetCommonerAbilities(Character person, Commoner commoner)
    {
        person.Set(Ability.Valour, Math.Min(95, 20 + commoner.Brawn * 3));
        person.Set(Ability.Command, Math.Min(95, 15 + (commoner.Brawn + commoner.Wits) * 3 / 2));
        person.Set(Ability.Wisdom, Math.Min(95, 15 + commoner.Wits * 3));
        person.Set(Ability.Governance, Math.Min(95, 15 + (commoner.Craft + commoner.Wits) * 3 / 2));
        person.Set(Ability.Charm, 20 + _manorRandom.NextInt(25));
        int first = _manorRandom.NextInt(TraitCount);
        int second = _manorRandom.NextInt(TraitCount - 1);
        person.TraitA = (CharacterTrait)first;
        person.TraitB = (CharacterTrait)(second >= first ? second + 1 : second);
    }

    private void PromoteCommoner(PromoteCommonerCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        Commoner? commoner = manor?.CommonerById(command.Commoner);
        if (manor is null || commoner is null || PromoteObstacle(manor, commoner) is not null)
        {
            return;
        }

        Character lord = CharacterById(manor.Lord)!;
        Pay(manor, -PromotionPrice);
        Discharge(manor, commoner);
        Culture culture = _content.GetCulture(ContentId.Parse(manor.Culture));
        int age = commoner.AgeAt(Day, DaysPerYear);
        var person = new Character(_people.Count, culture.Id, commoner.Sex, commoner.GivenName, commoner.FamilyName, culture.NameRules.FamilyFirst, culture.NameRules.Separator, Day - age * DaysPerYear - DaysPerYear / 2)
        {
            Faction = lord.Faction,
            Region = manor.Region,
        };
        SetCommonerAbilities(person, commoner);
        if (lord.Faction >= 0)
        {
            // Raised as a courtier: the court gives them an army or a region as it sees fit.
            person.Post = CharacterPost.Courtier;
            person.Loyalty = 80;
        }
        else
        {
            person.Post = CharacterPost.Companion;
            person.Follows = lord.Id;
            person.Region = LocationOf(lord);
            person.Loyalty = CompanionStartingLoyalty + 10;
        }

        person.Fame = 2;
        person.ChangeRelation(lord.Id, 30);
        lord.ChangeRelation(person.Id, 10);
        FounderLooks(person);
        AddPerson(person);
        FoundHouse(commoner.FamilyName, culture.Id, person);
        manor.People.Remove(commoner);
        manor.Promoted++;
        Record(person, DeedKind.RoseFromCommons, manor.Region);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommonerPromoted, manor.Region, -1, -1, lord.Faction, person.Id, lord.Id, Value: manor.Id));
    }

    // ---------------------------------------------------------------- the day

    private void ManorDaily()
    {
        Fix64 harvest = CurrentSeason?.Harvest ?? Fix64.One;
        for (int m = 0; m < _manors.Count; m++)
        {
            Manor manor = _manors[m];
            manor.LastSilver = 0;
            manor.Lord = ResolveLord(manor);
            SettleConsignment(manor, Day + 1);
            if (manor.Lord < 0 && _regions[manor.Region].Owner < 0)
            {
                // Nobody's land: the people get by on what is left.
                Eat(manor);
                Settle(manor);
                continue;
            }

            ApplyForHearthWork(manor);
            Raise(manor);
            Raided(manor);
            Work(manor, harvest);
            Eat(manor);
            Learn(manor);
            Settle(manor);
            Tax(manor);
            Migrate(manor);
            if (manor.Steward)
            {
                Steward(manor);
            }

            Rehouse(manor);
            ClampStores(manor);
        }
    }

    private void Raise(Manor manor)
    {
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            if (b.BuildDays > 0 && --b.BuildDays == 0)
            {
                _defenseCache.Remove(manor.Id);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.EstateBuilt, manor.Region, -1, -1, _regions[manor.Region].Owner, manor.Lord, Value: b.Estate, Amount: manor.Id));
            }
        }
    }

    private void Raided(Manor manor)
    {
        int owner = _regions[manor.Region].Owner;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Raiding && army.Node == manor.Region && army.Faction != owner)
            {
                manor.HarmDay = Day;
                for (int w = 0; w < _wareDefs.Length; w++)
                {
                    if (_wareDefs[w].Store == WareStore.Food)
                    {
                        manor.Stores[w] -= manor.Stores[w] / 10;
                    }
                }

                return;
            }
        }
    }

    private void Work(Manor manor, Fix64 harvest)
    {
        Terrain terrain = _regionData[manor.Region].Terrain;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            EstateDef def = _estateDefs[b.Estate];
            if (!b.Standing || def.Recipe is not EstateRecipe recipe)
            {
                continue;
            }

            int effort = 0;
            for (int p = 0; p < manor.People.Count; p++)
            {
                Commoner c = manor.People[p];
                if (c.Job == CommonerJob.Worker && c.Work == b.Id)
                {
                    effort += (70 + c.Craft * 3) / def.Workers;
                    if (++c.Practice >= 20)
                    {
                        c.Practice = 0;
                        c.Craft = Math.Min(Commoner.MaxTalent, c.Craft + 1);
                    }
                }
            }

            if (def.TerrainBonus.Contains(terrain))
            {
                effort = effort * 5 / 4;
            }

            if (def.Seasonal)
            {
                effort = (Fix64.FromInt(effort) * harvest).FloorToInt();
            }

            if (effort <= 0)
            {
                b.Supplied = recipe.Inputs.Count == 0;
                continue;
            }

            b.Progress += effort;
            int needed = 100 * recipe.Days;
            while (b.Progress >= needed)
            {
                if (!HasAll(manor, recipe.Inputs))
                {
                    b.Progress = needed;
                    b.Supplied = false;
                    break;
                }

                b.Progress -= needed;
                b.Supplied = true;
                foreach (WareAmount a in recipe.Inputs)
                {
                    manor.Stores[WareIndexOf(a.Ware)] -= a.Amount;
                }

                foreach (WareAmount a in recipe.Outputs)
                {
                    manor.Stores[WareIndexOf(a.Ware)] += a.Amount;
                }
            }
        }
    }

    private bool HasAll(Manor manor, IReadOnlyList<WareAmount> wares)
    {
        foreach (WareAmount a in wares)
        {
            if (manor.Stores[WareIndexOf(a.Ware)] < a.Amount)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The people eat round the table, one portion from each kind of food in turn, so a varied store feeds a happier manor.</summary>
    private void Eat(Manor manor)
    {
        int need = FoodNeedOf(manor);
        int eaten = 0;
        var tasted = new bool[_wareDefs.Length];
        int w = 0;
        int empty = 0;
        while (eaten < need && empty < _wareDefs.Length)
        {
            if (_wareDefs[w].Kind == WareKind.Food && manor.Stores[w] > 0)
            {
                manor.Stores[w]--;
                tasted[w] = true;
                eaten++;
                empty = 0;
            }
            else
            {
                empty++;
            }

            w = (w + 1) % _wareDefs.Length;
        }

        int variety = 0;
        for (int i = 0; i < tasted.Length; i++)
        {
            if (tasted[i])
            {
                variety++;
            }
        }

        manor.LastNeed = need;
        manor.LastEaten = eaten;
        manor.LastVariety = variety;
        manor.Hungry = eaten < need ? manor.Hungry + 1 : 0;
    }

    private void Learn(Manor manor)
    {
        bool school = false;
        bool drill = false;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            EstateDef def = _estateDefs[b.Estate];
            school |= b.Standing && def.School && WorkersAt(manor, b.Id) > 0;
            drill |= b.Standing && def.Drill;
        }

        if (!school && !drill)
        {
            return;
        }

        for (int i = 0; i < manor.People.Count; i++)
        {
            Commoner c = manor.People[i];
            if (c.Job == CommonerJob.Soldier && drill && ++c.Practice >= 12)
            {
                c.Practice = 0;
                c.Brawn = Math.Min(Commoner.MaxTalent, c.Brawn + 1);
            }
            else if (school && c.Job != CommonerJob.Soldier && c.AgeAt(Day, DaysPerYear) < 30 && (Day + c.Id) % 15 == 0)
            {
                c.Wits = Math.Min(18, c.Wits + 1);
            }
        }
    }

    private void Settle(Manor manor)
    {
        int target = Math.Clamp(MoodOf(manor).Total, 0, 100);
        manor.HappinessTarget = target;
        if (manor.Happiness < target)
        {
            manor.Happiness = Math.Min(target, manor.Happiness + 2);
        }
        else if (manor.Happiness > target)
        {
            manor.Happiness = Math.Max(target, manor.Happiness - 2);
        }
    }

    private void Tax(Manor manor)
    {
        int n = manor.People.Count;
        int levy = manor.Levy switch
        {
            Levy.Light => n / 10,
            Levy.Normal => n / 5,
            Levy.Heavy => n * 2 / 5,
            _ => 0,
        };
        manor.LastLevy = levy;
        if (levy > 0)
        {
            Pay(manor, levy);
        }
    }

    private void Migrate(Manor manor)
    {
        int housing = HousingOf(manor);
        int h = manor.Happiness;
        if (manor.Hungry >= 2 && manor.People.Count > 0)
        {
            Depart(manor);
        }
        else if (h >= 50 && manor.People.Count < Math.Min(housing, MaxManorPeople) && _manorRandom.NextInt(100) < (h - 40) * 3 / 2)
        {
            Arrive(manor);
        }
        else if (h < 35 && manor.People.Count > 0 && _manorRandom.NextInt(100) < (35 - h) * 2)
        {
            Depart(manor);
        }

        bool herbs = false;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            herbs |= b.Standing && _estateDefs[b.Estate].Herbs && WorkersAt(manor, b.Id) > 0;
        }

        for (int i = manor.People.Count - 1; i >= 0; i--)
        {
            Commoner c = manor.People[i];
            int age = c.AgeAt(Day, DaysPerYear);
            if (age >= 60 && _manorRandom.NextInt(herbs ? 1200 : 600) < age - 55)
            {
                Discharge(manor, c);
                manor.People.RemoveAt(i);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommonerDied, manor.Region, -1, -1, _regions[manor.Region].Owner, manor.Lord, Value: manor.Id, Amount: c.Id));
            }
        }
    }

    /// <summary>A new household comes to live in the manor: named by its culture, talents drawn, now and then a gifted one.</summary>
    private Commoner Arrive(Manor manor)
    {
        Culture culture = _content.GetCulture(ContentId.Parse(manor.Culture));
        Sex sex = _manorRandom.NextBool() ? Sex.Male : Sex.Female;
        string given = PersonNames.Given(culture, _manorRandom);
        string family = PersonNames.Family(culture, _manorRandom);
        int age = 16 + _manorRandom.NextInt(30);
        var c = new Commoner(manor.NextCommoner++, given, family, sex, Day - age * DaysPerYear - _manorRandom.NextInt(DaysPerYear))
        {
            Brawn = 3 + _manorRandom.NextInt(10),
            Craft = 3 + _manorRandom.NextInt(10),
            Wits = 3 + _manorRandom.NextInt(10),
            ArrivedDay = Day,
        };
        if (_manorRandom.NextInt(25) == 0)
        {
            c.Gifted = true;
            int gift = 15 + _manorRandom.NextInt(5);
            switch (_manorRandom.NextInt(3))
            {
                case 0:
                    c.Brawn = gift;
                    break;
                case 1:
                    c.Craft = gift;
                    break;
                default:
                    c.Wits = gift;
                    break;
            }
        }

        manor.People.Add(c);
        Rehouse(manor);
        if (Tick > 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommonerArrived, manor.Region, -1, -1, _regions[manor.Region].Owner, manor.Lord, Value: manor.Id, Amount: c.Id));
        }

        return c;
    }

    /// <summary>A household gives up and leaves: the idle first, then the newest.</summary>
    private void Depart(Manor manor)
    {
        int pick = -1;
        for (int i = manor.People.Count - 1; i >= 0; i--)
        {
            if (manor.People[i].Job == CommonerJob.Idle)
            {
                pick = i;
                break;
            }
        }

        if (pick < 0)
        {
            for (int i = manor.People.Count - 1; i >= 0; i--)
            {
                if (manor.People[i].Job != CommonerJob.Soldier)
                {
                    pick = i;
                    break;
                }
            }
        }

        if (pick < 0)
        {
            pick = manor.People.Count - 1;
        }

        Commoner c = manor.People[pick];
        Discharge(manor, c);
        manor.People.RemoveAt(pick);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommonerLeft, manor.Region, -1, -1, _regions[manor.Region].Owner, manor.Lord, Value: manor.Id, Amount: c.Id));
    }

    /// <summary>The homeless move into houses with room, in the order the houses were raised.</summary>
    private void Rehouse(Manor manor)
    {
        var room = new Dictionary<int, int>();
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            ManorBuilding b = manor.Buildings[i];
            if (b.Standing && _estateDefs[b.Estate].Housing > 0)
            {
                room[b.Id] = _estateDefs[b.Estate].Housing;
            }
        }

        for (int i = 0; i < manor.People.Count; i++)
        {
            Commoner c = manor.People[i];
            if (c.Home >= 0 && room.TryGetValue(c.Home, out int left) && left > 0)
            {
                room[c.Home] = left - 1;
            }
            else
            {
                c.Home = -1;
            }
        }

        for (int i = 0; i < manor.People.Count; i++)
        {
            Commoner c = manor.People[i];
            if (c.Home >= 0)
            {
                continue;
            }

            for (int k = 0; k < manor.Buildings.Count; k++)
            {
                int id = manor.Buildings[k].Id;
                if (room.TryGetValue(id, out int left) && left > 0)
                {
                    room[id] = left - 1;
                    c.Home = id;
                    break;
                }
            }
        }
    }

    /// <summary>What overflows a store spoils or is thrown out, the most plentiful ware first.</summary>
    private void ClampStores(Manor manor)
    {
        foreach (WareStore store in new[] { WareStore.Food, WareStore.Goods, WareStore.Arms })
        {
            int over = StoredIn(manor, store) - StoreCapOf(manor, store);
            while (over > 0)
            {
                int most = -1;
                for (int w = 0; w < _wareDefs.Length; w++)
                {
                    if (_wareDefs[w].Store == store && manor.Stores[w] > 0 && (most < 0 || manor.Stores[w] > manor.Stores[most]))
                    {
                        most = w;
                    }
                }

                if (most < 0)
                {
                    break;
                }

                int cut = Math.Min(over, Math.Max(1, manor.Stores[most] - (manor.Stores[most] * 9 / 10)));
                manor.Stores[most] -= cut;
                over -= cut;
            }
        }

        for (int w = 0; w < _wareDefs.Length; w++)
        {
            manor.Stores[w] = Math.Max(0, manor.Stores[w]);
        }
    }

    /// <summary>Gives idle hands the empty places: food first, then timber and stone, then the rest in the order raised.</summary>
    private void StaffVacancies(Manor manor)
    {
        foreach (EstateCategory category in new[] { EstateCategory.Food, EstateCategory.Industry, EstateCategory.Civic, EstateCategory.Military })
        {
            for (int i = 0; i < manor.Buildings.Count; i++)
            {
                ManorBuilding b = manor.Buildings[i];
                EstateDef def = _estateDefs[b.Estate];
                if (!b.Standing || def.Category != category)
                {
                    continue;
                }

                int open = def.Workers - WorkersAt(manor, b.Id);
                for (int p = 0; p < manor.People.Count && open > 0; p++)
                {
                    Commoner c = manor.People[p];
                    if (c.Job == CommonerJob.Idle)
                    {
                        c.Job = CommonerJob.Worker;
                        c.Work = b.Id;
                        c.Practice = 0;
                        open--;
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- what a besieged manor brings to the field

    /// <summary>
    /// The siege a battle is, when it is fought at a manor whose ring is closed and one side is the region's own: the
    /// manor, the army holding it and the one assaulting it. Null for a battle in the open.
    /// </summary>
    public ManorSiege? ManorSiegeOf(PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        Manor? manor = ManorAt(battle.Region);
        Army? a = ArmyById(battle.ArmyA);
        Army? b = ArmyById(battle.ArmyB);
        if (manor is null || a is null || b is null)
        {
            return null;
        }

        ManorDefense defense = DefenseOf(manor);
        if (!defense.Enclosed)
        {
            return null;
        }

        int owner = _regions[battle.Region].Owner;
        if (a.Faction == owner && b.Faction != owner && a.Node == battle.Region)
        {
            return new ManorSiege(manor.Id, a.Id, b.Id, defense);
        }

        if (b.Faction == owner && a.Faction != owner && b.Node == battle.Region)
        {
            return new ManorSiege(manor.Id, b.Id, a.Id, defense);
        }

        return null;
    }

    /// <summary>
    /// The garrison's men at a siege are listed after the defending army's squads; a fought siege takes them off before
    /// the army's survivors are applied and kills the commoners who fell, the unarmoured first.
    /// </summary>
    private IReadOnlyList<int> TakeGarrisonSurvivors(PendingBattle battle, Army army, IReadOnlyList<int> survivors)
    {
        if (survivors.Count <= army.Squads.Count)
        {
            return survivors;
        }

        Manor? manor = ManorAt(battle.Region);
        if (manor is not null)
        {
            manor.HarmDay = Day;
            (int spear, int archer, int infantry) = MenByRole(manor);
            int k = army.Squads.Count;
            int[] start = { spear, archer, infantry };
            string[] roles = { "spear", "archer", "infantry" };
            for (int r = 0; r < 3; r++)
            {
                if (start[r] <= 0)
                {
                    continue;
                }

                int left = k < survivors.Count ? Math.Clamp(survivors[k], 0, start[r]) : start[r];
                k++;
                int fallen = (start[r] - left + MenPerSoldier - 1) / MenPerSoldier;
                for (int i = manor.People.Count - 1; i >= 0 && fallen > 0; i--)
                {
                    Commoner c = manor.People[i];
                    string role = c.Arms >= 0 && _wareDefs[c.Arms].Arms is string named ? named : "spear";
                    if (c.Job == CommonerJob.Soldier && role == roles[r] && !c.Armour)
                    {
                        manor.People.RemoveAt(i);
                        fallen--;
                    }
                }

                for (int i = manor.People.Count - 1; i >= 0 && fallen > 0; i--)
                {
                    Commoner c = manor.People[i];
                    string role = c.Arms >= 0 && _wareDefs[c.Arms].Arms is string named ? named : "spear";
                    if (c.Job == CommonerJob.Soldier && role == roles[r])
                    {
                        manor.People.RemoveAt(i);
                        fallen--;
                    }
                }
            }

            _defenseCache.Remove(manor.Id);
        }

        var trimmed = new int[army.Squads.Count];
        for (int i = 0; i < trimmed.Length; i++)
        {
            trimmed[i] = survivors[i];
        }

        return trimmed;
    }

    /// <summary>A manor whose land is taken by force is sacked: half its stores carried off, the garrison cut down, a quarter of its people fled.</summary>
    private void ManorRegionCaptured(int region, int captor)
    {
        Manor? manor = ManorAt(region);
        if (manor is null)
        {
            return;
        }

        if (_defecting)
        {
            manor.Lord = ResolveLord(manor);
            return;
        }

        bool protectedHomes = SparedThisCapture(region);
        if (protectedHomes)
        {
            // Disarm the garrison, but leave the households and their stores alone.
            manor.People.RemoveAll(c => c.Job == CommonerJob.Soldier);
        }
        else
        {
            for (int w = 0; w < _wareDefs.Length; w++)
            {
                manor.Stores[w] /= 2;
            }

            manor.People.RemoveAll(c => c.Job == CommonerJob.Soldier);
            int flee = manor.People.Count / 4;
            FollowPassHousehold(manor, flee, captor);
            for (int i = 0; i < flee && manor.People.Count > 0; i++)
            {
                manor.People.RemoveAt(manor.People.Count - 1);
            }

            manor.Buildings.RemoveAll(b => !b.Standing);
            manor.HarmDay = Day;
            manor.Happiness = Math.Min(manor.Happiness, 35);
        }
        if (manor.Kind != ManorKind.Holding)
        {
            manor.Holder = -1;
            manor.Kind = ManorKind.Crown;
            manor.Steward = true;
        }

        _defenseCache.Remove(manor.Id);
        Rehouse(manor);
        if (!protectedHomes)
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ManorSacked, region, -1, -1, captor, manor.Lord, Value: manor.Id));
    }

    /// <summary>A dead person's holding passes to the house heir, else the eldest child, else the spouse; with nobody, it falls to the land's court.</summary>
    private void ManorOnDeath(Character late)
    {
        for (int m = 0; m < _manors.Count; m++)
        {
            Manor manor = _manors[m];
            if (manor.Kind != ManorKind.Holding || manor.Holder != late.Id)
            {
                continue;
            }

            Character? heir = HoldingHeir(late);
            if (heir is not null)
            {
                manor.Holder = heir.Id;
                manor.Lord = heir.Id;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ManorInherited, manor.Region, -1, -1, heir.Faction, heir.Id, late.Id, Value: manor.Id));
            }
            else
            {
                manor.Holder = -1;
                manor.Kind = ManorKind.Crown;
                manor.Steward = true;
                manor.Lord = ResolveLord(manor);
            }
        }
    }

    private Character? HoldingHeir(Character late)
    {
        static bool Fits(Character? p, Character late) => p is not null && p.IsAlive && p.Id != late.Id && p.Post != CharacterPost.Child;
        House? house = HouseOf(late);
        Character? named = house is null ? null : CharacterById(house.Heir);
        if (Fits(named, late))
        {
            return named;
        }

        Character? eldest = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if ((person.Father == late.Id || person.Mother == late.Id) && Fits(person, late) && (eldest is null || person.BirthDay < eldest.BirthDay))
            {
                eldest = person;
            }
        }

        if (eldest is not null)
        {
            return eldest;
        }

        Character? spouse = CharacterById(late.Spouse);
        return Fits(spouse, late) ? spouse : null;
    }

    // ---------------------------------------------------------------- hashing and snapshots

    private void WriteManorHash(StateHasher hasher)
    {
        RandomState state = _manorRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
        hasher.Add(_manors.Count);
        for (int m = 0; m < _manors.Count; m++)
        {
            Manor manor = _manors[m];
            hasher.Add(manor.Region);
            hasher.Add((int)manor.Kind);
            hasher.Add(manor.Holder);
            hasher.Add(manor.Lord);
            hasher.Add(manor.Culture);
            hasher.Add(manor.Steward ? 1 : 0);
            hasher.Add((int)manor.Ration);
            hasher.Add((int)manor.Levy);
            hasher.Add(manor.Happiness);
            hasher.Add(manor.NextBuilding);
            hasher.Add(manor.NextCommoner);
            hasher.Add(manor.FoundedDay);
            hasher.Add(manor.HarmDay);
            hasher.Add(manor.Hungry);
            hasher.Add(manor.Mustered);
            hasher.Add(manor.Promoted);
            for (int w = 0; w < manor.Stores.Length; w++)
            {
                hasher.Add(manor.Stores[w]);
            }

            hasher.Add(manor.Buildings.Count);
            foreach (ManorBuilding b in manor.Buildings)
            {
                hasher.Add(b.Id);
                hasher.Add(b.Estate);
                hasher.Add(b.X);
                hasher.Add(b.Y);
                hasher.Add(b.BuildDays);
                hasher.Add(b.Progress);
                hasher.Add(b.Supplied ? 1 : 0);
            }

            hasher.Add(manor.People.Count);
            foreach (Commoner c in manor.People)
            {
                hasher.Add(c.Id);
                hasher.Add(c.GivenName);
                hasher.Add(c.FamilyName);
                hasher.Add((int)c.Sex);
                hasher.Add(c.BirthDay);
                hasher.Add(c.Brawn);
                hasher.Add(c.Craft);
                hasher.Add(c.Wits);
                hasher.Add(c.Gifted ? 1 : 0);
                hasher.Add((int)c.Job);
                hasher.Add(c.Work);
                hasher.Add(c.Home);
                hasher.Add(c.Arms);
                hasher.Add(c.Armour ? 1 : 0);
                hasher.Add(c.Practice);
                hasher.Add(c.ArrivedDay);
            }
        }
    }

    private void SaveManors(SimWriter writer)
    {
        RandomState state = _manorRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        writer.WriteInt32(_wareDefs.Length);
        for (int w = 0; w < _wareDefs.Length; w++)
        {
            writer.WriteString(_wareDefs[w].Id.Value);
        }

        writer.WriteInt32(_manors.Count);
        foreach (Manor manor in _manors)
        {
            writer.WriteInt32(manor.Region);
            writer.WriteInt32((int)manor.Kind);
            writer.WriteInt32(manor.Holder);
            writer.WriteInt32(manor.Lord);
            writer.WriteString(manor.Culture);
            writer.WriteInt32(manor.Steward ? 1 : 0);
            writer.WriteInt32((int)manor.Ration);
            writer.WriteInt32((int)manor.Levy);
            writer.WriteInt32(manor.Happiness);
            writer.WriteInt32(manor.NextBuilding);
            writer.WriteInt32(manor.NextCommoner);
            writer.WriteInt32(manor.FoundedDay);
            writer.WriteInt32(manor.HarmDay);
            writer.WriteInt32(manor.Hungry);
            writer.WriteInt32(manor.Mustered);
            writer.WriteInt32(manor.Promoted);
            for (int w = 0; w < manor.Stores.Length; w++)
            {
                writer.WriteInt32(manor.Stores[w]);
            }

            writer.WriteInt32(manor.Buildings.Count);
            foreach (ManorBuilding b in manor.Buildings)
            {
                writer.WriteInt32(b.Id);
                writer.WriteString(_estateDefs[b.Estate].Id.Value);
                writer.WriteInt32(b.X);
                writer.WriteInt32(b.Y);
                writer.WriteInt32(b.BuildDays);
                writer.WriteInt32(b.Progress);
                writer.WriteInt32(b.Supplied ? 1 : 0);
            }

            writer.WriteInt32(manor.People.Count);
            foreach (Commoner c in manor.People)
            {
                writer.WriteInt32(c.Id);
                writer.WriteString(c.GivenName);
                writer.WriteString(c.FamilyName);
                writer.WriteInt32((int)c.Sex);
                writer.WriteInt32(c.BirthDay);
                writer.WriteInt32(c.Brawn);
                writer.WriteInt32(c.Craft);
                writer.WriteInt32(c.Wits);
                writer.WriteInt32(c.Gifted ? 1 : 0);
                writer.WriteInt32((int)c.Job);
                writer.WriteInt32(c.Work);
                writer.WriteInt32(c.Home);
                writer.WriteInt32(c.Arms);
                writer.WriteInt32(c.Armour ? 1 : 0);
                writer.WriteInt32(c.Practice);
                writer.WriteInt32(c.ArrivedDay);
            }
        }
    }

    private void LoadManors(SimReader reader)
    {
        _manorRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        int wares = reader.ReadInt32();
        var wareMap = new int[wares];
        for (int w = 0; w < wares; w++)
        {
            wareMap[w] = WareIndexOf(ContentId.Parse(reader.ReadString()));
        }

        _manors.Clear();
        _defenseCache.Clear();
        _manorAt = new int[_regions.Length];
        Array.Fill(_manorAt, -1);
        int count = reader.ReadInt32();
        for (int m = 0; m < count; m++)
        {
            int region = reader.ReadInt32();
            var kind = (ManorKind)reader.ReadInt32();
            int holder = reader.ReadInt32();
            int lord = reader.ReadInt32();
            string culture = reader.ReadString();
            var manor = new Manor(m, region, kind, culture, _wareDefs.Length)
            {
                Holder = holder,
                Lord = lord,
                Steward = reader.ReadInt32() != 0,
                Ration = (Ration)reader.ReadInt32(),
                Levy = (Levy)reader.ReadInt32(),
                Happiness = reader.ReadInt32(),
                NextBuilding = reader.ReadInt32(),
                NextCommoner = reader.ReadInt32(),
                FoundedDay = reader.ReadInt32(),
                HarmDay = reader.ReadInt32(),
                Hungry = reader.ReadInt32(),
                Mustered = reader.ReadInt32(),
                Promoted = reader.ReadInt32(),
            };
            var armsMap = new int[wares];
            for (int w = 0; w < wares; w++)
            {
                int amount = reader.ReadInt32();
                armsMap[w] = wareMap[w];
                if (wareMap[w] >= 0)
                {
                    manor.Stores[wareMap[w]] = amount;
                }
            }

            int buildings = reader.ReadInt32();
            for (int i = 0; i < buildings; i++)
            {
                int id = reader.ReadInt32();
                int estate = EstateIndexOf(ContentId.Parse(reader.ReadString()));
                var b = new ManorBuilding(id, estate, reader.ReadInt32(), reader.ReadInt32())
                {
                    BuildDays = reader.ReadInt32(),
                    Progress = reader.ReadInt32(),
                    Supplied = reader.ReadInt32() != 0,
                };
                if (estate >= 0)
                {
                    manor.Buildings.Add(b);
                }
            }

            int people = reader.ReadInt32();
            for (int i = 0; i < people; i++)
            {
                var c = new Commoner(reader.ReadInt32(), reader.ReadString(), reader.ReadString(), (Sex)reader.ReadInt32(), reader.ReadInt32())
                {
                    Brawn = reader.ReadInt32(),
                    Craft = reader.ReadInt32(),
                    Wits = reader.ReadInt32(),
                    Gifted = reader.ReadInt32() != 0,
                    Job = (CommonerJob)reader.ReadInt32(),
                    Work = reader.ReadInt32(),
                    Home = reader.ReadInt32(),
                };
                int arms = reader.ReadInt32();
                c.Arms = arms >= 0 && arms < wares ? armsMap[arms] : -1;
                c.Armour = reader.ReadInt32() != 0;
                c.Practice = reader.ReadInt32();
                c.ArrivedDay = reader.ReadInt32();
                manor.People.Add(c);
            }

            _manors.Add(manor);
            if (region >= 0 && region < _manorAt.Length)
            {
                _manorAt[region] = m;
            }
        }
    }
}

/// <summary>A battle fought at the walls of a manor: which manor, who holds it and who assaults it, and what the walls amount to.</summary>
public sealed record ManorSiege(int Manor, int Defender, int Attacker, ManorDefense Defense);

/// <summary>The parts of the mood a manor's people drift toward.</summary>
public readonly record struct ManorMood
{
    public int Base { get; init; }

    public int Food { get; init; }

    public int Variety { get; init; }

    public int Levy { get; init; }

    public int Works { get; init; }

    public int Drink { get; init; }

    public int Crowding { get; init; }

    public int Order { get; init; }

    public int Harm { get; init; }

    /// <summary>How well the manor is laid out (어울림), -5..+6.</summary>
    public int Harmony { get; init; }

    public int Total => Base + Food + Variety + Levy + Works + Drink + Crowding + Order + Harm + Harmony;
}
