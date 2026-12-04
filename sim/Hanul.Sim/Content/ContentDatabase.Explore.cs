namespace Hanul.Sim.Content;

/// <summary>The content of the wide world: kinds of sites, named landmarks, exploration feats, the customs of each culture's lands and the lines of each landscape.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, SiteKindDef> _siteKinds = new();
    private readonly SortedDictionary<ContentId, LandmarkDef> _landmarks = new();
    private readonly SortedDictionary<ContentId, FeatDef> _feats = new();
    private readonly SortedDictionary<ContentId, CustomsDef> _customs = new();
    private readonly SortedDictionary<ContentId, LandscapeDef> _landscapes = new();
    private readonly SortedDictionary<ContentId, WildDef> _wilds = new();
    private readonly SortedDictionary<ContentId, PasserDef> _passers = new();

    /// <summary>Kinds of travellers on the wild ways (and the bandits), in id order.</summary>
    public IEnumerable<PasserDef> Passers => _passers.Values;

    /// <summary>Kinds of open country between towns, in id order.</summary>
    public IEnumerable<WildDef> Wilds => _wilds.Values;

    /// <summary>Kinds of sites in id order.</summary>
    public IEnumerable<SiteKindDef> SiteKinds => _siteKinds.Values;

    /// <summary>Named places in id order.</summary>
    public IEnumerable<LandmarkDef> Landmarks => _landmarks.Values;

    /// <summary>Exploration feats in id order.</summary>
    public IEnumerable<FeatDef> Feats => _feats.Values;

    /// <summary>The customs of each culture's lands, in id order.</summary>
    public IEnumerable<CustomsDef> Customs => _customs.Values;

    /// <summary>Landscape lines by ground, in id order.</summary>
    public IEnumerable<LandscapeDef> Landscapes => _landscapes.Values;

    public bool TryGetSiteKind(ContentId id, out SiteKindDef? def) => _siteKinds.TryGetValue(id, out def);

    public bool TryGetLandmark(ContentId id, out LandmarkDef? def) => _landmarks.TryGetValue(id, out def);

    /// <summary>The customs written for a culture's lands, or null.</summary>
    public CustomsDef? CustomsOf(ContentId culture)
    {
        foreach (CustomsDef customs in _customs.Values)
        {
            if (customs.Culture == culture)
            {
                return customs;
            }
        }

        return null;
    }

    /// <summary>The landscape written for a kind of ground, or null.</summary>
    public LandscapeDef? LandscapeOf(Terrain terrain)
    {
        foreach (LandscapeDef landscape in _landscapes.Values)
        {
            if (Enum.TryParse(landscape.Terrain, ignoreCase: true, out Terrain named) && named == terrain)
            {
                return landscape;
            }
        }

        return null;
    }

    private void LoadExplore(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "sitekinds":
                Add(_siteKinds, Parse<SiteKindDef>(file), d => d.Id, "sitekind");
                break;
            case "landmarks":
                Add(_landmarks, Parse<LandmarkDef>(file), d => d.Id, "landmark");
                break;
            case "feats":
                Add(_feats, Parse<FeatDef>(file), d => d.Id, "feat");
                break;
            case "customs":
                Add(_customs, Parse<CustomsDef>(file), d => d.Id, "customs");
                break;
            case "landscapes":
                Add(_landscapes, Parse<LandscapeDef>(file), d => d.Id, "landscape");
                break;
            case "wilds":
                Add(_wilds, Parse<WildDef>(file), d => d.Id, "wild");
                break;
            case "passers":
                Add(_passers, Parse<PasserDef>(file), d => d.Id, "passer");
                break;
            default:
                break;
        }

        void Add<T>(SortedDictionary<ContentId, T> into, T value, Func<T, ContentId> id, string category)
        {
            CheckId(file, id(value), ns, category, fileName);
            if (!into.TryAdd(id(value), value))
            {
                throw new ContentException(file.RelativePath, $"duplicate {category} id {id(value)}.");
            }
        }
    }

    private void ValidateExplore()
    {
        ValidateWilds();
        foreach (SiteKindDef kind in _siteKinds.Values)
        {
            foreach (string terrain in kind.Terrains)
            {
                if (!Enum.TryParse(terrain, ignoreCase: true, out Terrain _))
                {
                    throw new ContentException(kind.Id.Value, $"unknown terrain '{terrain}'.");
                }
            }

            foreach (ContentId continent in kind.Continents)
            {
                if (!_continents.ContainsKey(continent))
                {
                    throw new ContentException(kind.Id.Value, $"unknown continent {continent}.");
                }
            }

            if (kind.People is { } people && !_peoples.ContainsKey(people))
            {
                throw new ContentException(kind.Id.Value, $"unknown people {people}.");
            }

            if (kind.SidePassage is not null && kind.Rooms < 2)
            {
                throw new ContentException(kind.Id.Value, "a side passage needs a room before the heart.");
            }

            if (kind.Weight < 0 || kind.Hidden is < 0 or > 100 || kind.Rooms is < 0 or > 9 || kind.Danger is < 0 or > 120)
            {
                throw new ContentException(kind.Id.Value, "weight, hidden (0..100), rooms (0..9) or danger (0..120) out of range.");
            }

            if (kind.SilverMin < 0 || kind.SilverMax < kind.SilverMin || kind.ItemTierMin < ItemDef.MinTier || kind.ItemTierMax > ItemDef.MaxTier || kind.ItemTierMax < kind.ItemTierMin)
            {
                throw new ContentException(kind.Id.Value, "silver or item tier range is wrong.");
            }

            if (kind.Weight > 0 && kind.Prefixes.Count == 0)
            {
                throw new ContentException(kind.Id.Value, "a kind scattered over the world needs prefixes to name its sites.");
            }

            CheckEffects(kind.Id, kind.Visit);
        }

        foreach (LandmarkDef landmark in _landmarks.Values)
        {
            if (!_regions.TryGetValue(landmark.Region, out Region? region))
            {
                throw new ContentException(landmark.Id.Value, $"stands in unknown region {landmark.Region}.");
            }

            if (region.IsSea)
            {
                throw new ContentException(landmark.Id.Value, $"cannot stand on open water ({landmark.Region}).");
            }

            if (!_siteKinds.ContainsKey(landmark.Kind))
            {
                throw new ContentException(landmark.Id.Value, $"is of unknown kind {landmark.Kind}.");
            }

            if (landmark.Item is { } item && (!_items.TryGetValue(item, out ItemDef? def) || !def.Unique))
            {
                throw new ContentException(landmark.Id.Value, $"keeps {item}, which is not a unique item.");
            }

            if (landmark.Tide is not (null or "low" or "high"))
            {
                throw new ContentException(landmark.Id.Value, "a landmark waits for low or high water.");
            }

            if (landmark.Rooms is < 0 or > 9 || landmark.Danger is < 0 or > 120 || landmark.Hidden is < 0 or > 100)
            {
                throw new ContentException(landmark.Id.Value, "rooms, danger or hidden out of range.");
            }
        }

        foreach (FeatDef feat in _feats.Values)
        {
            if (feat.Count < 1)
            {
                throw new ContentException(feat.Id.Value, "a feat needs a count of at least 1.");
            }

            if ((feat.Kind == FeatKind.Category) != feat.Category.HasValue)
            {
                throw new ContentException(feat.Id.Value, "only a category feat names a category, and it must.");
            }
        }

        foreach (CustomsDef customs in _customs.Values)
        {
            if (!_cultures.ContainsKey(customs.Culture))
            {
                throw new ContentException(customs.Id.Value, $"describes unknown culture {customs.Culture}.");
            }
        }

        foreach (LandscapeDef landscape in _landscapes.Values)
        {
            if (!Enum.TryParse(landscape.Terrain, ignoreCase: true, out Terrain _))
            {
                throw new ContentException(landscape.Id.Value, $"unknown terrain '{landscape.Terrain}'.");
            }
        }

        foreach (ItemDef item in _items.Values)
        {
            if (item.Chart is { } chart && !_continents.ContainsKey(chart.Continent))
            {
                throw new ContentException(item.Id.Value, $"charts unknown continent {chart.Continent}.");
            }
        }
    }

    private void ValidatePassers()
    {
        string[] roles = { "peddler", "caravan", "pilgrim", "hunter", "courier", "refugee", "bandit", "relief" };
        string[] offers = { "trade", "news", "escort", "alms", "toll" };
        string[] needs = { "road", "wild", "war" };
        foreach (PasserDef passer in _passers.Values)
        {
            if (Array.IndexOf(roles, passer.Role) < 0 || passer.Speed is < 300 or > 3000 || passer.Weight < 1 || passer.Units < 0
                || passer.Guards < 0 || passer.Silver < 0 || passer.Lines.Count == 0 || passer.Offers.Count == 0)
            {
                throw new ContentException(passer.Id.Value, "a traveller has a known role, a speed of 300 to 3000, a weight, offers and lines.");
            }

            if (passer.Offers.Any(o => Array.IndexOf(offers, o) < 0) || passer.Needs.Any(n => Array.IndexOf(needs, n) < 0))
            {
                throw new ContentException(passer.Id.Value, "names an unknown offer or need.");
            }

            if (passer.Role == "bandit" && passer.Gangs.Count == 0)
            {
                throw new ContentException(passer.Id.Value, "bandits need gang names.");
            }
        }
    }

    private void ValidateWilds()
    {
        ValidatePassers();
        string[] seasons = { "spring", "summer", "autumn", "winter" };
        foreach (WildDef wild in _wilds.Values)
        {
            if (wild.Fits.Count == 0 || wild.Creatures.Count == 0 || wild.Gathers.Count == 0 || wild.Speed is < 500 or > 2000
                || wild.Game is < 100 or > 1000 || wild.Bounty is < 100 or > 1000 || !Enum.TryParse(wild.Ground, ignoreCase: true, out Terrain _))
            {
                throw new ContentException(wild.Id.Value, "a wild country fits some ground, has beasts and things to gather, a speed of 500 to 2000, game and bounty of 100 to 1000 and a known ground.");
            }

            foreach ((string terrain, int weight) in wild.Fits)
            {
                if (!Enum.TryParse(terrain, ignoreCase: true, out Terrain _) || weight is < 1 or > 9)
                {
                    throw new ContentException(wild.Id.Value, $"fits unknown ground '{terrain}' or with a weight outside 1 to 9.");
                }
            }

            foreach (WildCreatureDef beast in wild.Creatures)
            {
                Commodity(beast.Commodity);
                if (beast.Extra is { } extra)
                {
                    Commodity(extra);
                }

                if (beast.Units < 1 || beast.Difficulty is < 1 or > 100 || beast.Danger is < 0 or > 3 || beast.Hours is < 1 or > 12 || beast.Temper is not ("shy" or "fierce"))
                {
                    throw new ContentException(wild.Id.Value, $"beast {beast.Key} needs units, a difficulty of 1 to 100, danger 0 to 3, 1 to 12 hours and a shy or fierce temper.");
                }

                Seasons(beast.Seasons);
            }

            foreach (WildGatherDef gather in wild.Gathers)
            {
                Commodity(gather.Commodity);
                if (gather.Units < 1 || gather.Hours is < 1 or > 12)
                {
                    throw new ContentException(wild.Id.Value, $"gathering {gather.Key} needs units and 1 to 12 hours.");
                }

                Seasons(gather.Seasons);
                if (gather.Tide is not (null or "low" or "spring"))
                {
                    throw new ContentException(wild.Id.Value, $"gathering {gather.Key} names an unknown tide '{gather.Tide}'.");
                }
            }

            if (wild.Remains is { } remains)
            {
                Commodity(remains.Commodity);
            }

            foreach (WildHazardDef hazard in wild.Hazards)
            {
                if (hazard.Odds is < 1 or > 1000 || hazard.Resist is not ("none" or "valour" or "wisdom") || (hazard.Night && hazard.Day))
                {
                    throw new ContentException(wild.Id.Value, $"danger {hazard.Key} needs odds of 1 to 1000 per mille, a resist of none, valour or wisdom, and cannot be both by night and by day.");
                }

                Seasons(hazard.Seasons);
                if (hazard.Tide is not (null or "flood"))
                {
                    throw new ContentException(wild.Id.Value, $"danger {hazard.Key} names an unknown tide '{hazard.Tide}'.");
                }
            }

            void Commodity(ContentId id)
            {
                if (_commodities.Count > 0 && !_commodities.ContainsKey(id))
                {
                    throw new ContentException(wild.Id.Value, $"yields unknown commodity {id}.");
                }
            }

            void Seasons(IReadOnlyList<string> list)
            {
                foreach (string season in list)
                {
                    if (Array.IndexOf(seasons, season) < 0)
                    {
                        throw new ContentException(wild.Id.Value, $"names unknown season '{season}'.");
                    }
                }
            }
        }
    }
}
