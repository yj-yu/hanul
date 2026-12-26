using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The wild ways (들길): the open country between every two neighbouring land regions, each of a kind the ground of its
/// two towns calls for (meadow road, hunting grounds, marsh, desert track, steppe, mountain pass ...). The world's
/// traffic wears paths through them (발길): armies, caravans and drifters trample a way into a quick road with little game
/// left, while a way nobody walks goes back to the wilds, slow and dangerous but rich in game and herbs, and herds
/// drift away from busy ways to quiet ones. A battle leaves its leavings on the ways around it. A hero on the road may
/// stop to hunt and gather, fill a satchel that spoils unless salted, sell the catch to a town's market, and meet the
/// spirit beast of a wild way, to be slain for its treasure (and the way's curse) or spared for its blessing.
/// The ways draw from their own random stream, so the rest of the world never feels them.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Worn a highway (a road link) never drops below.</summary>
    public const int RoadWornFloor = 300;

    /// <summary>A way at least this worn is a beaten path: quicker and safer, and its rare things are gone.</summary>
    public const int TroddenWorn = 600;

    /// <summary>A way below this wear is wild: rare things grow and the spirit beast may show.</summary>
    public const int WildWorn = 300;

    /// <summary>Wear a hero's crossing adds.</summary>
    public const int HeroCrossingWear = 30;

    /// <summary>Wear any other traveller's crossing adds.</summary>
    public const int CrossingWear = 6;

    /// <summary>Wear a column on the march adds each day it is on the link.</summary>
    public const int ArmyWear = 25;

    /// <summary>Wear country folk add each day to a road between two towns.</summary>
    public const int RoadTraffic = 5;

    /// <summary>Game below this has nothing left to hunt; bounty below it nothing to gather.</summary>
    public const int SpentStock = 100;

    /// <summary>Days a battle's leavings lie on the ways around it.</summary>
    public const int RemainsDays = 30;

    /// <summary>Days a spared spirit walks with the hero.</summary>
    public const int BlessingDays = 60;

    /// <summary>Per cent of the market price a town's traders pay for the catch.</summary>
    public const int CatchPricePercent = 85;

    /// <summary>One in this many wild ways has its spirit beast about in a given season.</summary>
    public const int SpiritRarity = 5;

    private const ulong WildSeedSalt = 0x91D5_7A1E_0B0A_D5E1UL;

    private readonly List<Way> _ways = new();
    private readonly List<Wayfarer> _wayfarers = new();
    private WildDef[] _wildDefs = Array.Empty<WildDef>();
    private int[][] _wayOf = Array.Empty<int[]>();
    private ulong _wildSeed;
    private DeterministicRandom _wildRandom = new(1);

    /// <summary>Kinds of wild country, in content order (ways name theirs by index).</summary>
    public IReadOnlyList<WildDef> WildList => _wildDefs;

    /// <summary>Every way between neighbouring land regions, by index.</summary>
    public IReadOnlyList<Way> Ways => _ways;

    /// <summary>Everyone who has walked the wild ways with a satchel, by person id.</summary>
    public IReadOnlyList<Wayfarer> Wayfarers => _wayfarers;

    public WildDef WildOf(Way way)
    {
        ArgumentNullException.ThrowIfNull(way);
        return _wildDefs[way.Kind];
    }

    /// <summary>The index of the way between two neighbouring land regions, or -1 (no link, the sea, or no wild content).</summary>
    public int WayBetween(int a, int b)
    {
        if (a < 0 || a >= _wayOf.Length || b < 0)
        {
            return -1;
        }

        int[] links = _links[a];
        for (int i = 0; i < links.Length; i++)
        {
            if (links[i] == b)
            {
                return _wayOf[a][i];
            }
        }

        return -1;
    }

    /// <summary>The way the person walks now: the one they are travelling, or -1 when they stand in a region.</summary>
    public int WayOfTraveller(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.TravelTo >= 0 ? WayBetween(person.Region, person.TravelTo) : -1;
    }

    /// <summary>The person's satchel and record of the wilds, or null for someone who never walked them with one.</summary>
    public Wayfarer? WayfarerOf(int person)
    {
        int lo = 0;
        int hi = _wayfarers.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int found = _wayfarers[mid].Person;
            if (found == person)
            {
                return _wayfarers[mid];
            }

            if (found < person)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    private Wayfarer WayfarerFor(Character person)
    {
        if (WayfarerOf(person.Id) is { } found)
        {
            return found;
        }

        var made = new Wayfarer(person.Id, _commodityDefs.Length);
        int at = 0;
        while (at < _wayfarers.Count && _wayfarers[at].Person < person.Id)
        {
            at++;
        }

        _wayfarers.Insert(at, made);
        return made;
    }

    /// <summary>Whether the hero has stopped on the road.</summary>
    public bool IsHalted(Character person) => person.TravelTo >= 0 && WayfarerOf(person.Id) is { Halted: true };

    /// <summary>Whether the way has worn into a beaten path.</summary>
    public static bool IsTrodden(Way way) => way.Worn >= TroddenWorn;

    /// <summary>Whether the way has gone back to the wilds.</summary>
    public static bool IsWild(Way way) => way.Worn < WildWorn;

    /// <summary>Game the way can hold at its wear: a beaten path keeps little.</summary>
    public int GameCapacity(Way way)
    {
        int cap = WildOf(way).Game * (1000 - way.Worn * 7 / 10) / 1000;
        return way.CursedUntil > Day ? cap / 5 : cap;
    }

    /// <summary>What the way can hold to gather at its wear.</summary>
    public int BountyCapacity(Way way) => WildOf(way).Bounty * (1000 - way.Worn * 4 / 10) / 1000;

    /// <summary>Per mille of a lone rider's time the way takes at its kind and wear: a beaten path is up to a quarter quicker.</summary>
    public int WayPace(Way way) => WildOf(way).Speed * (1000 - way.Worn / 4) / 1000 * (way.Paved ? HighwayPace : 1000) / 1000;

    /// <summary>Whether the spirit beast of the way is about now: one wild way in a few each season, until it is met.</summary>
    public bool SpiritAbout(int wayIndex)
    {
        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return false;
        }

        Way way = _ways[wayIndex];
        if (!IsWild(way) || way.SpiritGoneUntil > Day || way.Game < 400)
        {
            return false;
        }

        ulong h = Mix(_wildSeed ^ ((ulong)(uint)wayIndex << 20) ^ (ulong)(uint)SeasonCount());
        return h % SpiritRarity == 0;
    }

    /// <summary>Whether the beast of the way's kind is about at this hour and season (and, for a spirit, at all).</summary>
    public bool BeastAbout(int wayIndex, int beast)
    {
        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return false;
        }

        WildDef kind = WildOf(_ways[wayIndex]);
        if (beast < 0 || beast >= kind.Creatures.Count)
        {
            return false;
        }

        WildCreatureDef def = kind.Creatures[beast];
        if (!InSeason(def.Seasons) || (def.Night && !IsNight))
        {
            return false;
        }

        return !def.Spirit || SpiritAbout(wayIndex);
    }

    /// <summary>Whether it is between dusk and dawn.</summary>
    public const int NightBegins = 20;
    public const int NightEnds = 5;
    public bool IsNight => IsNightAt(Tick);

    public static bool IsNightAt(int tick)
    {
        int hour = tick % TicksPerDay / TicksPerHour;
        return hour >= NightBegins || hour < NightEnds;
    }

    private bool InSeason(IReadOnlyList<string> seasons) =>
        seasons.Count == 0 || (CurrentSeason is { } season && seasons.Contains(season.Id));

    /// <summary>How many seasons have turned since the calendar began, so a way's spirit can come and go with them.</summary>
    private int SeasonCount() => SeasonCountAt(Day);

    private static ulong Mix(ulong z)
    {
        z += 0x9E37_79B9_7F4A_7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return z ^ (z >> 31);
    }

    // ---------------------------------------------------------------- the world's ways

    /// <summary>Lays a way over every link between two land regions, its kind called for by their ground; called once from the constructor.</summary>
    private void InitWilds(ulong seed)
    {
        _wildDefs = _content.Wilds.ToArray();
        _wildSeed = seed ^ WildSeedSalt;
        _wildRandom = new DeterministicRandom(_wildSeed);
        InitRoads();
        _wayOf = new int[_regions.Length][];
        for (int a = 0; a < _regions.Length; a++)
        {
            _wayOf[a] = new int[_links[a].Length];
            Array.Fill(_wayOf[a], -1);
        }

        if (_wildDefs.Length == 0)
        {
            return;
        }

        for (int a = 0; a < _regions.Length; a++)
        {
            if (_sea[a])
            {
                continue;
            }

            int[] links = _links[a];
            for (int i = 0; i < links.Length; i++)
            {
                int b = links[i];
                if (b <= a || _sea[b])
                {
                    continue;
                }

                int kind = PickWild(a, b);
                if (kind < 0)
                {
                    continue;
                }

                var way = new Way(a, b, kind) { Worn = IsRoad(a, b) ? 500 : 120 };
                way.Game = GameCapacity(way);
                way.Bounty = BountyCapacity(way);
                int index = _ways.Count;
                _ways.Add(way);
                _wayOf[a][i] = index;
                int[] back = _links[b];
                for (int k = 0; k < back.Length; k++)
                {
                    if (back[k] == a)
                    {
                        _wayOf[b][k] = index;
                    }
                }
            }
        }
    }

    /// <summary>The kind of country between two regions: weighted by how strongly their ground calls for each, drawn by a hash of the seed and the pair.</summary>
    private int PickWild(int a, int b)
    {
        string ta = _regionData[a].Terrain.ToString().ToLowerInvariant();
        string tb = _regionData[b].Terrain.ToString().ToLowerInvariant();
        long total = 0;
        var weights = new long[_wildDefs.Length];
        for (int k = 0; k < _wildDefs.Length; k++)
        {
            IReadOnlyDictionary<string, int> fits = _wildDefs[k].Fits;
            int score = (fits.TryGetValue(ta, out int wa) ? wa : 0) + (fits.TryGetValue(tb, out int wb) ? wb : 0);
            weights[k] = (long)score * score * score;
            total += weights[k];
        }

        if (total == 0)
        {
            return -1;
        }

        long roll = (long)(Mix(_wildSeed ^ ((ulong)(uint)a << 32) ^ (uint)b) % (ulong)total);
        for (int k = 0; k < weights.Length; k++)
        {
            if (roll < weights[k])
            {
                return k;
            }

            roll -= weights[k];
        }

        return weights.Length - 1;
    }

    // ---------------------------------------------------------------- the day

    /// <summary>At the day's end: traffic wears the ways and the untrodden ones grow back, game drifts from busy ways to quiet ones, leavings fade, and the catch spoils.</summary>
    private void WildsDaily()
    {
        if (_ways.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.EdgeFrom >= 0 && army.EdgeTo >= 0 && WayBetween(army.EdgeFrom, army.EdgeTo) is int w and >= 0)
            {
                _ways[w].Traffic += ArmyWear;
            }
        }

        bool winter = CurrentSeason?.Id == "winter";
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            if (IsRoad(way.A, way.B) && _cities.Length > way.B && _cities[way.A] is not null && _cities[way.B] is not null)
            {
                way.Traffic += RoadTraffic;
            }

            int floor = IsRoad(way.A, way.B) ? RoadWornFloor : 0;
            int fade = 2 + (way.Worn / 100);
            way.Worn = Math.Clamp(way.Worn + way.Traffic - (way.Paved ? (fade + 1) / 2 : fade), floor, 1000);
            way.Traffic = 0;

            int cap = GameCapacity(way);
            if (way.Game < cap)
            {
                way.Game += Math.Max(1, (cap - way.Game) / (winter ? 40 : 20));
            }
            else if (way.Game > cap)
            {
                // The herd will not stay where the road is busy: half of what leaves drifts to the quietest way next door.
                int leaving = Math.Max(1, (way.Game - cap) / 8);
                way.Game -= leaving;
                int to = QuietestNeighbour(i);
                if (to >= 0)
                {
                    _ways[to].Game = Math.Min(1000, _ways[to].Game + (leaving / 2));
                }
            }

            int bountyCap = BountyCapacity(way);
            if (way.Bounty < bountyCap)
            {
                way.Bounty += Math.Max(1, (bountyCap - way.Bounty) / (winter ? 30 : 15));
            }
            else if (way.Bounty > bountyCap)
            {
                way.Bounty -= Math.Max(1, (way.Bounty - bountyCap) / 10);
            }

            if (way.Remains > 0)
            {
                way.Remains = Math.Max(0, way.Remains - (1000 / RemainsDays));
            }
        }

        for (int i = 0; i < _wayfarers.Count; i++)
        {
            Spoil(_wayfarers[i]);
        }

        RoadsDaily();
    }

    /// <summary>The least worn way sharing an end with the way, or -1.</summary>
    private int QuietestNeighbour(int index)
    {
        Way way = _ways[index];
        int best = -1;
        int bestWorn = int.MaxValue;
        foreach (int end in new[] { way.A, way.B })
        {
            int[] ways = _wayOf[end];
            for (int k = 0; k < ways.Length; k++)
            {
                int other = ways[k];
                if (other >= 0 && other != index && _ways[other].Worn < bestWorn)
                {
                    best = other;
                    bestWorn = _ways[other].Worn;
                }
            }
        }

        return best;
    }

    /// <summary>Whether this commodity can spoil overnight in a traveller's satchel.</summary>
    public bool SpoilsInSatchel(int commodity) => (uint)commodity < (uint)_commodityDefs.Length && _commodityDefs[commodity].Spoil >= 10;

    /// <summary>Fresh catch (meat and fish) goes off by the day; salt in the satchel keeps it twice as long.</summary>
    private void Spoil(Wayfarer wayfarer)
    {
        bool salted = false;
        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            if (wayfarer.Satchel[c] > 0 && _commodityDefs[c].Kind == CommodityKind.Food && _commodityDefs[c].Spoil == 0)
            {
                salted = true;
            }
        }

        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            int units = wayfarer.Satchel[c];
            if (units <= 0 || !SpoilsInSatchel(c))
            {
                continue;
            }

            int lost = ((units * _commodityDefs[c].Spoil * 10) + 999) / 1000;
            if (salted)
            {
                lost = (lost + 1) / 2;
            }

            wayfarer.Satchel[c] = Math.Max(0, units - lost);
        }
    }

    /// <summary>A traveller arrived over a way: their feet wear it.</summary>
    private void WearWay(int from, int to, Character person)
    {
        int w = WayBetween(from, to);
        if (w < 0)
        {
            return;
        }

        if (IsHero(person.Id))
        {
            _ways[w].Traffic += HeroCrossingWear;
            if (WayfarerOf(person.Id) is { } wayfarer)
            {
                wayfarer.Crossings++;
                wayfarer.Halted = false;
                wayfarer.Held = false;
                wayfarer.CampAt = -1;
            }
        }
        else
        {
            _ways[w].Traffic += CrossingWear;
        }
    }

    /// <summary>A battle was fought in the region: every way out of it is strewn with its leavings, trampled, and its game fled.</summary>
    private void BattleOnWays(int region)
    {
        if (region < 0 || region >= _wayOf.Length)
        {
            return;
        }

        int[] ways = _wayOf[region];
        for (int k = 0; k < ways.Length; k++)
        {
            if (ways[k] >= 0)
            {
                Way way = _ways[ways[k]];
                way.Remains = 1000;
                way.Traffic += 150;
                way.Game = Math.Max(0, way.Game - 300);
            }
        }
    }

    // ---------------------------------------------------------------- the road

    /// <summary>Ticks the hero's ride over the way takes at its kind and wear; the plain base when there is no way.</summary>
    private int WayTicks(int from, int to, int ticks, int departure, bool cliffPath)
    {
        int w = WayBetween(from, to);
        if (w < 0)
        {
            return ticks;
        }

        int tidePace = cliffPath ? FloodPace : TidePace(_ways[w], departure);
        return Math.Max(TicksPerHour, (int)((long)ticks * WayPace(_ways[w]) / 1000 * tidePace / 1000));
    }

    /// <summary>Ticks a played hero's ride from one region into a neighbouring one takes over the way between them, before a guide or a horse.</summary>
    public int RideTicks(int from, int to) => RideTicksAt(from, to, Tick);

    private int RideTicksAt(int from, int to, int tick, bool cliffPath = false) =>
        WayTicks(from, to, TravelTicksAt(from, to, tick), tick, cliffPath);

    /// <summary>The dangers of the way meet the hero as they set out: each may hold them up, tire, starve or fright them, unless warded off.</summary>
    private void WayDangers(Character hero, bool cliffPath)
    {
        int w = WayOfTraveller(hero);
        if (w < 0)
        {
            return;
        }

        Way way = _ways[w];
        WildDef kind = WildOf(way);
        Wayfarer wayfarer = WayfarerFor(hero);
        if (wayfarer.BlessedUntil > Day)
        {
            return;
        }

        bool guided = ExplorerOf(hero.Id) is { } explorer && explorer.Guided(Day);
        for (int h = 0; h < kind.Hazards.Count; h++)
        {
            WildHazardDef hazard = kind.Hazards[h];
            if (!InSeason(hazard.Seasons) || (hazard.Night && !IsNight) || (hazard.Day && IsNight))
            {
                continue;
            }

            if (hazard.Tide == "flood" && (cliffPath || !FloodOvertakes(way, Tick, hero.ArriveTick)))
            {
                continue;
            }

            int odds = hazard.Odds;
            if (guided)
            {
                odds /= 2;
            }

            if (IsTrodden(way))
            {
                odds /= 2;
            }

            if (way.Paved)
            {
                odds /= 2;
            }
            else if (IsWild(way))
            {
                odds = odds * 3 / 2;
            }

            if (_wildRandom.NextInt(1000) >= odds)
            {
                continue;
            }

            int ward = hazard.Resist switch
            {
                "valour" => EffectiveAbility(hero, Ability.Valour),
                "wisdom" => EffectiveAbility(hero, Ability.Wisdom),
                _ => 0,
            };
            if (ward > 0 && _wildRandom.NextInt(100) < Math.Clamp(ward - 30, 0, 60))
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildDangerWarded, hero.Region, -1, -1, -1, hero.Id, Value: w, Amount: h));
                continue;
            }

            hero.ArriveTick += hazard.Delay * TicksPerHour;
            if (DailyOf(hero.Id) is { } record)
            {
                record.Fatigue = Math.Min(MaxNeed, record.Fatigue + hazard.Fatigue);
                record.Hunger = Math.Min(MaxNeed, record.Hunger + hazard.Hunger);
            }

            if (hazard.Stress > 0)
            {
                AddStress(hero, hazard.Stress);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildDanger, hero.Region, -1, -1, -1, hero.Id, Value: w, Amount: h));
        }
    }

    /// <summary>On the road with an empty saddlebag, a hungry hero eats from the catch (fish or meat) when there is any; true when they ate.</summary>
    private bool EatFromSatchel(Character hero, DailyRecord record)
    {
        if (WayfarerOf(hero.Id) is not { } wayfarer)
        {
            return false;
        }

        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            if (wayfarer.Satchel[c] > 0 && TrailFood(c))
            {
                wayfarer.Satchel[c]--;
                record.Hunger = Math.Max(0, record.Hunger - MealFill);
                record.Meals++;
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- what the hero does there

    /// <summary>
    /// Why the hero cannot work the way: "self" (dead or not a hero), "way" (no such way), "far" (neither on it nor at
    /// one of its ends), "busy"; null when they can.
    /// </summary>
    public string? WayObstacle(Character hero, int wayIndex)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || !IsHero(hero.Id))
        {
            return "self";
        }

        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return "way";
        }

        Way way = _ways[wayIndex];
        bool on = hero.TravelTo >= 0 ? WayOfTraveller(hero) == wayIndex : hero.Army < 0 && (hero.Region == way.A || hero.Region == way.B);
        if (!on)
        {
            return "far";
        }

        return IsBusy(hero) ? "busy" : null;
    }

    /// <summary>Why the hero cannot hunt the beast: a <see cref="WayObstacle"/>, "beast" (not about now), "game" (hunted out), "full" (the satchel is full); null when they can.</summary>
    public string? HuntObstacle(Character hero, int wayIndex, int beast, bool spare = false)
    {
        if (WayObstacle(hero, wayIndex) is { } why)
        {
            return why;
        }

        if (IsFollowingCliffDetour(hero))
        {
            return "cliff_detour";
        }

        if (!BeastAbout(wayIndex, beast) || (spare && !WildOf(_ways[wayIndex]).Creatures[beast].Spirit))
        {
            return "beast";
        }

        if (_ways[wayIndex].Game < SpentStock && !WildOf(_ways[wayIndex]).Creatures[beast].Spirit)
        {
            return "game";
        }

        return !spare && WayfarerOf(hero.Id) is { } wayfarer && wayfarer.Carried >= Wayfarer.SatchelSize ? "full" : null;
    }

    /// <summary>Per cent odds the hero brings the beast down (or, sparing a spirit, comes near enough to be blessed).</summary>
    public int HuntOdds(Character hero, int wayIndex, int beast, bool spare = false)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return 0;
        }

        Way way = _ways[wayIndex];
        WildCreatureDef def = WildOf(way).Creatures[Math.Clamp(beast, 0, WildOf(way).Creatures.Count - 1)];
        if (spare)
        {
            return Math.Clamp(40 + EffectiveAbility(hero, Ability.Wisdom) - 50 + (EffectiveAbility(hero, Ability.Charm) / 4) - (def.Difficulty / 4), 10, 90);
        }

        return Math.Clamp(50 + EffectiveAbility(hero, Ability.Valour) - def.Difficulty + ((way.Game - 500) / 25), 5, 95);
    }

    /// <summary>Why the hero cannot gather there: a <see cref="WayObstacle"/>, "season", "rare" (only on a wild way), "bounty" (picked bare), "remains" (no battle leavings), "full"; null when they can.</summary>
    public string? GatherObstacle(Character hero, int wayIndex, int gather)
    {
        if (WayObstacle(hero, wayIndex) is { } why)
        {
            return why;
        }

        if (IsFollowingCliffDetour(hero))
        {
            return "cliff_detour";
        }

        Way way = _ways[wayIndex];
        WildDef kind = WildOf(way);
        if (gather < 0)
        {
            if (kind.Remains is null || way.Remains < SpentStock)
            {
                return "remains";
            }
        }
        else
        {
            if (gather >= kind.Gathers.Count)
            {
                return "way";
            }

            WildGatherDef def = kind.Gathers[gather];
            if (!InSeason(def.Seasons))
            {
                return "season";
            }

            if (def.Rare && !IsWild(way))
            {
                return "rare";
            }

            if (!TideAllows(def.Tide, Tick))
            {
                return "tide";
            }

            if (way.Bounty < SpentStock)
            {
                return "bounty";
            }
        }

        return WayfarerOf(hero.Id) is { } wayfarer && wayfarer.Carried >= Wayfarer.SatchelSize ? "full" : null;
    }

    private void HaltOnWay(HaltOnWayCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { IsAlive: true } hero || hero.TravelTo < 0 || WayOfTraveller(hero) < 0)
        {
            return;
        }

        Wayfarer wayfarer = WayfarerFor(hero);
        if (!command.Halt && (wayfarer.Held || IsBusy(hero)))
        {
            // Finish the current activity or deal with the people blocking the road before moving on.
            return;
        }

        wayfarer.Halted = command.Halt;
    }

    private void HuntWild(HuntWildCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || HuntObstacle(hero, command.Way, command.Beast, command.Spare) is not null)
        {
            return;
        }

        Way way = _ways[command.Way];
        WildCreatureDef def = WildOf(way).Creatures[command.Beast];
        Wayfarer wayfarer = WayfarerFor(hero);
        if (hero.TravelTo >= 0)
        {
            wayfarer.Halted = true;
        }

        Busy(hero, def.Hours);
        wayfarer.Hunts++;
        int odds = HuntOdds(hero, command.Way, command.Beast, command.Spare);
        bool won = _wildRandom.NextInt(100) < odds;
        if (def.Spirit)
        {
            way.SpiritGoneUntil = Day + SeasonDaysLeft();
        }

        if (command.Spare)
        {
            if (won)
            {
                wayfarer.Spared++;
                wayfarer.BlessedUntil = Day + BlessingDays;
                way.Bounty = 1000;
                hero.Fame += 3;
                AddStress(hero, -15);
            }

            _events.Add(new CampaignEvent(Tick, won ? CampaignEventKind.WildSpiritSpared : CampaignEventKind.WildSpiritFled, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: command.Beast));
            return;
        }

        if (won)
        {
            wayfarer.Kills++;
            int units = def.Units + (EffectiveAbility(hero, Ability.Valour) >= def.Difficulty + 20 ? 1 : 0);
            Put(wayfarer, def.Commodity, units);
            if (def.Extra is { } extra)
            {
                Put(wayfarer, extra, def.ExtraUnits);
            }

            if (def.Spirit)
            {
                wayfarer.Slain++;
                hero.Fame += 6;
                AddStress(hero, 10);
                way.CursedUntil = Day + DaysPerYear;
                way.Game /= 2;
            }
            else
            {
                way.Game = Math.Max(0, way.Game - 80);
                hero.Fame += def.Danger >= 3 ? 3 : def.Danger >= 2 ? 1 : 0;
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildHunted, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: command.Beast));
            return;
        }

        way.Game = Math.Max(0, way.Game - 20);
        if (def.Danger > 0)
        {
            AddStress(hero, def.Danger * 5);
            if (DailyOf(hero.Id) is { } record)
            {
                record.Fatigue = Math.Min(MaxNeed, record.Fatigue + (def.Danger * 6));
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildHuntFailed, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: command.Beast));
    }

    private void GatherWild(GatherWildCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || GatherObstacle(hero, command.Way, command.Gather) is not null)
        {
            return;
        }

        Way way = _ways[command.Way];
        WildDef kind = WildOf(way);
        Wayfarer wayfarer = WayfarerFor(hero);
        if (hero.TravelTo >= 0)
        {
            wayfarer.Halted = true;
        }

        wayfarer.Gathers++;
        if (command.Gather < 0)
        {
            WildRemainsDef remains = kind.Remains!;
            Busy(hero, remains.Hours);
            int found = Math.Max(1, remains.Units * way.Remains / 1000 + _wildRandom.NextInt(2));
            Put(wayfarer, remains.Commodity, found);
            way.Remains = Math.Max(0, way.Remains - 250);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildGathered, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: -1));
            return;
        }

        WildGatherDef def = kind.Gathers[command.Gather];
        Busy(hero, def.Hours);
        int units = Math.Max(1, def.Units * (500 + way.Bounty) / 1000 + (EffectiveAbility(hero, Ability.Wisdom) >= 60 ? 1 : 0));
        Put(wayfarer, def.Commodity, units);
        way.Bounty = Math.Max(0, way.Bounty - (def.Rare ? 250 : 100));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WildGathered, LocationOf(hero), -1, -1, -1, hero.Id, Value: command.Way, Amount: command.Gather));
    }

    /// <summary>Why the hero cannot sell the catch: "self", "road" (on the way), "town" (no market where they stand), "empty"; null when they can.</summary>
    public string? SellCatchObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || !IsHero(hero.Id))
        {
            return "self";
        }

        if (hero.TravelTo >= 0)
        {
            return "road";
        }

        if (CityAt(hero.Region) is null)
        {
            return "town";
        }

        return WayfarerOf(hero.Id) is { Carried: > 0 } ? null : "empty";
    }

    /// <summary>Silver the town's traders would pay for the satchel now.</summary>
    public int CatchWorth(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (CityAt(hero.Region) is not { } city || WayfarerOf(hero.Id) is not { } wayfarer)
        {
            return 0;
        }

        long fen = 0;
        for (int c = 0; c < wayfarer.Satchel.Length; c++)
        {
            fen += (long)wayfarer.Satchel[c] * PriceOf(city, c) * CatchPricePercent / 100;
        }

        return (int)(fen / 100);
    }

    private void SellCatch(SellCatchCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || SellCatchObstacle(hero) is not null)
        {
            return;
        }

        City city = CityAt(hero.Region)!;
        Wayfarer wayfarer = WayfarerOf(hero.Id)!;
        int silver = CatchWorth(hero);
        int fish = silver == 0 ? CommodityIndexOf(FishCommodity) : -1;
        int donated = fish < 0 ? 0 : wayfarer.Satchel[fish];
        int units = 0;
        for (int c = 0; c < wayfarer.Satchel.Length; c++)
        {
            if (wayfarer.Satchel[c] > 0)
            {
                city.Stock[c] += wayfarer.Satchel[c] * 1000L;
                units += wayfarer.Satchel[c];
                wayfarer.Satchel[c] = 0;
            }
        }

        if (donated > 0) OfferFishSupper(hero, city, fish, donated);
        hero.Silver += silver;
        _cityDirty = true;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CatchSold, hero.Region, -1, -1, -1, hero.Id, Value: units, Amount: silver));
    }

    private void Put(Wayfarer wayfarer, ContentId commodity, int units)
    {
        int c = CommodityIndexOf(commodity);
        if (c < 0 || units <= 0)
        {
            return;
        }

        int room = Wayfarer.SatchelSize - wayfarer.Carried;
        wayfarer.Satchel[c] += Math.Clamp(units, 0, Math.Max(0, room));
    }

    private void Busy(Character hero, int hours)
    {
        LifeRecord record = Life(hero);
        record.BusyUntil = Math.Max(record.BusyUntil, Tick) + hours * TicksPerHour;
    }

    /// <summary>Days left in the current season (at least one).</summary>
    private int SeasonDaysLeft()
    {
        int count = SeasonCountAt(Day);
        for (int day = Day + 1; day < Day + 400; day++)
        {
            if (SeasonCountAt(day) != count)
            {
                return day - Day;
            }
        }

        return 90;
    }

    private int SeasonCountAt(int day)
    {
        if (_calendar is null || _calendar.Seasons.Count == 0)
        {
            return day / 90;
        }

        int year = 0;
        for (int s = 0; s < _calendar.Seasons.Count; s++)
        {
            year += _calendar.Seasons[s].Days;
        }

        int into = (day + _daysBeforeStart) % Math.Max(1, year);
        int index = 0;
        for (int s = 0; s < _calendar.Seasons.Count; s++)
        {
            if (into < _calendar.Seasons[s].Days)
            {
                index = s;
                break;
            }

            into -= _calendar.Seasons[s].Days;
        }

        return ((day + _daysBeforeStart) / Math.Max(1, year) * _calendar.Seasons.Count) + index;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteWildsHash(StateHasher hasher)
    {
        bool withCargoTolls = _ways.Any(way => way.CargoTollRemainder != 0);
        hasher.Add(withCargoTolls ? _ways.Count | int.MinValue : _ways.Count);
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            hasher.Add(way.Worn);
            hasher.Add(way.Game);
            hasher.Add(way.Bounty);
            hasher.Add(way.Remains);
            hasher.Add(way.Traffic);
            hasher.Add(way.SpiritGoneUntil);
            hasher.Add(way.CursedUntil);
            if (withCargoTolls)
            {
                hasher.Add(way.CargoTollRemainder);
            }
        }

        hasher.Add(_wayfarers.Count);
        for (int i = 0; i < _wayfarers.Count; i++)
        {
            Wayfarer x = _wayfarers[i];
            hasher.Add(x.Person);
            hasher.Add(x.Halted ? 1 : 0);
            hasher.Add(x.BlessedUntil);
            hasher.Add(x.Hunts);
            hasher.Add(x.Kills);
            hasher.Add(x.Gathers);
            hasher.Add(x.Crossings);
            hasher.Add(x.Spared);
            hasher.Add(x.Slain);
            for (int c = 0; c < x.Satchel.Length; c++)
            {
                hasher.Add(x.Satchel[c]);
            }
        }

        RandomState state = _wildRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
        WriteRoadsHash(hasher);
    }

    private void SaveWilds(SimWriter writer)
    {
        // Older maps have a positive way count and no fractional cargo tolls.
        bool withCargoTolls = _ways.Any(way => way.CargoTollRemainder != 0);
        writer.WriteInt32(withCargoTolls ? _ways.Count | int.MinValue : _ways.Count);
        for (int i = 0; i < _ways.Count; i++)
        {
            Way way = _ways[i];
            writer.WriteInt32(way.Worn);
            writer.WriteInt32(way.Game);
            writer.WriteInt32(way.Bounty);
            writer.WriteInt32(way.Remains);
            writer.WriteInt32(way.Traffic);
            writer.WriteInt32(way.SpiritGoneUntil);
            writer.WriteInt32(way.CursedUntil);
            if (withCargoTolls)
            {
                writer.WriteByte(way.CargoTollRemainder);
            }
        }

        writer.WriteInt32(_wayfarers.Count);
        for (int i = 0; i < _wayfarers.Count; i++)
        {
            Wayfarer x = _wayfarers[i];
            writer.WriteInt32(x.Person);
            writer.WriteBool(x.Halted);
            writer.WriteInt32(x.BlessedUntil);
            writer.WriteInt32(x.Hunts);
            writer.WriteInt32(x.Kills);
            writer.WriteInt32(x.Gathers);
            writer.WriteInt32(x.Crossings);
            writer.WriteInt32(x.Spared);
            writer.WriteInt32(x.Slain);
            writer.WriteInt32(x.Satchel.Length);
            for (int c = 0; c < x.Satchel.Length; c++)
            {
                writer.WriteInt32(x.Satchel[c]);
            }
        }

        RandomState state = _wildRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        SaveRoads(writer);
    }

    private void LoadWilds(SimReader reader)
    {
        int encodedCount = reader.ReadInt32();
        bool withCargoTolls = encodedCount < 0;
        int count = encodedCount & int.MaxValue;
        if (count != _ways.Count)
        {
            throw new InvalidDataException($"Snapshot has {count} wild ways, this map has {_ways.Count}.");
        }

        for (int i = 0; i < count; i++)
        {
            Way way = _ways[i];
            way.Worn = reader.ReadInt32();
            way.Game = reader.ReadInt32();
            way.Bounty = reader.ReadInt32();
            way.Remains = reader.ReadInt32();
            way.Traffic = reader.ReadInt32();
            way.SpiritGoneUntil = reader.ReadInt32();
            way.CursedUntil = reader.ReadInt32();
            way.CargoTollRemainder = withCargoTolls ? reader.ReadByte() : (byte)0;
            if (way.CargoTollRemainder >= 100)
            {
                throw new InvalidDataException("Invalid fractional cargo toll.");
            }
        }

        _wayfarers.Clear();
        int people = reader.ReadInt32();
        for (int i = 0; i < people; i++)
        {
            int person = reader.ReadInt32();
            bool halted = reader.ReadBool();
            int blessed = reader.ReadInt32();
            int hunts = reader.ReadInt32();
            int kills = reader.ReadInt32();
            int gathers = reader.ReadInt32();
            int crossings = reader.ReadInt32();
            int spared = reader.ReadInt32();
            int slain = reader.ReadInt32();
            int length = reader.ReadInt32();
            var x = new Wayfarer(person, _commodityDefs.Length)
            {
                Halted = halted,
                BlessedUntil = blessed,
                Hunts = hunts,
                Kills = kills,
                Gathers = gathers,
                Crossings = crossings,
                Spared = spared,
                Slain = slain,
            };
            for (int c = 0; c < length; c++)
            {
                int units = reader.ReadInt32();
                if (c < x.Satchel.Length)
                {
                    x.Satchel[c] = units;
                }
            }

            _wayfarers.Add(x);
        }

        _wildRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        LoadRoads(reader);
    }
}
