namespace Hanul.Sim.Content;

/// <summary>The manor content: wares and estate buildings, with their cross-checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, WareDef> _wares = new();
    private readonly SortedDictionary<ContentId, EstateDef> _estates = new();

    /// <summary>Wares in ascending id order; manors number their stores in this order.</summary>
    public IEnumerable<WareDef> Wares => _wares.Values;

    /// <summary>Estate buildings in ascending id order; manors number them in this order.</summary>
    public IEnumerable<EstateDef> Estates => _estates.Values;

    public WareDef GetWare(ContentId id) =>
        _wares.TryGetValue(id, out WareDef? ware) ? ware : throw new KeyNotFoundException($"Unknown ware {id}.");

    public EstateDef GetEstate(ContentId id) =>
        _estates.TryGetValue(id, out EstateDef? estate) ? estate : throw new KeyNotFoundException($"Unknown estate building {id}.");

    private bool LoadManor(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "wares":
            {
                WareDef ware = Parse<WareDef>(file);
                CheckId(file, ware.Id, ns, "ware", fileName);
                if (!_wares.TryAdd(ware.Id, ware))
                {
                    throw new ContentException(file.RelativePath, $"duplicate ware id {ware.Id}.");
                }

                return true;
            }

            case "estates":
            {
                EstateDef estate = Parse<EstateDef>(file);
                CheckId(file, estate.Id, ns, "estate", fileName);
                if (!_estates.TryAdd(estate.Id, estate))
                {
                    throw new ContentException(file.RelativePath, $"duplicate estate id {estate.Id}.");
                }

                return true;
            }

            default:
                return false;
        }
    }

    private void ValidateManor()
    {
        foreach (WareDef ware in _wares.Values)
        {
            if (ware.Value <= 0)
            {
                throw new ContentException(ware.Id.Value, "a ware is worth at least one silver.");
            }

            if (ware.Arms is not null && (ware.Kind != WareKind.Arms || ware.Arms is not ("spear" or "archer" or "infantry")))
            {
                throw new ContentException(ware.Id.Value, "only arms name a role, and the role is spear, archer or infantry.");
            }
        }

        int halls = 0;
        foreach (EstateDef e in _estates.Values)
        {
            if (e.Size.Count != 2 || e.Width < 1 || e.Height < 1 || e.Width > 6 || e.Height > 6)
            {
                throw new ContentException(e.Id.Value, "size is [width, height], each 1 to 6 tiles.");
            }

            if (e.Days <= 0 || e.Silver < 0 || e.Workers < 0 || e.Housing < 0 || e.Garrison < 0)
            {
                throw new ContentException(e.Id.Value, "needs a day or more of work and no negative silver, workers, housing or garrison.");
            }

            foreach (WareAmount cost in e.Wares)
            {
                CheckWare(e.Id, cost);
            }

            if (e.Recipe is EstateRecipe recipe)
            {
                if (recipe.Days <= 0 || e.Workers <= 0)
                {
                    throw new ContentException(e.Id.Value, "a recipe takes a day or more and needs workers.");
                }

                foreach (WareAmount a in recipe.Inputs)
                {
                    CheckWare(e.Id, a);
                }

                foreach (WareAmount a in recipe.Outputs)
                {
                    CheckWare(e.Id, a);
                }
            }

            if (e.Defense != EstateDefense.None && (e.Width != 1 || e.Height != 1 || e.Strength <= 0))
            {
                throw new ContentException(e.Id.Value, "walls, gates and towers are single tiles with a strength.");
            }

            if (e.Mood > 0 && (e.Recipe is null || e.Serves <= 0))
            {
                throw new ContentException(e.Id.Value, "a building that lifts the mood when supplied needs a recipe and the number it serves.");
            }

            if (e.Category == EstateCategory.Hall)
            {
                halls++;
                if (!e.Unique)
                {
                    throw new ContentException(e.Id.Value, "the hall is unique.");
                }
            }
        }

        if (_estates.Count > 0 && halls != 1)
        {
            throw new ContentException("estates", "exactly one estate building is the hall.");
        }

        void CheckWare(ContentId owner, WareAmount amount)
        {
            if (!_wares.ContainsKey(amount.Ware) || amount.Amount <= 0)
            {
                throw new ContentException(owner.Value, $"names unknown ware {amount.Ware} or a non-positive amount.");
            }
        }
    }
}
