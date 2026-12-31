using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The sea and what crosses it: sea regions only fleets pass through, ships each court builds at its harbours and
/// lends to the armies it sends over the water, lanes that the seasons and the age of discovery open and close,
/// fights at sea settled on the spot, storms, the fog over lands nobody of the court has seen, and the goods and
/// trade that run between realms at peace.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Soldiers one ship carries; an army needs a ship for every forty men (rounded up) to put to sea.</summary>
    public const int MenPerShip = 40;

    /// <summary>A court builds no more ships than this for each harbour it holds.</summary>
    public const int ShipsPerPort = 8;

    /// <summary>Ships waiting at each harbour a court holds when the world starts.</summary>
    public const int StartingShipsPerPort = 3;

    /// <summary>Every this many days each held harbour launches a ship, up to <see cref="ShipsPerPort"/>.</summary>
    public const int ShipBuildDays = 2;

    /// <summary>Silver a court pays to send navigators out over a sea region it knows.</summary>
    public const int ExploreCost = 60;

    /// <summary>Most silver a day one trade partner can bring a court.</summary>
    public const int TradeCapPerPartner = 12;

    /// <summary>Chance in a hundred each day that a fleet at sea meets a storm; far higher in a closed season.</summary>
    public const int StormChance = 3;

    public const int ClosedSeasonStormChance = 30;

    /// <summary>Map units a fleet sails a day, whatever the soldiers aboard would march.</summary>
    private static readonly Fix64 SailUnitsPerDay = Fix64.FromInt(150);

    /// <summary>Chance in a hundred, each hour, that two hostile fleets under way in the same sea find each other.</summary>
    public const int InterceptChance = 35;

    /// <summary>Chance in a hundred, each hour, that a fleet keeping station catches a hostile fleet in its sea.</summary>
    public const int StationInterceptChance = 60;

    private bool[] _sea = Array.Empty<bool>();
    private int[] _landRegions = Array.Empty<int>();
    private int[][] _regionGoods = Array.Empty<int[]>();
    private int[] _regionContinent = Array.Empty<int>();
    private Good[] _goods = Array.Empty<Good>();
    private ContentId[] _continents = Array.Empty<ContentId>();
    private ulong[][] _known = Array.Empty<ulong[]>();
    private ulong[] _continentsSeen = Array.Empty<ulong>();
    private ulong[] _tradePartners = Array.Empty<ulong>();
    private int[] _tradeIncome = Array.Empty<int>();
    private int[] _goodsIncome = Array.Empty<int>();
    private bool _anySea;

    /// <summary>True when the map has sea regions at all; maps without them skip every sea rule.</summary>
    public bool HasSea => _anySea;

    public bool IsSea(int region) => _sea[region];

    /// <summary>Land regions in ascending index order.</summary>
    public IReadOnlyList<int> LandRegions => _landRegions;

    /// <summary>The trade goods of this world in ascending id order; region goods are indices into it.</summary>
    public IReadOnlyList<Good> GoodsList => _goods;

    /// <summary>Indices into <see cref="GoodsList"/> of the goods a region produces.</summary>
    public IReadOnlyList<int> GoodsOf(int region) => _regionGoods[region];

    /// <summary>The continents of this world in ascending id order (-1 for a region that names none).</summary>
    public IReadOnlyList<ContentId> ContinentList => _continents;

    public int ContinentOf(int region) => _regionContinent[region];

    /// <summary>Silver the faction earned yesterday from trade partners.</summary>
    public int TradeIncome(int faction) => ValidFaction(faction) ? _tradeIncome[faction] : 0;

    /// <summary>Silver the faction earned yesterday from the goods it holds.</summary>
    public int GoodsIncome(int faction) => ValidFaction(faction) ? _goodsIncome[faction] : 0;

    /// <summary>Whether faction <paramref name="faction"/> traded with <paramref name="other"/> yesterday.</summary>
    public bool Trades(int faction, int other) =>
        ValidFaction(faction) && ValidFaction(other) && (_tradePartners[faction] & (1UL << other)) != 0;

    /// <summary>Indices into <see cref="GoodsList"/> of the goods the faction holds in some region today, ascending.</summary>
    public IReadOnlyList<int> HeldGoods(int faction)
    {
        var held = new bool[_goods.Length];
        for (int i = 0; i < _landRegions.Length; i++)
        {
            int r = _landRegions[i];
            if (ValidFaction(faction) && _regions[r].Owner == faction)
            {
                foreach (int g in _regionGoods[r])
                {
                    held[g] = true;
                }
            }
        }

        var list = new List<int>();
        for (int g = 0; g < held.Length; g++)
        {
            if (held[g])
            {
                list.Add(g);
            }
        }

        return list;
    }

    /// <summary>Indices into <see cref="GoodsList"/> of the goods the faction lacks but gets from its trade partners (as reckoned yesterday), ascending.</summary>
    public IReadOnlyList<int> ImportsOf(int faction)
    {
        var list = new List<int>();
        if (!ValidFaction(faction))
        {
            return list;
        }

        var own = new bool[_goods.Length];
        var brought = new bool[_goods.Length];
        foreach (int g in HeldGoods(faction))
        {
            own[g] = true;
        }

        for (int i = 0; i < _landRegions.Length; i++)
        {
            int r = _landRegions[i];
            int owner = _regions[r].Owner;
            if (owner >= 0 && owner != faction && Trades(faction, owner))
            {
                foreach (int g in _regionGoods[r])
                {
                    brought[g] = true;
                }
            }
        }

        for (int g = 0; g < _goods.Length; g++)
        {
            if (brought[g] && !own[g])
            {
                list.Add(g);
            }
        }

        return list;
    }

    /// <summary>Whether the faction's people have seen the region; a free band, outside every court, knows the ground it walks.</summary>
    public bool Knows(int faction, int region) =>
        !ValidFaction(faction) || (_known[faction][region >> 6] & (1UL << (region & 63))) != 0;

    /// <summary>Whether the faction has seen any region of the continent.</summary>
    public bool HasSeenContinent(int faction, int continent) =>
        continent < 0 || !ValidFaction(faction) || (_continentsSeen[faction] & (1UL << continent)) != 0;

    /// <summary>Regions the faction knows.</summary>
    public int KnownCount(int faction)
    {
        if (!ValidFaction(faction))
        {
            return _regions.Length;
        }

        int count = 0;
        foreach (ulong word in _known[faction])
        {
            count += System.Numerics.BitOperations.PopCount(word);
        }

        return count;
    }

    /// <summary>Whether fleets may set out into a sea region today: the age of discovery has reached it and the season does not close it.</summary>
    public bool SeaOpen(int region)
    {
        Region data = _regionData[region];
        if (!data.IsSea)
        {
            return true;
        }

        if (Day < data.OpensDay)
        {
            return false;
        }

        Season? season = CurrentSeason;
        return season is null || !Contains(data.Closed, season.Id);
    }

    /// <summary>Ships an army needs to put to sea.</summary>
    public static int ShipsNeeded(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        return (army.Strength + MenPerShip - 1) / MenPerShip;
    }

    /// <summary>Harbours the faction holds.</summary>
    public int PortsHeld(int faction)
    {
        int ports = 0;
        for (int i = 0; i < _landRegions.Length; i++)
        {
            int r = _landRegions[i];
            if (_regions[r].Owner == faction && _regionData[r].Port)
            {
                ports++;
            }
        }

        return ports;
    }

    /// <summary>
    /// Whether an army may step from <paramref name="from"/> into <paramref name="to"/>: a court's army goes only where its
    /// people have been or seen; only a court's army puts to sea, from a harbour, into a lane open today (once at sea,
    /// a fleet sails on whatever the season).
    /// </summary>
    /// <summary>
    /// A fleet keeping station: an army at rest afloat on a sea region. It catches hostile fleets crossing its sea more
    /// often, shuts that sea to the trade of courts at war with it, and is victualled from an own harbour on its shore.
    /// </summary>
    public bool OnStation(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        return army.IsAlive && army.AtSea && army.State == ArmyState.Idle && army.Node >= 0 && _sea[army.Node];
    }

    /// <summary>The sea region an army afloat is in (the nearer end of its lane, or the sea end of a harbour lane), or -1 ashore.</summary>
    public int SeaZone(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (!_anySea || !army.AtSea || !army.IsAlive)
        {
            return -1;
        }

        int region = RegionOf(army);
        if (_sea[region])
        {
            return region;
        }

        if (army.Node < 0)
        {
            int other = region == army.EdgeFrom ? army.EdgeTo : army.EdgeFrom;
            if (other >= 0 && _sea[other])
            {
                return other;
            }
        }

        return -1;
    }

    /// <summary>True when a fleet of a court at war with <paramref name="faction"/> keeps station on <paramref name="sea"/>.</summary>
    public bool Blockaded(int faction, int sea)
    {
        if (!_anySea || sea < 0 || !_sea[sea])
        {
            return false;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.Node == sea && army.Faction >= 0 && army.Faction != faction && OnStation(army) && AtWar(army.Faction, faction))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The lowest-index harbour of the army's own court on the shore of the sea it keeps station on, or -1.</summary>
    public int SupplyPort(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (!OnStation(army) || army.Faction < 0)
        {
            return -1;
        }

        int best = -1;
        int[] links = _links[army.Node];
        for (int k = 0; k < links.Length; k++)
        {
            int r = links[k];
            if (!_sea[r] && _regionData[r].Port && _regions[r].Owner == army.Faction && (best < 0 || r < best))
            {
                best = r;
            }
        }

        return best;
    }

    /// <summary>Silver a fleet costs to raise.</summary>
    public const int FleetCost = 360;

    /// <summary>Marines of each of the two kinds (the culture's infantry and archers) a new fleet carries.</summary>
    public const int FleetMarines = 40;

    /// <summary>The own harbour a fleet raised on <paramref name="sea"/> would put out from (the lowest index), or -1.</summary>
    public int FleetHarbour(int faction, int sea)
    {
        if (!_anySea || !ValidFaction(faction) || sea < 0 || sea >= _regions.Length || !_sea[sea])
        {
            return -1;
        }

        int[] links = _links[sea];
        int best = -1;
        for (int k = 0; k < links.Length; k++)
        {
            int r = links[k];
            if (!_sea[r] && _regionData[r].Port && _regions[r].Owner == faction && (best < 0 || r < best))
            {
                best = r;
            }
        }

        return best;
    }

    /// <summary>True when the court can raise a fleet on the sea now: an own harbour on it, the sea known and open, the silver and the ships in hand.</summary>
    public bool CanRaiseFleet(int faction, int sea) =>
        FleetHarbour(faction, sea) >= 0 && Knows(faction, sea) && SeaOpen(sea)
        && _factions[faction].Silver >= FleetCost && _factions[faction].Ships >= (2 * FleetMarines + MenPerShip - 1) / MenPerShip;

    private void RaiseFleet(RaiseFleetCommand command)
    {
        int faction = command.PlayerId;
        if (!TryGetRegionIndex(command.Region, out int sea) || !CanRaiseFleet(faction, sea))
        {
            return;
        }

        ContentId culture = _factions[faction].Culture;
        IReadOnlyList<UnitType> units = _content.UnitsOf(culture);
        UnitType? marine = units.FirstOrDefault(u => u.Role == UnitRole.Infantry) ?? units.FirstOrDefault();
        UnitType? archer = units.FirstOrDefault(u => u.Role == UnitRole.Archer) ?? marine;
        if (marine is null || archer is null)
        {
            return;
        }

        var squads = new List<ArmySquad> { new(marine.Id, FleetMarines), new(archer.Id, FleetMarines) };
        var fleet = new Army(_nextArmyId++, faction, culture, squads)
        {
            Node = sea,
            EdgeFrom = sea,
            Food = Fix64.FromInt(MaxFoodDays),
            Morale = StartingMorale,
        };
        fleet.Ships = ShipsNeeded(fleet);
        _factions[faction].Ships -= fleet.Ships;
        _factions[faction].Silver -= FleetCost;
        _armies.Add(fleet);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FleetRaised, sea, fleet.Id, -1, faction, Amount: fleet.Ships));
    }

    /// <summary>Hourly: hostile fleets in the same sea may find each other; a fleet keeping station is the better lookout.</summary>
    private void SeaIntercepts()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army a = _armies[i];
            int zone = SeaZone(a);
            if (zone < 0 || !CanFight(a))
            {
                continue;
            }

            for (int j = i + 1; j < _armies.Count; j++)
            {
                Army b = _armies[j];
                if (SeaZone(b) != zone || !CanFight(b) || !Hostile(a, b))
                {
                    continue;
                }

                int chance = OnStation(a) || OnStation(b) ? StationInterceptChance : InterceptChance;
                if (Random.NextInt(100) >= chance)
                {
                    continue;
                }

                NavalBattle(a, b, zone);
                if (!CanFight(a))
                {
                    break;
                }
            }
        }
    }

    public bool CanEnter(Army army, int from, int to) =>
        CanCompleteSeasonalCrossing(from, to, Tick, 1) && CanEnterTerrain(army, from, to);

    private bool CanEnterTerrain(Army army, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (!_anySea)
        {
            return true;
        }

        if (!Knows(army.Faction, to))
        {
            return false;
        }

        if (!_sea[to])
        {
            return true;
        }

        if (army.Faction < 0)
        {
            return false;
        }

        if (_sea[from])
        {
            return true;
        }

        // Putting to sea takes a harbour, an open lane and enough of the court's ships for every man.
        return _regionData[from].Port && SeaOpen(to) && (army.Ships > 0 || _factions[army.Faction].Ships >= ShipsNeeded(army));
    }

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Indexes the sea, goods and continents of the map; called once from the constructor.</summary>
    private void InitSea()
    {
        int n = _regionData.Length;
        _sea = new bool[n];
        var land = new List<int>(n);
        _goods = _content.Goods.ToArray();
        _continents = _content.Continents.Select(c => c.Id).ToArray();
        _regionGoods = new int[n][];
        _regionContinent = new int[n];
        for (int r = 0; r < n; r++)
        {
            Region data = _regionData[r];
            _sea[r] = data.IsSea;
            _anySea |= data.IsSea;
            if (!data.IsSea)
            {
                land.Add(r);
            }

            var goods = new List<int>(data.Goods.Count);
            foreach (ContentId good in data.Goods)
            {
                int g = Array.FindIndex(_goods, x => x.Id == good);
                if (g >= 0 && !goods.Contains(g))
                {
                    goods.Add(g);
                }
            }

            goods.Sort();
            _regionGoods[r] = goods.ToArray();
            _regionContinent[r] = data.Continent is { } c ? Array.FindIndex(_continents, x => x == c) : -1;
        }

        _landRegions = land.ToArray();
        int f = _factions.Length;
        int words = (n + 63) / 64;
        _known = new ulong[f][];
        for (int i = 0; i < f; i++)
        {
            _known[i] = new ulong[words];
        }

        _continentsSeen = new ulong[f];
        _tradePartners = new ulong[f];
        _tradeIncome = new int[f];
        _goodsIncome = new int[f];
    }

    /// <summary>
    /// Opening state of the sea: every court knows the continents it holds land on and the waters off their coasts,
    /// and keeps a few ships at each of its harbours. Trade partners are reckoned once so the first day opens no flood
    /// of new routes.
    /// </summary>
    private void SeedSea()
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            ulong home = 0;
            bool anyContinentless = false;
            for (int r = 0; r < _regions.Length; r++)
            {
                if (_regions[r].Owner == f)
                {
                    if (_regionContinent[r] >= 0)
                    {
                        home |= 1UL << _regionContinent[r];
                    }
                    else
                    {
                        anyContinentless = true;
                    }
                }
            }

            for (int r = 0; r < _regions.Length; r++)
            {
                int c = _regionContinent[r];
                bool onHome = c >= 0 ? (home & (1UL << c)) != 0 : anyContinentless || home == 0;
                if (!onHome || _sea[r])
                {
                    continue;
                }

                Reveal(f, r, events: false);
                int[] links = _links[r];
                for (int k = 0; k < links.Length; k++)
                {
                    Reveal(f, links[k], events: false);
                }
            }

            _factions[f].Ships = StartingShipsPerPort * PortsHeld(f);
        }

        if (_anySea)
        {
            Trade(events: false, pay: false);
        }
    }

    /// <summary>Marks a region as seen by the faction, telling the chronicle when it is the first sight of a continent.</summary>
    private void Reveal(int faction, int region, bool events = true)
    {
        if (!ValidFaction(faction))
        {
            return;
        }

        _known[faction][region >> 6] |= 1UL << (region & 63);
        int c = _regionContinent[region];
        if (c >= 0 && (_continentsSeen[faction] & (1UL << c)) == 0)
        {
            _continentsSeen[faction] |= 1UL << c;
            if (events && !_sea[region])
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ContinentSighted, region, -1, -1, faction, Value: c));
            }
        }
    }

    /// <summary>Every court's armies see the ground they stand on or cross, and the regions next to it.</summary>
    private void RevealAroundArmies()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Faction < 0)
            {
                continue;
            }

            int at = army.Node >= 0 ? army.Node : army.EdgeTo;
            if (army.Node >= 0 && _travelLinks.TryGetValue(at, out var crossings))
            {
                foreach (int next in crossings.Skip(_links[at].Length))
                {
                    if (CanCompleteSeasonalCrossing(at, next, Tick, 1))
                    {
                        Reveal(army.Faction, next);
                    }
                }
            }

            if (Knows(army.Faction, at) && (army.Node >= 0 || Knows(army.Faction, army.EdgeFrom)) && AllLinksKnown(army.Faction, at))
            {
                continue;
            }

            Reveal(army.Faction, at);
            int[] links = _links[at];
            for (int k = 0; k < links.Length; k++)
            {
                Reveal(army.Faction, links[k]);
            }
        }
    }

    private bool AllLinksKnown(int faction, int region)
    {
        int[] links = _links[region];
        for (int k = 0; k < links.Length; k++)
        {
            if (!Knows(faction, links[k]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// An army about to leave <paramref name="from"/> for <paramref name="to"/>: stepping off a harbour onto the sea it
    /// borrows ships from its court, and it stays put (with a note for the chronicle) when the lane is shut or the
    /// harbour has too few ships. Returns false when it may not go.
    /// </summary>
    private bool Embark(Army army, int from, int to)
    {
        if (!_anySea || !_sea[to] || _sea[from] || army.Ships > 0)
        {
            return true;
        }

        int need = ShipsNeeded(army);
        if (army.Faction < 0 || !_regionData[from].Port || !SeaOpen(to) || _factions[army.Faction].Ships < need)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FleetHeld, from, army.Id, -1, army.Faction, Value: to, Amount: need));
            return false;
        }

        _factions[army.Faction].Ships -= need;
        army.Ships = need;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FleetSailed, from, army.Id, -1, army.Faction, Value: to, Amount: need));
        return true;
    }

    /// <summary>An army reaching land from the sea goes ashore and its ships go back to its court.</summary>
    private void Disembark(Army army, int region)
    {
        if (army.Ships <= 0 || _sea[region])
        {
            return;
        }

        if (ValidFaction(army.Faction))
        {
            _factions[army.Faction].Ships += army.Ships;
        }

        army.Ships = 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FleetLanded, region, army.Id, -1, army.Faction));
    }

    /// <summary>
    /// Two hostile fleets that meet on the water fight it out at once: each side's strength, morale and admiral's
    /// wisdom, with a deterministic roll, decide it. The loser loses about half its men and ships and turns back;
    /// the winner loses a sixth or so.
    /// </summary>
    private void NavalBattle(Army a, Army b, int region)
    {
        int generalA = a.General;
        int generalB = b.General;
        int powerA = NavalPower(a) * (80 + Random.NextInt(41));
        int powerB = NavalPower(b) * (80 + Random.NextInt(41));
        Army winner = powerA >= powerB ? a : b;
        Army loser = winner == a ? b : a;
        int lostLoser = Sink(loser, 35 + Random.NextInt(21));
        int lostWinner = Sink(winner, 10 + Random.NextInt(11));
        a.Battles++;
        b.Battles++;
        winner.Victories++;
        winner.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), winner.Morale + VictoryMorale);
        loser.Morale = Fix64.Max(Fix64.Zero, loser.Morale - DefeatMorale);
        winner.GraceTicks = Math.Max(winner.GraceTicks, TicksPerHour);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.NavalBattle, region, winner.Id, loser.Id, SideOf(winner), Value: lostWinner, Amount: lostLoser));
        if (!loser.IsAlive)
        {
            // Sink already struck it off.
        }
        else
        {
            Retreat(loser);
        }

        AfterBattle(a, b, generalA, generalB, winner, loser, region);
    }

    private int NavalPower(Army army)
    {
        int wisdom = CharacterById(army.General) is { IsAlive: true } admiral ? admiral.Wisdom : 0;
        int morale = Math.Clamp(army.Morale.FloorToInt(), 0, MaxMorale);
        return Math.Max(1, army.Strength * (50 + morale) / 100 * (100 + wisdom) / 100);
    }

    /// <summary>Takes a share of every block of an army (and of its ships) to the bottom; returns the men lost. An army left with nobody is destroyed.</summary>
    private int Sink(Army army, int percent)
    {
        int lost = 0;
        for (int s = army.Squads.Count - 1; s >= 0; s--)
        {
            ArmySquad squad = army.Squads[s];
            int drowned = Math.Max(1, squad.Count * percent / 100);
            lost += Math.Min(drowned, squad.Count);
            int left = squad.Count - drowned;
            if (left <= 0)
            {
                army.Squads.RemoveAt(s);
            }
            else
            {
                army.Squads[s] = squad.Shrunk(left);
            }
        }

        army.Ships = Math.Max(0, army.Ships - (army.Ships * percent + 99) / 100);
        if (army.Squads.Count == 0)
        {
            Destroy(army);
        }

        return lost;
    }

    /// <summary>The day at sea: storms, ships launched at the harbours, lanes that open with the age, goods and trade.</summary>
    private void SeaDaily()
    {
        if (!_anySea)
        {
            return;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Ships <= 0 || army.State == ArmyState.InBattle)
            {
                continue;
            }

            int at = army.Node >= 0 ? army.Node : _sea[army.EdgeTo] ? army.EdgeTo : army.EdgeFrom;
            int chance = SeaOpen(at) ? StormChance : ClosedSeasonStormChance;
            if (Random.NextInt(100) < chance)
            {
                int lost = Sink(army, 8 + Random.NextInt(8));
                army.Morale = Fix64.Max(Fix64.Zero, army.Morale - Fix64.FromInt(5));
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.Storm, at, army.Id, -1, army.Faction, Amount: lost));
            }
        }

        if (Day % ShipBuildDays == 0)
        {
            for (int f = 0; f < _factions.Length; f++)
            {
                int ports = PortsHeld(f);
                int cap = ports * ShipsPerPort;
                if (_factions[f].Ships < cap)
                {
                    _factions[f].Ships = Math.Min(cap, _factions[f].Ships + ports);
                }
            }
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            if (_sea[r] && _regionData[r].OpensDay > 0 && _regionData[r].OpensDay == Day)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.SeaLaneOpened, r, -1, -1, -1));
            }
        }

        Trade(events: true, pay: true);
    }

    /// <summary>
    /// Reckons each court's goods and trade partners and pays the day's silver. A court earns a third of the worth of
    /// every good it holds. It trades with every court it is not at war with and can reach: across a land border, or
    /// by sea from one of its harbours over open waters it knows to a harbour of theirs. A partner pays
    /// half the worth of every good it holds that the court lacks (the full worth by sea), up to <see cref="TradeCapPerPartner"/>.
    /// Regions under raid produce nothing.
    /// </summary>
    private void Trade(bool events, bool pay)
    {
        int factions = _factions.Length;
        int goods = _goods.Length;
        var held = new bool[factions, Math.Max(1, goods)];
        var raided = new bool[_regions.Length];
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Raiding && army.Node >= 0)
            {
                raided[army.Node] = true;
            }
        }

        for (int i = 0; i < _landRegions.Length; i++)
        {
            int r = _landRegions[i];
            int owner = _regions[r].Owner;
            if (owner < 0 || raided[r])
            {
                continue;
            }

            foreach (int g in _regionGoods[r])
            {
                held[owner, g] = true;
            }
        }

        var land = new ulong[factions];
        for (int i = 0; i < _landRegions.Length; i++)
        {
            int r = _landRegions[i];
            int owner = _regions[r].Owner;
            if (owner < 0)
            {
                continue;
            }

            int[] links = _links[r];
            for (int k = 0; k < links.Length; k++)
            {
                int other = _regions[links[k]].Owner;
                if (!_sea[links[k]] && other >= 0 && other != owner)
                {
                    land[owner] |= 1UL << other;
                }
            }
        }

        // A fleet on station shuts its sea to every court at war with its own.
        var blockaded = new bool[factions, _regions.Length];
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.Faction < 0 || !OnStation(army))
            {
                continue;
            }

            for (int f = 0; f < factions; f++)
            {
                if (f != army.Faction && AtWar(army.Faction, f))
                {
                    blockaded[f, army.Node] = true;
                }
            }
        }

        var reached = new bool[_regions.Length];
        var queue = new Queue<int>();
        for (int f = 0; f < factions; f++)
        {
            ulong sea = 0;
            Array.Clear(reached);
            queue.Clear();
            for (int i = 0; i < _landRegions.Length; i++)
            {
                int r = _landRegions[i];
                if (_regions[r].Owner != f || !_regionData[r].Port)
                {
                    continue;
                }

                int[] links = _links[r];
                for (int k = 0; k < links.Length; k++)
                {
                    int s = links[k];
                    if (_sea[s] && !reached[s] && Knows(f, s) && SeaOpen(s) && !blockaded[f, s])
                    {
                        reached[s] = true;
                        queue.Enqueue(s);
                    }
                }
            }

            while (queue.Count > 0)
            {
                int s = queue.Dequeue();
                int[] links = _links[s];
                for (int k = 0; k < links.Length; k++)
                {
                    int next = links[k];
                    if (_sea[next])
                    {
                        if (!reached[next] && Knows(f, next) && SeaOpen(next) && !blockaded[f, next])
                        {
                            reached[next] = true;
                            queue.Enqueue(next);
                        }
                    }
                    else if (_regionData[next].Port && _regions[next].Owner is int other && other >= 0 && other != f)
                    {
                        sea |= 1UL << other;
                    }
                }
            }

            ulong partners = 0;
            int trade = 0;
            for (int p = 0; p < factions; p++)
            {
                ulong bit = 1UL << p;
                bool byLand = (land[f] & bit) != 0;
                bool bySea = (sea & bit) != 0;
                if (p == f || (!byLand && !bySea) || AtWar(f, p))
                {
                    continue;
                }

                int worth = 0;
                for (int g = 0; g < goods; g++)
                {
                    if (held[p, g] && !held[f, g])
                    {
                        worth += _goods[g].Value;
                    }
                }

                if (worth == 0)
                {
                    continue;
                }

                partners |= bit;
                trade += Math.Min(TradeCapPerPartner, byLand ? worth / 2 : worth);
            }

            int fromGoods = 0;
            for (int g = 0; g < goods; g++)
            {
                if (held[f, g])
                {
                    fromGoods += Math.Max(1, _goods[g].Value / 3);
                }
            }

            if (events)
            {
                ulong opened = partners & ~_tradePartners[f];
                ulong cut = _tradePartners[f] & ~partners;
                for (int p = 0; p < factions; p++)
                {
                    if ((opened & (1UL << p)) != 0)
                    {
                        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TradeOpened, CapitalOf(f), -1, -1, f, Value: p));
                    }
                    else if ((cut & (1UL << p)) != 0)
                    {
                        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TradeCut, CapitalOf(f), -1, -1, f, Value: p));
                    }
                }
            }

            _tradePartners[f] = partners;
            _tradeIncome[f] = trade;
            _goodsIncome[f] = fromGoods;
            if (pay)
            {
                _factions[f].Silver += trade + fromGoods;
            }
        }
    }

    /// <summary>
    /// Sends navigators from the court out over a sea region it knows and can sail today: the waters next to it come out
    /// of the fog, and where those lanes are open too, the harbours on their far shores.
    /// </summary>
    private void Explore(ExploreCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f) || !_regionIndex.TryGetValue(command.Region, out int sea) || !_sea[sea] || !Knows(f, sea)
            || !SeaOpen(sea) || _factions[f].Silver < ExploreCost)
        {
            return;
        }

        int before = KnownCount(f);
        _factions[f].Silver -= ExploreCost;
        int[] links = _links[sea];
        for (int k = 0; k < links.Length; k++)
        {
            int r = links[k];
            Reveal(f, r);
            if (_sea[r] && SeaOpen(r))
            {
                // A lane the navigators can sail today: they follow it and sight the coasts at its far end.
                int[] far = _links[r];
                for (int j = 0; j < far.Length; j++)
                {
                    if (!_sea[far[j]])
                    {
                        Reveal(f, far[j]);
                    }
                }
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SeaExplored, sea, -1, -1, f, Amount: KnownCount(f) - before));
    }

    /// <summary>Sea regions the faction knows, can sail today and that border regions it has not yet seen; navigators are worth sending there.</summary>
    public bool WorthExploring(int faction, int sea)
    {
        if (!_sea[sea] || !Knows(faction, sea) || !SeaOpen(sea))
        {
            return false;
        }

        int[] links = _links[sea];
        for (int k = 0; k < links.Length; k++)
        {
            if (!Knows(faction, links[k]))
            {
                return true;
            }

            if (_sea[links[k]] && SeaOpen(links[k]))
            {
                int[] far = _links[links[k]];
                for (int j = 0; j < far.Length; j++)
                {
                    if (!_sea[far[j]] && !Knows(faction, far[j]))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private void WriteSeaHash(StateHasher hasher)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            hasher.Add(_factions[f].Ships);
            hasher.Add(_continentsSeen[f]);
            hasher.Add(_tradePartners[f]);
            hasher.Add(_tradeIncome[f]);
            hasher.Add(_goodsIncome[f]);
            foreach (ulong word in _known[f])
            {
                hasher.Add(word);
            }
        }
    }

    private void SaveSea(SimWriter writer)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            writer.WriteInt32(_factions[f].Ships);
            writer.WriteUInt64(_continentsSeen[f]);
            writer.WriteUInt64(_tradePartners[f]);
            writer.WriteInt32(_tradeIncome[f]);
            writer.WriteInt32(_goodsIncome[f]);
            writer.WriteInt32(_known[f].Length);
            foreach (ulong word in _known[f])
            {
                writer.WriteUInt64(word);
            }
        }
    }

    private void LoadSea(SimReader reader)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            _factions[f].Ships = reader.ReadInt32();
            _continentsSeen[f] = reader.ReadUInt64();
            _tradePartners[f] = reader.ReadUInt64();
            _tradeIncome[f] = reader.ReadInt32();
            _goodsIncome[f] = reader.ReadInt32();
            int words = reader.ReadInt32();
            if (words != _known[f].Length)
            {
                throw new InvalidDataException($"Snapshot knows {words * 64} regions, this map has {_regions.Length}.");
            }

            for (int w = 0; w < words; w++)
            {
                _known[f][w] = reader.ReadUInt64();
            }
        }
    }
}

/// <summary>Working arrays for sequential march searches by one commander.</summary>
internal sealed class MarchSearchWorkspace(int regions)
{
    public Fix64[] Cost { get; } = new Fix64[regions];
    public int[] Previous { get; } = new int[regions];
    public bool[] Done { get; } = new bool[regions];
    public RegionHeap Open { get; } = new(regions);

    // Only a caller that owns and reuses this workspace can reuse this table. The public API
    // always gets fresh backing arrays. Sea access also depends on ships and discoveries.
    public CampaignWorld? Land { get; private set; }
    public MarchTable? Last { get; private set; }
    private Fix64 _pace;
    private bool _retreat;
    private Season? _season;
    private List<(int From, int To, int Offset, int Duration, Season? Season, bool Open)>? _checks;

    public bool Reusable(CampaignWorld world, int from, Fix64 pace, bool retreat, Season? season)
    {
        if (Last?.From != from || !ReferenceEquals(world, Land) || pace != _pace || retreat != _retreat
            || !ReferenceEquals(season, _season))
        {
            return false;
        }

        // Recheck both open and rejected crossings, at the projected entry time on this route.
        // If all decisions agree, the same fixed-order search would settle the same nodes.
        if (_checks != null)
        {
            foreach (var checkedEdge in _checks)
            {
                int tick = world.Tick + checkedEdge.Offset;
                if (!ReferenceEquals(world.SeasonAt(tick).Season, checkedEdge.Season)
                    || world.CanCompleteSeasonalCrossing(checkedEdge.From, checkedEdge.To, tick, checkedEdge.Duration) != checkedEdge.Open)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public void Begin(CampaignWorld world, Fix64 pace, bool retreat, Season? season)
    {
        Last = null;
        Land = world.HasSea ? null : world;
        _pace = pace;
        _retreat = retreat;
        _season = season;
        _checks?.Clear();
    }

    public void RememberCrossing(int from, int to, int departure, int duration, bool open)
    {
        if (Land != null)
        {
            (_checks ??= new()).Add((from, to, departure - Land.Tick, duration, Land.SeasonAt(departure).Season, open));
        }
    }

    public MarchTable Finish(int from) => Last = new MarchTable(from, Cost, Previous);
}

/// <summary>A binary heap of regions keyed by march cost, ties to the lower region index, for the march search.</summary>
internal sealed class RegionHeap
{
    private (Fix64 Cost, int Region)[] _items;

    public RegionHeap(int capacity)
    {
        _items = new (Fix64, int)[Math.Max(4, capacity)];
    }

    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Push(Fix64 cost, int region)
    {
        if (Count == _items.Length)
        {
            Array.Resize(ref _items, _items.Length * 2);
        }

        int i = Count++;
        _items[i] = (cost, region);
        while (i > 0)
        {
            int parent = (i - 1) >> 1;
            if (!Before(_items[i], _items[parent]))
            {
                break;
            }

            (_items[i], _items[parent]) = (_items[parent], _items[i]);
            i = parent;
        }
    }

    public (Fix64 Cost, int Region) Pop()
    {
        (Fix64, int) top = _items[0];
        _items[0] = _items[--Count];
        int i = 0;
        while (true)
        {
            int left = 2 * i + 1;
            if (left >= Count)
            {
                break;
            }

            int best = left + 1 < Count && Before(_items[left + 1], _items[left]) ? left + 1 : left;
            if (!Before(_items[best], _items[i]))
            {
                break;
            }

            (_items[i], _items[best]) = (_items[best], _items[i]);
            i = best;
        }

        return top;
    }

    private static bool Before((Fix64 Cost, int Region) a, (Fix64 Cost, int Region) b) =>
        a.Cost < b.Cost || (a.Cost == b.Cost && a.Region < b.Region);
}
