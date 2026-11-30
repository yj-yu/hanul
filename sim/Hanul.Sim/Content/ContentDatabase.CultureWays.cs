namespace Hanul.Sim.Content;

/// <summary>The ways of the cultures (문화): the ages a court grows through and the traditions a culture keeps.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, AgeDef> _ages = new();
    private readonly SortedDictionary<ContentId, TraditionDef> _traditions = new();

    /// <summary>Ages in ascending id order.</summary>
    public IEnumerable<AgeDef> Ages => _ages.Values;

    /// <summary>Traditions in ascending id order.</summary>
    public IEnumerable<TraditionDef> Traditions => _traditions.Values;

    private bool LoadCultureWays(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "ages":
                AgeDef age = Parse<AgeDef>(file);
                CheckId(file, age.Id, ns, "age", fileName);
                if (!_ages.TryAdd(age.Id, age))
                {
                    throw new ContentException(file.RelativePath, $"duplicate age id {age.Id}.");
                }

                return true;
            case "traditions":
                TraditionDef tradition = Parse<TraditionDef>(file);
                CheckId(file, tradition.Id, ns, "tradition", fileName);
                if (!_traditions.TryAdd(tradition.Id, tradition))
                {
                    throw new ContentException(file.RelativePath, $"duplicate tradition id {tradition.Id}.");
                }

                return true;
            default:
                return false;
        }
    }

    private void ValidateCultureWays()
    {
        AgeDef[] ages = _ages.Values.OrderBy(a => a.Order).ThenBy(a => a.Id).ToArray();
        for (int i = 0; i < ages.Length; i++)
        {
            if (ages[i].Slots < 1 || (i == 0 ? ages[i].Doctrines != 0 : ages[i].Doctrines <= ages[i - 1].Doctrines || ages[i].Slots < ages[i - 1].Slots))
            {
                throw new ContentException(ages[i].Id.Value, "the first age needs no doctrines; each later age needs more and opens at least as many slots.");
            }
        }

        var starts = new SortedDictionary<ContentId, int>();
        foreach (TraditionDef tradition in _traditions.Values)
        {
            CheckModifiers(tradition.Id, tradition.Effects, realmScope: false);
            if (tradition.Effects.Count == 0 || tradition.Cost < 0 || tradition.NeedsAge < 0 || (ages.Length > 0 && tradition.NeedsAge >= ages.Length))
            {
                throw new ContentException(tradition.Id.Value, "a tradition has effects, a cost of zero or more, and needs an age that exists.");
            }

            if ((tradition.NeedsTerrain is null) != (tradition.NeedsCount == 0))
            {
                throw new ContentException(tradition.Id.Value, "a tradition that needs ground names how many regions of it, and only then.");
            }

            foreach (ContentId culture in tradition.StartCultures)
            {
                CheckCulture(tradition.Id, culture);
                starts[culture] = starts.GetValueOrDefault(culture) + 1;
            }
        }

        int first = ages.Length > 0 ? ages[0].Slots : 0;
        foreach ((ContentId culture, int count) in starts)
        {
            if (count > first)
            {
                throw new ContentException(culture.Value, $"starts with {count} traditions, more than the first age's {first} slots.");
            }
        }
    }
}
