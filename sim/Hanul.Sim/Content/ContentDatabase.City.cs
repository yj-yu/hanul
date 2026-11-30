namespace Hanul.Sim.Content;

/// <summary>The town economy content (고을 살림): commodities, classes, districts, workshops, offices, policies, guilds, taxes and tiers.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, CommodityDef> _commodities = new();
    private readonly SortedDictionary<ContentId, ClassDef> _classes = new();
    private readonly SortedDictionary<ContentId, DistrictDef> _districts = new();
    private readonly SortedDictionary<ContentId, WorkshopDef> _workshops = new();
    private readonly SortedDictionary<ContentId, OfficeDef> _offices = new();
    private readonly SortedDictionary<ContentId, PolicyDef> _policies = new();
    private readonly SortedDictionary<ContentId, GuildDef> _guilds = new();
    private readonly SortedDictionary<ContentId, TaxDef> _taxes = new();
    private readonly SortedDictionary<ContentId, CityTierDef> _tiers = new();
    private readonly SortedDictionary<ContentId, SpecialtyDef> _specialties = new();
    private readonly SortedDictionary<ContentId, ShockDef> _shocks = new();

    /// <summary>Famous makes in ascending id order; towns number their marks in this order.</summary>
    public IEnumerable<SpecialtyDef> Specialties => _specialties.Values;

    public IEnumerable<ShockDef> Shocks => _shocks.Values;

    /// <summary>Commodities in ascending id order; towns number their markets in this order.</summary>
    public IEnumerable<CommodityDef> Commodities => _commodities.Values;

    public IEnumerable<ClassDef> Classes => _classes.Values;

    public IEnumerable<DistrictDef> Districts => _districts.Values;

    public IEnumerable<WorkshopDef> Workshops => _workshops.Values;

    public IEnumerable<OfficeDef> Offices => _offices.Values;

    public IEnumerable<PolicyDef> Policies => _policies.Values;

    public IEnumerable<GuildDef> Guilds => _guilds.Values;

    public IEnumerable<TaxDef> Taxes => _taxes.Values;

    /// <summary>Town tiers from the smallest (by rank).</summary>
    public IEnumerable<CityTierDef> Tiers => _tiers.Values.OrderBy(t => t.Rank);

    private void LoadCity(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "commodities":
                Add(_commodities, Parse<CommodityDef>(file), d => d.Id, "commodity");
                break;
            case "classes":
                Add(_classes, Parse<ClassDef>(file), d => d.Id, "class");
                break;
            case "districts":
                Add(_districts, Parse<DistrictDef>(file), d => d.Id, "district");
                break;
            case "workshops":
                Add(_workshops, Parse<WorkshopDef>(file), d => d.Id, "workshop");
                break;
            case "offices":
                Add(_offices, Parse<OfficeDef>(file), d => d.Id, "office");
                break;
            case "policies":
                Add(_policies, Parse<PolicyDef>(file), d => d.Id, "policy");
                break;
            case "guilds":
                Add(_guilds, Parse<GuildDef>(file), d => d.Id, "guild");
                break;
            case "taxes":
                Add(_taxes, Parse<TaxDef>(file), d => d.Id, "tax");
                break;
            case "tiers":
                Add(_tiers, Parse<CityTierDef>(file), d => d.Id, "tier");
                break;
            case "specialties":
                Add(_specialties, Parse<SpecialtyDef>(file), d => d.Id, "specialty");
                break;
            case "shocks":
                Add(_shocks, Parse<ShockDef>(file), d => d.Id, "shock");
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

    private void ValidateCity()
    {
        foreach (ShockDef s in _shocks.Values)
        {
            bool one = (s.Commodity is null) != (s.Kind is null);
            if (!one || (s.Commodity is { } c && !_commodities.ContainsKey(c)) || s.Days <= 0 || s.Weight <= 0 || s.Stock < -100 || s.Demand < 0)
            {
                throw new ContentException(s.Id.Value, "a shock names one known commodity or one kind, lasts a day or more, weighs 1 or more and loses at most all the stock.");
            }
        }

        foreach (SpecialtyDef s in _specialties.Values)
        {
            if (!_commodities.ContainsKey(s.Commodity) || !_workshops.TryGetValue(s.Workshop, out WorkshopDef? w) || s.Levels <= 0 || s.Output < 0 || s.Premium < 0)
            {
                throw new ContentException(s.Id.Value, "a specialty names a known commodity and workshop, levels from 1 and no negative bonus.");
            }

            if (!w.Outputs.Any(o => o.Commodity == s.Commodity))
            {
                throw new ContentException(s.Id.Value, $"workshop {s.Workshop} does not make {s.Commodity}.");
            }

            foreach (ContentId g in s.Goods)
            {
                if (!_goods.ContainsKey(g))
                {
                    throw new ContentException(s.Id.Value, $"unknown good {g}.");
                }
            }
        }

        foreach (CommodityDef c in _commodities.Values)
        {
            if (c.Price <= 0 || c.Tier < 1 || c.Spoil is < 0 or > 1000)
            {
                throw new ContentException(c.Id.Value, "a commodity has a price of a pun or more, a tier from 1 and spoils 0 to 1000 per mille.");
            }

            if (c.Army < 0 || c.Wares.Any(w => !_wares.ContainsKey(w)))
            {
                throw new ContentException(c.Id.Value, "a commodity's army need is not negative and its wares are known manor wares.");
            }

            if (c.War < -90 || c.Hard < -90 || c.Holy < -90 || c.Seasons.Values.Any(v => v < -90))
            {
                throw new ContentException(c.Id.Value, "a commodity's war and season wants are -90 percent or more.");
            }

            if (c.Good is { } good && !_goods.ContainsKey(good))
            {
                throw new ContentException(c.Id.Value, $"unknown good {good}.");
            }
        }

        foreach (ClassDef k in _classes.Values)
        {
            if (k.Share < 0 || k.RisesTo is { } up && (!_classes.ContainsKey(up) || up == k.Id))
            {
                throw new ContentException(k.Id.Value, "a class has no negative share and rises into another known class.");
            }

            foreach (ClassNeed need in k.Needs)
            {
                if (need.Amount <= 0 || (need.Commodity is null) == (need.Kind is null) || need.Commodity is { } c && !_commodities.ContainsKey(c))
                {
                    throw new ContentException(k.Id.Value, "each need names one known commodity or one kind, and a positive amount.");
                }

                if (need.Kind is { } kind && !_commodities.Values.Any(x => x.Kind == kind))
                {
                    throw new ContentException(k.Id.Value, $"no commodity is of kind {kind}.");
                }
            }
        }

        if (_classes.Count > 0 && _classes.Values.Sum(k => k.Share) != 1000)
        {
            throw new ContentException("classes", "the shares of the classes add up to 1000.");
        }

        foreach (DistrictDef d in _districts.Values)
        {
            if (d.Slots < 0 || d.Cost < 0 || d.Days <= 0 || d.Tier < 0)
            {
                throw new ContentException(d.Id.Value, "a district has no negative slots, cost or tier and takes a day or more.");
            }

            if (d.Labour < 0 || d.Materials.Any(a => a.Amount <= 0 || !_commodities.ContainsKey(a.Commodity)))
            {
                throw new ContentException(d.Id.Value, "a district's materials name known commodities in positive amounts and its labour is not negative.");
            }

            foreach (ClassHousing h in d.Housing)
            {
                CheckClass(d.Id, h.Class);
            }

            CheckModifiers(d.Id, d.Effects);
        }

        foreach (WorkshopDef w in _workshops.Values)
        {
            if (!_districts.ContainsKey(w.District))
            {
                throw new ContentException(w.Id.Value, $"unknown district {w.District}.");
            }

            CheckClass(w.Id, w.Class);
            if (w.Workers < 0 || w.Cost < 0 || w.Days <= 0 || w.MaxLevel < 0 || w.Upkeep < 0)
            {
                throw new ContentException(w.Id.Value, "a workshop has no negative workers, cost, levels or upkeep and takes a day or more.");
            }

            if (w.Workers == 0 && (w.Inputs.Count > 0 || w.Outputs.Count > 0))
            {
                throw new ContentException(w.Id.Value, "a workshop that makes or uses things needs workers.");
            }

            foreach (CommodityAmount a in w.Inputs.Concat(w.Outputs).Concat(w.Materials))
            {
                if (a.Amount <= 0 || !_commodities.ContainsKey(a.Commodity))
                {
                    throw new ContentException(w.Id.Value, $"inputs and outputs name known commodities in positive amounts ({a.Commodity}).");
                }
            }

            foreach (ContentId g in w.Goods)
            {
                if (!_goods.ContainsKey(g))
                {
                    throw new ContentException(w.Id.Value, $"unknown good {g}.");
                }
            }

            CheckModifiers(w.Id, w.Effects);
        }

        foreach (OfficeDef o in _offices.Values)
        {
            if (o.Ability is not ("valour" or "wisdom" or "command" or "governance" or "charm") || o.Salary < 0)
            {
                throw new ContentException(o.Id.Value, "an office names an ability and pays no negative salary.");
            }

            CheckModifiers(o.Id, o.Effects);
        }

        foreach (PolicyDef p in _policies.Values)
        {
            if (string.IsNullOrWhiteSpace(p.Group) || p.Upkeep < 0)
            {
                throw new ContentException(p.Id.Value, "a policy belongs to a group and has no negative upkeep.");
            }

            CheckModifiers(p.Id, p.Effects);
            foreach (ClassApproval a in p.Approval)
            {
                if (a.Class is { } c)
                {
                    CheckClass(p.Id, c);
                }
            }
        }

        foreach (GuildDef g in _guilds.Values)
        {
            CheckClass(g.Id, g.Class);
            if (g.People < 0 || g.Levels < 0 || g.Workshops.Count == 0 || g.Workshops.Any(w => !_workshops.ContainsKey(w)))
            {
                throw new ContentException(g.Id.Value, "a guild names its known workshops and no negative thresholds.");
            }

            if (g.Wants is { } wants && !_policies.ContainsKey(wants))
            {
                throw new ContentException(g.Id.Value, $"wants unknown policy {wants}.");
            }

            CheckModifiers(g.Id, g.Effects);
            CheckModifiers(g.Id, g.Charter);
        }

        foreach (TaxDef t in _taxes.Values)
        {
            if (t.Levels.Count == 0 || t.Default < 0 || t.Default >= t.Levels.Count || t.Levels.Any(l => l.Rate < 0))
            {
                throw new ContentException(t.Id.Value, "a tax has levels with no negative rate and a default among them.");
            }

            if (t.Class is { } c)
            {
                CheckClass(t.Id, c);
            }

            if (t.ApprovalClass is { } a)
            {
                CheckClass(t.Id, a);
            }

            if (t.Base == TaxBase.Sales ? t.Commodity is not { } sold || !_commodities.ContainsKey(sold) : t.Commodity is not null)
            {
                throw new ContentException(t.Id.Value, "a sales tax names a known commodity and no other tax does.");
            }

            if (t.Base == TaxBase.Output && t.Class is null)
            {
                throw new ContentException(t.Id.Value, "an output tax names the class whose work it is laid on.");
            }
        }

        var ranks = new HashSet<int>();
        int last = -1;
        foreach (CityTierDef tier in _tiers.Values.OrderBy(t => t.Rank))
        {
            if (!ranks.Add(tier.Rank) || tier.Population <= last && tier.Rank > 0 || tier.Districts < 1)
            {
                throw new ContentException(tier.Id.Value, "tiers have distinct ranks, rising populations and room for a district.");
            }

            last = tier.Population;
        }

        if (_classes.Count > 0 && (_tiers.Count == 0 || _commodities.Count == 0 || !_districts.Values.Any(d => d.Start)))
        {
            throw new ContentException("tiers", "a town economy needs tiers, commodities and a starting district.");
        }

        void CheckClass(ContentId owner, ContentId c)
        {
            if (!_classes.ContainsKey(c))
            {
                throw new ContentException(owner.Value, $"unknown class {c}.");
            }
        }

        void CheckModifiers(ContentId owner, IReadOnlyList<CityModifier> mods)
        {
            foreach (CityModifier m in mods)
            {
                if (m.Class is { } c)
                {
                    CheckClass(owner, c);
                }
            }
        }
    }
}
