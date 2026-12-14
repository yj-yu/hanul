using Hanul.Sim.Campaign;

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
    private readonly SortedDictionary<ContentId, BookDef> _books = new();
    private readonly SortedDictionary<ContentId, BookSetDef> _bookSets = new();

    /// <summary>The world's books, in id order.</summary>
    public IEnumerable<BookDef> Books => _books.Values;

    /// <summary>Sets of books that answer a riddle together, in id order.</summary>
    public IEnumerable<BookSetDef> BookSets => _bookSets.Values;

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
            case "books":
                Add(_books, Parse<BookDef>(file), d => d.Id, "book");
                break;
            case "booksets":
                Add(_bookSets, Parse<BookSetDef>(file), d => d.Id, "bookset");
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

    private bool HasElapsedSagaChoiceRequirement(SagaBeatDef beat, SagaBeatDef source)
    {
        bool WaitsForChoice(SagaBeatDef gate) => gate.Scope == beat.Scope
            && gate.When.AfterDays.Any(delay => delay.Beat == source.Id && delay.Days >= source.Wait);

        return WaitsForChoice(beat) || (beat.When.AfterAny.Count > 0
            && beat.When.AfterAny.All(id => _saga.TryGetValue(id, out SagaBeatDef? gate) && WaitsForChoice(gate)));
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

        ValidateBooks();
        var usedStoryActivities = new HashSet<ContentId>();
        foreach (SagaBeatDef beat in _saga.Values)
        {
            if (beat.Act is < 1 or > 5)
            {
                throw new ContentException(beat.Id.Value, "act must be 1 to 5.");
            }

            if (beat.RememberedChoice is { } memory
                && (beat.Scope == SagaScope.World || memory.Beat == beat.Id
                    || !_saga.TryGetValue(memory.Beat, out SagaBeatDef? sourceChoice) || sourceChoice.Scope != beat.Scope
                    || !HasElapsedSagaChoiceRequirement(beat, sourceChoice)
                    || memory.Passages.Count == 0 || memory.Passages.Select(passage => passage.Option).Distinct().Count() != memory.Passages.Count
                    || memory.Passages.Any(passage => passage.Option < 0 || passage.Option >= sourceChoice.Options.Count
                        || string.IsNullOrWhiteSpace(passage.Text.Ko) || string.IsNullOrWhiteSpace(passage.Text.En))))
            {
                throw new ContentException(beat.Id.Value, "remembered narration needs distinct passages for an earlier choice of the same scope whose deadline has passed.");
            }

            CheckCultures(beat.Id, beat.Cultures);
            CheckRegions(beat.Id, beat.When.Holds);
            CheckRegions(beat.Id, beat.When.Reach);
            CheckRegions(beat.Id, beat.When.MapRegions);
            foreach (ContentId lore in beat.Lore)
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(beat.Id.Value, $"reveals unknown lore {lore}.");
                }
            }

            if (((beat.When.Victory || beat.When.VictoryKind.HasValue) && beat.When.BeforeVictory)
                || ((beat.LocalSponsor || beat.When.AtRest) && beat.Scope != SagaScope.Hero)
                || beat.LocalOrder is < -30 or > 30 || beat.LocalFood is < -100 or > 100)
            {
                throw new ContentException(beat.Id.Value, "a beat may require either side of victory, give a local sponsor only to a hero, change order by at most 30 and change local food by at most 100.");
            }

            if (beat.When.UnsettledSuccession && !beat.Options.Any(option => option.CourtSuccession.HasValue))
            {
                throw new ContentException(beat.Id.Value, "an unsettled succession needs a choice that establishes a law.");
            }

            if (beat.When.VictoryKind is { } victoryKind && victoryKind is not (Campaign.VictoryKind.Conquest
                or Campaign.VictoryKind.Prosperity or Campaign.VictoryKind.Heavenspire))
            {
                throw new ContentException(beat.Id.Value, "a named victory needs conquest, prosperity or Heavenspire.");
            }

            if (beat.When.Hardship is { } hardship && !_hardships.ContainsKey(hardship))
            {
                throw new ContentException(beat.Id.Value, $"waits for unknown hardship {hardship}.");
            }

            bool courtHolding = beat.Scope == SagaScope.Court && beat.When.Holds.Count > 0;
            if (beat.When.AtWarWithSeat is { } enemy && (beat.Scope != SagaScope.Court
                || !_regions.TryGetValue(enemy, out Region? opposingSeat) || !opposingSeat.Capital
                || beat.Cultures.Contains(opposingSeat.Culture)))
            {
                throw new ContentException(beat.Id.Value, "a court's named opponent must hold a foreign native capital.");
            }

            if (beat.Options.Any(option => option.PeaceTribute.HasValue)
                && (!courtHolding || beat.When.AtWarWithSeat is null || beat.Options[beat.Ai].PeaceTribute.HasValue
                    || beat.Options.Any(option => option.PeaceTribute is { } tribute
                        && (tribute is < 1 or > 500 || option.RegionalJudgment is not null || option.Silver != 0))))
            {
                throw new ContentException(beat.Id.Value, "a peace tribute needs a holding court, a named opponent at war and an unrestricted default.");
            }

            if ((beat.When.UnderRegency && beat.Scope != SagaScope.Court)
                || (beat.When.RulerAfterRegency is { } since
                    && (beat.Scope != SagaScope.Court || beat.When.UnderRegency || since is < 0 or > 365)))
            {
                throw new ContentException(beat.Id.Value, "a regency scene needs a court and may wait for either the regency or its completed handover.");
            }

            if (beat.When.RulerFaith is { } rulerFaith
                && (beat.Scope != SagaScope.Court || !_faiths.TryGetValue(rulerFaith, out FaithDef? requiredFaith) || requiredFaith.Secret))
            {
                throw new ContentException(beat.Id.Value, "a ruler faith condition needs a court and a public faith.");
            }

            if (beat.Options.Any(option => option.CourtSuccession.HasValue || option.CourtRegency.HasValue)
                && (!courtHolding || !beat.KeepInAnnals || beat.Cultures.Count != 1
                    || !beat.When.Holds.Any(id => _regions[id].Capital && _regions[id].Culture == beat.Cultures[0])
                    || beat.Options.Any(option => (option.CourtSuccession is { } law && !Enum.IsDefined(law))
                        || (option.CourtRegency is { } rule && !Enum.IsDefined(rule)))))
            {
                throw new ContentException(beat.Id.Value, "a succession or regency law needs a recorded choice by a court holding its culture's capital.");
            }
            bool wonderDelegate = beat.Scope == SagaScope.Hero && beat.When.SponsoredWonder is not null && beat.When.BeforeVictory;
            if (beat.StartsHardship is { } starts && (!_hardships.ContainsKey(starts) || (!courtHolding && !wonderDelegate)))
            {
                throw new ContentException(beat.Id.Value, $"cannot start {starts} without a known hardship and a court holding or sponsored work.");
            }

            if (beat.Options.Any(option => option.RegionalJudgment is not null))
            {
                bool localDelegate = beat.Scope == SagaScope.Hero && beat.LocalSponsor
                    && (beat.When.Reach.Count > 0 || beat.When.FreedCaptiveReunion || beat.When.ShortageAtRoadKitchen.Count > 0
                        || (beat.When.AtRest && beat.When.VisitMemorial.Count > 0))
                    && beat.When.SponsoredConstruction is null && beat.When.SponsoredWonder is null && beat.When.SponsoredWorkVictory is null;
                if ((!courtHolding && !localDelegate && !wonderDelegate) || (uint)beat.Ai >= (uint)beat.Options.Count
                    || beat.Options[beat.Ai].RegionalJudgment is not null)
                {
                    throw new ContentException(beat.Id.Value, "regional judgments require a court holding, local delegate or sponsored work, and a fallback without a judgment.");
                }
            }

            foreach (ContentId lore in beat.When.KnowsAny.Concat(beat.When.KnowsAll).Concat(beat.When.KnowsNone))
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(beat.Id.Value, $"waits for unknown lore {lore}.");
                }
            }

            if (beat.When.LocalFestival is { } festival && (beat.Scope != SagaScope.Hero
                || !_festivals.TryGetValue(festival, out FestivalDef? occasion) || occasion.Observance is null))
            {
                throw new ContentException(beat.Id.Value, "waits for a local observance a hero can attend.");
            }

            if (beat.When.MissedLocalFestival is { } missed && (beat.Scope != SagaScope.Hero || !beat.When.AtRest
                || beat.When.LocalFestival is not null || !_festivals.TryGetValue(missed, out FestivalDef? occasionMissed)
                || occasionMissed.Cost <= 0 || occasionMissed.Observance is null))
            {
                throw new ContentException(beat.Id.Value, "a missed observance needs a hero at rest and a funded local festival.");
            }

            if (beat.When.Season is { } season && !_calendars.Values.Any(calendar => calendar.IndexOf(season) >= 0))
            {
                throw new ContentException(beat.Id.Value, $"waits for an unknown season '{season}'.");
            }

            if (beat.PromisedVisit && (beat.When.Season is not null || beat.When.AfterAny.Count > 0 || beat.When.ChoseAny.Count > 0))
            {
                SagaCondition when = beat.When;
                bool fromInvitation = when.AfterAny.Count > 0 && when.After.Count == 0 && when.AfterDays.Count == 0
                    && when.Chose.Count == 0 && when.ChoseAny.Count == 0
                    && when.AfterAny.All(prior => _saga.TryGetValue(prior, out SagaBeatDef? invitation) && invitation.Scope == SagaScope.Hero);
                bool fromAnsweredInvitation = when.ChoseAny.Count > 0 && when.AfterAny.Count == 0 && when.After.Count == 0
                    && when.AfterDays.Count == 0 && when.Chose.Count == 0 && when.BeforeChoice is null
                    && when.ChoseAny.All(choice => _saga.TryGetValue(choice.Beat, out SagaBeatDef? answered)
                        && answered.Scope == SagaScope.Hero && (uint)choice.Option < (uint)answered.Options.Count);
                bool fromChoice = when.Season is not null && when.AfterAny.Count == 0 && when.ChoseAny.Count == 0 && when.Chose.Count == 1
                    && when.AfterDays.Count == 1 && !when.AfterDays[0].SameRegion && when.AfterDays[0].Beat == when.Chose[0].Beat
                    && _saga.TryGetValue(when.Chose[0].Beat, out SagaBeatDef? seasonalChoice) && seasonalChoice.Scope == SagaScope.Hero;
                if (beat.Scope != SagaScope.Hero || !when.AtRest || when.Reach.Count != 1
                    || when.LocalFestival is not null || when.MissedLocalFestival is not null || when.ArriveFrom is not null
                    || (!fromInvitation && !fromAnsweredInvitation && !fromChoice))
                {
                    throw new ContentException(beat.Id.Value, "a promised visit needs one destination and a prior hero invitation or a seasonal wait after a choice.");
                }
            }

            if (beat.PromisedVisit && beat.When.LocalFestival is { } visitFestival
                && (!beat.When.AtRest || beat.When.Reach.Count != 1 || beat.When.After.Count != 1
                    || _festivals[visitFestival].Observance?.Region != beat.When.Reach[0]
                    || !_saga.TryGetValue(beat.When.After[0], out SagaBeatDef? notice) || notice.Scope != SagaScope.Hero))
            {
                throw new ContentException(beat.Id.Value, "a promised observance visit needs a prior hero scene and the observance's location.");
            }

            if (beat.When.ClosedSeasonalCrossingTo is { } opposite
                && (beat.Scope != SagaScope.Hero || !beat.When.AtRest || beat.When.Reach.Count != 1
                    || !_regions.TryGetValue(beat.When.Reach[0], out Region? bank)
                    || !_regions.TryGetValue(opposite, out Region? otherBank)
                    || (!bank.SeasonalLinks.Any(link => link.Region == opposite)
                        && !otherBank.SeasonalLinks.Any(link => link.Region == bank.Id))))
            {
                throw new ContentException(beat.Id.Value, "a closed seasonal crossing needs a hero at rest at one of its two banks.");
            }

            if (beat.When.DepartAtNight && (beat.When.ArriveFrom is null || beat.When.ArriveViaSea is not null))
            {
                throw new ContentException(beat.Id.Value, "a night departure needs a promised land route.");
            }

            if (beat.When.ArriveViaSea is not null && beat.When.ArriveFrom is null)
            {
                throw new ContentException(beat.Id.Value, "a promised sea visit needs a departure port.");
            }

            if (beat.When.ArriveFrom is { } origin)
            {
                SagaCondition when = beat.When;
                if (beat.Scope != SagaScope.Hero || !beat.PromisedVisit || !when.AtRest || when.Reach.Count != 1
                    || when.AfterDays.Count != 1 || when.AfterDays[0].Days < 1 || when.AfterDays[0].SameRegion
                    || when.Chose.Count > 1 || (when.Chose.Count == 1 && when.Chose[0].Beat != when.AfterDays[0].Beat)
                    || !_saga.TryGetValue(when.AfterDays[0].Beat, out SagaBeatDef? departure) || departure.Scope != SagaScope.Hero
                    || departure.When.Reach.Count != 1 || departure.When.Reach[0] != origin
                    || !_regions.TryGetValue(origin, out Region? from) || from.IsSea
                    || !_regions.TryGetValue(when.Reach[0], out Region? to) || to.IsSea)
                {
                    throw new ContentException(beat.Id.Value, "a promised route needs a hero scene at its origin, a destination, and a departure date.");
                }

                if (when.ArriveViaSea is { } sea)
                {
                    if (from.Id == to.Id || !from.Port || !to.Port || !_regions.TryGetValue(sea, out Region? crossing) || !crossing.IsSea
                        || !from.Neighbours.Any(link => link.Region == sea) || !crossing.Neighbours.Any(link => link.Region == to.Id))
                    {
                        throw new ContentException(beat.Id.Value, "a promised sea route needs two ports joined by the named sea.");
                    }
                }
                else if (!from.Neighbours.Any(link => link.Region == to.Id)
                    && !from.SeasonalLinks.Any(link => link.Region == to.Id)
                    && !to.SeasonalLinks.Any(link => link.Region == from.Id))
                {
                    throw new ContentException(beat.Id.Value, "a promised road visit needs a direct land route.");
                }
            }

            if (beat.When.TideSurvey is { } survey
                && (survey is not ("low" or "high") || beat.Scope != SagaScope.Hero || !beat.When.AtRest
                    || beat.When.Reach.Count != 1 || beat.When.After.Count != 1 || beat.When.Fallen > 0
                    || !_regions.TryGetValue(beat.When.Reach[0], out Region? shore) || shore.IsSea || !shore.Port
                    || beat.Options.Count != 0 || beat.StartsHardship is not null))
            {
                throw new ContentException(beat.Id.Value, "a tide survey needs a preceding scene and an unoccupied hero at a port.");
            }

            if (beat.PromisedVisit && beat.When.TideSurvey is not null
                && (!_saga.TryGetValue(beat.When.After[0], out SagaBeatDef? surveySource) || surveySource.Scope != SagaScope.Hero))
            {
                throw new ContentException(beat.Id.Value, "a promised tide survey needs a prior hero scene.");
            }

            SagaCondition subjectWhen = beat.When;
            if (subjectWhen.LocalHouseHead
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Reach.Count != 1
                    || !_regions.TryGetValue(subjectWhen.Reach[0], out Region? houseTown) || houseTown.City is null
                    || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                    || subjectWhen.PilgrimAccount is not null || subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion
                    || subjectWhen.InheritedChildhoodReturn is not null || subjectWhen.InheritedReliefLesson is not null
                    || subjectWhen.CrossTraditionPilgrimage || subjectWhen.PerformedActivity is not null
                    || subjectWhen.GuestShrinePilgrimage.Count > 0 || subjectWhen.TideSurvey is not null
                    || subjectWhen.EscortedReliefFrom is not null || subjectWhen.DeliveredReliefFor is not null))
            {
                throw new ContentException(beat.Id.Value, "a local house head needs a hero meeting in one town without a second subject or action trigger.");
            }

            if (subjectWhen.LocalWitness
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Reach.Count != 1
                    || !_regions.TryGetValue(subjectWhen.Reach[0], out Region? witnessTown) || witnessTown.City is null
                    || subjectWhen.LocalHouseHead || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                    || subjectWhen.PilgrimAccount is not null || subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion
                    || subjectWhen.InheritedChildhoodReturn is not null || subjectWhen.InheritedReliefLesson is not null
                    || subjectWhen.SharedDefeatWithSwornKin || subjectWhen.CrossTraditionPilgrimage
                    || subjectWhen.PerformedActivity is not null || subjectWhen.GuestShrinePilgrimage.Count > 0
                    || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                    || subjectWhen.DeliveredReliefFor is not null || subjectWhen.DeliveredStoryQuest is not null
                    || subjectWhen.WrestlingWon.HasValue))
            {
                throw new ContentException(beat.Id.Value, "a local witness needs one town and no competing subject or action trigger.");
            }

            if (beat.Options.Any(option => option.JoinSubjectHouse)
                && (!subjectWhen.LocalHouseHead || beat.Options[beat.Ai].JoinSubjectHouse))
            {
                throw new ContentException(beat.Id.Value, "joining a house needs a meeting with its head and a default that does not join.");
            }

            if (subjectWhen.MarketHomecomingAfter is { } homecoming
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Reach.Count != 1
                    || !_regions.TryGetValue(subjectWhen.Reach[0], out Region? home) || home.City is null
                    || !_saga.TryGetValue(homecoming, out SagaBeatDef? opening) || opening.Scope != SagaScope.Hero
                    || opening.When.Reach.Count != 1 || opening.When.Reach[0] != home.Id || homecoming == beat.Id
                    || subjectWhen.SubjectFrom is not null || subjectWhen.Fallen > 0
                    || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null))
            {
                throw new ContentException(beat.Id.Value, "a market homecoming needs a hero at rest at the same market as its earlier scene.");
            }

            if ((subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion) && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest
                || (subjectWhen.MournedBattleDead && subjectWhen.FreedCaptiveReunion)
                || subjectWhen.Fallen > 0 || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                || subjectWhen.InheritedReliefLesson is not null || subjectWhen.PilgrimAccount is not null || subjectWhen.CrossTraditionPilgrimage
                || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                || subjectWhen.DeliveredReliefFor is not null || subjectWhen.PerformedActivity is not null || beat.PromisedVisit))
            {
                throw new ContentException(beat.Id.Value, "battle mourning or a prisoner reunion needs a hero at rest and no other subject or action trigger.");
            }

            if (subjectWhen.InheritedReliefLesson is { } lesson
                && (lesson is not (ChildhoodResponse.HearThem or ChildhoodResponse.GiveResponsibility)
                    || beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.SubjectFrom is not null
                    || subjectWhen.MarketHomecomingAfter is not null || subjectWhen.PilgrimAccount is not null
                    || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                    || subjectWhen.DeliveredReliefFor is not null || subjectWhen.PerformedActivity is not null || beat.PromisedVisit))
            {
                throw new ContentException(beat.Id.Value, "an inherited relief lesson needs a hero at rest, a resolved lesson and no other subject or action trigger.");
            }

            if (subjectWhen.InheritedChildhoodReturn is { } childhoodReturn
                && (!Enum.IsDefined(childhoodReturn.Example)
                    || childhoodReturn.Response is not (ChildhoodResponse.HearThem or ChildhoodResponse.GiveResponsibility)
                    || beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Fallen > 0
                    || subjectWhen.InheritedReliefLesson is not null || subjectWhen.SubjectFrom is not null
                    || subjectWhen.MarketHomecomingAfter is not null || subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion
                    || subjectWhen.PilgrimAccount is not null || subjectWhen.CrossTraditionPilgrimage || subjectWhen.TideSurvey is not null
                    || subjectWhen.EscortedReliefFrom is not null || subjectWhen.DeliveredReliefFor is not null
                    || subjectWhen.PerformedActivity is not null || beat.PromisedVisit))
            {
                throw new ContentException(beat.Id.Value, "an inherited childhood return needs a resolved lesson, a hero at rest and no other subject or action trigger.");
            }

            if (subjectWhen.CrossTraditionPilgrimage && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest
                || subjectWhen.Fallen > 0 || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                || subjectWhen.PilgrimAccount is not null || subjectWhen.InheritedReliefLesson is not null
                || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                || subjectWhen.DeliveredReliefFor is not null || subjectWhen.PerformedActivity is not null || beat.PromisedVisit))
            {
                throw new ContentException(beat.Id.Value, "a cross-tradition pilgrimage scene needs a hero completing their own rite and no other trigger.");
            }

            if (subjectWhen.GuestShrinePilgrimage.Count > 0
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Fallen > 0 || beat.PromisedVisit
                    || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                    || subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion || subjectWhen.PilgrimAccount is not null
                    || subjectWhen.InheritedReliefLesson is not null || subjectWhen.InheritedChildhoodReturn is not null
                    || subjectWhen.CrossTraditionPilgrimage || subjectWhen.TideSurvey is not null
                    || subjectWhen.EscortedReliefFrom is not null || subjectWhen.DeliveredReliefFor is not null
                    || subjectWhen.PerformedActivity is not null || subjectWhen.LocalFestival is not null
                    || subjectWhen.MissedLocalFestival is not null
                    || subjectWhen.GuestShrinePilgrimage.Any(id => !_saga.TryGetValue(id, out SagaBeatDef? shrine)
                        || shrine.AnnalsEcho?.GuestShrineFaiths is not { Count: > 0 }
                        || shrine.CharterSite is not { } site
                        || (subjectWhen.Reach.Count > 0 && !subjectWhen.Reach.Contains(site)))))
            {
                throw new ContentException(beat.Id.Value, "a guest shrine scene needs a hero completing a rite at one of its chartered sites and no other action trigger.");
            }

            if (subjectWhen.PilgrimAccount is not null && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest
                || subjectWhen.Fallen > 0 || subjectWhen.SubjectFrom is not null || subjectWhen.MarketHomecomingAfter is not null
                || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                || subjectWhen.DeliveredReliefFor is not null || subjectWhen.PerformedActivity is not null || beat.PromisedVisit))
            {
                throw new ContentException(beat.Id.Value, "a pilgrim account needs a hero listening in person and no other trigger.");
            }

            if (subjectWhen.SharedDefeatWithSwornKin
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || beat.PromisedVisit
                    || subjectWhen.SubjectFrom is not null || subjectWhen.LocalHouseHead || subjectWhen.PilgrimAccount is not null
                    || subjectWhen.MarketHomecomingAfter is not null || subjectWhen.InheritedReliefLesson is not null
                    || subjectWhen.InheritedChildhoodReturn is not null || subjectWhen.MournedBattleDead || subjectWhen.FreedCaptiveReunion
                    || subjectWhen.TideSurvey is not null || subjectWhen.PerformedActivity is not null || subjectWhen.DeliveredReliefFor is not null
                    || subjectWhen.EscortedReliefFrom is not null || subjectWhen.GuestShrinePilgrimage.Count > 0
                    || subjectWhen.CrossTraditionPilgrimage || subjectWhen.LocalFestival is not null || subjectWhen.MissedLocalFestival is not null))
            {
                throw new ContentException(beat.Id.Value, "a shared defeat needs a hero meeting sworn kin at rest with no competing subject or action trigger.");
            }

            if (subjectWhen.SubjectHere && subjectWhen.SubjectFrom is null)
            {
                throw new ContentException(beat.Id.Value, "requiring the subject's presence needs an earlier scene that names them.");
            }

            if (subjectWhen.SubjectFrom is { } subjectFrom
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || subjectWhen.Chose.Count != 1
                    || subjectWhen.Chose[0].Beat != subjectFrom || subjectWhen.Fallen > 0
                    || subjectWhen.TideSurvey is not null || subjectWhen.EscortedReliefFrom is not null
                    || !_saga.TryGetValue(subjectFrom, out SagaBeatDef? former)
                    || (former.When.MarketHomecomingAfter is null && former.When.PilgrimAccount is null && !former.When.MournedBattleDead && !former.When.FreedCaptiveReunion && former.When.InheritedChildhoodReturn is null && !former.When.LocalHouseHead && !former.When.LocalWitness && !former.When.SharedDefeatWithSwornKin)))
            {
                throw new ContentException(beat.Id.Value, "a returning saga subject needs a choice at the scene that first named that person.");
            }

            bool returnsToEarlierRegion = subjectWhen.Reach.Count == 0 && subjectWhen.AfterDays.Count == 1
                && subjectWhen.AfterDays[0].SameRegion && subjectWhen.Chose.Count == 1
                && subjectWhen.AfterDays[0].Beat == subjectWhen.Chose[0].Beat;
            bool returnsToWorkshop = subjectWhen.PerformedActivity is not null && subjectWhen.Reach.Count == 0
                && subjectWhen.After.Count == 1 && subjectWhen.AfterDays.Count == 1
                && subjectWhen.AfterDays[0].SameRegion && subjectWhen.AfterDays[0].Beat == subjectWhen.After[0];
            if (beat.PromisedVisit && subjectWhen.Reach.Count == 0
                && (beat.Scope != SagaScope.Hero || !subjectWhen.AtRest || (!returnsToEarlierRegion && !returnsToWorkshop)
                    || subjectWhen.ArriveFrom is not null || subjectWhen.Season is not null))
            {
                throw new ContentException(beat.Id.Value, "a visit without a fixed destination needs a delay from a choice in the same region.");
            }

            if (beat.WitnessFirstImpression is < -30 or > 30 || (beat.WitnessFirstImpression != 0 && !subjectWhen.LocalWitness))
            {
                throw new ContentException(beat.Id.Value, "a first impression needs a local witness.");
            }

            if (beat.SubjectGreeting is { } greeting
                && (subjectWhen.SubjectFrom is null || beat.Options.Count != 0
                    || (!returnsToEarlierRegion && (subjectWhen.Reach.Count != 1
                        || !_regions.TryGetValue(subjectWhen.Reach[0], out Region? meeting) || meeting.City is null))
                    || string.IsNullOrWhiteSpace(greeting.Ko) || string.IsNullOrWhiteSpace(greeting.En)))
            {
                throw new ContentException(beat.Id.Value, "a subject greeting needs a named outcome in one town and both translations.");
            }

            if (beat.SubjectGreetingTone is { } tone
                && (beat.SubjectGreeting is null || (tone.Guarded is null && tone.Trusted is null)
                    || new[] { tone.Guarded, tone.Trusted }.OfType<LocalizedText>()
                        .Any(line => string.IsNullOrWhiteSpace(line.Ko) || string.IsNullOrWhiteSpace(line.En))))
            {
                throw new ContentException(beat.Id.Value, "a subject greeting tone needs a default greeting and both translations for each variant.");
            }

            SagaCondition reliefWhen = beat.When;
            foreach (ContentId reliefOrigin in new[] { reliefWhen.WartimeFoodFrom, reliefWhen.EscortedReliefFrom }.OfType<ContentId>())
            {
                if (beat.Scope != SagaScope.Hero || !reliefWhen.AtRest || reliefWhen.Reach.Count != 1
                    || !_regions.TryGetValue(reliefOrigin, out Region? sender) || sender.IsSea || sender.City is null
                    || !_regions.TryGetValue(reliefWhen.Reach[0], out Region? receiver) || receiver.IsSea || receiver.City is null
                    || !sender.Neighbours.Any(link => link.Region == receiver.Id))
                {
                    throw new ContentException(beat.Id.Value, "frontier relief requires a hero at rest and a direct land route between two markets.");
                }
            }

            if (reliefWhen.EscortedReliefFrom is not null && (reliefWhen.TideSurvey is not null || reliefWhen.Fallen > 0))
            {
                throw new ContentException(beat.Id.Value, "the arrival of escorted relief cannot be a tide survey or depend on fallen courts.");
            }

            if (reliefWhen.DeliveredReliefFor is { } delivery
                && (beat.Scope != SagaScope.Hero || !reliefWhen.AtRest || reliefWhen.Reach.Count != 1
                    || !_regions.TryGetValue(reliefWhen.Reach[0], out Region? recipient) || recipient.IsSea || recipient.City is null
                    || reliefWhen.Chose.Count != 1 || !_saga.TryGetValue(reliefWhen.Chose[0].Beat, out SagaBeatDef? assignment)
                    || assignment.Scope != SagaScope.Hero
                    || !_hardships.TryGetValue(delivery, out HardshipDef? shortage) || shortage.Boon || shortage.Delivery?.Available == false
                    || reliefWhen.Hardship is not null || reliefWhen.TideSurvey is not null || reliefWhen.EscortedReliefFrom is not null
                    || reliefWhen.Fallen > 0 || beat.PromisedVisit || beat.StartsHardship is not null))
            {
                throw new ContentException(beat.Id.Value, "a public relief delivery scene needs a prior hero choice and the town receiving the supplies.");
            }

            if (beat.When.WrestlingWon.HasValue
                && (beat.Scope != SagaScope.Hero || !beat.PromisedVisit || !beat.When.AtRest || beat.When.Reach.Count != 1
                    || beat.When.After.Count != 1 || beat.When.Chose.Count != 1 || beat.When.Chose[0].Beat != beat.When.After[0]
                    || !_regions.TryGetValue(beat.When.Reach[0], out Region? ring) || ring.IsSea || ring.City is null
                    || beat.When.GuestShrinePilgrimage.Count > 0 || beat.When.PilgrimAccount is not null
                    || beat.When.EscortedReliefFrom is not null || beat.When.DeliveredReliefFor is not null
                    || beat.When.PerformedActivity is not null || beat.When.DeliveredStoryQuest is not null
                    || beat.When.TideSurvey is not null || beat.When.ArriveFrom is not null
                    || beat.When.LocalFestival is not null || beat.When.MissedLocalFestival is not null))
            {
                throw new ContentException(beat.Id.Value, "a story wrestling result needs an accepted hero invitation and a single town.");
            }

            if (beat.When.DeliveredStoryQuest is { } courier)
            {
                bool pilgrimReferral = _aims.Values.Any(aim => aim.PatronReferral == courier);
                if (beat.Scope != SagaScope.Hero || !beat.When.AtRest || beat.When.Reach.Count > 1
                    || (!pilgrimReferral && beat.When.Reach.Count != 1)
                    || !_quests.TryGetValue(courier, out QuestDef? storyQuest) || storyQuest.Kind != QuestKind.Courier
                    || (!storyQuest.Story && !pilgrimReferral)
                    || beat.PromisedVisit || beat.When.PerformedActivity is not null || beat.When.DeliveredReliefFor is not null
                    || beat.When.TideSurvey is not null || beat.When.EscortedReliefFrom is not null
                    || beat.When.GuestShrinePilgrimage.Count > 0 || beat.When.CrossTraditionPilgrimage
                    || beat.When.LocalFestival is not null || beat.When.MissedLocalFestival is not null
                    || beat.When.PilgrimAccount is not null)
                {
                    throw new ContentException(beat.Id.Value, "a delivered story quest needs a hero at the destination of a story courier or pilgrim referral with no other action trigger.");
                }
            }

            if (beat.When.PerformedActivity is { } activity)
            {
                if (!usedStoryActivities.Add(activity))
                {
                    throw new ContentException(beat.Id.Value, $"shares a story activity already assigned to another scene: {activity}.");
                }

                SagaCondition when = beat.When;
                if (beat.Scope != SagaScope.Hero || !when.AtRest || (when.Reach.Count != 1 && !returnsToWorkshop) || when.After.Count != 1
                    || !_saga.TryGetValue(when.After[0], out SagaBeatDef? invitation) || invitation.Scope != SagaScope.Hero
                    || !_activities.TryGetValue(activity, out ActivityDef? work) || !work.Story || when.Fallen > 0
                    || (beat.PromisedVisit && when.Chose.Count > 0
                        && (when.Chose.Count != 1 || when.Chose[0].Beat != when.After[0]))
                    || when.TideSurvey is not null || when.EscortedReliefFrom is not null || when.DeliveredReliefFor is not null
                    || when.LocalFestival is not null || beat.StartsHardship is not null)
                {
                    throw new ContentException(beat.Id.Value, "a story activity scene needs a prior hero scene, one region, and a story activity.");
                }
            }

            if (beat.When.RoadMealShortage && (beat.Scope != SagaScope.Hero || !beat.When.AtRest))
            {
                throw new ContentException(beat.Id.Value, "a road kitchen shortage needs a hero at rest.");
            }

            if (beat.When.ShortageAtRoadKitchen.Count > 0 && (beat.Scope != SagaScope.Hero || !beat.When.AtRest
                || beat.When.RoadMealShortage || beat.When.ShortageAtRoadKitchen.Any(id =>
                    !_saga.TryGetValue(id, out SagaBeatDef? kitchen) || !kitchen.OpensRoadKitchen)))
            {
                throw new ContentException(beat.Id.Value, "a current kitchen shortage needs a hero at rest and witnessed road kitchen outcomes.");
            }

            if (beat.PromisedVisit && beat.When.VisitedLandmarks.Count > 0)
            {
                SagaCondition when = beat.When;
                if (beat.Scope != SagaScope.Hero || !when.AtRest || when.Reach.Count != 1
                    || when.After.Count != 1 || when.VisitedLandmarks.Count != 1
                    || !_landmarks.TryGetValue(when.VisitedLandmarks[0], out LandmarkDef? site) || site.Region != when.Reach[0]
                    || !_saga.TryGetValue(when.After[0], out SagaBeatDef? invitation) || invitation.Scope != SagaScope.Hero
                    || when.LocalFestival is not null || when.TideSurvey is not null || when.AfterDays.Count > 0 || when.Chose.Count > 0)
                {
                    throw new ContentException(beat.Id.Value, "a promised landmark visit needs one prior hero scene and the landmark's location.");
                }
            }

            if (beat.RevealLandmark is { } guide && (beat.Scope != SagaScope.Hero || !beat.When.AtRest
                || beat.When.Reach.Count != 1 || !_landmarks.TryGetValue(guide, out LandmarkDef? landmarkGuide)
                || landmarkGuide.Region != beat.When.Reach[0]))
            {
                throw new ContentException(beat.Id.Value, "a saga guide needs a hero at the landmark's location.");
            }

            foreach (ContentId landmark in beat.When.VisitedLandmarks)
            {
                if (beat.Scope != SagaScope.Hero || !_landmarks.ContainsKey(landmark))
                {
                    throw new ContentException(beat.Id.Value, $"waits for a hero to visit unknown landmark {landmark}.");
                }
            }

            if ((beat.When.HallWon ?? beat.When.HallLost) is { } dojo
                && (beat.Scope != SagaScope.Hero || !_dojos.ContainsKey(dojo)
                    || (beat.When.HallWon.HasValue && beat.When.HallLost.HasValue)))
            {
                throw new ContentException(beat.Id.Value, "a hall result needs a hero beat, a known dojo and one outcome.");
            }

            if (beat.When.HeardCourtOutcome is { } account
                && (beat.Scope != SagaScope.Hero || !beat.When.AtRest || beat.When.Reach.Count != 1
                    || !_regions.TryGetValue(account.Seat, out Region? seat) || !seat.Capital
                    || !_saga.TryGetValue(account.Beat, out SagaBeatDef? recorded) || recorded.Scope != SagaScope.Court
                    || !recorded.Cultures.Contains(seat.Culture) || !recorded.When.Holds.Contains(account.Seat) || recorded.AnnalsEcho is null))
            {
                throw new ContentException(beat.Id.Value, "a hero hearing a court outcome needs a local scene and an attested outcome at its native seat.");
            }

            if (beat.When.ReadInscription is { } inscription
                && (beat.Scope != SagaScope.Hero || !_saga.TryGetValue(inscription, out SagaBeatDef? outcome)
                    || outcome.AnnalsEcho is null))
            {
                throw new ContentException(beat.Id.Value, $"needs a hero and an inscribed outcome for {inscription}.");
            }

            if (beat.When.ObservanceNotice is { } festivalNotice
                && (beat.Scope != SagaScope.Hero || !beat.When.AtRest || beat.When.Reach.Count != 1
                    || beat.When.ReadInscription is not null || !_festivals.TryGetValue(festivalNotice, out FestivalDef? custom)
                    || custom.Observance is not { CurrentAge: true } location || location.Region != beat.When.Reach[0]))
            {
                throw new ContentException(beat.Id.Value, "an observance notice needs a hero at rest in the town of a current-age observance.");
            }

            if (beat.When.VisitMemorial.Count > 0 && (beat.Scope != SagaScope.Hero
                || beat.When.VisitMemorial.Any(memorial => !_saga.TryGetValue(memorial, out SagaBeatDef? remembered)
                    || remembered.AnnalsEcho?.Memorial is null)))
            {
                throw new ContentException(beat.Id.Value, "a memorial visit needs a hero and a recorded memorial outcome.");
            }

            if ((beat.When.MemorialPrayer is not null || beat.When.MemorialTended) && (beat.When.VisitMemorial.Count == 0 || !beat.When.AtRest))
            {
                throw new ContentException(beat.Id.Value, "a memorial rite needs a corresponding memorial visit and a hero at rest.");
            }

            if (beat.When.InscriptionChoiceGroup is { Count: > 0 } group
                && (beat.When.ReadInscription is not { } inscribed || !_saga.TryGetValue(inscribed, out SagaBeatDef? branch)
                    || branch.AnnalsEcho is not { } inscribedEcho || !group.Contains(inscribedEcho.Beat)
                    || group.Any(source => !_saga.TryGetValue(source, out SagaBeatDef? earlier)
                        || earlier.Scope != branch.Scope || !earlier.KeepInAnnals || earlier.Options.Count == 0)))
            {
                throw new ContentException(beat.Id.Value, "an inscription choice group needs recorded decisions of the same scope including the inscribed outcome's own decision.");
            }

            foreach (ContentId? sponsored in new[] { beat.When.SponsoredConstruction, beat.When.SponsoredWonder, beat.When.SponsoredWorkVictory })
            {
                if (sponsored is { } work && (work == beat.Id || beat.Scope != SagaScope.Hero
                    || !_saga.TryGetValue(work, out SagaBeatDef? design) || design.Scope != SagaScope.Hero
                    || !design.Options.Any(option => option.GreatWorkDays is not null)))
                {
                    throw new ContentException(beat.Id.Value, "a sponsored work requires an earlier hero design choice.");
                }
            }

            if (beat.When.SponsoredWorkVictory is not null && beat.When.BeforeVictory)
            {
                throw new ContentException(beat.Id.Value, "a sponsored work victory cannot happen before a victory.");
            }

            if (beat.Options.Any(option => option.WonderTerms is not null)
                && (beat.When.SponsoredWonder is null || !beat.When.BeforeVictory || (uint)beat.Ai >= (uint)beat.Options.Count
                    || beat.Options[beat.Ai].WonderTerms is not null))
            {
                throw new ContentException(beat.Id.Value, "wonder terms require a sponsored work before victory and an unrestricted fallback.");
            }

            if (beat.When.ConstructionProgressDays < 0
                || (beat.When.ConstructionProgressDays > 0 && beat.When.SponsoredConstruction is null))
            {
                throw new ContentException(beat.Id.Value, "construction progress needs a sponsored active work.");
            }

            if (beat.When.SponsoredConstruction is not null && (beat.When.SponsoredWonder is not null || beat.When.SponsoredWorkVictory is not null))
            {
                throw new ContentException(beat.Id.Value, "an active construction cannot also require a completed work or its victory.");
            }

            if (beat.Options.Any(option => option is { ConstructionTrial: not null } or { ConstructionHold: not null })
                && (beat.When.SponsoredConstruction is null || !beat.When.BeforeVictory || (uint)beat.Ai >= (uint)beat.Options.Count
                    || beat.Options[beat.Ai] is { ConstructionTrial: not null } or { ConstructionHold: not null }))
            {
                throw new ContentException(beat.Id.Value, "construction terms require a sponsored project before victory and an unrestricted fallback.");
            }

            foreach (SagaDelayRef delay in beat.When.AfterDays)
            {
                if (delay.Days is < 1 or > 3650)
                {
                    throw new ContentException(beat.Id.Value, "a delayed beat waits between 1 and 3650 days.");
                }
                if (delay.SameRegion && (beat.Scope != SagaScope.Hero || !beat.When.AtRest
                    || !_saga.TryGetValue(delay.Beat, out SagaBeatDef? local) || local.Scope != SagaScope.Hero))
                {
                    throw new ContentException(beat.Id.Value, "a same-region delay needs two hero beats and a hero at rest.");
                }
            }

            foreach (ContentId before in beat.When.After.Concat(beat.When.AfterAny).Concat(beat.When.AfterDays.Select(delay => delay.Beat)))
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

            if ((uint)beat.Ai < (uint)beat.Options.Count
                && beat.Options[beat.Ai] is { } fallback
                && (fallback.RequiresBeat is not null || fallback.PersonalCost > 0 || fallback.RationCost > 0))
            {
                throw new ContentException(beat.Id.Value, "a witnessed or personally funded response needs an unrestricted fallback.");
            }

            if (beat.Options.Any(option => option.RequestsPublicRelief)
                && (beat.Scope != SagaScope.Hero || !beat.LocalSponsor || !beat.When.AtRest || beat.When.Reach.Count != 1
                    || !_regions.TryGetValue(beat.When.Reach[0], out Region? market) || market.IsSea || market.City is null
                    || beat.When.Hardship is not { } crisis || !_hardships.TryGetValue(crisis, out HardshipDef? need)
                    || need.Boon || need.Delivery?.Available == false || beat.Options[beat.Ai].RequestsPublicRelief))
            {
                throw new ContentException(beat.Id.Value, "a public relief request needs a local hero decision in a town with a deliverable hardship and a different default.");
            }

            if (beat.Options.Any(option => option.RequiresReliefPassage)
                && (beat.When.WartimeFoodFrom is null || beat.Options[beat.Ai].RequiresReliefPassage))
            {
                throw new ContentException(beat.Id.Value, "a relief pledge needs a wartime food hearing and an unrestricted fallback.");
            }

            foreach (SagaOption option in beat.Options)
            {
                if (option.RequiresBeat is { } required && (required == beat.Id
                    || !_saga.TryGetValue(required, out SagaBeatDef? witness) || witness.Scope != beat.Scope))
                {
                    throw new ContentException(beat.Id.Value, $"requires an earlier beat of the same scope: {required}.");
                }

                if (option.Piety is < -100 or > 100 || option.Repute is < -30 or > 30 || option.GreatWorkDays is < -30 or > 30
                    || option.Leans.Any(lean => !Enum.IsDefined(lean.Facet) || lean.Value is < -100 or > 100))
                {
                    throw new ContentException(beat.Id.Value, "an option gives at most 100 piety, 30 repute or build days, and weights known facets between -100 and 100.");
                }

                if (option.PersonalCost < 0 || (option.PersonalCost > 0 && (beat.Scope != SagaScope.Hero || option.Silver != 0)))
                {
                    throw new ContentException(beat.Id.Value, "a personal cost belongs to a hero response and replaces its silver change.");
                }

                if (option.RationCost is < 0 or > Campaign.CampaignWorld.MaxRations
                    || (option.RationCost > 0 && (beat.Scope != SagaScope.Hero || !beat.When.AtRest)))
                {
                    throw new ContentException(beat.Id.Value, "a ration cost needs a hero at rest and at most six packed rations.");
                }

                if (option.ObservanceAid is { } aid && (beat.When.MissedLocalFestival is not { } aidFestival
                    || _festivals[aidFestival].Observance is not { Rations: > 0 } || aid.Grain is < 0 or > 100
                    || (aid.Grain > 0) == (option.PersonalCost > 0) || (aid.Grain > 0 && !beat.LocalSponsor)
                    || beat.Options[beat.Ai].ObservanceAid is not null || option.RegionalJudgment is not null))
                {
                    throw new ContentException(beat.Id.Value, "observance aid needs provisions, one source of funding and an unrestricted fallback.");
                }

                if (option.WonderTerms is { } terms && (terms.Days is < -12 or > 12 || terms.Order is < -20 or > 20))
                {
                    throw new ContentException(beat.Id.Value, "wonder terms change standing days by at most 12 and local order by at most 20.");
                }

                if (option.ConstructionTrial is { } trial && (trial.Cost is < 1 or > 500 || trial.Days is < 0 or > 12))
                {
                    throw new ContentException(beat.Id.Value, "a construction trial costs 1 to 500 silver and adds 0 to 12 project days.");
                }

                if (option.ConstructionHold is { } hold && (hold.Days is < 1 or > SagaConstructionHold.MaxDays
                    || hold.ReleaseBeat == beat.Id || !_saga.TryGetValue(hold.ReleaseBeat, out SagaBeatDef? reply) || reply.Scope != SagaScope.Hero))
                {
                    throw new ContentException(beat.Id.Value, "a construction hold needs a later hero reply and a deadline between 1 and 12 days.");
                }

                if (option.RegionalJudgment is { } judgment && (judgment.Cost is < 0 or > 500 || judgment.Order is < -30 or > 30
                    || judgment.Grain is < 0 or > 100 || judgment.GrainReserve is < 0 or > 200
                    || (judgment.GrainReserve > 0 && judgment.Grain == 0)
                    || judgment.ReliefDays is < 0 or > 30 || (judgment.ReliefDays > 0 && (beat.When.Hardship is not { } relief || _hardships[relief].Boon))
                    || option.Silver != 0))
                {
                    throw new ContentException(beat.Id.Value, "a regional judgment uses its own treasury and grain costs, needs a grain cost to set a reserve, and relieves only the hardship named by the beat.");
                }

                if (option.RegionalJudgment is { GrainDestination: { } destination } dispatch
                    && (!courtHolding || dispatch.Grain <= 0 || dispatch.ReliefDays != 0
                        || !beat.When.MapRegions.Contains(destination) || !_regions.TryGetValue(destination, out Region? receiver)
                        || receiver.IsSea || receiver.City is null || destination == beat.When.Holds[0]
                        || !_regions[beat.When.Holds[0]].Neighbours.Any(link => link.Region == destination)))
                {
                    throw new ContentException(beat.Id.Value, "a court grain dispatch needs an adjacent town on the map, grain to send, and no local hardship relief.");
                }

                if (option.TaxEdict is { } edict && (!courtHolding || !beat.When.Holds.Contains(edict.Region)
                    || _regions[edict.Region].City is null || !_taxes.TryGetValue(edict.Tax, out TaxDef? tax)
                    || (uint)edict.Level >= (uint)tax.Levels.Count || edict.Cost is < 0 or > 500
                    || option == beat.Options[beat.Ai] || option.RegionalJudgment is not null
                    || option.PeaceTribute is not null || option.Silver != 0))
                {
                    throw new ContentException(beat.Id.Value, "a tax edict needs a held town, a tax level and a separate unobstructed default answer.");
                }

                if (option.SubjectRelation is < -30 or > 30 || (option.SubjectRelation != 0 && (beat.Scope != SagaScope.Hero
                    || (beat.When.PilgrimAccount is null && beat.When.MarketHomecomingAfter is null && beat.When.SubjectFrom is null && !beat.When.FreedCaptiveReunion && !beat.When.SharedDefeatWithSwornKin && !beat.When.LocalWitness))))
                {
                    throw new ContentException(beat.Id.Value, "a relationship change needs a hero scene with a named subject.");
                }

                foreach (ContentId lore in option.Lore)
                {
                    if (!_lore.ContainsKey(lore))
                    {
                        throw new ContentException(beat.Id.Value, $"an option reveals unknown lore {lore}.");
                    }
                }
            }

            if (beat.AnnalsEcho?.RoadMeal is { } meal && (beat.Scope != SagaScope.Hero
                || (meal.Region is { } mealRegion && (!_regions.TryGetValue(mealRegion, out Region? kitchen) || kitchen.IsSea))
                || meal.Grain is < 1 or > 30 || meal.Reserve is < 0 or > 200
                || (meal.Place is { } placeName && (string.IsNullOrWhiteSpace(placeName.Ko) || string.IsNullOrWhiteSpace(placeName.En)))))
            {
                throw new ContentException(beat.Id.Value, "an inherited road meal needs a land region and valid grain costs.");
            }

            if (beat.OpensRoadKitchen)
            {
                ContentId? address = beat.AnnalsEcho?.RoadMeal?.Region;
                bool fixedKitchen = beat.When.Reach.Count == 1 && _regions.TryGetValue(beat.When.Reach[0], out Region? kitchenTown)
                    && !kitchenTown.IsSea && (address is null || address == beat.When.Reach[0]);
                bool returningKitchen = returnsToEarlierRegion && address is null;
                if (beat.AnnalsEcho?.RoadMeal is null || beat.Scope != SagaScope.Hero || beat.Options.Count != 0
                    || !beat.When.AtRest || (!fixedKitchen && !returningKitchen))
                {
                    throw new ContentException(beat.Id.Value, "a current road kitchen needs a witnessed land destination, a road meal and no further choice.");
                }
            }

            if (beat.AnnalsEcho?.Memorial is { } place && (beat.Scope != SagaScope.Hero
                || (place.Region is { } placement && (!_regions.TryGetValue(placement, out Region? ground) || ground.IsSea))
                || string.IsNullOrWhiteSpace(place.Names.Ko) || string.IsNullOrWhiteSpace(place.Names.En)
                || string.IsNullOrWhiteSpace(place.Text.Ko) || string.IsNullOrWhiteSpace(place.Text.En)))
            {
                throw new ContentException(beat.Id.Value, "a memorial needs a known land region, name and text in both languages.");
            }

            if (beat.AnnalsEcho is { } echo && (!_saga.TryGetValue(echo.Beat, out SagaBeatDef? source) || !source.KeepInAnnals
                || source.Scope != beat.Scope
                || !(beat.When.Chose.Any(choice => choice.Beat == echo.Beat)
                    || (beat.When.ChoseAny.Count > 0 && beat.When.ChoseAny.All(choice => choice.Beat == echo.Beat)))
                || string.IsNullOrWhiteSpace(echo.Text.Ko) || string.IsNullOrWhiteSpace(echo.Text.En)))
            {
                throw new ContentException(beat.Id.Value, "an annals echo must follow a recorded choice of the same scope and give text in both languages.");
            }

            if (beat.AnnalsEcho is { PreservesSuccession: true } lawRecord
                && (beat.Scope != SagaScope.Court || beat.When.Chose.Count != 1
                    || beat.When.Chose[0].Beat != lawRecord.Beat
                    || (uint)beat.When.Chose[0].Option >= (uint)_saga[lawRecord.Beat].Options.Count
                    || _saga[lawRecord.Beat].Options[beat.When.Chose[0].Option].CourtSuccession is null))
            {
                throw new ContentException(beat.Id.Value, "a succession record needs one earlier court choice that enacted the law.");
            }

            if (beat.AnnalsEcho is { GuestShrineFaiths: { } guests } shrine
                && (beat.Options.Count != 0 || beat.CharterSite is not { } shrineDestination || _regions[shrineDestination].IsSea
                    || _saga[shrine.Beat].CharterSite is not { } charterRegion
                    || !_regions.TryGetValue(charterRegion, out Region? charterSite) || charterSite.IsSea
                    || (beat.Scope == SagaScope.Hero && !beat.When.AtRest)
                    || (beat.Scope == SagaScope.Court && (shrineDestination != charterRegion || !charterSite.Capital
                        || beat.Cultures.Count != 1 || beat.Cultures[0] != charterSite.Culture
                        || !_saga[shrine.Beat].Cultures.SequenceEqual(beat.Cultures)))
                    || guests.Count == 0 || guests.Distinct().Count() != guests.Count
                    || guests.Any(id => !_faiths.TryGetValue(id, out FaithDef? faith) || faith.Secret
                        || faith.Pilgrimage == PilgrimageRule.Forbidden || faith.HolySites.Contains(shrineDestination)
                        || faith.GuestShrines.Contains(shrineDestination))))
            {
                throw new ContentException(beat.Id.Value, "a guest shrine needs a witnessed local charter or native court charter, a land destination, and distinct public faiths with no shrine there.");
            }

            if (beat.When.BeforeChoice is { } pending && (pending == beat.Id || !_saga.TryGetValue(pending, out SagaBeatDef? question)
                || question.Scope != beat.Scope || question.Options.Count == 0))
            {
                throw new ContentException(beat.Id.Value, $"must precede an answer to a question of the same scope: {pending}.");
            }

            foreach (SagaChoiceRef chose in beat.When.Chose.Concat(beat.When.ChoseAny))
            {
                if (chose.Beat == beat.Id || !_saga.TryGetValue(chose.Beat, out SagaBeatDef? prior)
                    || prior.Options.Count <= chose.Option || chose.Option < 0 || prior.Scope != beat.Scope)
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

    private static readonly string[] BookGenres = { "chronicle", "scripture", "hymn", "travel", "treatise", "letter", "log", "verse", "tale", "ledger", "manual", "riddle" };

    private static readonly string[] BookAbilities = { "valour", "wisdom", "command", "governance", "charm" };

    private void ValidateBooks()
    {
        var inSet = new HashSet<ContentId>();
        foreach (BookDef book in _books.Values)
        {
            if (book.Pages.Count == 0 || !BookGenres.Contains(book.Genre) || book.Price < 0)
            {
                throw new ContentException(book.Id.Value, "needs pages, a known genre and a price of 0 or more.");
            }

            foreach (ContentId culture in book.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(book.Id.Value, $"names unknown culture {culture}.");
                }
            }

            foreach (ContentId lore in book.Teaches)
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(book.Id.Value, $"teaches unknown lore {lore}.");
                }
            }

            foreach (ContentId kind in book.Reveals)
            {
                if (!_siteKinds.ContainsKey(kind))
                {
                    throw new ContentException(book.Id.Value, $"reveals unknown site kind {kind}.");
                }
            }

            if (book.AfterHeroStory is { } story
                && (!_saga.TryGetValue(story, out SagaBeatDef? beat) || beat.Scope != SagaScope.Hero))
            {
                throw new ContentException(book.Id.Value, $"requires unknown or non-personal story {story}.");
            }

            foreach (ContentId structure in book.ReadAt.Concat(book.SoldAt))
            {
                if (!_structures.ContainsKey(structure))
                {
                    throw new ContentException(book.Id.Value, $"is kept at unknown structure {structure}.");
                }
            }

            foreach (BookArchiveCopy copy in book.ArchiveCopies)
            {
                if (!_regions.TryGetValue(copy.Region, out Region? archiveRegion) || archiveRegion.IsSea || !_structures.ContainsKey(copy.Structure))
                {
                    throw new ContentException(book.Id.Value, $"cannot keep an archive copy at {copy.Structure} in {copy.Region}.");
                }
            }

            if (book.ArchiveCopies.Distinct().Count() != book.ArchiveCopies.Count)
            {
                throw new ContentException(book.Id.Value, "lists the same archive copy twice.");
            }

            if (book.ReadAt.Count + book.ArchiveCopies.Count + book.SoldAt.Count + book.FoundIn.Count == 0)
            {
                throw new ContentException(book.Id.Value, "is kept nowhere: give it readAt, archiveCopies, soldAt or foundIn.");
            }
        }

        foreach (BookSetDef set in _bookSets.Values)
        {
            if (set.Books.Count < 2 || set.Levels is < 1 or > 3)
            {
                throw new ContentException(set.Id.Value, "needs two books or more and 1 to 3 levels.");
            }

            foreach (ContentId book in set.Books)
            {
                if (!_books.ContainsKey(book) || !inSet.Add(book))
                {
                    throw new ContentException(set.Id.Value, $"names unknown book {book}, or one already in another set.");
                }
            }

            foreach ((string key, int value) in set.Abilities)
            {
                if (!BookAbilities.Contains(key) || value is < 1 or > 2)
                {
                    throw new ContentException(set.Id.Value, $"ability gift {key} must be a known ability of 1 or 2.");
                }
            }

            if (set.Skill is { } skill && !_skills.ContainsKey(skill))
            {
                throw new ContentException(set.Id.Value, $"wakes unknown skill {skill}.");
            }
        }
    }
}
