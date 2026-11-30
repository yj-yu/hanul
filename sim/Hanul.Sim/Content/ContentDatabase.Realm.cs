namespace Hanul.Sim.Content;

/// <summary>The realm-management content: buildings, doctrines, edicts and affairs, with their cross-checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, BuildingDef> _buildings = new();
    private readonly SortedDictionary<ContentId, DoctrineDef> _doctrines = new();
    private readonly SortedDictionary<ContentId, EdictDef> _edicts = new();
    private readonly SortedDictionary<ContentId, AffairDef> _affairs = new();
    private readonly SortedDictionary<ContentId, FocusDef> _focuses = new();

    /// <summary>Buildings in ascending id order; the campaign numbers them in this order.</summary>
    public IEnumerable<BuildingDef> Buildings => _buildings.Values;

    public BuildingDef GetBuilding(ContentId id) =>
        _buildings.TryGetValue(id, out BuildingDef? building) ? building : throw new KeyNotFoundException($"Unknown building {id}.");

    /// <summary>Doctrines in ascending id order.</summary>
    public IEnumerable<DoctrineDef> Doctrines => _doctrines.Values;

    public DoctrineDef GetDoctrine(ContentId id) =>
        _doctrines.TryGetValue(id, out DoctrineDef? doctrine) ? doctrine : throw new KeyNotFoundException($"Unknown doctrine {id}.");

    /// <summary>Edicts in ascending id order.</summary>
    public IEnumerable<EdictDef> Edicts => _edicts.Values;

    public EdictDef GetEdict(ContentId id) =>
        _edicts.TryGetValue(id, out EdictDef? edict) ? edict : throw new KeyNotFoundException($"Unknown edict {id}.");

    /// <summary>Affairs (나랏일) in ascending id order.</summary>
    public IEnumerable<AffairDef> Affairs => _affairs.Values;

    public AffairDef GetAffair(ContentId id) =>
        _affairs.TryGetValue(id, out AffairDef? affair) ? affair : throw new KeyNotFoundException($"Unknown affair {id}.");

    /// <summary>Region focuses in ascending id order.</summary>
    public IEnumerable<FocusDef> Focuses => _focuses.Values;

    private void LoadRealm(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "buildings":
                Add(_buildings, Parse<BuildingDef>(file), b => b.Id, "building");
                break;
            case "doctrines":
                Add(_doctrines, Parse<DoctrineDef>(file), d => d.Id, "doctrine");
                break;
            case "edicts":
                Add(_edicts, Parse<EdictDef>(file), e => e.Id, "edict");
                break;
            case "affairs":
                Add(_affairs, Parse<AffairDef>(file), a => a.Id, "affair");
                break;
            case "focuses":
                Add(_focuses, Parse<FocusDef>(file), f => f.Id, "focus");
                break;
            default:
                if (!LoadState(file, folder, ns, fileName) && !LoadFaith(file, folder, ns, fileName) && !LoadCultureWays(file, folder, ns, fileName))
                {
                    LoadLife(file, folder, ns, fileName);
                }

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

    private void ValidateRealm()
    {
        foreach (BuildingDef b in _buildings.Values)
        {
            if (b.Cost < 0 || b.Days <= 0 || b.Upkeep < 0 || b.Development < 0)
            {
                throw new ContentException(b.Id.Value, "needs a day or more of work and no negative cost, upkeep or development.");
            }

            CheckCulture(b.Id, b.Culture);
            CheckDoctrine(b.Id, b.Doctrine);
            if (b.Upgrades is { } from && (!_buildings.ContainsKey(from) || from == b.Id))
            {
                throw new ContentException(b.Id.Value, $"upgrades unknown building {from}.");
            }

            if (b.Good is { } good && !_goods.ContainsKey(good))
            {
                throw new ContentException(b.Id.Value, $"needs unknown good {good}.");
            }

            if (b.Wonder && !b.Seat)
            {
                throw new ContentException(b.Id.Value, "a great work stands in the seat.");
            }

            CheckModifiers(b.Id, b.Effects, realmScope: false);
        }

        foreach (DoctrineDef d in _doctrines.Values)
        {
            if (d.Cost <= 0 || d.Tier <= 0)
            {
                throw new ContentException(d.Id.Value, "needs a positive cost and tier.");
            }

            CheckCulture(d.Id, d.Culture);
            foreach (ContentId need in d.Requires)
            {
                if (!_doctrines.TryGetValue(need, out DoctrineDef? before))
                {
                    throw new ContentException(d.Id.Value, $"requires unknown doctrine {need}.");
                }

                if (before.Tier >= d.Tier)
                {
                    throw new ContentException(d.Id.Value, $"requires {need}, which is not on an earlier row.");
                }

                if (before.Culture is { } c && c != d.Culture)
                {
                    throw new ContentException(d.Id.Value, $"requires {need}, a doctrine of another culture.");
                }
            }

            if (d.Apex && d.Culture is null)
            {
                throw new ContentException(d.Id.Value, "a crowning doctrine belongs to a culture.");
            }

            CheckModifiers(d.Id, d.Effects, realmScope: true);
        }

        foreach (EdictDef e in _edicts.Values)
        {
            if (e.Upkeep < 0 || e.Cooldown < 0)
            {
                throw new ContentException(e.Id.Value, "upkeep and cooldown cannot be negative.");
            }

            CheckCulture(e.Id, e.Culture);
            CheckDoctrine(e.Id, e.Doctrine);
            CheckModifiers(e.Id, e.Effects, realmScope: true);
        }

        foreach (FocusDef focus in _focuses.Values)
        {
            CheckDoctrine(focus.Id, focus.Doctrine);
            CheckModifiers(focus.Id, focus.Effects, realmScope: false);
        }

        foreach (AffairDef a in _affairs.Values)
        {
            if (a.Options.Count is < 2 or > 4)
            {
                throw new ContentException(a.Id.Value, "offers two to four answers.");
            }

            if (a.Trigger.Chance is <= 0 or > 1000 || a.Trigger.Cooldown < 0)
            {
                throw new ContentException(a.Id.Value, "chance is in thousandths (1..1000) and the cooldown is not negative.");
            }

            CheckCulture(a.Id, a.Trigger.Culture);
            if (a.Trigger.Building is { } tb && !_buildings.ContainsKey(tb))
            {
                throw new ContentException(a.Id.Value, $"waits on unknown building {tb}.");
            }

            if (a.Trigger.Good is { } tg && !_goods.ContainsKey(tg))
            {
                throw new ContentException(a.Id.Value, $"waits on unknown good {tg}.");
            }

            foreach (AffairOption option in a.Options)
            {
                for (AffairEffect? effect = option.Effect; effect is not null; effect = effect.Otherwise)
                {
                    if (effect.Building is { } eb && !_buildings.ContainsKey(eb))
                    {
                        throw new ContentException(a.Id.Value, $"raises unknown building {eb}.");
                    }

                    if (effect.Chance is < 1 or > 100 || (effect.Chance < 100) != (effect.Otherwise is not null))
                    {
                        throw new ContentException(a.Id.Value, "an answer that may fail has a chance below 100 and says what happens otherwise.");
                    }

                    if (effect.Modifiers.Count > 0 && effect.Days <= 0)
                    {
                        throw new ContentException(a.Id.Value, "a passing condition lasts a day or more.");
                    }

                    CheckModifiers(a.Id, effect.Modifiers, realmScope: true);
                }
            }
        }

        ValidateState();
        ValidateFaith();
        ValidateCultureWays();
    }

    private void CheckCulture(ContentId owner, ContentId? culture)
    {
        if (culture is { } c && !_cultures.ContainsKey(c))
        {
            throw new ContentException(owner.Value, $"references unknown culture {c}.");
        }
    }

    private void CheckDoctrine(ContentId owner, ContentId? doctrine)
    {
        if (doctrine is { } d && !_doctrines.ContainsKey(d))
        {
            throw new ContentException(owner.Value, $"needs unknown doctrine {d}.");
        }
    }

    private static void CheckModifiers(ContentId owner, IReadOnlyList<RealmModifier> modifiers, bool realmScope)
    {
        foreach (RealmModifier m in modifiers)
        {
            if (m.Value == 0)
            {
                throw new ContentException(owner.Value, $"a {m.Stat} modifier of zero does nothing.");
            }

            if (realmScope && m.Stat == RealmStat.Slots)
            {
                throw new ContentException(owner.Value, "building slots come from buildings and development, not from the whole realm.");
            }
        }
    }
}
