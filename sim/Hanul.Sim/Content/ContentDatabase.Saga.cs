namespace Hanul.Sim.Content;

/// <summary>The story content: the codex's lore, the beats of the saga and the prologues.</summary>
public sealed partial class ContentDatabase
{
    private static readonly string[] SagaPostNames = { "drifter", "courtier", "general", "governor", "ruler", "captain", "chief", "companion" };

    private readonly SortedDictionary<ContentId, LoreDef> _lore = new();
    private readonly SortedDictionary<ContentId, SagaBeatDef> _saga = new();
    private readonly SortedDictionary<ContentId, PrologueDef> _prologues = new();
    private readonly SortedDictionary<ContentId, SagaChainDef> _chains = new();
    private readonly SortedDictionary<ContentId, SagaEraDef> _eras = new();

    /// <summary>The stories of the saga a game may switch on or off, in id order.</summary>
    public IEnumerable<SagaChainDef> SagaChains => _chains.Values;

    /// <summary>The ages a new game may begin in, in setting order.</summary>
    public IEnumerable<SagaEraDef> SagaEras => _eras.Values.OrderBy(e => e.Order).ThenBy(e => e.Id);

    public bool TryGetSagaChain(ContentId id, out SagaChainDef? def) => _chains.TryGetValue(id, out def);

    public bool TryGetSagaEra(ContentId id, out SagaEraDef? def) => _eras.TryGetValue(id, out def);

    /// <summary>Entries of the codex in id order.</summary>
    public IEnumerable<LoreDef> Lore => _lore.Values;

    /// <summary>Beats of the saga in id order.</summary>
    public IEnumerable<SagaBeatDef> Saga => _saga.Values;

    /// <summary>Prologues in id order.</summary>
    public IEnumerable<PrologueDef> Prologues => _prologues.Values;

    public bool TryGetLore(ContentId id, out LoreDef? def) => _lore.TryGetValue(id, out def);

    public bool TryGetSagaBeat(ContentId id, out SagaBeatDef? def) => _saga.TryGetValue(id, out def);

    /// <summary>
    /// The panels that open a new game: every world prologue, then those of the culture played, then (for a hero game)
    /// the hero prologues of that culture or of none, each group in order and then id order.
    /// </summary>
    public IReadOnlyList<ProloguePanel> PrologueFor(ContentId culture, bool hero)
    {
        var panels = new List<ProloguePanel>();
        Append(PrologueScope.World);
        Append(PrologueScope.Culture);
        if (hero)
        {
            Append(PrologueScope.Hero);
        }

        return panels;

        void Append(PrologueScope scope)
        {
            bool specific = false;
            if (scope == PrologueScope.Hero)
            {
                foreach (PrologueDef def in _prologues.Values)
                {
                    specific |= def.Scope == scope && def.Cultures.Contains(culture);
                }
            }

            foreach (PrologueDef def in _prologues.Values.Where(p => p.Scope == scope).OrderBy(p => p.Order))
            {
                bool fits = scope switch
                {
                    PrologueScope.World => true,
                    PrologueScope.Culture => def.Cultures.Contains(culture),
                    _ => specific ? def.Cultures.Contains(culture) : def.Cultures.Count == 0,
                };
                if (fits)
                {
                    panels.AddRange(def.Panels);
                }
            }
        }
    }

    private void LoadSaga(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "lore":
                Add(_lore, Parse<LoreDef>(file), d => d.Id, "lore");
                break;
            case "saga":
                Add(_saga, Parse<SagaBeatDef>(file), d => d.Id, "saga");
                break;
            case "prologues":
                Add(_prologues, Parse<PrologueDef>(file), d => d.Id, "prologue");
                break;
            case "chains":
                Add(_chains, Parse<SagaChainDef>(file), d => d.Id, "chain");
                break;
            case "eras":
                Add(_eras, Parse<SagaEraDef>(file), d => d.Id, "era");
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

    private void ValidateSaga()
    {
        foreach (LoreDef lore in _lore.Values)
        {
            CheckCultures(lore.Id, lore.Cultures);
            CheckRegions(lore.Id, lore.Regions);
            if (lore.People is { } people && !_peoples.ContainsKey(people))
            {
                throw new ContentException(lore.Id.Value, $"names unknown people {people}.");
            }

            foreach (ContentId family in lore.FaithFamilies)
            {
                if (!_faithFamilies.ContainsKey(family))
                {
                    throw new ContentException(lore.Id.Value, $"is told by unknown faith family {family}.");
                }
            }

            if (lore.AccountOf is { } of && (of == lore.Id || !_lore.TryGetValue(of, out LoreDef? told) || told.AccountOf is not null))
            {
                throw new ContentException(lore.Id.Value, $"is an account of {of}, which must be another entry that is not itself an account.");
            }
        }

        foreach (SagaBeatDef beat in _saga.Values)
        {
            if (beat.Act is < 1 or > 5)
            {
                throw new ContentException(beat.Id.Value, "act must be 1 to 5.");
            }

            CheckCultures(beat.Id, beat.Cultures);
            CheckRegions(beat.Id, beat.When.Holds);
            CheckRegions(beat.Id, beat.When.Reach);
            foreach (ContentId lore in beat.Lore)
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(beat.Id.Value, $"reveals unknown lore {lore}.");
                }
            }

            foreach (ContentId before in beat.When.After)
            {
                if (before == beat.Id || !_saga.TryGetValue(before, out SagaBeatDef? prior))
                {
                    throw new ContentException(beat.Id.Value, $"waits for unknown beat {before}.");
                }

                if (prior.Scope != SagaScope.World && prior.Scope != beat.Scope)
                {
                    throw new ContentException(beat.Id.Value, $"waits for {before}, a {prior.Scope} beat, which a {beat.Scope} beat cannot see.");
                }
            }

            foreach (string post in beat.When.Posts)
            {
                if (!SagaPostNames.Contains(post))
                {
                    throw new ContentException(beat.Id.Value, $"names unknown post '{post}'.");
                }
            }

            if (beat.When.People is { } people && !_peoples.ContainsKey(people))
            {
                throw new ContentException(beat.Id.Value, $"names unknown people {people}.");
            }

            if (beat.Quest is { } quest && (!_quests.TryGetValue(quest, out QuestDef? story) || story.Kind == QuestKind.Introduce))
            {
                throw new ContentException(beat.Id.Value, $"posts unknown quest {quest}, or one that seeks a person (a story quest leads to a place).");
            }

            if (beat.QuestRegion is { } region && !_regions.ContainsKey(region))
            {
                throw new ContentException(beat.Id.Value, $"leads its quest to unknown region {region}.");
            }

            if (beat.Fame != 0 && beat.Scope != SagaScope.Hero)
            {
                throw new ContentException(beat.Id.Value, "only a hero beat can give renown.");
            }

            if (beat.Chain is { } chain && !_chains.ContainsKey(chain))
            {
                throw new ContentException(beat.Id.Value, $"belongs to unknown story {chain}.");
            }

            if (beat.Options.Count > 0 && (beat.Scope == SagaScope.World || beat.Ai < 0 || beat.Ai >= beat.Options.Count || beat.Wait < 1))
            {
                throw new ContentException(beat.Id.Value, "a choice belongs to a court or hero beat, with a default option among its options and a wait of a day or more.");
            }

            foreach (SagaOption option in beat.Options)
            {
                foreach (ContentId lore in option.Lore)
                {
                    if (!_lore.ContainsKey(lore))
                    {
                        throw new ContentException(beat.Id.Value, $"an option reveals unknown lore {lore}.");
                    }
                }
            }

            foreach (SagaChoiceRef chose in beat.When.Chose)
            {
                if (!_saga.TryGetValue(chose.Beat, out SagaBeatDef? prior) || prior.Options.Count <= chose.Option || chose.Option < 0 || prior.Scope != beat.Scope)
                {
                    throw new ContentException(beat.Id.Value, $"follows option {chose.Option} of {chose.Beat}, which is no choice of the same scope.");
                }
            }
        }

        foreach (SagaEraDef era in _eras.Values)
        {
            foreach (ContentId lore in era.Lore)
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(era.Id.Value, $"knows unknown lore {lore}.");
                }
            }

            foreach (ContentId chain in era.Quiet)
            {
                if (!_chains.ContainsKey(chain))
                {
                    throw new ContentException(era.Id.Value, $"quiets unknown story {chain}.");
                }
            }
        }

        foreach (PrologueDef prologue in _prologues.Values)
        {
            CheckCultures(prologue.Id, prologue.Cultures);
            if (prologue.Panels.Count == 0)
            {
                throw new ContentException(prologue.Id.Value, "has no panels.");
            }

            if (prologue.Scope == PrologueScope.Culture && prologue.Cultures.Count == 0)
            {
                throw new ContentException(prologue.Id.Value, "a culture prologue must name its cultures.");
            }
        }

        void CheckCultures(ContentId owner, IReadOnlyList<ContentId> cultures)
        {
            foreach (ContentId culture in cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(owner.Value, $"names unknown culture {culture}.");
                }
            }
        }

        void CheckRegions(ContentId owner, IReadOnlyList<ContentId> regions)
        {
            foreach (ContentId region in regions)
            {
                if (!_regions.ContainsKey(region))
                {
                    throw new ContentException(owner.Value, $"names unknown region {region}.");
                }
            }
        }
    }
}
