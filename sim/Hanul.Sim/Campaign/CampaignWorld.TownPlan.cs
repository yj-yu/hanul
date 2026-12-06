using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Town plans: the street plan of every region's town, drawn from its culture's style (a walled grid, rings round a
/// fire, lanes bending up a hill ...), its size (development and seat), its sea and river, and the realm buildings it
/// has raised. A plan is generated on demand from its own random stream; once the town's holder rearranges it (puts
/// a structure down, moves or turns one, pulls one down, lays a lane) the plan is kept in the world, and from then on
/// it grows by itself: what the realm raises appears on a free lot, and homes fill in as the town develops.
/// </summary>
public sealed partial class CampaignWorld
{
    private const ulong TownStream = 0x544F574E504C414EUL;
    private const int TownGrowthDays = 4;
    private const int TownWardWidth = 16;
    private const int MaxTownWards = 4;
    private const int HarmonyShortlist = 12;
    private const int HarmonyWeight = 8;

    // Directions of a sixteen-point compass as cos and sin times 1000, so wall rings are drawn without floats.
    private static readonly int[] CompassCos = { 1000, 924, 707, 383, 0, -383, -707, -924, -1000, -924, -707, -383, 0, 383, 707, 924 };
    private static readonly int[] CompassSin = { 0, 383, 707, 924, 1000, 924, 707, 383, 0, -383, -707, -924, -1000, -924, -707, -383 };

    private static readonly (int W, int H)[] TownSizes = { (56, 38), (70, 46), (84, 56), (100, 64) };
    private static readonly int[] TownHomes = { 24, 42, 64, 92 };

    private readonly Dictionary<ContentId, int> _structureIndex = new();
    private StructureDef[] _structureDefs = Array.Empty<StructureDef>();
    private int[] _buildingStructure = Array.Empty<int>();
    private int _wonderStructure = -1;
    private TownPlan?[] _townPlans = Array.Empty<TownPlan?>();
    private readonly Dictionary<int, (ulong Key, TownPlan Plan)> _drawnTowns = new();

    /// <summary>Structures in content order; lots number them by index into this list.</summary>
    public IReadOnlyList<StructureDef> StructureList => _structureDefs;

    public int StructureIndexOf(ContentId id) => _structureIndex.TryGetValue(id, out int index) ? index : -1;

    /// <summary>The plan the holder has shaped, or null while the town is still drawn fresh from its region.</summary>
    public TownPlan? KeptTownPlan(int region) => region >= 0 && region < _townPlans.Length ? _townPlans[region] : null;

    /// <summary>The town as it stands today: the kept plan, or one drawn from the region as it is now.</summary>
    /// <remarks>A drawn plan is remembered (outside the world's state) until the region's size or buildings change.</remarks>
    public TownPlan TownPlanOf(int region)
    {
        if (KeptTownPlan(region) is { } kept)
        {
            return kept;
        }

        ulong key = TownKey(region);
        if (_drawnTowns.TryGetValue(region, out (ulong Key, TownPlan Plan) drawn) && drawn.Key == key)
        {
            return drawn.Plan;
        }

        TownPlan plan = GenerateTown(region);
        _drawnTowns[region] = (key, plan);
        return plan;
    }

    private ulong TownKey(int region)
    {
        RegionRealm realm = _regionRealm[region];
        ulong key = (ulong)TownWidthTarget(region) * 1_000_003UL + (ulong)realm.Development * 7919UL + (IsSeat(region) ? 1UL : 0UL);
        foreach (int b in realm.Buildings)
        {
            key = key * 31UL + (ulong)(b + 1);
        }

        return key;
    }

    /// <summary>0 a village, 1 a walled town, 2 a city, 3 a great city; a seat counts one size up.</summary>
    public int TownTier(int region)
    {
        int dev = _regionRealm[region].Development;
        int tier = dev <= 2 ? 0 : dev <= 4 ? 1 : dev <= 7 ? 2 : 3;
        return Math.Min(3, tier + (IsSeat(region) ? 1 : 0));
    }

    // Keep each town's ground texture and path grid bounded. Beyond that, more wards need separate maps.
    private int TownWidthTarget(int region) =>
        TownSizes[TownTier(region)].W + TownWardWidth * Math.Clamp((CityAt(region)?.Tier ?? 0) - 1, 0, MaxTownWards);

    private void InitTowns()
    {
        _structureDefs = _content.Structures.ToArray();
        _structureIndex.Clear();
        for (int i = 0; i < _structureDefs.Length; i++)
        {
            _structureIndex[_structureDefs[i].Id] = i;
        }

        _buildingStructure = new int[_buildingDefs.Length];
        Array.Fill(_buildingStructure, -1);
        _wonderStructure = -1;
        for (int s = 0; s < _structureDefs.Length; s++)
        {
            if (_structureDefs[s].Wonder && _wonderStructure < 0)
            {
                _wonderStructure = s;
            }

            foreach (ContentId building in _structureDefs[s].Buildings)
            {
                if (_buildingIndex.TryGetValue(building, out int b) && _buildingStructure[b] < 0)
                {
                    _buildingStructure[b] = s;
                }
            }
        }

        _townPlans = new TownPlan?[_regions.Length];
        InitHarmony();
    }

    /// <summary>The structure that stands for a realm building in town, or -1.</summary>
    public int StructureForBuilding(int building)
    {
        if (building < 0 || building >= _buildingDefs.Length)
        {
            return -1;
        }

        return _buildingDefs[building].Wonder && _wonderStructure >= 0 ? _wonderStructure : _buildingStructure[building];
    }

    // ------------------------------------------------------------------------------------------------ holder's hand

    /// <summary>Whether the player may rearrange the region's town: its governor or ruler for a hero, its court otherwise.</summary>
    public bool MayArrange(int playerId, int region)
    {
        if (region < 0 || region >= _regions.Length || _regionData[region].Kind != RegionKind.Land)
        {
            return false;
        }

        int owner = _regions[region].Owner;
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            Character? person = CharacterById(hero);
            return person is { IsAlive: true } && (person.Governs == region || (person.Post == CharacterPost.Ruler && owner >= 0 && person.Faction == owner));
        }

        if (!ValidFaction(playerId) || owner != playerId)
        {
            return false;
        }

        Character? governor = GovernorOf(region);
        return governor is null || !IsHero(governor.Id) || governor.Post == CharacterPost.Ruler;
    }

    /// <summary>Silver the player would pay from: the hero's purse, or the court's treasury.</summary>
    public int ArrangePurse(int playerId)
    {
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            return CharacterById(hero)?.Silver ?? 0;
        }

        return ValidFaction(playerId) ? _factions[playerId].Silver : 0;
    }

    private void PayArrange(int playerId, int silver)
    {
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            if (CharacterById(hero) is { } person)
            {
                person.Silver -= silver;
            }
        }
        else if (ValidFaction(playerId))
        {
            _factions[playerId].Silver -= silver;
        }
    }

    /// <summary>Silver to move or turn a standing structure.</summary>
    public int MoveCost(int structure)
    {
        StructureDef def = _structureDefs[structure];
        return def.Decor ? 2 : Math.Max(5, (def.Cost > 0 ? def.Cost : 100) / 5);
    }

    /// <summary>Silver to lay one tile of lane.</summary>
    public const int LaneCost = 2;

    /// <summary>Why the player cannot put the structure down there now; null when they can.</summary>
    public string? BuildObstacle(int playerId, int region, int structure, int x, int y, Facing facing)
    {
        if (!MayArrange(playerId, region))
        {
            return TownObstacle.Owner;
        }

        if (structure < 0 || structure >= _structureDefs.Length)
        {
            return TownObstacle.Place;
        }

        StructureDef def = _structureDefs[structure];
        if (def.Cost <= 0 || def.Wonder || def.Seat)
        {
            return TownObstacle.Fixed;
        }

        if (def.Development > _regionRealm[region].Development)
        {
            return TownObstacle.Development;
        }

        TownPlan plan = TownPlanOf(region);
        if (def.Unique && CountOf(plan, structure) > 0)
        {
            return TownObstacle.Unique;
        }

        string? fit = FitObstacle(plan, plan.Occupancy(_structureDefs), plan.Inside(), def, x, y, facing, -1);
        if (fit is not null)
        {
            return fit;
        }

        return ArrangePurse(playerId) < def.Cost ? TownObstacle.Silver : null;
    }

    /// <summary>Why the player cannot move or turn the lot there now; null when they can.</summary>
    public string? MoveObstacle(int playerId, int region, int lot, int x, int y, Facing facing)
    {
        if (!MayArrange(playerId, region))
        {
            return TownObstacle.Owner;
        }

        TownPlan plan = TownPlanOf(region);
        TownLot? standing = plan.LotById(lot);
        if (standing is null)
        {
            return TownObstacle.Place;
        }

        StructureDef def = _structureDefs[standing.Structure];
        string? fit = FitObstacle(plan, plan.Occupancy(_structureDefs), plan.Inside(), def, x, y, facing, lot);
        if (fit is not null)
        {
            return fit;
        }

        return ArrangePurse(playerId) < MoveCost(standing.Structure) ? TownObstacle.Silver : null;
    }

    /// <summary>Why the player cannot pull the lot down; null when they can.</summary>
    public string? ClearObstacle(int playerId, int region, int lot)
    {
        if (!MayArrange(playerId, region))
        {
            return TownObstacle.Owner;
        }

        TownLot? standing = TownPlanOf(region).LotById(lot);
        if (standing is null)
        {
            return TownObstacle.Place;
        }

        StructureDef def = _structureDefs[standing.Structure];
        return def.Venue is not null || def.Wonder || def.Cost <= 0 || StandsForRaised(region, standing.Structure) ? TownObstacle.Fixed : null;
    }

    /// <summary>Why the player cannot lay (or take up) a lane on the tile; null when they can.</summary>
    public string? PaveObstacle(int playerId, int region, int x, int y, bool lay)
    {
        if (!MayArrange(playerId, region))
        {
            return TownObstacle.Owner;
        }

        TownPlan plan = TownPlanOf(region);
        if (!plan.InBounds(x, y))
        {
            return TownObstacle.Place;
        }

        TownTile tile = plan[x, y];
        if (lay)
        {
            if (tile != TownTile.Open || plan.Occupancy(_structureDefs)[y * plan.Width + x] != 0)
            {
                return TownObstacle.Place;
            }

            return ArrangePurse(playerId) < LaneCost ? TownObstacle.Silver : null;
        }

        return tile is TownTile.Road or TownTile.Lane ? null : TownObstacle.Place;
    }

    private void BuildInTown(BuildInTownCommand command)
    {
        int structure = StructureIndexOf(command.Structure);
        if (BuildObstacle(command.PlayerId, command.Region, structure, command.X, command.Y, command.Facing) is not null)
        {
            return;
        }

        TownPlan plan = KeepTown(command.Region);
        PayArrange(command.PlayerId, _structureDefs[structure].Cost);
        plan.Lots.Add(new TownLot(plan.NextLot++, structure, command.X, command.Y, command.Facing) { ByHand = true });
    }

    private void MoveInTown(MoveInTownCommand command)
    {
        if (MoveObstacle(command.PlayerId, command.Region, command.Lot, command.X, command.Y, command.Facing) is not null)
        {
            return;
        }

        TownPlan plan = KeepTown(command.Region);
        TownLot lot = plan.LotById(command.Lot)!;
        PayArrange(command.PlayerId, MoveCost(lot.Structure));
        lot.X = command.X;
        lot.Y = command.Y;
        lot.Facing = command.Facing;
        lot.ByHand = true;
    }

    private void ClearInTown(ClearInTownCommand command)
    {
        if (ClearObstacle(command.PlayerId, command.Region, command.Lot) is not null)
        {
            return;
        }

        TownPlan plan = KeepTown(command.Region);
        plan.Lots.Remove(plan.LotById(command.Lot)!);
    }

    private void PaveInTown(PaveInTownCommand command)
    {
        if (PaveObstacle(command.PlayerId, command.Region, command.X, command.Y, command.Lay) is not null)
        {
            return;
        }

        TownPlan plan = KeepTown(command.Region);
        if (command.Lay)
        {
            PayArrange(command.PlayerId, LaneCost);
            plan[command.X, command.Y] = TownTile.Lane;
        }
        else
        {
            plan[command.X, command.Y] = TownTile.Open;
        }
    }

    private TownPlan KeepTown(int region) => _townPlans[region] ??= TownPlanOf(region).Clone();

    private static int CountOf(TownPlan plan, int structure)
    {
        int count = 0;
        foreach (TownLot lot in plan.Lots)
        {
            if (lot.Structure == structure)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>True when the structure stands for a realm building the region has raised.</summary>
    private bool StandsForRaised(int region, int structure)
    {
        foreach (int b in _regionRealm[region].Buildings)
        {
            if (StructureForBuilding(b) == structure)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Why a structure cannot stand there on the plan; null when it can. <paramref name="ignore"/> is the lot being moved.</summary>
    private string? FitObstacle(TownPlan plan, int[] occupied, bool[] inside, StructureDef def, int x, int y, Facing facing, int ignore)
    {
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, facing);
        if (x < 0 || y < 0 || x + w > plan.Width || y + h > plan.Height)
        {
            return TownObstacle.Place;
        }

        bool anyInside = false;
        bool anyOutside = false;
        bool byWater = false;
        for (int ty = y; ty < y + h; ty++)
        {
            for (int tx = x; tx < x + w; tx++)
            {
                int i = ty * plan.Width + tx;
                if (plan.Tiles[i] != TownTile.Open || (occupied[i] != 0 && occupied[i] != ignore + 1))
                {
                    return plan.Tiles[i] == TownTile.Water ? TownObstacle.Water : TownObstacle.Place;
                }

                anyInside |= inside[i];
                anyOutside |= !inside[i];
            }
        }

        if (!def.Decor)
        {
            (int dx, int dy) = TownPlan.DoorTile(x, y, w, h, facing);
            if (!plan.InBounds(dx, dy) || !TownPlan.IsStreet(plan[dx, dy]))
            {
                return TownObstacle.Street;
            }
        }

        if (plan.Walled)
        {
            if (def.Outside && anyInside)
            {
                return TownObstacle.Walls;
            }

            bool walledIn = def.District is TownDistrict.Civic or TownDistrict.Sacred or TownDistrict.Noble;
            if (walledIn && anyOutside)
            {
                return TownObstacle.Walls;
            }
        }

        if (def.Port)
        {
            for (int ty = y - 2; ty <= y + h + 1 && !byWater; ty++)
            {
                for (int tx = x - 2; tx <= x + w + 1; tx++)
                {
                    if (plan.InBounds(tx, ty) && plan[tx, ty] is TownTile.Water)
                    {
                        byWater = true;
                        break;
                    }
                }
            }

            if (!byWater)
            {
                return TownObstacle.Water;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------------------------------------ growth

    /// <summary>Kept towns grow by themselves every few days: raised buildings appear, and homes fill in.</summary>
    private void TownDaily()
    {
        for (int region = 0; region < _townPlans.Length; region++)
        {
            TownPlan? plan = _townPlans[region];
            if (plan is null || (Day + region) % TownGrowthDays != 0)
            {
                continue;
            }

            var rng = new DeterministicRandom(Seed ^ TownStream ^ ((ulong)(region + 1) * 0xD1B54A32D192ED03UL) ^ (ulong)Day);
            _townPlans[region] = plan = AddTownWard(region, plan, rng);
            GrowTown(region, plan, rng, all: false);
        }
    }

    private TownPlan AddTownWard(int region, TownPlan plan, DeterministicRandom rng)
    {
        int oldWidth = plan.Width;
        int width = Math.Min(TownWidthTarget(region), oldWidth + TownWardWidth);
        if (width <= oldWidth)
        {
            return plan;
        }

        // Use the eastern exit so every existing road, lot and doorway keeps its coordinates.
        int roadY = -1;
        for (int y = 1; y < plan.Height - 1; y++)
        {
            if (plan[oldWidth - 1, y] is TownTile.Road or TownTile.Lane
                && (roadY < 0 || Math.Abs(y - plan.CenterY) < Math.Abs(roadY - plan.CenterY)))
            {
                roadY = y;
            }
        }
        if (roadY < 0)
        {
            return plan;
        }

        TownPlan grown = plan.CopyWithWidth(width);
        int laneX = oldWidth + (width - oldWidth) / 2;
        for (int y = 0; y < plan.Height; y++)
        {
            // The waterline at the old edge continues through the new ground.
            if (plan[oldWidth - 1, y] is TownTile.Water or TownTile.Bridge)
            {
                Array.Fill(grown.Tiles, TownTile.Water, y * width + oldWidth, width - oldWidth);
            }
        }
        for (int x = oldWidth; x < width; x++)
        {
            grown[x, roadY] = TownTile.Road;
        }
        for (int direction = -1; direction <= 1; direction += 2)
        {
            for (int y = roadY + direction; y > 1 && y < grown.Height - 2 && Math.Abs(y - roadY) <= 11; y += direction)
            {
                if (grown[laneX, y] != TownTile.Open)
                {
                    break;
                }
                grown[laneX, y] = TownTile.Lane;
            }
        }

        int[] occupied = grown.Occupancy(_structureDefs);
        bool[] inside = grown.Inside();
        int dev = _regionRealm[region].Development;
        int target = Math.Min(8, width - oldWidth);
        for (int i = 0; i < target; i++)
        {
            int structure = PickFiller(dev, rng);
            if (structure >= 0)
            {
                PlaceBest(grown, occupied, inside, structure, region, rng, oldWidth);
            }
        }
        return grown;
    }

    /// <summary>Puts up what the realm has raised and is missing, then (unless only that) one more home if the town is short.</summary>
    private void GrowTown(int region, TownPlan plan, DeterministicRandom rng, bool all)
    {
        int[] occupied = plan.Occupancy(_structureDefs);
        bool[] inside = plan.Inside();
        foreach (int s in RequiredStructures(region))
        {
            if (CountOf(plan, s) == 0)
            {
                PlaceOrClear(plan, ref occupied, inside, s, region, rng);
            }
        }

        // Non-unique structures that stand for several raised buildings (workshops, stables) stand once for each.
        var wanted = new int[_structureDefs.Length];
        foreach (int b in _regionRealm[region].Buildings)
        {
            int s = StructureForBuilding(b);
            if (s >= 0 && !_structureDefs[s].Unique)
            {
                wanted[s]++;
            }
        }

        for (int s = 0; s < wanted.Length; s++)
        {
            for (int n = CountOf(plan, s); n < wanted[s]; n++)
            {
                if (!PlaceOrClear(plan, ref occupied, inside, s, region, rng))
                {
                    break;
                }
            }
        }

        int homes = TownHomes[TownTier(region)];
        int have = 0;
        foreach (TownLot lot in plan.Lots)
        {
            if (_structureDefs[lot.Structure].Weight > 0)
            {
                have++;
            }
        }

        int dev = _regionRealm[region].Development;
        int add = all ? homes - have : Math.Min(1, homes - have);
        for (int i = 0; i < add; i++)
        {
            int s = PickFiller(dev, rng);
            if (s < 0 || !PlaceBest(plan, occupied, inside, s, region, rng))
            {
                break;
            }
        }
    }

    /// <summary>The unique structures the town must have: its venues, what its raised buildings stand for, its landmarks.</summary>
    private List<int> RequiredStructures(int region)
    {
        var list = new List<int>();
        int dev = _regionRealm[region].Development;
        bool seat = IsSeat(region);
        bool port = _regionData[region].Port;
        int tier = TownTier(region);
        var seatVenues = new List<string>();
        if (seat)
        {
            foreach (StructureDef def in _structureDefs)
            {
                if (def.Seat && def.Venue is not null)
                {
                    seatVenues.Add(def.Venue);
                }
            }
        }

        for (int s = 0; s < _structureDefs.Length; s++)
        {
            StructureDef def = _structureDefs[s];
            if (!def.Unique || def.Wonder || (def.Port && !port) || (def.Seat && !seat))
            {
                continue;
            }

            if (def.Venue is not null)
            {
                bool replaced = !def.Seat && seatVenues.Contains(def.Venue);
                if (!replaced && (def.Development <= dev || def.Cost <= 0))
                {
                    list.Add(s);
                }
            }
            else if (def.Buildings.Count == 0 && def.Workshops.Count == 0 && tier >= 1 && def.Development <= dev && !def.Decor)
            {
                list.Add(s);
            }
            else if (def.Buildings.Count == 0 && def.Port && def.Development <= dev)
            {
                list.Add(s);
            }
        }

        foreach (int b in _regionRealm[region].Buildings)
        {
            int s = StructureForBuilding(b);
            if (s >= 0 && _structureDefs[s].Unique && !list.Contains(s))
            {
                list.Add(s);
            }
        }

        return list;
    }

    private int PickFiller(int dev, DeterministicRandom rng)
    {
        int total = 0;
        foreach (StructureDef def in _structureDefs)
        {
            if (def.Weight > 0 && def.Development <= dev && !def.Outside && !def.Decor)
            {
                total += def.Weight;
            }
        }

        if (total <= 0)
        {
            return -1;
        }

        int roll = rng.NextInt(total);
        for (int s = 0; s < _structureDefs.Length; s++)
        {
            StructureDef def = _structureDefs[s];
            if (def.Weight > 0 && def.Development <= dev && !def.Outside && !def.Decor)
            {
                roll -= def.Weight;
                if (roll < 0)
                {
                    return s;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// Puts a structure the realm has raised on a free lot; when there is none, the old homes nearest its quarter that
    /// nobody placed by hand are pulled down to make room (up to three).
    /// </summary>
    private bool PlaceOrClear(TownPlan plan, ref int[] occupied, bool[] inside, int structure, int region, DeterministicRandom rng)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (PlaceBest(plan, occupied, inside, structure, region, rng))
            {
                return true;
            }

            (int ax, int ay) = DistrictAnchor(plan, _structureDefs[structure], region);
            TownLot? nearest = null;
            int best = int.MaxValue;
            foreach (TownLot lot in plan.Lots)
            {
                if (lot.ByHand || _structureDefs[lot.Structure].Weight <= 0)
                {
                    continue;
                }

                int d = Math.Abs(lot.X - ax) + Math.Abs(lot.Y - ay);
                if (d < best)
                {
                    best = d;
                    nearest = lot;
                }
            }

            if (nearest is null)
            {
                return false;
            }

            plan.Lots.Remove(nearest);
            occupied = plan.Occupancy(_structureDefs);
        }

        return false;
    }

    /// <summary>Puts the structure on the best free lot for its district; false when none is left.</summary>
    private bool PlaceBest(TownPlan plan, int[] occupied, bool[] inside, int structure, int region, DeterministicRandom rng, int minimumX = 0)
    {
        StructureDef def = _structureDefs[structure];
        (int ax, int ay) = DistrictAnchor(plan, def, region);
        var candidates = new List<(int Score, int X, int Y, Facing Facing)>();
        if (def.Decor)
        {
            int tries = 160 + plan.Width * 4;
            for (int t = 0; t < tries; t++)
            {
                int x = minimumX + rng.NextInt(plan.Width - minimumX);
                int y = rng.NextInt(plan.Height);
                Facing f = def.Width == def.Depth ? Facing.South : (Facing)(rng.NextInt(2) * 1);
                if (FitObstacle(plan, occupied, inside, def, x, y, f, -1) is not null)
                {
                    continue;
                }

                candidates.Add((Score(def, x, y, f, ax, ay, plan, inside) + rng.NextInt(24), x, y, f));
            }
        }
        else
        {
            for (int i = 0; i < plan.Tiles.Length; i++)
            {
                if (!TownPlan.IsStreet(plan.Tiles[i]) || plan.Tiles[i] == TownTile.Gate)
                {
                    continue;
                }

                int dx = i % plan.Width;
                int dy = i / plan.Width;
                for (int f = 0; f < 4; f++)
                {
                    var facing = (Facing)f;
                    (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, facing);
                    (int x, int y) = facing switch
                    {
                        Facing.South => (dx - w / 2, dy - h),
                        Facing.North => (dx - w / 2, dy + 1),
                        Facing.East => (dx - w, dy - h / 2),
                        _ => (dx + 1, dy - h / 2),
                    };
                    if (x < minimumX || FitObstacle(plan, occupied, inside, def, x, y, facing, -1) is not null)
                    {
                        continue;
                    }

                    candidates.Add((Score(def, x, y, facing, ax, ay, plan, inside) + rng.NextInt(20), x, y, facing));
                }
            }
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        // The best few by quarter and frontage are weighed again by harmony, so a town grows into pleasing neighbourhoods.
        candidates.Sort((a, b) => b.Score != a.Score ? b.Score.CompareTo(a.Score) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X != b.X ? a.X.CompareTo(b.X) : a.Facing.CompareTo(b.Facing));
        int bestScore = int.MinValue;
        int bx = 0;
        int by = 0;
        Facing bf = Facing.South;
        for (int i = 0; i < Math.Min(HarmonyShortlist, candidates.Count); i++)
        {
            (int score, int x, int y, Facing facing) = candidates[i];
            score += HarmonyDelta(plan, occupied, structure, x, y, facing) * HarmonyWeight;
            if (score > bestScore)
            {
                (bestScore, bx, by, bf) = (score, x, y, facing);
            }
        }

        var lot = new TownLot(plan.NextLot++, structure, bx, by, bf);
        plan.Lots.Add(lot);
        (int fw, int fh) = TownPlan.Footprint(def.Width, def.Depth, bf);
        for (int y = by; y < by + fh; y++)
        {
            for (int x = bx; x < bx + fw; x++)
            {
                occupied[y * plan.Width + x] = lot.Id + 1;
            }
        }

        return true;
    }

    private static int Score(StructureDef def, int x, int y, Facing facing, int ax, int ay, TownPlan plan, bool[] inside)
    {
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, facing);
        int cx = x + w / 2;
        int cy = y + h / 2;
        int distance = Math.Abs(cx - ax) + Math.Abs(cy - ay) * 3 / 2;
        int score = -distance * 6;

        // Grand buildings like to look down the street at the viewer; homes do not mind.
        if (def.Venue is not null || def.District is TownDistrict.Civic or TownDistrict.Sacred or TownDistrict.Noble)
        {
            score += facing == Facing.South ? 30 : facing == Facing.North ? 0 : 10;
        }
        else if (facing == Facing.South)
        {
            score += 8;
        }

        if (plan.Walled && !def.Outside && inside[cy * plan.Width + cx])
        {
            score += 40;
        }

        // Wells and statues stand by the street; trees, gardens and fields keep off it and leave the frontage for doors.
        if (def.Decor)
        {
            int touching = 0;
            for (int ty = y - 1; ty <= y + h; ty++)
            {
                for (int tx = x - 1; tx <= x + w; tx++)
                {
                    if (plan.InBounds(tx, ty) && TownPlan.IsStreet(plan[tx, ty]))
                    {
                        touching++;
                    }
                }
            }

            score += def.Shape is StructureShape.Well or StructureShape.Statue ? Math.Min(touching, 3) * 15 : -touching * 25;
        }

        return score;
    }

    private (int X, int Y) DistrictAnchor(TownPlan plan, StructureDef def, int region)
    {
        int cx = plan.CenterX;
        int cy = plan.CenterY;
        int w = plan.Width;
        int h = plan.Height;
        (int gx, int gy) = MainGate(plan);
        return def.District switch
        {
            TownDistrict.Civic => (cx, cy - 5),
            TownDistrict.Noble => (cx + w / 6, cy - h / 4),
            TownDistrict.Market => def.Venue is not null ? (cx, cy + 3) : (cx + (int)((uint)region % 3) - 1, cy + 4),
            TownDistrict.Military => (gx + (gx < cx ? 5 : -5), gy + (gy > cy ? -4 : 4)),
            TownDistrict.Sacred => (cx - w / 4, cy - h / 4),
            TownDistrict.Craft => (cx + w / 4, cy + h / 6),
            TownDistrict.Harbour => (cx, h - 1),
            TownDistrict.Farm => (cx, def.Outside ? h - 2 : cy),
            TownDistrict.Green => (cx - w / 5, cy - h / 6),
            _ => (cx, cy),
        };
    }

    private static (int X, int Y) MainGate(TownPlan plan)
    {
        int best = -1;
        int bestDistance = -1;
        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            if (plan.Tiles[i] != TownTile.Gate)
            {
                continue;
            }

            int y = i / plan.Width;
            int d = y - plan.CenterY;
            if (d > bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }

        return best < 0 ? (plan.CenterX, plan.Height - 2) : (best % plan.Width, best / plan.Width);
    }

    // ------------------------------------------------------------------------------------------------ generation

    /// <summary>Draws the town fresh from its region: water, wall, streets by the culture's layout, then what stands.</summary>
    public TownPlan GenerateTown(int region)
    {
        if (region < 0 || region >= _regions.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(region));
        }

        Region data = _regionData[region];
        TownStyleDef? style = _content.TownStyleOf(data.Culture);
        TownLayout layout = style?.Layout ?? TownLayout.Organic;
        int tier = TownTier(region);
        (int w, int h) = TownSizes[tier];
        var rng = new DeterministicRandom(Seed ^ TownStream ^ ((ulong)(region + 1) * 0x9E3779B97F4A7C15UL) ^ ((ulong)tier << 56));
        var plan = new TownPlan(w, h);
        bool port = data.Port;
        int shore = port ? h - 6 : h;
        plan.CenterX = w / 2 + rng.NextInt(-2, 3);
        plan.CenterY = port ? shore / 2 + 1 : h / 2 + rng.NextInt(-1, 2);
        plan.Walled = layout == TownLayout.Scattered ? tier >= 2 : tier >= 1 || data.City.Walls > 0;

        if (port)
        {
            int top = shore;
            for (int x = 0; x < w; x++)
            {
                if (rng.NextInt(4) == 0)
                {
                    top = Math.Clamp(top + rng.NextInt(-1, 2), shore - 1, shore + 1);
                }

                for (int y = top; y < h; y++)
                {
                    plan[x, y] = TownTile.Water;
                }
            }
        }
        else if (data.Terrain == Terrain.River || (style?.Canals ?? false))
        {
            RiverThrough(plan, rng);
        }

        int rx = Math.Min(plan.CenterX - 3, w - plan.CenterX - 4) - (tier == 0 ? 2 : 0);
        int ry = Math.Min(plan.CenterY - 3, (port ? shore - 2 : h - 3) - plan.CenterY);
        if (plan.Walled)
        {
            WallRing(plan, style?.WallShape ?? ShapeOf(layout), rx, ry, rng);
        }

        bool[] inside = plan.Inside();
        int px = tier == 0 ? 2 : 3;
        int py = tier == 0 ? 1 : 2;
        if (layout == TownLayout.Grid)
        {
            px++;
        }

        // The main streets: out through the gates from the square, then the lanes the layout asks for.
        bool straight = layout is TownLayout.Grid or TownLayout.Canal or TownLayout.Ring or TownLayout.Linear;
        int bottom = port ? shore - 1 : h - 1;
        MainStreet(plan, plan.CenterX, plan.CenterY, plan.CenterX, bottom, straight, rng);
        if (layout != TownLayout.Linear || port)
        {
            MainStreet(plan, plan.CenterX, plan.CenterY, 0, plan.CenterY + rng.NextInt(-2, 3), straight, rng);
        }

        MainStreet(plan, plan.CenterX, plan.CenterY, w - 1, plan.CenterY + rng.NextInt(-2, 3), straight, rng);
        if (layout == TownLayout.Linear)
        {
            MainStreet(plan, plan.CenterX, plan.CenterY, 0, plan.CenterY, true, rng);
        }

        if (tier >= 2 || layout == TownLayout.Ring)
        {
            MainStreet(plan, plan.CenterX, plan.CenterY, plan.CenterX + rng.NextInt(-3, 4), 0, straight, rng);
        }

        // A quay along the shore on either side of where the main street meets the water.
        if (port)
        {
            int reach = w / 3 + tier * 2;
            for (int x = Math.Max(1, plan.CenterX - reach); x < Math.Min(w - 1, plan.CenterX + reach); x++)
            {
                int y = 0;
                while (y < h - 1 && plan[x, y + 1] != TownTile.Water)
                {
                    y++;
                }

                for (int ty = y; ty >= y - 1 && ty > 0; ty--)
                {
                    if (plan[x, ty] is TownTile.Open or TownTile.Lane)
                    {
                        plan[x, ty] = ty == y ? TownTile.Road : plan[x, ty];
                    }
                }

                // Keep the quay joined where the shore steps up or down a tile.
                if (x > 0 && plan[x - 1, y] == TownTile.Open && plan[x - 1, y + 1] != TownTile.Water)
                {
                    plan[x - 1, y] = TownTile.Road;
                }
            }
        }

        for (int y = plan.CenterY - py; y <= plan.CenterY + py; y++)
        {
            for (int x = plan.CenterX - px; x <= plan.CenterX + px; x++)
            {
                if (plan.InBounds(x, y) && plan[x, y] is not (TownTile.Wall or TownTile.Tower or TownTile.Gate or TownTile.Water))
                {
                    plan[x, y] = TownTile.Plaza;
                }
            }
        }

        // The great buildings take their places round the square and along the main streets before the lanes are
        // cut, so the hall and the temple are never squeezed out by a grid of little blocks.
        int[] occupied = plan.Occupancy(_structureDefs);
        List<int> required = RequiredStructures(region);
        foreach (int b in _regionRealm[region].Buildings)
        {
            int s = StructureForBuilding(b);
            if (s >= 0 && _structureDefs[s].Wonder && !required.Contains(s))
            {
                required.Add(s);
            }
        }

        required.Sort((a, b) =>
        {
            int area = (_structureDefs[b].Width * _structureDefs[b].Depth).CompareTo(_structureDefs[a].Width * _structureDefs[a].Depth);
            return area != 0 ? area : a.CompareTo(b);
        });
        var late = new List<int>();
        foreach (int s in required)
        {
            if (_structureDefs[s].Width * _structureDefs[s].Depth < 12 || !PlaceBest(plan, occupied, inside, s, region, rng))
            {
                late.Add(s);
            }
        }

        Lanes(plan, layout, tier, inside, occupied, rng, style?.Canals ?? false);
        JoinLanes(plan, occupied, inside);
        PruneLanes(plan);
        foreach (int s in late)
        {
            PlaceBest(plan, occupied, inside, s, region, rng);
        }

        GrowTown(region, plan, rng, all: true);
        Scatter(plan, occupied, inside, StructureShape.Well, 1 + tier, region, rng);
        Scatter(plan, occupied, inside, StructureShape.Statue, tier, region, rng);
        if (_regionRealm[region].Development >= 3)
        {
            Scatter(plan, occupied, inside, StructureShape.Garden, tier, region, rng);
            Scatter(plan, occupied, inside, StructureShape.Pavilion, Math.Max(0, tier - 1), region, rng);
            Scatter(plan, occupied, inside, StructureShape.Pond, Math.Max(0, tier - 1), region, rng);
        }

        Scatter(plan, occupied, inside, StructureShape.Field, plan.Walled ? 6 + tier * 2 : 3 + tier, region, rng);
        Scatter(plan, occupied, inside, StructureShape.Tree, 14 + tier * 6, region, rng);
        while (plan.Width < TownWidthTarget(region))
        {
            TownPlan grown = AddTownWard(region, plan, rng);
            if (ReferenceEquals(grown, plan))
            {
                break;
            }
            plan = grown;
        }
        return plan;
    }

    private void Scatter(TownPlan plan, int[] occupied, bool[] inside, StructureShape shape, int count, int region, DeterministicRandom rng)
    {
        int s = -1;
        for (int i = 0; i < _structureDefs.Length && s < 0; i++)
        {
            if (_structureDefs[i].Shape == shape)
            {
                s = i;
            }
        }

        for (int n = 0; n < count && s >= 0; n++)
        {
            if (!PlaceBest(plan, occupied, inside, s, region, rng))
            {
                return;
            }
        }
    }

    private static void RiverThrough(TownPlan plan, DeterministicRandom rng)
    {
        int x = plan.Width * 2 / 3 + rng.NextInt(-3, 4);
        for (int y = 0; y < plan.Height; y++)
        {
            if (rng.NextInt(3) == 0)
            {
                x = Math.Clamp(x + rng.NextInt(-1, 2), plan.Width / 2 + 4, plan.Width - 4);
            }

            plan[x, y] = TownTile.Water;
            plan[x + 1, y] = TownTile.Water;
        }
    }

    private static WallShape ShapeOf(TownLayout layout) => layout switch
    {
        TownLayout.Grid or TownLayout.Canal => WallShape.Square,
        TownLayout.Ring => WallShape.Round,
        _ => WallShape.Irregular,
    };

    private static void WallRing(TownPlan plan, WallShape shape, int rx, int ry, DeterministicRandom rng)
    {
        var points = new List<(int X, int Y)>();
        bool everyCorner = false;
        if (shape == WallShape.Square)
        {
            points.Add((plan.CenterX - rx, plan.CenterY - ry));
            points.Add((plan.CenterX + rx, plan.CenterY - ry));
            points.Add((plan.CenterX + rx, plan.CenterY + ry));
            points.Add((plan.CenterX - rx, plan.CenterY + ry));
        }
        else if (shape == WallShape.Octagon)
        {
            // Cut corners a third of the way along each side.
            int cx = rx * 2 / 5;
            int cy = ry * 2 / 5;
            points.Add((plan.CenterX - rx + cx, plan.CenterY - ry));
            points.Add((plan.CenterX + rx - cx, plan.CenterY - ry));
            points.Add((plan.CenterX + rx, plan.CenterY - ry + cy));
            points.Add((plan.CenterX + rx, plan.CenterY + ry - cy));
            points.Add((plan.CenterX + rx - cx, plan.CenterY + ry));
            points.Add((plan.CenterX - rx + cx, plan.CenterY + ry));
            points.Add((plan.CenterX - rx, plan.CenterY + ry - cy));
            points.Add((plan.CenterX - rx, plan.CenterY - ry + cy));
            everyCorner = true;
        }
        else if (shape == WallShape.Star)
        {
            // Bastions on the diagonals and the axes jut out; the curtains between them are drawn in.
            for (int k = 0; k < 16; k++)
            {
                int r = k % 2 == 0 ? 1000 : 840;
                points.Add((plan.CenterX + CompassCos[k] * rx * r / 1_000_000, plan.CenterY + CompassSin[k] * ry * r / 1_000_000));
            }
        }
        else
        {
            int jitter = shape == WallShape.Round ? 0 : 140;
            for (int k = 0; k < 16; k++)
            {
                int r = 1000 - (jitter > 0 ? rng.NextInt(jitter) : 0);
                points.Add((plan.CenterX + CompassCos[k] * rx * r / 1_000_000, plan.CenterY + CompassSin[k] * ry * r / 1_000_000));
            }
        }

        var runTowers = new List<(int X, int Y)>();
        for (int i = 0; i < points.Count; i++)
        {
            (int x0, int y0) = points[i];
            (int x1, int y1) = points[(i + 1) % points.Count];
            int along = 0;
            Line4(x0, y0, x1, y1, (x, y) =>
            {
                if (plan.InBounds(x, y))
                {
                    plan[x, y] = TownTile.Wall;
                }

                // Long straight curtains of an octagon get a tower every few paces, like the square's.
                if (shape == WallShape.Octagon && ++along % 8 == 0)
                {
                    runTowers.Add((x, y));
                }
            });
        }

        foreach ((int x, int y) in runTowers)
        {
            MarkTower(plan, x, y);
        }

        int step = points.Count == 4 || everyCorner ? 1 : 2;
        for (int i = 0; i < points.Count; i += step)
        {
            (int x, int y) = points[i];
            if (plan.InBounds(x, y) && plan[x, y] == TownTile.Wall)
            {
                plan[x, y] = TownTile.Tower;
            }
        }

        // Towers along long straight runs too.
        if (points.Count == 4)
        {
            for (int x = plan.CenterX - rx + 6; x < plan.CenterX + rx - 3; x += 7)
            {
                MarkTower(plan, x, plan.CenterY - ry);
                MarkTower(plan, x, plan.CenterY + ry);
            }

            for (int y = plan.CenterY - ry + 5; y < plan.CenterY + ry - 3; y += 6)
            {
                MarkTower(plan, plan.CenterX - rx, y);
                MarkTower(plan, plan.CenterX + rx, y);
            }
        }
    }

    private static void MarkTower(TownPlan plan, int x, int y)
    {
        if (plan.InBounds(x, y) && plan[x, y] == TownTile.Wall)
        {
            plan[x, y] = TownTile.Tower;
        }
    }

    /// <summary>Visits a 4-connected line of tiles from (x0, y0) to (x1, y1), so walls and streets never leak diagonally.</summary>
    private static void Line4(int x0, int y0, int x1, int y1, Action<int, int> visit)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;
        int x = x0;
        int y = y0;
        visit(x, y);
        while (x != x1 || y != y1)
        {
            if (2 * err > -dy && (2 * err >= dx || x != x1) && x != x1)
            {
                err -= dy;
                x += sx;
            }
            else
            {
                err += dx;
                y += sy;
            }

            visit(x, y);
        }
    }

    /// <summary>A main street two tiles wide from (x0, y0) to (x1, y1): straight, or bending as it goes.</summary>
    private static void MainStreet(TownPlan plan, int x0, int y0, int x1, int y1, bool straight, DeterministicRandom rng)
    {
        bool vertical = Math.Abs(y1 - y0) >= Math.Abs(x1 - x0);
        var path = new List<(int X, int Y)>();
        if (straight)
        {
            if (vertical)
            {
                Line4(x0, y0, x0, y1, (x, y) => path.Add((x, y)));
                Line4(x0, y1, x1, y1, (x, y) => path.Add((x, y)));
            }
            else
            {
                Line4(x0, y0, x1, y0, (x, y) => path.Add((x, y)));
                Line4(x1, y0, x1, y1, (x, y) => path.Add((x, y)));
            }
        }
        else
        {
            // Walk the long way one tile at a time, drifting sideways now and then and settling back toward the end.
            int x = x0;
            int y = y0;
            int drift = 0;
            path.Add((x, y));
            while (vertical ? y != y1 : x != x1)
            {
                int left = vertical ? Math.Abs(y1 - y) : Math.Abs(x1 - x);
                int off = vertical ? x1 - x : y1 - y;
                if (rng.NextInt(5) == 0)
                {
                    drift = rng.NextInt(-1, 2);
                }

                int side = Math.Abs(off) >= left - 1 ? Math.Sign(off) : drift;
                if (side != 0 && rng.NextInt(2) == 0)
                {
                    if (vertical)
                    {
                        x += side;
                    }
                    else
                    {
                        y += side;
                    }

                    path.Add((x, y));
                }

                if (vertical)
                {
                    y += Math.Sign(y1 - y);
                }
                else
                {
                    x += Math.Sign(x1 - x);
                }

                path.Add((x, y));
            }

            Line4(x, y, x1, y1, (px, py) => path.Add((px, py)));
        }

        foreach ((int x, int y) in path)
        {
            Pave(plan, x, y, TownTile.Road);
            if (vertical)
            {
                Pave(plan, x + 1, y, TownTile.Road);
            }
            else
            {
                Pave(plan, x, y + 1, TownTile.Road);
            }
        }
    }

    private static void Pave(TownPlan plan, int x, int y, TownTile street)
    {
        if (!plan.InBounds(x, y))
        {
            return;
        }

        plan[x, y] = plan[x, y] switch
        {
            TownTile.Wall or TownTile.Tower or TownTile.Gate => TownTile.Gate,
            TownTile.Water or TownTile.Bridge => TownTile.Bridge,
            TownTile.Road or TownTile.Plaza => plan[x, y],
            _ => street,
        };
    }

    /// <summary>A lane that stops at the wall, the water's edge (unless bridged) and the edge of the plan.</summary>
    private static bool LaneTile(TownPlan plan, int[] occupied, int x, int y, bool bridge)
    {
        if (!plan.InBounds(x, y) || occupied[y * plan.Width + x] != 0 || x == 0 || y == 0 || x == plan.Width - 1 || y == plan.Height - 1)
        {
            return false;
        }

        switch (plan[x, y])
        {
            case TownTile.Wall or TownTile.Tower or TownTile.Gate:
                return false;
            case TownTile.Water:
                if (!bridge)
                {
                    return false;
                }

                plan[x, y] = TownTile.Bridge;
                return true;
            case TownTile.Open:
                plan[x, y] = TownTile.Lane;
                return true;
            default:
                return true;
        }
    }

    private static void Lanes(TownPlan plan, TownLayout layout, int tier, bool[] inside, int[] occupied, DeterministicRandom rng, bool canals)
    {
        int w = plan.Width;
        int h = plan.Height;
        int cx = plan.CenterX;
        int cy = plan.CenterY;
        switch (layout)
        {
            case TownLayout.Grid or TownLayout.Canal:
            {
                int stepX = 7;
                int stepY = 6;
                for (int x = cx % stepX + 1; x < w - 1; x += stepX)
                {
                    for (int y = 1; y < h - 1; y++)
                    {
                        if (inside[y * w + x] || !plan.Walled)
                        {
                            LaneTile(plan, occupied, x, y, bridge: true);
                        }
                    }
                }

                int row = 0;
                for (int y = cy % stepY + 1; y < h - 1; y += stepY, row++)
                {
                    for (int x = 1; x < w - 1; x++)
                    {
                        if (inside[y * w + x] || !plan.Walled)
                        {
                            LaneTile(plan, occupied, x, y, bridge: true);
                            if (canals && row % 2 == 1 && y + 1 < h - 1 && plan[x, y + 1] == TownTile.Open && occupied[(y + 1) * w + x] == 0 && inside[(y + 1) * w + x])
                            {
                                plan[x, y + 1] = TownTile.Water;
                            }
                        }
                    }
                }

                break;
            }

            case TownLayout.Ring:
            {
                int rx = Math.Max(4, Math.Min(cx - 3, w - cx - 4));
                int ry = Math.Max(3, Math.Min(cy - 3, h - cy - 4));
                foreach (int r in new[] { 420, 720 })
                {
                    var pts = new List<(int, int)>();
                    for (int k = 0; k < 16; k++)
                    {
                        pts.Add((cx + CompassCos[k] * rx * r / 1_000_000, cy + CompassSin[k] * ry * r / 1_000_000));
                    }

                    for (int i = 0; i < pts.Count; i++)
                    {
                        (int x0, int y0) = pts[i];
                        (int x1, int y1) = pts[(i + 1) % pts.Count];
                        Line4(x0, y0, x1, y1, (x, y) => LaneTile(plan, occupied, x, y, bridge: true));
                    }
                }

                foreach (int k in new[] { 2, 6, 10, 14 })
                {
                    Line4(cx, cy, cx + CompassCos[k] * rx * 800 / 1_000_000, cy + CompassSin[k] * ry * 800 / 1_000_000, (x, y) => LaneTile(plan, occupied, x, y, bridge: true));
                }

                break;
            }

            case TownLayout.Terraced:
            {
                var rows = new List<int>();
                for (int y = cy - 5; y > 2; y -= 5)
                {
                    rows.Add(y);
                }

                for (int y = cy + 5; y < h - 3; y += 5)
                {
                    rows.Add(y);
                }

                foreach (int y0 in rows)
                {
                    int y = y0;
                    for (int x = 1; x < w - 1; x++)
                    {
                        if (rng.NextInt(9) == 0)
                        {
                            int ny = Math.Clamp(y + rng.NextInt(-1, 2), y0 - 1, y0 + 1);
                            if (ny != y && (inside[ny * w + x] || !plan.Walled))
                            {
                                LaneTile(plan, occupied, x, ny, bridge: true);
                                y = ny;
                            }
                        }

                        if (inside[y * w + x] || !plan.Walled)
                        {
                            LaneTile(plan, occupied, x, y, bridge: true);
                        }
                    }
                }

                // Stairs between the terraces.
                rows.Add(cy);
                rows.Sort();
                for (int i = 0; i + 1 < rows.Count; i++)
                {
                    int stairs = 1 + rng.NextInt(2);
                    for (int s = 0; s < stairs; s++)
                    {
                        int x = cx + rng.NextInt(-w / 3, w / 3 + 1);
                        for (int y = rows[i]; y <= rows[i + 1]; y++)
                        {
                            if (inside[y * w + x] || !plan.Walled)
                            {
                                LaneTile(plan, occupied, x, y, bridge: true);
                            }
                        }
                    }
                }

                break;
            }

            case TownLayout.Linear:
            {
                for (int x = 3 + rng.NextInt(3); x < w - 2; x += 5 + rng.NextInt(4))
                {
                    int up = 3 + rng.NextInt(6);
                    int down = 3 + rng.NextInt(6);
                    for (int y = cy - up; y <= cy + down; y++)
                    {
                        if (inside[Math.Clamp(y, 0, h - 1) * w + x] || !plan.Walled)
                        {
                            LaneTile(plan, occupied, x, y, bridge: false);
                        }
                    }
                }

                break;
            }

            default:
                if (layout == TownLayout.Scattered)
                {
                    WobblyLanes(plan, inside, occupied, rng, 10, 8, 55);
                }
                else
                {
                    WobblyLanes(plan, inside, occupied, rng, 7, 6, 70);
                }

                Branches(plan, layout == TownLayout.Scattered ? 4 + tier * 3 : 6 + tier * 4, inside, occupied, rng);
                break;
        }

        // Alleys off the planned streets, so the blocks are not all the same.
        if (layout is TownLayout.Ring or TownLayout.Terraced or TownLayout.Linear)
        {
            Branches(plan, 6 + tier * 5, inside, occupied, rng);
        }
    }

    /// <summary>
    /// A loose net of lanes that wander a tile aside now and then: crossing lines every few tiles each way, each running
    /// only part of the way (<paramref name="reach"/> percent at most), so blocks come out uneven with dead ends and
    /// T-crossings, the way an old town grows.
    /// </summary>
    private static void WobblyLanes(TownPlan plan, bool[] inside, int[] occupied, DeterministicRandom rng, int stepX, int stepY, int reach)
    {
        int w = plan.Width;
        int h = plan.Height;
        for (int x0 = 2 + rng.NextInt(stepX); x0 < w - 2; x0 += stepX - 1 + rng.NextInt(3))
        {
            int length = h * (reach / 2 + rng.NextInt(reach / 2 + 1)) / 100;
            int start = rng.NextInt(Math.Max(1, h - length));
            int x = x0;
            for (int y = start; y < start + length && y < h - 1; y++)
            {
                if (rng.NextInt(7) == 0)
                {
                    int nx = Math.Clamp(x + (rng.NextInt(2) == 0 ? -1 : 1), 1, w - 2);
                    if (inside[y * w + nx] || !plan.Walled)
                    {
                        LaneTile(plan, occupied, nx, y, bridge: true);
                        x = nx;
                    }
                }

                if (inside[y * w + x] || !plan.Walled)
                {
                    LaneTile(plan, occupied, x, y, bridge: true);
                }
            }
        }

        for (int y0 = 2 + rng.NextInt(stepY); y0 < h - 2; y0 += stepY - 1 + rng.NextInt(3))
        {
            int length = w * (reach / 2 + rng.NextInt(reach / 2 + 1)) / 100;
            int start = rng.NextInt(Math.Max(1, w - length));
            int y = y0;
            for (int x = start; x < start + length && x < w - 1; x++)
            {
                if (rng.NextInt(8) == 0)
                {
                    int ny = Math.Clamp(y + (rng.NextInt(2) == 0 ? -1 : 1), 1, h - 2);
                    if (inside[ny * w + x] || !plan.Walled)
                    {
                        LaneTile(plan, occupied, x, ny, bridge: true);
                        y = ny;
                    }
                }

                if (inside[y * w + x] || !plan.Walled)
                {
                    LaneTile(plan, occupied, x, y, bridge: true);
                }
            }
        }
    }

    /// <summary>
    /// Joins every stretch of street that does not reach the square to the nearest street that does, by the shortest
    /// way over open ground (a lane), so a hall put down across a lane does not cut the quarter behind it off.
    /// </summary>
    private static void JoinLanes(TownPlan plan, int[] occupied, bool[] inside)
    {
        int n = plan.Tiles.Length;
        int w = plan.Width;
        for (int round = 0; round < 24; round++)
        {
            // Mark the streets joined to the square.
            var joined = new bool[n];
            var stack = new Stack<int>();
            stack.Push(plan.CenterY * w + plan.CenterX);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (joined[i] || !TownPlan.IsStreet(plan.Tiles[i]))
                {
                    continue;
                }

                joined[i] = true;
                foreach (int j in Neighbours4(plan, i))
                {
                    stack.Push(j);
                }
            }

            int loose = -1;
            for (int i = 0; i < n && loose < 0; i++)
            {
                if (TownPlan.IsStreet(plan.Tiles[i]) && !joined[i])
                {
                    loose = i;
                }
            }

            if (loose < 0)
            {
                return;
            }

            // Breadth-first from the whole loose stretch over open, free ground until a joined street is met.
            var from = new int[n];
            Array.Fill(from, -2);
            var queue = new Queue<int>();
            var piece = new Stack<int>();
            piece.Push(loose);
            while (piece.Count > 0)
            {
                int i = piece.Pop();
                if (from[i] != -2 || !TownPlan.IsStreet(plan.Tiles[i]) || joined[i])
                {
                    continue;
                }

                from[i] = -1;
                queue.Enqueue(i);
                foreach (int j in Neighbours4(plan, i))
                {
                    piece.Push(j);
                }
            }

            int met = -1;
            while (queue.Count > 0 && met < 0)
            {
                int i = queue.Dequeue();
                foreach (int j in Neighbours4(plan, i))
                {
                    if (from[j] != -2)
                    {
                        continue;
                    }

                    if (joined[j])
                    {
                        from[j] = i;
                        met = j;
                        break;
                    }

                    if (plan.Tiles[j] == TownTile.Open && occupied[j] == 0 && (inside[j] || !plan.Walled || !inside[i]))
                    {
                        from[j] = i;
                        queue.Enqueue(j);
                    }
                }
            }

            if (met < 0)
            {
                // Nothing reachable: take the stretch up.
                for (int i = 0; i < n; i++)
                {
                    if (from[i] == -1)
                    {
                        plan.Tiles[i] = plan.Tiles[i] == TownTile.Bridge ? TownTile.Water : plan.Tiles[i] is TownTile.Gate ? TownTile.Wall : TownTile.Open;
                    }
                }

                continue;
            }

            for (int i = from[met]; i >= 0 && from[i] != -1; i = from[i])
            {
                if (plan.Tiles[i] == TownTile.Open)
                {
                    plan.Tiles[i] = TownTile.Lane;
                }
            }
        }
    }

    private static IEnumerable<int> Neighbours4(TownPlan plan, int i)
    {
        int x = i % plan.Width;
        int y = i / plan.Width;
        if (x > 0)
        {
            yield return i - 1;
        }

        if (x < plan.Width - 1)
        {
            yield return i + 1;
        }

        if (y > 0)
        {
            yield return i - plan.Width;
        }

        if (y < plan.Height - 1)
        {
            yield return i + plan.Width;
        }
    }

    /// <summary>Takes up lanes and bridges that do not join the square, so every street leads somewhere.</summary>
    private static void PruneLanes(TownPlan plan)
    {
        var joined = new bool[plan.Tiles.Length];
        var stack = new Stack<int>();
        stack.Push(plan.CenterY * plan.Width + plan.CenterX);
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            if (joined[i] || !TownPlan.IsStreet(plan.Tiles[i]))
            {
                continue;
            }

            joined[i] = true;
            int x = i % plan.Width;
            int y = i / plan.Width;
            if (x > 0)
            {
                stack.Push(i - 1);
            }

            if (x < plan.Width - 1)
            {
                stack.Push(i + 1);
            }

            if (y > 0)
            {
                stack.Push(i - plan.Width);
            }

            if (y < plan.Height - 1)
            {
                stack.Push(i + plan.Width);
            }
        }

        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            if (!joined[i] && plan.Tiles[i] is TownTile.Lane or TownTile.Road)
            {
                plan.Tiles[i] = TownTile.Open;
            }
            else if (!joined[i] && plan.Tiles[i] == TownTile.Bridge)
            {
                plan.Tiles[i] = TownTile.Water;
            }
        }
    }

    /// <summary>Lanes that leave a street sideways, wander a few tiles with a turn or two, and stop at whatever they meet.</summary>
    private static void Branches(TownPlan plan, int count, bool[] inside, int[] occupied, DeterministicRandom rng)
    {
        int w = plan.Width;
        for (int n = 0; n < count; n++)
        {
            var streets = new List<int>();
            for (int i = 0; i < plan.Tiles.Length; i++)
            {
                if (plan.Tiles[i] is TownTile.Road or TownTile.Lane)
                {
                    streets.Add(i);
                }
            }

            if (streets.Count == 0)
            {
                return;
            }

            int start = streets[rng.NextInt(streets.Count)];
            int x = start % w;
            int y = start / w;
            int dir = rng.NextInt(4);
            int length = 5 + rng.NextInt(9);
            for (int step = 0; step < length; step++)
            {
                if (step > 2 && rng.NextInt(6) == 0)
                {
                    dir = (dir + (rng.NextInt(2) == 0 ? 1 : 3)) % 4;
                }

                int nx = x + (dir == 0 ? 1 : dir == 2 ? -1 : 0);
                int ny = y + (dir == 1 ? 1 : dir == 3 ? -1 : 0);
                if (!plan.InBounds(nx, ny) || (plan.Walled && !inside[ny * w + nx]))
                {
                    break;
                }

                bool open = plan[nx, ny] == TownTile.Open;
                if (!LaneTile(plan, occupied, nx, ny, bridge: rng.NextInt(3) == 0))
                {
                    break;
                }

                x = nx;
                y = ny;
                if (!open && step > 1)
                {
                    break;
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ state

    private void WriteTownHash(StateHasher hasher)
    {
        WriteTownSearchHash(hasher);
        for (int r = 0; r < _townPlans.Length; r++)
        {
            TownPlan? plan = _townPlans[r];
            if (plan is null)
            {
                continue;
            }

            hasher.Add(r);
            hasher.Add(plan.Width);
            hasher.Add(plan.Height);
            hasher.Add(plan.CenterX);
            hasher.Add(plan.CenterY);
            hasher.Add(plan.Walled);
            hasher.Add(plan.NextLot);
            for (int i = 0; i < plan.Tiles.Length; i++)
            {
                hasher.Add((byte)plan.Tiles[i]);
            }

            hasher.Add(plan.Lots.Count);
            foreach (TownLot lot in plan.Lots)
            {
                hasher.Add(lot.Id);
                hasher.Add(lot.Structure);
                hasher.Add(lot.X);
                hasher.Add(lot.Y);
                hasher.Add((byte)lot.Facing);
                hasher.Add(lot.ByHand);
            }
        }
    }

    private void SaveTowns(SimWriter writer)
    {
        SaveTownSearches(writer);
        int kept = 0;
        foreach (TownPlan? plan in _townPlans)
        {
            kept += plan is null ? 0 : 1;
        }

        writer.WriteInt32(kept);
        for (int r = 0; r < _townPlans.Length; r++)
        {
            TownPlan? plan = _townPlans[r];
            if (plan is null)
            {
                continue;
            }

            writer.WriteString(_regionData[r].Id.Value);
            writer.WriteInt32(plan.Width);
            writer.WriteInt32(plan.Height);
            writer.WriteInt32(plan.CenterX);
            writer.WriteInt32(plan.CenterY);
            writer.WriteBool(plan.Walled);
            writer.WriteInt32(plan.NextLot);
            var bytes = new byte[plan.Tiles.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = (byte)plan.Tiles[i];
            }

            writer.WriteBytes(bytes);
            writer.WriteInt32(plan.Lots.Count);
            foreach (TownLot lot in plan.Lots)
            {
                writer.WriteInt32(lot.Id);
                writer.WriteString(_structureDefs[lot.Structure].Id.Value);
                writer.WriteInt32(lot.X);
                writer.WriteInt32(lot.Y);
                writer.WriteByte((byte)lot.Facing);
                writer.WriteBool(lot.ByHand);
            }
        }
    }

    private void LoadTowns(SimReader reader)
    {
        LoadTownSearches(reader);
        _townPlans = new TownPlan?[_regions.Length];
        int kept = reader.ReadInt32();
        for (int k = 0; k < kept; k++)
        {
            int region = RegionIndexOf(ContentId.Parse(reader.ReadString()));
            var plan = new TownPlan(reader.ReadInt32(), reader.ReadInt32())
            {
                CenterX = reader.ReadInt32(),
                CenterY = reader.ReadInt32(),
                Walled = reader.ReadBool(),
                NextLot = reader.ReadInt32(),
            };
            byte[] bytes = reader.ReadBytes();
            if (bytes.Length != plan.Tiles.Length)
            {
                throw new InvalidDataException($"Town plan of {_regionData[region].Id} has {bytes.Length} tiles, expected {plan.Tiles.Length}.");
            }

            for (int i = 0; i < bytes.Length; i++)
            {
                plan.Tiles[i] = (TownTile)bytes[i];
            }

            int lots = reader.ReadInt32();
            for (int i = 0; i < lots; i++)
            {
                int id = reader.ReadInt32();
                int structure = StructureIndexOf(ContentId.Parse(reader.ReadString()));
                int x = reader.ReadInt32();
                int y = reader.ReadInt32();
                var facing = (Facing)reader.ReadByte();
                bool byHand = reader.ReadBool();
                if (structure >= 0)
                {
                    plan.Lots.Add(new TownLot(id, structure, x, y, facing) { ByHand = byHand });
                }
            }

            _townPlans[region] = plan;
        }
    }
}
