namespace Hanul.Sim.Content;

/// <summary>The content of the wide world: kinds of sites, named landmarks, exploration feats, the customs of each culture's lands and the lines of each landscape.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, SiteKindDef> _siteKinds = new();
    private readonly SortedDictionary<ContentId, LandmarkDef> _landmarks = new();
    private readonly SortedDictionary<ContentId, FeatDef> _feats = new();
    private readonly SortedDictionary<ContentId, CustomsDef> _customs = new();
    private readonly SortedDictionary<ContentId, LandscapeDef> _landscapes = new();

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
}
