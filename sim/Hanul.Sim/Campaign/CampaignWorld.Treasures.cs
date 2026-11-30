using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hero's torn treasure map: which treasure, how many pieces they hold and the spot where it lies hidden.</summary>
public sealed record TreasureMap(int Hero, ContentId Treasure, int Pieces, int Spot);

/// <summary>
/// 보물 지도 조각: hidden treasures whose maps are torn into pieces. A hero comes by a piece when they scatter an outlaw
/// band, or buys one from a town peddler for <see cref="MapPieceFee"/> at most once every <see cref="MapPieceEvery"/>
/// days. Which treasure a piece belongs to follows the land's culture, the hero and the day; the hiding place is fixed
/// when the first piece is found. Once every piece is held the spot shows, and digging there yields the treasure's
/// silver and item. Up to <see cref="MaxTreasureMaps"/> maps are pieced together at once. Nothing here draws from the
/// world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Silver a peddler asks for a map piece.</summary>
    public const int MapPieceFee = 40;

    /// <summary>Days a hero waits between buying pieces.</summary>
    public const int MapPieceEvery = 12;

    /// <summary>Maps a hero pieces together at once.</summary>
    public const int MaxTreasureMaps = 3;

    private readonly List<TreasureMap> _treasureMaps = new();
    private readonly List<(int Hero, int Day)> _pieceBuys = new();
    private TreasureDef[]? _treasureDefs;

    /// <summary>The hidden treasures of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<TreasureDef> TreasureDefs => _treasureDefs ??= Content.Treasures.ToArray();

    /// <summary>Every map being pieced together, by hero then treasure id.</summary>
    public IReadOnlyList<TreasureMap> TreasureMaps => _treasureMaps;

    /// <summary>Index of a treasure in <see cref="TreasureDefs"/>, or -1.</summary>
    public int TreasureIndexOf(ContentId id)
    {
        for (int i = 0; i < TreasureDefs.Count; i++)
        {
            if (TreasureDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The hero's maps, in treasure id order.</summary>
    public IReadOnlyList<TreasureMap> MapsOf(int hero)
    {
        var maps = new List<TreasureMap>();
        for (int i = 0; i < _treasureMaps.Count; i++)
        {
            if (_treasureMaps[i].Hero == hero)
            {
                maps.Add(_treasureMaps[i]);
            }
        }

        return maps;
    }

    /// <summary>True when the map holds every piece, so its spot shows.</summary>
    public bool IsWhole(TreasureMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        int index = TreasureIndexOf(map.Treasure);
        return index >= 0 && map.Pieces >= TreasureDefs[index].Pieces;
    }

    /// <summary>The treasure a piece found by the hero in the region on the day belongs to, or -1 on sea or unheld land.</summary>
    public int TreasureFor(int hero, int region, int day)
    {
        if (region < 0 || region >= _regions.Length || IsSea(region) || _regions[region].Owner < 0)
        {
            return -1;
        }

        ContentId culture = _factions[_regions[region].Owner].Culture;
        var told = new List<int>();
        for (int i = 0; i < TreasureDefs.Count; i++)
        {
            if (TreasureDefs[i].Cultures.Count == 0 || TreasureDefs[i].Cultures.Contains(culture))
            {
                told.Add(i);
            }
        }

        if (told.Count == 0)
        {
            return -1;
        }

        long pick = ((long)day * 5) + ((long)hero * 11) + ((long)region * 3);
        return told[(int)(pick % told.Count)];
    }

    /// <summary>The spot where the treasure lies for the hero: a land region of one of its cultures (any land when none holds it).</summary>
    public int TreasureSpot(int hero, int treasure, int day)
    {
        TreasureDef def = TreasureDefs[treasure];
        var land = new List<int>();
        var any = new List<int>();
        for (int r = 0; r < _regions.Length; r++)
        {
            if (IsSea(r))
            {
                continue;
            }

            any.Add(r);
            int owner = _regions[r].Owner;
            if (def.Cultures.Count == 0 || (owner >= 0 && def.Cultures.Contains(_factions[owner].Culture)))
            {
                land.Add(r);
            }
        }

        List<int> from = land.Count > 0 ? land : any;
        long pick = ((long)hero * 31) + ((long)treasure * 17) + ((long)day * 7);
        return from.Count == 0 ? -1 : from[(int)(pick % from.Count)];
    }

    /// <summary>The day the hero last bought a piece, or -1.</summary>
    public int LastPieceBuyDay(int hero)
    {
        for (int i = 0; i < _pieceBuys.Count; i++)
        {
            if (_pieceBuys[i].Hero == hero)
            {
                return _pieceBuys[i].Day;
            }
        }

        return -1;
    }

    /// <summary>
    /// The hero comes by a piece of the treasure of the region. Null when the region holds none, the map is already
    /// whole, or the hero already pieces together <see cref="MaxTreasureMaps"/> other maps.
    /// </summary>
    internal TreasureMap? GainMapPiece(Character hero, int region, bool bought)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int treasure = TreasureFor(hero.Id, region, Day);
        if (treasure < 0)
        {
            return null;
        }

        TreasureDef def = TreasureDefs[treasure];
        int at = -1;
        int held = 0;
        for (int i = 0; i < _treasureMaps.Count; i++)
        {
            if (_treasureMaps[i].Hero != hero.Id)
            {
                continue;
            }

            held++;
            if (_treasureMaps[i].Treasure == def.Id)
            {
                at = i;
            }
        }

        TreasureMap map;
        if (at >= 0)
        {
            if (_treasureMaps[at].Pieces >= def.Pieces)
            {
                return null;
            }

            map = _treasureMaps[at] with { Pieces = _treasureMaps[at].Pieces + 1 };
            _treasureMaps[at] = map;
        }
        else
        {
            if (held >= MaxTreasureMaps)
            {
                return null;
            }

            map = new TreasureMap(hero.Id, def.Id, 1, TreasureSpot(hero.Id, treasure, Day));
            _treasureMaps.Add(map);
            _treasureMaps.Sort((a, b) => a.Hero != b.Hero ? a.Hero.CompareTo(b.Hero) : string.CompareOrdinal(a.Treasure.Value, b.Treasure.Value));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MapPieceFound, map.Pieces >= def.Pieces ? map.Spot : region, bought ? 1 : 0, -1, hero.Faction, hero.Id, Value: treasure, Amount: map.Pieces));
        return map;
    }

    /// <summary>A hero who scatters an outlaw band finds a map piece among the spoils.</summary>
    private void MapPieceFromBattle(Character? general, int region)
    {
        if (general is not null && IsHero(general.Id))
        {
            GainMapPiece(general, region, bought: false);
        }
    }

    /// <summary>Why the hero cannot buy a piece now ("dead", "place", "soon", "full", "silver"), or null when they can.</summary>
    public string? MapPieceObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int region = LocationOf(hero);
        int treasure = TreasureFor(hero.Id, region, Day);
        if (treasure < 0)
        {
            return "place";
        }

        int last = LastPieceBuyDay(hero.Id);
        if (last >= 0 && Day - last < MapPieceEvery)
        {
            return "soon";
        }

        TreasureMap? same = null;
        int held = 0;
        foreach (TreasureMap map in MapsOf(hero.Id))
        {
            held++;
            if (map.Treasure == TreasureDefs[treasure].Id)
            {
                same = map;
            }
        }

        if ((same is not null && IsWhole(same)) || (same is null && held >= MaxTreasureMaps))
        {
            return "full";
        }

        return hero.Silver < MapPieceFee ? "silver" : null;
    }

    private void BuyMapPieceCommanded(BuyMapPieceCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || MapPieceObstacle(hero) is not null)
        {
            return;
        }

        hero.Silver -= MapPieceFee;
        bool found = false;
        for (int i = 0; i < _pieceBuys.Count; i++)
        {
            if (_pieceBuys[i].Hero == hero.Id)
            {
                _pieceBuys[i] = (hero.Id, Day);
                found = true;
                break;
            }
        }

        if (!found)
        {
            _pieceBuys.Add((hero.Id, Day));
            _pieceBuys.Sort((a, b) => a.Hero.CompareTo(b.Hero));
        }

        GainMapPiece(hero, LocationOf(hero), bought: true);
    }

    /// <summary>Why the hero cannot dig for treasure <paramref name="treasure"/> now ("dead", "none", "place"), or null when they can.</summary>
    public string? DigObstacle(Character hero, int treasure)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        TreasureMap? map = treasure >= 0 && treasure < TreasureDefs.Count ? MapOf(hero.Id, TreasureDefs[treasure].Id) : null;
        if (map is null || !IsWhole(map))
        {
            return "none";
        }

        return LocationOf(hero) == map.Spot ? null : "place";
    }

    private TreasureMap? MapOf(int hero, ContentId treasure)
    {
        for (int i = 0; i < _treasureMaps.Count; i++)
        {
            if (_treasureMaps[i].Hero == hero && _treasureMaps[i].Treasure == treasure)
            {
                return _treasureMaps[i];
            }
        }

        return null;
    }

    private void DigTreasureCommanded(DigTreasureCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && DigObstacle(hero, command.Treasure) is null)
        {
            DigTreasure(hero, command.Treasure);
        }
    }

    /// <summary>The hero digs up the treasure at its spot (call only when <see cref="DigObstacle"/> is null).</summary>
    internal Item? DigTreasure(Character hero, int treasure)
    {
        TreasureDef def = TreasureDefs[treasure];
        TreasureMap map = MapOf(hero.Id, def.Id)!;
        _treasureMaps.Remove(map);
        hero.Silver += def.Silver;
        Item? item = null;
        if (def.Item is { } id && _content.TryGetItem(id, out ItemDef? itemDef) && itemDef is not null && !(itemDef.Unique && ItemExists(id)))
        {
            item = Forge(itemDef, hero);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TreasureDug, map.Spot, -1, item?.Id ?? -1, hero.Faction, hero.Id, Value: treasure, Amount: def.Silver));
        return item;
    }

    private bool ItemExists(ContentId id)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Def == id)
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteTreasureHash(StateHasher hasher)
    {
        hasher.Add(_treasureMaps.Count);
        for (int i = 0; i < _treasureMaps.Count; i++)
        {
            hasher.Add(_treasureMaps[i].Hero);
            hasher.Add(_treasureMaps[i].Treasure.Value);
            hasher.Add(_treasureMaps[i].Pieces);
            hasher.Add(_treasureMaps[i].Spot);
        }

        hasher.Add(_pieceBuys.Count);
        for (int i = 0; i < _pieceBuys.Count; i++)
        {
            hasher.Add(_pieceBuys[i].Hero);
            hasher.Add(_pieceBuys[i].Day);
        }
    }

    private void SaveTreasures(SimWriter writer)
    {
        writer.WriteInt32(_treasureMaps.Count);
        for (int i = 0; i < _treasureMaps.Count; i++)
        {
            writer.WriteInt32(_treasureMaps[i].Hero);
            writer.WriteString(_treasureMaps[i].Treasure.Value);
            writer.WriteInt32(_treasureMaps[i].Pieces);
            writer.WriteInt32(_treasureMaps[i].Spot);
        }

        writer.WriteInt32(_pieceBuys.Count);
        for (int i = 0; i < _pieceBuys.Count; i++)
        {
            writer.WriteInt32(_pieceBuys[i].Hero);
            writer.WriteInt32(_pieceBuys[i].Day);
        }
    }

    private void LoadTreasures(SimReader reader)
    {
        _treasureMaps.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var treasure = ContentId.Parse(reader.ReadString());
            int pieces = reader.ReadInt32();
            int spot = reader.ReadInt32();
            _treasureMaps.Add(new TreasureMap(hero, treasure, pieces, spot));
        }

        _pieceBuys.Clear();
        int buys = reader.ReadInt32();
        for (int i = 0; i < buys; i++)
        {
            int hero = reader.ReadInt32();
            int day = reader.ReadInt32();
            _pieceBuys.Add((hero, day));
        }
    }
}
