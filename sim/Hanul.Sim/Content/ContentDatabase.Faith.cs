namespace Hanul.Sim.Content;

/// <summary>The faiths of the world (신앙): faith families, faiths and tenets, with their cross-checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, FaithFamilyDef> _faithFamilies = new();
    private readonly SortedDictionary<ContentId, FaithDef> _faiths = new();
    private readonly SortedDictionary<ContentId, TenetDef> _tenets = new();

    /// <summary>Faith families in ascending id order.</summary>
    public IEnumerable<FaithFamilyDef> FaithFamilies => _faithFamilies.Values;

    /// <summary>Faiths in ascending id order.</summary>
    public IEnumerable<FaithDef> Faiths => _faiths.Values;

    /// <summary>Tenets in ascending id order.</summary>
    public IEnumerable<TenetDef> Tenets => _tenets.Values;

    public TenetDef GetTenet(ContentId id) =>
        _tenets.TryGetValue(id, out TenetDef? tenet) ? tenet : throw new KeyNotFoundException($"Unknown tenet {id}.");

    private bool LoadFaith(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "faithfamilies":
                Add(_faithFamilies, Parse<FaithFamilyDef>(file), f => f.Id, "faithfamily");
                return true;
            case "faiths":
                Add(_faiths, Parse<FaithDef>(file), f => f.Id, "faith");
                return true;
            case "tenets":
                Add(_tenets, Parse<TenetDef>(file), t => t.Id, "tenet");
                return true;
            default:
                return false;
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

    private void ValidateFaith()
    {
        foreach (TenetDef tenet in _tenets.Values)
        {
            CheckPlain(tenet.Id, tenet.Effects);
            if (tenet.HolyWar is < -90 or > 100 || tenet.Pilgrimage is < 0 or > 200 || tenet.Fervor is < -20 or > 20)
            {
                throw new ContentException(tenet.Id.Value, "a tenet bends holy wars by -90 to 100%, pilgrimages by 0 to 200% and fervour by -20 to 20.");
            }
        }

        foreach (FaithFamilyDef family in _faithFamilies.Values)
        {
            if (family.Myth is { } myth && !_lore.ContainsKey(myth))
            {
                throw new ContentException(family.Id.Value, $"tells an unknown creation myth {myth}.");
            }

            if (family.Breaking is { } breaking && !_lore.ContainsKey(breaking))
            {
                throw new ContentException(family.Id.Value, $"keeps an unknown record of the breaking {breaking}.");
            }
        }

        var started = new HashSet<ContentId>();
        foreach (FaithDef faith in _faiths.Values)
        {
            if (!_faithFamilies.ContainsKey(faith.Family))
            {
                throw new ContentException(faith.Id.Value, $"belongs to unknown faith family {faith.Family}.");
            }

            if (faith.Tenets.Count is < 1 or > 3 || faith.Tenets.Distinct().Count() != faith.Tenets.Count || faith.Tenets.Any(t => !_tenets.ContainsKey(t)))
            {
                throw new ContentException(faith.Id.Value, "a faith holds one to three known tenets, each once.");
            }

            if (faith.HolySites.Count == 0 || faith.HolySites.Any(r => !_regions.ContainsKey(r)))
            {
                throw new ContentException(faith.Id.Value, "a faith has one or more holy sites, each a known region.");
            }

            if (faith.GuestShrines.Count > 0 && (faith.Secret || faith.Pilgrimage == PilgrimageRule.Forbidden
                || faith.GuestShrines.Distinct().Count() != faith.GuestShrines.Count
                || faith.GuestShrines.Any(r => faith.HolySites.Contains(r) || !_regions.TryGetValue(r, out Region? site) || site.IsSea)))
            {
                throw new ContentException(faith.Id.Value, "guest shrines need a public faith open to pilgrimage and distinct land sites.");
            }

            if ((faith.Head == FaithHead.None) != (faith.HeadTitle is null))
            {
                throw new ContentException(faith.Id.Value, "a faith with a head names its title, and only then.");
            }

            if (faith.Virtues.Intersect(faith.Sins).Any())
            {
                throw new ContentException(faith.Id.Value, "a trait is a virtue or a sin, not both.");
            }

            if (faith.HeresyOf is { } parent)
            {
                if (!_faiths.TryGetValue(parent, out FaithDef? from) || from.HeresyOf is not null || from.Family != faith.Family || faith.StartCultures.Count > 0)
                {
                    throw new ContentException(faith.Id.Value, "a heresy breaks from a known faith of its own family, which is no heresy itself, and no culture starts in it.");
                }
            }

            foreach (ContentId culture in faith.StartCultures)
            {
                CheckCulture(faith.Id, culture);
                if (!started.Add(culture))
                {
                    throw new ContentException(faith.Id.Value, $"culture {culture} already starts in another faith.");
                }
            }
        }

        if (_faiths.Count > 0 && _cultures.Keys.FirstOrDefault(c => !started.Contains(c)) is { Value: not null } missing)
        {
            throw new ContentException(missing.Value, "every culture starts in a faith.");
        }
    }
}
