namespace Hanul.Sim.Content;

/// <summary>The town content: structures and culture town styles, with their cross-checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, StructureDef> _structures = new();
    private readonly SortedDictionary<ContentId, TownStyleDef> _townStyles = new();
    private readonly SortedDictionary<ContentId, ChatterDef> _chatter = new();

    /// <summary>The street talk of the towns in ascending id order.</summary>
    public IEnumerable<ChatterDef> Chatter => _chatter.Values;

    /// <summary>Structures in ascending id order; town plans number them in this order.</summary>
    public IEnumerable<StructureDef> Structures => _structures.Values;

    public IEnumerable<TownStyleDef> TownStyles => _townStyles.Values;

    public StructureDef GetStructure(ContentId id) =>
        _structures.TryGetValue(id, out StructureDef? s) ? s : throw new KeyNotFoundException($"Unknown structure {id}.");

    /// <summary>The town style of a culture, or null when the culture has none.</summary>
    public TownStyleDef? TownStyleOf(ContentId culture)
    {
        foreach (TownStyleDef style in _townStyles.Values)
        {
            if (style.Culture == culture)
            {
                return style;
            }
        }

        return null;
    }

    private bool LoadTown(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "structures":
            {
                StructureDef s = Parse<StructureDef>(file);
                CheckId(file, s.Id, ns, "structure", fileName);
                if (!_structures.TryAdd(s.Id, s))
                {
                    throw new ContentException(file.RelativePath, $"duplicate structure id {s.Id}.");
                }

                return true;
            }

            case "townstyles":
            {
                TownStyleDef t = Parse<TownStyleDef>(file);
                CheckId(file, t.Id, ns, "townstyle", fileName);
                if (!_townStyles.TryAdd(t.Id, t))
                {
                    throw new ContentException(file.RelativePath, $"duplicate town style id {t.Id}.");
                }

                return true;
            }

            case "chatter":
            {
                ChatterDef c = Parse<ChatterDef>(file);
                CheckId(file, c.Id, ns, "chatter", fileName);
                if (!_chatter.TryAdd(c.Id, c))
                {
                    throw new ContentException(file.RelativePath, $"duplicate chatter id {c.Id}.");
                }

                return true;
            }

            default:
                return false;
        }
    }

    private void ValidateTown()
    {
        foreach (ChatterDef c in _chatter.Values)
        {
            if (c.Lines.Count == 0 || c.Weight < 1)
            {
                throw new ContentException(c.Id.Value, "street talk needs a line and a weight.");
            }

            foreach (ContentId culture in c.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(c.Id.Value, $"names unknown culture {culture}.");
                }
            }
        }

        var venues = new Dictionary<string, ContentId>(StringComparer.Ordinal);
        foreach (StructureDef s in _structures.Values)
        {
            if (s.Width < 1 || s.Depth < 1 || s.Width > 10 || s.Depth > 8 || s.Cost < 0 || s.Weight < 0 || s.Development is < 1 or > 10)
            {
                throw new ContentException(s.Id.Value, "footprint, cost, weight or development is out of range.");
            }

            foreach (ContentId b in s.Buildings)
            {
                if (!_buildings.ContainsKey(b))
                {
                    throw new ContentException(s.Id.Value, $"stands for unknown building {b}.");
                }
            }

            if (s.Venue is not null)
            {
                if (!s.Unique || s.Decor)
                {
                    throw new ContentException(s.Id.Value, "a venue's structure is unique and has a door.");
                }

                if (!s.Seat && !venues.TryAdd(s.Venue, s.Id))
                {
                    throw new ContentException(s.Id.Value, $"venue {s.Venue} already has {venues[s.Venue]}.");
                }
            }
        }

        foreach (TownStyleDef t in _townStyles.Values)
        {
            if (!_cultures.ContainsKey(t.Culture))
            {
                throw new ContentException(t.Id.Value, $"names unknown culture {t.Culture}.");
            }
        }
    }
}
