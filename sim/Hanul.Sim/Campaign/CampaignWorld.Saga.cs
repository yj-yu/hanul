using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A beat of the saga that happened: the day, the beat (an index into <see cref="CampaignWorld.SagaBeats"/>), the court and hero it happened to, and the region it names.</summary>
public sealed record SagaEntry(int Day, int Beat, int Court, int Hero, int Region, int Subject = -1);

/// <summary>What one court or one played hero knows of the lore and which beats of the saga have happened to them.</summary>
public sealed class SagaKeeper
{
    internal SagaKeeper(int key, int lore, int beats)
    {
        Key = key;
        Lore = new bool[lore];
        Beats = new bool[beats];
        Choices = new int[beats];
        Array.Fill(Choices, -1);
    }

    /// <summary>The court's index, or <see cref="CampaignWorld.HeroKeeperBase"/> plus the hero's id.</summary>
    public int Key { get; }

    internal bool[] Lore { get; }

    internal bool[] Beats { get; }

    /// <summary>The option chosen at each beat with a choice; -1 while unanswered or for beats without one.</summary>
    internal int[] Choices { get; }
}

/// <summary>A beat waiting for its court or hero to choose: the entry of the saga log and the day the default is taken.</summary>
public sealed record SagaPending(int Entry, int Deadline);

/// <summary>A story visit, either from an earlier choice or on the day of a local observance.</summary>
public readonly record struct SagaVisit(int SourceEntry, int Region, int EarliestDay, int Festival = -1, int FromRegion = -1, string? Tide = null, int ViaRegion = -1, int Site = -1, ContentId? Activity = null, bool DepartAtNight = false, bool Wrestling = false);

/// <summary>
/// 사가: the story of the age. Beats of the saga are content: a world beat happens once when the first court meets its
/// conditions (the main storyline of the age: comets, waking towers, the shards drawing together), a court beat once to
/// each court of its cultures (the realms' arcs), a hero beat once to each played hero (a personal story). None is
/// random: each waits for a day, for other beats, for star shards held, lands, wars or renown. A beat writes the
/// chronicle, reveals lore to the codex and may post a story quest. Lore is also found by holding or standing in the
/// regions an entry names, or among the villages of a people. The seven star shards sit in the regions marked
/// <c>shard</c>; whoever holds the region keeps the shard.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Keys of hero keepers start here, so they sort after every court.</summary>
    public const int HeroKeeperBase = 1_000_000;

    /// <summary>The year of Strife a campaign opens in unless its age says otherwise.</summary>
    public const int FirstStrifeYear = 24;

    private int _strifeBase = FirstStrifeYear;
    private SagaChainDef[] _chainDefs = Array.Empty<SagaChainDef>();
    private bool[] _chainOff = Array.Empty<bool>();
    private ContentId? _era;
    private readonly List<int> _sagaChosen = new();
    private readonly List<SagaPending> _sagaPending = new();

    /// <summary>The year of Strife on the first day.</summary>
    public int StrifeBase => _strifeBase;

    /// <summary>The age this world opened in, or null for the default.</summary>
    public ContentId? SagaEra => _era;

    /// <summary>The stories of the saga, in id order.</summary>
    public IReadOnlyList<SagaChainDef> SagaChains => _chainDefs;

    /// <summary>Whether a story plays in this world.</summary>
    public bool ChainPlays(ContentId chain)
    {
        int i = SagaIndex(_chainDefs, chain, static d => d.Id);
        return i < 0 || !_chainOff[i];
    }

    /// <summary>Beats waiting for an answer, oldest first.</summary>
    public IReadOnlyList<SagaPending> SagaPendings => _sagaPending;

    /// <summary>The option chosen at an entry of the saga log; -1 when it had no choice or waits for one.</summary>
    public int SagaChosen(int entry) => entry >= 0 && entry < _sagaChosen.Count ? _sagaChosen[entry] : -1;

    /// <summary>The scene's passage, based on the keeper's earlier choice.</summary>
    public LocalizedText SagaNarration(int entryIndex)
    {
        SagaEntry entry = _sagaLog[entryIndex];
        SagaBeatDef beat = _beatDefs[entry.Beat];
        if (KeeperWitnessOnly(entry)) return WitnessAtTheGate;
        // The first day records a region, not a night at an inn. Tell the
        // rumour from that shore even when the journal is read years later.
        if (beat.Id.Value == "core:saga/h01_first_road")
            return (uint)entry.Region < (uint)RegionCount && IsSea(entry.Region) ? NewsBySea : NewsByRoad;
        return SagaRememberedPassage(entryIndex).Passage ?? beat.Text;
    }

    private static readonly LocalizedText NewsByRoad = new()
    {
        Ko = "{region}에 긴 길의 소문이 돌았다. “칠 년 흉년 끝에 쌀이 온대. 고개에 맥짐승이 나타나 길벗 연합이 호위꾼을 찾는다지.”",
        En = "Word reached {region} from the Long Road. “Rice at last, after seven lean years! A vein-beast holds the pass. The Gilbeot League needs guards.”",
    };

    private static readonly LocalizedText NewsBySea = new()
    {
        Ko = "{region}의 뱃사람들이 긴 길의 소식을 전했다. “산길에 맥짐승이 나와 쌀을 배로 돌린대. 길벗 연합이 노잡이를 구한다더군.”",
        En = "On the waters of {region}, sailors passed on news from the Long Road. “A vein-beast holds the pass. The rice goes by sea. Gilbeot needs rowers.”",
    };

    /// <summary>The settled entries whose choices shaped this passage or satisfied its choice conditions.</summary>
    public IEnumerable<int> SagaChoiceSources(int entryIndex)
    {
        SagaBeatDef beat = _beatDefs[_sagaLog[entryIndex].Beat];
        int remembered = SagaRememberedPassage(entryIndex).Source;
        if (remembered >= 0)
        {
            yield return remembered;
        }

        var seen = new HashSet<int> { remembered };
        foreach (SagaChoiceRef choice in beat.When.Chose.Concat(beat.When.ChoseAny))
        {
            int source = FindSagaChoiceSource(entryIndex, choice.Beat);
            if (source >= 0 && SagaChosen(source) == choice.Option && seen.Add(source))
            {
                yield return source;
            }
        }
    }

    private (int Source, LocalizedText? Passage) SagaRememberedPassage(int entryIndex)
    {
        SagaBeatDef beat = _beatDefs[_sagaLog[entryIndex].Beat];
        if (beat.RememberedChoice is { } memory)
        {
            int source = FindSagaChoiceSource(entryIndex, memory.Beat);
            int chosen = SagaChosen(source);
            foreach (SagaChoicePassage passage in memory.Passages)
            {
                if (passage.Option == chosen)
                {
                    return (source, passage.Text);
                }
            }
        }

        return (-1, null);
    }

    private int FindSagaChoiceSource(int entryIndex, ContentId source)
    {
        SagaEntry entry = _sagaLog[entryIndex];
        int beat = BeatIndex(source);
        bool personal = _beatDefs[entry.Beat].Scope == SagaScope.Hero;
        for (int earlier = entryIndex - 1; earlier >= 0; earlier--)
        {
            SagaEntry past = _sagaLog[earlier];
            if (past.Beat == beat && (personal ? past.Hero == entry.Hero : past.Court == entry.Court))
            {
                return earlier;
            }
        }

        return -1;
    }

    /// <summary>Whether an entry of the saga log still waits for its answer.</summary>
    public bool SagaWaits(int entry)
    {
        for (int i = 0; i < _sagaPending.Count; i++)
        {
            if (_sagaPending[i].Entry == entry)
            {
                return true;
            }
        }

        return false;
    }

    private LoreDef[] _loreDefs = Array.Empty<LoreDef>();
    private SagaBeatDef[] _beatDefs = Array.Empty<SagaBeatDef>();
    private readonly Dictionary<int, List<int>> _arrivalBeats = new();
    // A march finishes before the day's stories and encounters. Keep its arrival provisional until both are settled.
    private readonly List<(int Hero, int Region)> _sagaMarchArrivals = new();
    private int[][] _loreRegions = Array.Empty<int[]>();
    private int[] _lorePeople = Array.Empty<int>();
    private bool[] _worldBeats = Array.Empty<bool>();
    private readonly List<SagaKeeper> _keepers = new();
    private readonly List<SagaEntry> _sagaLog = new();
    private readonly Dictionary<int, SagaRoadMeal> _sagaRoadMeals = new();

    /// <summary>The kitchen serving travelers today, including customs inherited from earlier ages.</summary>
    public SagaRoadMeal? RoadMealAt(int region) => _sagaRoadMeals.GetValueOrDefault(region) ?? AgeRoadMealAt(region);

    private bool HasWitnessedKitchenShortage(int hero, int region, IReadOnlyList<ContentId> kitchens)
    {
        if (!_sagaRoadMeals.TryGetValue(region, out SagaRoadMeal? active) || HasRoadMealGrain(region, active))
        {
            return false;
        }

        foreach (ContentId kitchen in kitchens)
        {
            int beat = BeatIndex(kitchen);
            int witnessed = LatestHeroSagaEntry(beat, hero);
            if (witnessed >= 0 && _sagaLog[witnessed].Region == region && ReferenceEquals(active, _beatDefs[beat].AnnalsEcho?.RoadMeal))
            {
                return true;
            }
        }

        return false;
    }

    private void RememberSagaRoadMeal(int beat, int region)
    {
        if (_beatDefs[beat] is { OpensRoadKitchen: true, AnnalsEcho.RoadMeal: { } meal } && HasTown(region))
        {
            _sagaRoadMeals[region] = meal;
        }
    }

    /// <summary>The codex's entries, in id order; lore indices refer to this list.</summary>
    public IReadOnlyList<LoreDef> LoreDefs => _loreDefs;

    /// <summary>Beats of the saga, in id order; beat indices refer to this list.</summary>
    public IReadOnlyList<SagaBeatDef> SagaBeats => _beatDefs;

    /// <summary>Every beat that happened, oldest first.</summary>
    public IReadOnlyList<SagaEntry> SagaLog => _sagaLog;

    /// <summary>Outstanding visits inferred from the hero's past scenes and the current story content.</summary>
    public IEnumerable<SagaVisit> PromisedSagaVisits(int heroId)
    {
        if (CharacterById(heroId) is not { IsAlive: true } hero)
        {
            yield break;
        }

        HashSet<(int Source, int Region)>? ringVisits = null;
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            SagaCondition when = beat.When;
            if (!beat.PromisedVisit || beat.Scope != SagaScope.Hero || !Fits(beat, hero.Culture)
                || when.MapRegions.Any(place => !_regionIndex.ContainsKey(place))
                || (beat.Chain is { } chain && !ChainPlays(chain)) || BeatHappened(b, -1, heroId))
            {
                continue;
            }

            int region = -1;
            if (when.Reach.Count == 1)
            {
                if (!_regionIndex.TryGetValue(when.Reach[0], out region))
                {
                    continue;
                }
            }
            else if (when.Reach.Count != 0 || when.AfterDays.Count != 1 || !when.AfterDays[0].SameRegion)
            {
                continue;
            }

            if (when.WrestlingWon.HasValue)
            {
                ContentId invitation = when.After[0];
                int invitationEntry = LatestHeroSagaEntry(BeatIndex(invitation), heroId);
                if (invitationEntry >= 0 && region >= 0 && ChampionOf(region) >= 0
                    && SagaChosen(invitationEntry) == when.Chose[0].Option && !StoryWrestlingResolved(heroId, invitation)
                    && (ringVisits ??= new()).Add((invitationEntry, region)))
                {
                    int start = WrestlingOf(heroId)?.LastDay == Day ? Day + 1 : Day;
                    yield return new SagaVisit(invitationEntry, region, start + DaysToCockpit(region, start), Wrestling: true);
                }

                continue;
            }

            if (when.TideSurvey is { } tide && when.After.Count == 1)
            {
                int surveyEntry = LatestHeroSagaEntry(BeatIndex(when.After[0]), heroId);
                if (surveyEntry >= 0)
                {
                    yield return new SagaVisit(surveyEntry, region, Day, Tide: tide);
                }
                continue;
            }

            if (when.PerformedActivity is { } activity && when.After.Count == 1)
            {
                int entry = LatestHeroSagaEntry(BeatIndex(when.After[0]), heroId);
                if (entry >= 0 && (when.Chose.Count == 0 || SagaChosen(entry) == when.Chose[0].Option))
                {
                    SagaEntry invitation = _sagaLog[entry];
                    int destination = region >= 0 ? region : invitation.Region;
                    int earliest = region >= 0 ? Day : invitation.Day + when.AfterDays[0].Days;
                    if (destination >= 0)
                    {
                        yield return new SagaVisit(entry, destination, earliest, Activity: activity);
                    }
                }
                continue;
            }

            if (when.VisitedLandmarks.Count == 1 && when.After.Count == 1)
            {
                int entry = LatestHeroSagaEntry(BeatIndex(when.After[0]), heroId);
                if (entry >= 0)
                {
                    int site = SitesIn(region).FirstOrDefault(id => LandmarkOf(_sites[id])?.Id == when.VisitedLandmarks[0], -1);
                    if (site >= 0)
                    {
                        yield return new SagaVisit(entry, region, Day, Site: site);
                    }
                }
                continue;
            }

            if (when.LocalFestival is { } observance && when.After.Count == 1)
            {
                int sourceBeat = BeatIndex(when.After[0]);
                int entry = LatestHeroSagaEntry(sourceBeat, heroId);
                if (entry >= 0 && NextLocalObservance(region, observance) is { } date)
                {
                    yield return new SagaVisit(entry, region, date.Day, date.Festival);
                }
                continue;
            }

            if ((when.AfterAny.Count > 0 || when.ChoseAny.Count > 0) && when.AfterDays.Count == 0)
            {
                int invitationEntry = -1;
                foreach (ContentId invitation in when.AfterAny)
                {
                    invitationEntry = Math.Max(invitationEntry, LatestHeroSagaEntry(BeatIndex(invitation), heroId));
                }

                foreach (SagaChoiceRef choice in when.ChoseAny)
                {
                    int entry = LatestHeroSagaEntry(BeatIndex(choice.Beat), heroId);
                    if (entry >= 0 && SagaChosen(entry) == choice.Option)
                    {
                        invitationEntry = Math.Max(invitationEntry, entry);
                    }
                }

                if (invitationEntry >= 0)
                {
                    int? date = when.Season is { } seasonOfVisit
                        ? NextSagaSeasonDay(seasonOfVisit, Day) : _sagaLog[invitationEntry].Day;
                    if (date is { } earliest)
                    {
                        yield return new SagaVisit(invitationEntry, region, earliest);
                    }
                }
                continue;
            }

            if (when.AfterDays.Count != 1 || (when.Chose.Count != 1 && (when.ArriveFrom is null || when.Chose.Count != 0)))
            {
                continue;
            }

            SagaDelayRef delay = when.AfterDays[0];
            int source = BeatIndex(delay.Beat);
            int? option = when.Chose.Count == 1 ? when.Chose[0].Option : null;
            if (source < 0 || _beatDefs[source].Scope != SagaScope.Hero || (option.HasValue && delay.Beat != when.Chose[0].Beat))
            {
                continue;
            }

            int sourceEntry = LatestHeroSagaEntry(source, heroId);
            if (sourceEntry >= 0 && (!option.HasValue || SagaChosen(sourceEntry) == option.Value))
            {
                SagaEntry entry = _sagaLog[sourceEntry];
                if (region < 0 && delay.SameRegion)
                {
                    region = entry.Region;
                }
                if (region >= 0 && (!delay.SameRegion || entry.Region == region))
                {
                    int from = -1;
                    int via = -1;
                    if (when.ArriveFrom is { } origin)
                    {
                        if (!_regionIndex.TryGetValue(origin, out from))
                        {
                            continue;
                        }
                        if (when.ArriveViaSea is { } sea)
                        {
                            if (!_regionIndex.TryGetValue(sea, out via) || !LinksOf(from).Contains(via) || !LinksOf(via).Contains(region))
                            {
                                continue;
                            }
                        }
                        else if (WayBetween(from, region) < 0 && SeasonalCrossingSeason(from, region) is null)
                        {
                            continue;
                        }
                    }
                    int earliest = entry.Day + delay.Days;
                    if (when.Season is { } season)
                    {
                        if (when.After.Any(before => !BeatHappened(BeatIndex(before), hero.Faction, heroId))
                            || NextSagaSeasonDay(season, Math.Max(Day, earliest)) is not { } date)
                        {
                            continue;
                        }
                        earliest = date;
                        if (when.After.Count == 1 && LatestHeroSagaEntry(BeatIndex(when.After[0]), heroId) is >= 0 and var invitation)
                        {
                            sourceEntry = invitation;
                        }
                    }
                    yield return new SagaVisit(sourceEntry, region, earliest, FromRegion: from, ViaRegion: via,
                        DepartAtNight: when.DepartAtNight);
                }
            }
        }
    }

    public bool CanPerformSagaActivity(int heroId, SagaVisit visit) => visit.Activity is { } activity
        && _content.TryGetActivity(activity, out ActivityDef? def) && def is not null
        && CharacterById(heroId) is { IsAlive: true } hero && ActivityObstacle(hero, def) is null;

    public bool CanWrestleSagaVisit(int heroId, SagaVisit visit) => visit.Wrestling && Day >= visit.EarliestDay
        && CharacterById(heroId) is { IsAlive: true } hero && AtRestForSaga(hero) && LocationOf(hero) == visit.Region
        && WrestleObstacle(hero) is null;

    public bool CanVisitSagaLandmark(int heroId, SagaVisit visit) => visit.Site >= 0
        && CharacterById(heroId) is { IsAlive: true } hero && ExploreObstacle(hero, visit.Site) is null;

    public bool CanSurveySagaVisit(int heroId, SagaVisit visit) => visit.Tide is { } tide
        && CharacterById(heroId) is { } hero && AtRestForSaga(hero) && LocationOf(hero) == visit.Region
        && TideAllows(tide, Tick) && SearchObstacle(hero) is null;

    private int? NextSagaSeasonDay(string id, int fromDay)
    {
        if (Calendar is not { } calendar || calendar.IndexOf(id) is not (>= 0 and var index))
        {
            return null;
        }

        int yearDay = (_daysBeforeStart + fromDay) % calendar.YearDays;
        int start = 0;
        for (int s = 0; s < index; s++)
        {
            start += calendar.Seasons[s].Days;
        }

        if (yearDay >= start && yearDay < start + calendar.Seasons[index].Days)
        {
            return fromDay;
        }
        return fromDay + (start - yearDay + calendar.YearDays) % calendar.YearDays;
    }

    private int LatestHeroSagaEntry(int beat, int hero) => BeatHappened(beat, -1, hero)
        ? _sagaLog.FindLastIndex(entry => entry.Hero == hero && entry.Beat == beat)
        : -1;

    private SagaEntry? CurrentRegionalSagaOutcome(ContentId charter, int site, int beforeDay)
    {
        int choice = BeatIndex(charter);
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry result = _sagaLog[i];
            if (result.Day >= beforeDay || _beatDefs[result.Beat].AnnalsEcho?.Beat != charter)
            {
                continue;
            }

            if (_beatDefs[choice].Scope == SagaScope.Court)
            {
                if (result.Region == site && ValidFaction(result.Court) && _regions[site].Owner == result.Court)
                {
                    return result;
                }
                continue;
            }

            // The hero made the choice in its home town even when its outcome was witnessed elsewhere.
            int origin = LatestHeroSagaEntry(choice, result.Hero);
            if (origin >= 0 && origin < i && _sagaLog[origin].Region == site)
            {
                return result;
            }
        }

        return null;
    }

    /// <summary>The year of Strife today (the campaign opens in the 24th).</summary>
    public int StrifeYear => StrifeYearOf(Day);

    /// <summary>The year of Strife for any campaign day, changing at the calendar's new year.</summary>
    public int StrifeYearOf(int day) => _strifeBase + YearOf(day) - YearOf(0);

    public bool WorldBeatHappened(int beat) => beat >= 0 && beat < _worldBeats.Length && _worldBeats[beat];

    /// <summary>Whether the beat happened to the court (or, for a world beat, in the world).</summary>
    public bool BeatHappened(int beat, int court, int hero = -1)
    {
        if (beat < 0 || beat >= _beatDefs.Length)
        {
            return false;
        }

        if (_beatDefs[beat].Scope == SagaScope.World)
        {
            return _worldBeats[beat];
        }

        SagaKeeper? keeper = _beatDefs[beat].Scope == SagaScope.Hero ? KeeperOf(HeroKeeperBase + hero) : KeeperOf(court);
        return keeper is not null && keeper.Beats[beat];
    }

    public int LoreIndex(ContentId id) => SagaIndex(_loreDefs, id, static d => d.Id);

    public int BeatIndex(ContentId id) => SagaIndex(_beatDefs, id, static d => d.Id);

    // InitSaga copies all three tables in ContentDatabase's unique ContentId
    // order. A prerequisite lookup can use that order without changing the
    // sequence in which beats and their effects are evaluated.
    private static int SagaIndex<T>(T[] defs, ContentId id, Func<T, ContentId> key)
    {
        int lo = 0;
        int hi = defs.Length - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            int order = key(defs[mid]).CompareTo(id);
            if (order == 0)
            {
                return mid;
            }

            if (order < 0)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return -1;
    }

    /// <summary>
    /// Whether the court or the hero knows the lore. A hero knows what they found and what the court they serve knows; a
    /// hero not yet followed by the saga knows the lore of their culture and the common lore.
    /// </summary>
    public bool KnowsLore(int lore, int court, int hero = -1)
    {
        if (lore < 0 || lore >= _loreDefs.Length)
        {
            return false;
        }

        if (court >= 0 && KeeperOf(court) is { } courtKeeper && courtKeeper.Lore[lore])
        {
            return true;
        }

        if (court >= 0 && TellsOwnFaith(_loreDefs[lore], FaithOfFaction(court)))
        {
            return true;
        }

        if (hero >= 0 && CharacterById(hero) is { } believer && TellsOwnFaith(_loreDefs[lore], FaithOf(believer)))
        {
            return true;
        }

        if (hero < 0)
        {
            return false;
        }

        if (KeeperOf(HeroKeeperBase + hero) is { } heroKeeper)
        {
            return heroKeeper.Lore[lore];
        }

        return CharacterById(hero) is { } person && KnownFromStart(_loreDefs[lore], person.Culture);
    }

    /// <summary>Lore entries the court or hero knows.</summary>
    public int LoreKnownCount(int court, int hero = -1)
    {
        int count = 0;
        for (int i = 0; i < _loreDefs.Length; i++)
        {
            count += KnowsLore(i, court, hero) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Star shards the court keeps: regions marked as a shard's resting place that it holds.</summary>
    public int ShardsHeld(int faction)
    {
        int count = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            count += _regionData[r].Shard && _regions[r].Owner == faction && faction >= 0 ? 1 : 0;
        }

        return count;
    }

    /// <summary>Regions of this map that keep a star shard, in index order.</summary>
    public IReadOnlyList<int> ShardRegions()
    {
        var shards = new List<int>();
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regionData[r].Shard)
            {
                shards.Add(r);
            }
        }

        return shards;
    }

    private SagaKeeper? KeeperOf(int key)
    {
        int lo = 0;
        int hi = _keepers.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int k = _keepers[mid].Key;
            if (k == key)
            {
                return _keepers[mid];
            }

            if (k < key)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    private bool KnownFromStart(LoreDef lore, ContentId culture) =>
        lore.Known || lore.Cultures.Contains(culture)
        || (_era is { } era && _content.TryGetSagaEra(era, out SagaEraDef? def) && def!.Lore.Contains(lore.Id));

    /// <summary>Reads the story content and opens a keeper for every court with the lore it knows from the start.</summary>
    private void InitSaga(CampaignSetup setup)
    {
        _loreDefs = _content.Lore.ToArray();
        _beatDefs = _content.Saga.ToArray();
        _chainDefs = _content.SagaChains.ToArray();
        _chainOff = new bool[_chainDefs.Length];
        SagaEraDef? era = setup.SagaEra is { } eraId && _content.TryGetSagaEra(eraId, out SagaEraDef? named) ? named : null;
        _era = era?.Id;
        _strifeBase = era?.Year ?? FirstStrifeYear;
        for (int i = 0; i < _chainDefs.Length; i++)
        {
            ContentId chain = _chainDefs[i].Id;
            bool quiet = !_chainDefs[i].Default || (era is not null && era.Quiet.Contains(chain));
            _chainOff[i] = (quiet && !setup.SagaOn.Contains(chain)) || setup.SagaOff.Contains(chain);
        }

        _worldBeats = new bool[_beatDefs.Length];
        // Only unconditional discoveries run on arrival. Keep choices and dated stories on their usual schedule.
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.Scope != SagaScope.Hero || beat.Options.Count != 0 || beat.When.Reach.Count == 0
                || beat.When != new SagaCondition { Reach = beat.When.Reach })
            {
                continue;
            }

            foreach (ContentId id in beat.When.Reach)
            {
                if (!_regionIndex.TryGetValue(id, out int r))
                {
                    continue;
                }

                if (!_arrivalBeats.TryGetValue(r, out List<int>? beats))
                {
                    beats = new List<int>();
                    _arrivalBeats.Add(r, beats);
                }
                beats.Add(b);
            }
        }

        _loreRegions = new int[_loreDefs.Length][];
        _lorePeople = new int[_loreDefs.Length];
        for (int i = 0; i < _loreDefs.Length; i++)
        {
            var regions = new List<int>();
            foreach (ContentId id in _loreDefs[i].Regions)
            {
                if (_regionIndex.TryGetValue(id, out int r))
                {
                    regions.Add(r);
                }
            }

            regions.Sort();
            _loreRegions[i] = regions.ToArray();
            _lorePeople[i] = _loreDefs[i].People is { } people ? PeopleIndex(people) : -1;
        }

        _keepers.Clear();
        _sagaLog.Clear();
        _sagaRoadMeals.Clear();
        _sagaChosen.Clear();
        _sagaPending.Clear();
        for (int f = 0; f < _factions.Length; f++)
        {
            _keepers.Add(NewKeeper(f, _factions[f].Culture));
        }
    }

    private SagaKeeper NewKeeper(int key, ContentId culture)
    {
        var keeper = new SagaKeeper(key, _loreDefs.Length, _beatDefs.Length);
        for (int i = 0; i < _loreDefs.Length; i++)
        {
            keeper.Lore[i] = KnownFromStart(_loreDefs[i], culture);
        }

        return keeper;
    }

    private void AddKeeper(SagaKeeper keeper)
    {
        int at = 0;
        while (at < _keepers.Count && _keepers[at].Key < keeper.Key)
        {
            at++;
        }

        _keepers.Insert(at, keeper);
    }

    // ---------------------------------------------------------------- daily

    private void SagaDaily()
    {
        if (_beatDefs.Length == 0 && _loreDefs.Length == 0)
        {
            return;
        }

        for (int i = 0; i < _heroes.Count; i++)
        {
            if (KeeperOf(HeroKeeperBase + _heroes[i]) is null && CharacterById(_heroes[i]) is { } hero)
            {
                AddKeeper(NewKeeper(HeroKeeperBase + hero.Id, hero.Culture));
            }
        }

        var held = new int[_factions.Length];
        for (int r = 0; r < _regions.Length; r++)
        {
            if (ValidFaction(_regions[r].Owner))
            {
                held[_regions[r].Owner]++;
            }
        }

        int fallen = 0;
        for (int f = 0; f < _factions.Length; f++)
        {
            fallen += held[f] == 0 ? 1 : 0;
        }

        DiscoverLore();

        // Choices left unanswered take their default; oldest first so the log reads in order.
        for (int i = 0; i < _sagaPending.Count;)
        {
            if (_sagaPending[i].Deadline <= Day)
            {
                SagaPending due = _sagaPending[i];
                _sagaPending.RemoveAt(i);
                ApplySagaChoice(due.Entry, NaturalSagaChoice(_sagaLog[due.Entry]));
            }
            else
            {
                i++;
            }
        }

        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.When.TideSurvey is not null || beat.When.EscortedReliefFrom is not null || beat.When.DeliveredReliefFor is not null
                || beat.When.PerformedActivity is not null || beat.When.PilgrimAccount is not null || beat.When.CrossTraditionPilgrimage
                || beat.When.WrestlingWon.HasValue
                || beat.When.GuestShrinePilgrimage.Count > 0
                || (beat.Chain is { } chain && !ChainPlays(chain)))
            {
                continue;
            }

            switch (beat.Scope)
            {
                case SagaScope.World:
                    if (!_worldBeats[b])
                    {
                        TryWorldBeat(b, held, fallen);
                    }

                    break;
                case SagaScope.Court:
                    for (int f = 0; f < _factions.Length; f++)
                    {
                        SagaKeeper keeper = KeeperOf(f)!;
                        if (!keeper.Beats[b] && held[f] > 0 && RulerOf(f) is not null && Fits(beat, _factions[f].Culture)
                            && (!_factions[f].Minor || !beat.Options.Any(option => option.CourtSuccession.HasValue || option.CourtRegency.HasValue))
                            && (!beat.When.UnsettledSuccession || InheritedSuccession(_factions[f].Culture) is null)
                            && Meets(beat, f, null, fallen, out int region)
                            && CanStartSagaHardship(beat, b, region))
                        {
                            FireBeat(b, f, null, region);
                        }
                    }

                    break;
                case SagaScope.Hero:
                    for (int i = 0; i < _heroes.Count; i++)
                    {
                        Character? hero = CharacterById(_heroes[i]);
                        SagaKeeper? keeper = KeeperOf(HeroKeeperBase + _heroes[i]);
                        if (hero is { IsAlive: true } && keeper is not null && !keeper.Beats[b] && Fits(beat, hero.Culture)
                            && Meets(beat, ServiceOf(hero), hero, fallen, out int region)
                            && (beat.When.Reach.Count == 0 || StandingForDailySaga(hero, b))
                            && CanStartSagaHardship(beat, b, region)
                            && TrySagaSubject(beat.When, hero, region, out int subject))
                        {
                            RecordSagaBeat(b, ServiceOf(hero), hero, region, subject);
                        }
                    }

                    break;
            }
        }
    }

    private void RecordTideSurvey(Character hero)
    {
        int court = ServiceOf(hero);
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.When.TideSurvey is { } tide && TideAllows(tide, Tick)
                && !BeatHappened(b, court, hero.Id) && Fits(beat, hero.Culture)
                && (beat.Chain is not { } chain || ChainPlays(chain))
                && Meets(beat, court, hero, 0, out int region))
            {
                FireBeat(b, court, hero, region);
            }
        }
    }

    private static bool Fits(SagaBeatDef beat, ContentId culture) => beat.Cultures.Count == 0 || beat.Cultures.Contains(culture);

    private void RecordEscortedRelief(Character hero, int from, int to)
    {
        ContentId origin = _regionData[from].Id;
        int court = ServiceOf(hero);
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.When.EscortedReliefFrom == origin && !BeatHappened(b, court, hero.Id)
                && Fits(beat, hero.Culture) && (beat.Chain is not { } chain || ChainPlays(chain))
                && Meets(beat, court, hero, 0, out int region) && region == to)
            {
                FireBeat(b, court, hero, to);
            }
        }
    }

    private void RecordPublicRelief(Character hero, int destination, ContentId hardship)
    {
        int court = ServiceOf(hero);
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.When.DeliveredReliefFor == hardship && !BeatHappened(b, court, hero.Id)
                && Fits(beat, hero.Culture) && (beat.Chain is not { } chain || ChainPlays(chain))
                && Meets(beat, court, hero, 0, out int region) && region == destination)
            {
                FireBeat(b, court, hero, destination);
            }
        }
    }

    private void RecordCrossTraditionPilgrimage(Character hero, int shrine)
    {
        int faith = FaithOf(hero);
        int local = FaithOfRegion(shrine);
        if (PublicPilgrimageFaith(faith) && local >= 0 && !_faithDefs[local].Secret && !IsSea(shrine)
            && _faithFamily[faith] != _faithFamily[local])
        {
            RecordHeroSagaAt(hero, shrine, when => when.CrossTraditionPilgrimage);
        }
    }

    private void RecordGuestShrinePilgrimage(Character hero, int site)
    {
        foreach (GuestShrine shrine in SagaGuestShrinesOf(FaithOf(hero)))
        {
            if (shrine.Site == site && GuestShrineIsOpen(shrine))
            {
                ContentId outcome = _beatDefs[shrine.Outcome].Id;
                RecordHeroSagaAt(hero, site, when => when.GuestShrinePilgrimage.Contains(outcome));
            }
        }
    }

    private bool StoryWrestlingResolved(int hero, ContentId invitation) => _sagaLog.Any(entry =>
        entry.Hero == hero && _beatDefs[entry.Beat].When is { WrestlingWon: not null } fought && fought.After[0] == invitation);

    private void RecordStoryWrestling(Character hero, int region, bool won) =>
        RecordHeroSagaAt(hero, region, when => when.WrestlingWon == won && !StoryWrestlingResolved(hero.Id, when.After[0]));

    private void RecordPilgrimAccount(Character hero, Character pilgrim, PilgrimAccountOffer offer, PilgrimAccountReception reception) =>
        RecordHeroSagaAt(hero, offer.Meeting, when => when.PilgrimAccount == reception, pilgrim.Id, storyRegion: offer.Shrine);

    private void RecordHeroSagaAt(Character hero, int meeting, Func<SagaCondition, bool> matches, int subject = -1, int? storyRegion = null)
    {
        int court = ServiceOf(hero);
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            if (matches(_beatDefs[b].When))
            {
                RecordHeroBeatAt(b, hero, court, meeting, subject, storyRegion);
            }
        }
    }

    private void RecordHeroBeatAt(int b, Character hero, int court, int meeting, int subject = -1, int? storyRegion = null)
    {
        SagaBeatDef beat = _beatDefs[b];
        if (!BeatHappened(b, court, hero.Id)
            && Fits(beat, hero.Culture) && (beat.Chain is not { } chain || ChainPlays(chain))
            && Meets(beat, court, hero, 0, out int region) && region == meeting)
        {
            int keeper = HeroKeeperBase + hero.Id;
            if (KeeperOf(keeper) is null)
            {
                AddKeeper(NewKeeper(keeper, hero.Culture));
            }
            RecordSagaBeat(b, court, hero, storyRegion ?? meeting, subject);
        }
    }

    private void RecordArrivalBeats(Character hero, int destination)
    {
        if (!_arrivalBeats.TryGetValue(destination, out List<int>? beats) || !AtRestForSaga(hero))
        {
            return;
        }

        int court = ServiceOf(hero);
        foreach (int beat in beats)
        {
            RecordHeroBeatAt(beat, hero, court, destination);
        }
    }

    private void SettleSagaMarchArrivals()
    {
        foreach ((int id, int region) in _sagaMarchArrivals)
        {
            if (IsHero(id) && CharacterById(id) is { } hero && ArmyById(hero.Army) is { State: ArmyState.Idle } army
                && army.General == id && army.Node == region)
            {
                RecordArrivalBeats(hero, region);
            }
        }
        _sagaMarchArrivals.Clear();
    }

    private int ReadyStoryActivity(Character hero, ContentId activity, out int subject)
    {
        subject = -1;
        if (!IsHero(hero.Id))
        {
            return -1;
        }

        int court = ServiceOf(hero);
        for (int b = 0; b < _beatDefs.Length; b++)
        {
            SagaBeatDef beat = _beatDefs[b];
            if (beat.When.PerformedActivity == activity && !BeatHappened(b, court, hero.Id)
                && Fits(beat, hero.Culture) && (beat.Chain is not { } chain || ChainPlays(chain))
                && Meets(beat, court, hero, 0, out int region)
                && TrySagaSubject(beat.When, hero, region, out subject))
            {
                return b;
            }
        }

        return -1;
    }

    private void TryWorldBeat(int b, int[] held, int fallen)
    {
        SagaBeatDef beat = _beatDefs[b];
        if (beat.When.Victory || beat.When.VictoryKind.HasValue)
        {
            if (_victor >= 0 && Meets(beat, _victor, null, fallen, out int won))
            {
                FireBeat(b, _victor, null, won);
            }

            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            if (held[f] > 0 && Fits(beat, _factions[f].Culture) && Meets(beat, f, null, fallen, out int region))
            {
                FireBeat(b, f, null, region);
                return;
            }
        }
    }

    /// <summary>Whether every condition of the beat holds today for the court (and the hero, for a hero beat); the region the beat names comes out.</summary>
    private bool Meets(SagaBeatDef beat, int f, Character? hero, int fallen, out int region)
    {
        SagaCondition when = beat.When;
        region = hero is not null ? LocationOf(hero) : ValidFaction(f) ? CapitalOf(f) : -1;
        if (Day < when.MinDay || (when.MaxDay >= 0 && Day > when.MaxDay) || fallen < when.Fallen
            || (when.Season is { } season && CurrentSeason?.Id != season)
            || (when.UnderRegency && RegencyOf(f) is not { Regent: >= 0 })
            || (when.RulerAfterRegency is { } since && !RulerCrownedAfterRegency(f, since))
            || (when.RulerFaith is { } rulerFaith && (RulerOf(f) is not { } reigning || FaithOf(reigning) != FaithIndexOf(rulerFaith)))
            || (when.Victory && _victor < 0) || (when.BeforeVictory && _victor >= 0)
            || (when.VictoryKind is { } won && (_victor < 0 || _victoryKind != won))
            || (when.MapRegions.Count > 0 && when.MapRegions.Any(place => !_regionIndex.ContainsKey(place))))
        {
            return false;
        }

        for (int i = 0; i < when.After.Count; i++)
        {
            int prior = BeatIndex(when.After[i]);
            if (!BeatHappened(prior, f, hero?.Id ?? -1))
            {
                return false;
            }
        }

        if (when.AfterAny.Count > 0 && !when.AfterAny.Any(before => BeatHappened(BeatIndex(before), f, hero?.Id ?? -1)))
        {
            return false;
        }

        foreach (SagaDelayRef delay in when.AfterDays)
        {
            if (!SagaDelayMet(BeatIndex(delay.Beat), f, hero?.Id ?? -1, delay.Days, delay.SameRegion ? region : null))
            {
                return false;
            }
        }

        if (when.Chose.Count > 0 || when.ChoseAny.Count > 0 || when.BeforeChoice is not null)
        {
            SagaKeeper? keeper = hero is not null ? KeeperOf(HeroKeeperBase + hero.Id) : KeeperOf(f);
            int pending = when.BeforeChoice is { } question ? BeatIndex(question) : -1;
            if (keeper is null || (pending >= 0 && keeper.Choices[pending] >= 0)
                || !when.Chose.All(MadeChoice) || (when.ChoseAny.Count > 0 && !when.ChoseAny.Any(MadeChoice)))
            {
                return false;
            }

            bool MadeChoice(SagaChoiceRef choice)
            {
                int prior = BeatIndex(choice.Beat);
                return prior >= 0 && keeper.Choices[prior] == choice.Option;
            }
        }

        if (when.SponsoredWorkVictory is { } victoryDesign
            && (hero is null || _victoryKind != VictoryKind.Heavenspire || _victor != SagaSponsorOf(hero.Id, victoryDesign)))
        {
            return false;
        }

        if (when.SponsoredConstruction is { } design)
        {
            f = hero is not null ? SagaSponsorOf(hero.Id, design) : -1;
            if (!BuildingWorkAt(f, region)
                || (when.ConstructionProgressDays > 0 && ConstructionProgressDays(f, region) < when.ConstructionProgressDays))
            {
                return false;
            }
        }

        if (when.SponsoredWonder is { } work)
        {
            f = hero is not null ? SagaSponsorOf(hero.Id, work) : -1;
            if (!CompletedWorkAt(f, region))
            {
                return false;
            }
        }

        if (when.AtRest && !AtRestForSaga(hero))
        {
            return false;
        }

        int witness = hero?.Id ?? -1;
        if ((when.KnowsAny.Count > 0 && !when.KnowsAny.Any(id => KnowsLore(LoreIndex(id), f, witness)))
            || when.KnowsAll.Any(id => !KnowsLore(LoreIndex(id), f, witness))
            || when.KnowsNone.Any(id => KnowsLore(LoreIndex(id), f, witness)))
        {
            return false;
        }

        bool needsCourt = when.Shards > 0 || when.Holds.Count > 0 || when.LostSeat || when.Wonder || when.AtWar || when.People is not null
            || (hero is null && when.Reach.Count > 0);
        if (needsCourt && !ValidFaction(f))
        {
            return false;
        }

        if (when.Shards > 0 && ShardsHeld(f) < when.Shards)
        {
            return false;
        }

        for (int i = 0; i < when.Holds.Count; i++)
        {
            if (!_regionIndex.TryGetValue(when.Holds[i], out int r) || _regions[r].Owner != f)
            {
                return false;
            }

            region = i == 0 ? r : region;
        }

        if (when.Reach.Count > 0 && !Reaches(when.Reach, f, hero, ref region))
        {
            return false;
        }

        if (when.ClosedSeasonalCrossingTo is { } shore
            && (!_regionIndex.TryGetValue(shore, out int otherBank) || SeasonalCrossingDaysUntilOpen(region, otherBank) is not > 0))
        {
            return false;
        }

        if (when.ArriveFrom is { } origin && (hero is null || !ArrivedForSaga(hero.Id, region, origin, when.ArriveViaSea, when.AfterDays[0], when.DepartAtNight)))
        {
            return false;
        }

        if (when.DeliveredStoryQuest is { } quest && (hero is null || !DeliveredStoryQuest(hero.Id, quest, region)))
        {
            return false;
        }

        if (when.HeardCourtOutcome is { } account && !CourtOutcomeRecorded(account))
        {
            return false;
        }

        if (when.ReadInscription is { } inscription && (hero is null || !ReadAgeInscription(hero, region, inscription, when.InscriptionChoiceGroup)))
        {
            return false;
        }

        if (when.ObservanceNotice is { } notice && (hero is null || !KnowsObservance(hero, region, notice)))
        {
            return false;
        }

        if (when.VisitMemorial.Count > 0
            && (hero is null || !VisitedAgeMemorial(hero, region, when.VisitMemorial, when.MemorialPrayer, when.MemorialTended)))
        {
            return false;
        }

        if (when.WartimeFoodFrom is { } foodRoad
            && (!_regionIndex.TryGetValue(foodRoad, out int supply) || (uint)region >= (uint)_regions.Length
                || TradeWarClosureBetween(supply, region) != WartimeTradeClosure.HostileCourts || !MarketFoodAt(region).InCrisis))
        {
            return false;
        }

        if (when.RoadMealShortage && (!HasTown(region) || AgeRoadMealAt(region) is not { } kitchen
            || HasRoadMealGrain(region, kitchen)))
        {
            return false;
        }

        if (when.ShortageAtRoadKitchen.Count > 0
            && (hero is null || !HasTown(region) || !HasWitnessedKitchenShortage(hero.Id, region, when.ShortageAtRoadKitchen)))
        {
            return false;
        }

        if (when.VisitedLandmarks.Count > 0 && (hero is null || !VisitedSagaLandmarks(hero.Id, when.VisitedLandmarks)))
        {
            return false;
        }

        if ((when.LocalFestival is { } festival && !FestivalToday(region, festival, CampaignEventKind.FestivalKept))
            || (when.MissedLocalFestival is { } missed && !FestivalToday(region, missed, CampaignEventKind.LocalObservanceMissed)))
        {
            return false;
        }

        if (when.Hardship is { } hardship && !SuffersHardship(region, hardship))
        {
            return false;
        }

        if (when.LostSeat && !LostSeat(f))
        {
            return false;
        }

        if (when.Wonder && (f >= _factionRealm.Length || _factionRealm[f].WonderDay < 0))
        {
            return false;
        }

        if ((when.AtWar && !AtWarWithLiving(f))
            || (when.AtWarWithSeat is { } seat && SagaWarOpponent(f, seat) < 0))
        {
            return false;
        }

        if (when.People is { } people && Standing(f, PeopleIndex(people)) < when.Standing)
        {
            return false;
        }

        if ((when.HallWon is { } hall && (hero is null || HallChallengeOf(hero.Id, hall) is not { Won: true }))
            || (when.HallLost is { } loss && (hero is null || HallChallengeOf(hero.Id, loss) is not { Won: false })))
        {
            return false;
        }

        if (when.Nemesis && (hero is null || hero.Nemesis < 0 || CharacterById(hero.Nemesis) is not { IsAlive: true }))
        {
            return false;
        }

        if (when.Fame > 0 || when.Posts.Count > 0)
        {
            if (hero is null || hero.Fame < when.Fame)
            {
                return false;
            }

            if (when.Posts.Count > 0 && !when.Posts.Contains(PostName(hero.Post)))
            {
                return false;
            }
        }

        return true;
    }

    private bool AtRestForSaga(Character? hero) =>
        hero is { IsAlive: true, TravelTo: < 0, HeldBy: < 0 } && !IsJailed(hero)
        && ArmyById(hero.Army) is not ({ IsAlive: true, Node: < 0 } or { IsAlive: true, State: ArmyState.InBattle });

    // LocationOf uses the nearer end of a link. Even a real node can be a waypoint on a longer march.
    private bool StandingForDailySaga(Character hero, int beat = -1)
    {
        if (!AtRestForSaga(hero))
        {
            return false;
        }

        if (hero.Follows >= 0)
        {
            return CharacterById(hero.Follows) is { Follows: < 0 } leader && StandingForDailySaga(leader, beat);
        }

        if (hero.Army < 0 || ArmyById(hero.Army) is not { IsAlive: true } army)
        {
            return true;
        }

        // On a midnight arrival only the discoveries await the encounter check. Dated choices still run today.
        return army.State == ArmyState.Idle && (!_sagaMarchArrivals.Contains((hero.Id, army.Node))
            || (beat >= 0 && !_arrivalBeats[army.Node].Contains(beat)));
    }

    private bool Reaches(IReadOnlyList<ContentId> places, int f, Character? hero, ref int region)
    {
        for (int i = 0; i < places.Count; i++)
        {
            if (!_regionIndex.TryGetValue(places[i], out int r))
            {
                continue;
            }

            if (hero is not null ? LocationOf(hero) == r : ArmyStandsIn(f, r))
            {
                region = r;
                return true;
            }
        }

        return false;
    }

    private bool ArmyStandsIn(int f, int region)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Faction == f && RegionOf(army) == region)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The court's culture keeps its seat of old (a capital of its culture) on this map, and the court does not hold it.</summary>
    private bool LostSeat(int f)
    {
        bool any = false;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regionData[r].Capital && _regionData[r].Culture == _factions[f].Culture)
            {
                any = true;
                if (_regions[r].Owner == f)
                {
                    return false;
                }
            }
        }

        return any;
    }

    private bool AtWarWithLiving(int f)
    {
        for (int g = 0; g < _factions.Length; g++)
        {
            if (g != f && AtWar(f, g) && RulerOf(g) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static string PostName(CharacterPost post) => post switch
    {
        CharacterPost.Drifter => "drifter",
        CharacterPost.Courtier => "courtier",
        CharacterPost.General => "general",
        CharacterPost.Governor => "governor",
        CharacterPost.Ruler => "ruler",
        CharacterPost.Captain => "captain",
        CharacterPost.Chief => "chief",
        CharacterPost.Companion => "companion",
        _ => string.Empty,
    };

    private bool VisitedSagaLandmarks(int hero, IReadOnlyList<ContentId> landmarks)
    {
        if (ExplorerOf(hero) is not { DelveSite: < 0 } explorer)
        {
            return false;
        }

        foreach (ContentId id in landmarks)
        {
            int index = Array.FindIndex(_landmarkDefs, landmark => landmark.Id == id);
            if (index < 0 || !_regionIndex.TryGetValue(_landmarkDefs[index].Region, out int place)
                || !_sitesIn[place].Any(site => _sites[site].Landmark == index && explorer.Sites[site] == SiteKnowledge.Visited))
            {
                return false;
            }
        }

        return true;
    }

    private bool ArrivedForSaga(int hero, int destination, ContentId origin, ContentId? sea, SagaDelayRef delay, bool departAtNight)
    {
        IReadOnlyList<RoadLeg> legs = RecentRoadLegs(hero);
        if (legs.Count == 0 || !_regionIndex.TryGetValue(origin, out int from) || legs[0].To != destination)
        {
            return false;
        }

        RoadLeg departure = legs[0];
        if (sea is { } seaId)
        {
            if (legs.Count < 2 || !_regionIndex.TryGetValue(seaId, out int via)
                || legs[0].From != via || legs[1].To != via || legs[1].Arrival > legs[0].Departure)
            {
                return false;
            }
            departure = legs[1];
        }

        int source = LatestHeroSagaEntry(BeatIndex(delay.Beat), hero);
        return departure.From == from && source >= 0 && departure.Departure / TicksPerDay >= _sagaLog[source].Day + delay.Days
            && (!departAtNight || IsNightAt(departure.Departure));
    }

    private bool SagaDelayMet(int beat, int court, int hero, int days, int? region)
    {
        if (!BeatHappened(beat, court, hero))
        {
            return false;
        }

        SagaScope scope = _beatDefs[beat].Scope;
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            if (entry.Beat == beat && (scope == SagaScope.World || (scope == SagaScope.Hero ? entry.Hero == hero : entry.Court == court)))
            {
                return Day - entry.Day >= days && (region is null || (region >= 0 && entry.Region == region));
            }
        }

        return false;
    }

    internal int NaturalSagaChoice(SagaEntry entry)
    {
        SagaBeatDef beat = _beatDefs[entry.Beat];
        Character? person = entry.Hero >= 0 ? CharacterById(entry.Hero) : RulerOf(entry.Court);
        if (person is null || SoulOf(person.Id) is not { } soul)
        {
            return beat.Ai;
        }

        int best = beat.Ai;
        long bestScore = Inclination(beat.Options[best]);
        for (int option = 0; option < beat.Options.Count; option++)
        {
            long score = Inclination(beat.Options[option]);
            if (score > bestScore && SagaChoiceObstacle(entry, beat.Options[option]) is null)
            {
                best = option;
                bestScore = score;
            }
        }

        return best;

        long Inclination(SagaOption option) => option.Leans.Sum(lean => (long)soul.FacetOf(lean.Facet) * lean.Value);
    }

    private const int HomecomingWitnessDays = 36;

    private bool TrySagaSubject(SagaCondition when, Character hero, int region, out int subject)
    {
        subject = -1;
        if (when.FreedCaptiveReunion)
        {
            subject = ReleasedCaptiveReunitedHere(hero, region);
            return subject >= 0;
        }

        if (when.MournedBattleDead)
        {
            subject = BattleDeadRememberedHere(hero, region);
            return subject >= 0;
        }

        SagaChildhoodReturn? homecoming = when.InheritedChildhoodReturn;
        if ((homecoming?.Response ?? when.InheritedReliefLesson) is { } lesson)
        {
            ChildhoodExample example = homecoming?.Example ?? ChildhoodExample.Relief;
            if (!HasTown(region) || InheritedChildhoodLessonOf(hero.Id, example) is not { } childhood
                || childhood.Response != lesson || (homecoming is not null && childhood.Region != region))
            {
                return false;
            }

            subject = childhood.Teacher;
            return true;
        }

        if (when.LocalHouseHead)
        {
            Character? head = _people.FirstOrDefault(person => CanJoinSubjectHouse(hero, person, region));
            subject = head?.Id ?? -1;
            return subject >= 0;
        }

        if (when.LocalWitness)
        {
            Character? witness = _people.FirstOrDefault(person => person.Id != hero.Id && person.Region == region
                && person.Post != CharacterPost.Ruler && !IsHero(person.Id) && person.Follows < 0 && person.Army < 0
                && person.IsAdultAt(Day, DaysPerYear) && SagaSubjectIsHere(person.Id, region));
            subject = witness?.Id ?? -1;
            return subject >= 0;
        }

        if (when.SharedDefeatWithSwornKin)
        {
            subject = SwornWitnessToDefeat(hero, region);
            return subject >= 0;
        }

        if (when.SubjectFrom is { } subjectFrom)
        {
            int sourceEntry = LatestHeroSagaEntry(BeatIndex(subjectFrom), hero.Id);
            if (sourceEntry >= 0)
            {
                subject = _sagaLog[sourceEntry].Subject;
            }

            return subject >= 0 && (!when.SubjectHere || SagaSubjectIsHere(subject, region));
        }

        if (when.MarketHomecomingAfter is not { } after)
        {
            return true;
        }

        int opening = LatestHeroSagaEntry(BeatIndex(after), hero.Id);
        if (opening < 0)
        {
            return false;
        }

        int firstDay = Math.Max(_sagaLog[opening].Day, Day - HomecomingWitnessDays);
        int latest = firstDay - 1;
        foreach (Character resident in _people)
        {
            if (resident.Id == hero.Id || resident.TravelTo >= 0 || resident.HeldBy >= 0
                || !resident.IsAlive || resident.Region != region || LocationOf(resident) != region
                || IsJailed(resident) || SoulOf(resident.Id) is not { } soul)
            {
                continue;
            }

            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory memory = soul.Memories[i];
                if (memory.Day < firstDay)
                {
                    break;
                }

                if (memory.Kind == MemoryKind.DisplacedByMarketHunger)
                {
                    break;
                }

                if (memory.Kind == MemoryKind.ReturnedAfterMarketRecovery && memory.Region == region)
                {
                    if (memory.Day > latest || (memory.Day == latest && resident.Id < subject))
                    {
                        (latest, subject) = (memory.Day, resident.Id);
                    }

                    break;
                }
            }
        }

        return subject >= 0;
    }

    private bool SagaSubjectIsHere(int character, int region) =>
        CharacterById(character) is { } person && AtRestForSaga(person) && LocationOf(person) == region
        && (person.Follows < 0 || CharacterById(person.Follows) is { Follows: < 0 } leader && AtRestForSaga(leader));

    private int SwornWitnessToDefeat(Character hero, int region)
    {
        if (!HasTown(region) || SoulOf(hero.Id) is not { } soul)
        {
            return -1;
        }

        const int talkDays = 30;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory fought = soul.Memories[i];
            if (Day - fought.Day > talkDays || fought.Day >= Day || fought.Kind != MemoryKind.FoughtBeside || fought.Value != 0
                || !hero.IsSwornTo(fought.Other) || !SagaSubjectIsHere(fought.Other, region)
                || SoulOf(fought.Other) is not { } companion)
            {
                continue;
            }

            if (companion.Memories.Contains(fought with { Other = hero.Id }))
            {
                return fought.Other;
            }
        }

        return -1;
    }

    private void FireBeat(int b, int f, Character? hero, int region) => RecordSagaBeat(b, f, hero, region, -1);

    private void RecordSagaBeat(int b, int f, Character? hero, int region, int subject)
    {
        SagaBeatDef beat = _beatDefs[b];
        QuestDef? quest = beat.Quest is { } questId && _content.TryGetQuest(questId, out QuestDef? authored) ? authored : null;
        if (hero is not null && (beat.When.SponsoredConstruction ?? beat.When.SponsoredWonder ?? beat.When.SponsoredWorkVictory) is { } work)
        {
            f = SagaSponsorOf(hero.Id, work);
        }
        else if (hero is not null && beat.LocalSponsor && region >= 0
            && (!ValidFaction(f) || quest is { DestinationTollWrit: true } || beat.Options.Any(option => option.RegionalJudgment is not null
                || option.ObservanceAid is { Grain: > 0 })))
        {
            f = _regions[region].Owner;
        }

        SagaKeeper? own = null;
        if (beat.Scope == SagaScope.World)
        {
            _worldBeats[b] = true;
        }
        else
        {
            own = beat.Scope == SagaScope.Hero ? KeeperOf(HeroKeeperBase + hero!.Id) : KeeperOf(f);
            own!.Beats[b] = true;
        }

        _sagaLog.Add(new SagaEntry(Day, b, f, hero?.Id ?? -1, region, subject));
        if (beat.WitnessFirstImpression != 0 && hero is not null && CharacterById(subject) is { IsAlive: true } witness)
        {
            witness.ChangeRelation(hero.Id, beat.WitnessFirstImpression);
        }

        RememberSagaRoadMeal(b, region);
        _sagaChosen.Add(-1);
        if (beat.Options.Count > 0)
        {
            _sagaPending.Add(new SagaPending(_sagaLog.Count - 1, Day + beat.Wait));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SagaBeat, region, -1, -1, f, hero?.Id ?? -1, Value: b));
        for (int i = 0; i < beat.Lore.Count; i++)
        {
            int lore = LoreIndex(beat.Lore[i]);
            if (own is not null)
            {
                Learn(own, lore, region);
            }
            else
            {
                for (int k = 0; k < _keepers.Count; k++)
                {
                    Learn(_keepers[k], lore, region, quiet: true);
                }
            }
        }

        if (beat.RevealLandmark is { } guide && hero is not null && ExplorerOf(hero.Id) is { } explorer)
        {
            int site = SitesIn(region).FirstOrDefault(id => LandmarkOf(_sites[id])?.Id == guide, -1);
            if (site >= 0 && explorer.Sites[site] < SiteKnowledge.Found)
            {
                FindSite(hero, explorer, _sites[site]);
            }
        }

        if (beat.StartsHardship is { } hardship)
        {
            int def = Array.FindIndex(_hardshipDefs ??= _content.Hardships.ToArray(), candidate => candidate.Id == hardship);
            BreakOut(region, def);
        }

        if (beat.LocalOrder != 0 && region >= 0)
        {
            RegionRealm realm = _regionRealm[region];
            realm.Order = Math.Clamp(realm.Order + beat.LocalOrder, 0, MaxOrder);
        }

        if (beat.LocalFood != 0 && HasTown(region))
        {
            RegionState town = _regions[region];
            town.Food += Math.Clamp(beat.LocalFood, -town.Food, Math.Max(0, FoodCap(region) - town.Food));
        }

        if (hero is not null && beat.Fame != 0)
        {
            hero.Fame = Math.Max(0, hero.Fame + beat.Fame);
        }

        if (quest is not null && ValidFaction(f) && RulerOf(f) is not null)
        {
            int to = CapitalOf(f);
            if (beat.QuestRegion is { } named && !_regionIndex.TryGetValue(named, out to))
            {
                return;
            }

            if (to >= 0 && !_sea[to])
            {
                if (!quest.DestinationTollWrit || _regions[to].Owner == f)
                {
                    Post(quest, f, to, -1, hero?.Id ?? -1);
                }
                else if (hero is not null && quest.DestinationLostLore is { } lost)
                {
                    HearTale(hero, lost, to);
                }
            }
        }
    }

    /// <summary>A court or hero answers a beat of the saga that waits for them.</summary>
    private void ChooseSaga(ChooseSagaCommand command)
    {
        int at = -1;
        for (int i = 0; i < _sagaPending.Count; i++)
        {
            at = _sagaPending[i].Entry == command.Entry ? i : at;
        }

        if (at < 0)
        {
            return;
        }

        SagaEntry entry = _sagaLog[command.Entry];
        SagaBeatDef beat = _beatDefs[entry.Beat];
        bool allowed = beat.Scope == SagaScope.Hero ? HeroOf(command.PlayerId) == entry.Hero : command.PlayerId == entry.Court;
        if (!allowed || command.Option < 0 || command.Option >= beat.Options.Count
            || SagaChoiceObstacle(entry, beat.Options[command.Option]) is not null)
        {
            return;
        }

        _sagaPending.RemoveAt(at);
        ApplySagaChoice(command.Entry, command.Option);
    }

    /// <summary>Whether the keeper has the experience an answer draws on.</summary>
    public bool SagaChoiceKnown(SagaEntry entry, SagaOption option) =>
        !(option.JoinSubjectHouse && KeeperWitnessOnly(entry)) &&
        (option.RequiresBeat is not { } required || BeatHappened(BeatIndex(required), entry.Court, entry.Hero));

    private bool DeliveredStoryQuest(int hero, ContentId quest, int destination) => _missions.Any(mission =>
        mission.State == MissionState.Done && mission.Quest == quest && mission.Assignee == hero && mission.Region == destination);

    private bool CourtOutcomeRecorded(SagaCourtOutcome account)
    {
        if (!_regionIndex.TryGetValue(account.Seat, out int seat))
        {
            return false;
        }

        int beat = BeatIndex(account.Beat);
        return _sagaLog.Any(entry => entry.Beat == beat && entry.Region == seat && ValidFaction(entry.Court)
            && !_factions[entry.Court].Minor && _factions[entry.Court].Culture == _regionData[seat].Culture);
    }

    private int SagaWarOpponent(int court, ContentId seat)
    {
        if (!ValidFaction(court) || _factions[court].Minor || !_regionIndex.TryGetValue(seat, out int region))
        {
            return -1;
        }

        int opponent = _regions[region].Owner;
        return ValidFaction(opponent) && !_factions[opponent].Minor && _factions[opponent].Culture == _regionData[region].Culture
            && RulerOf(opponent) is not null && AtWar(court, opponent) ? opponent : -1;
    }

    /// <summary>Why a choice is unavailable to its keeper, or null while it can be made.</summary>
    public string? SagaChoiceObstacle(SagaEntry entry, SagaOption option)
    {
        if (!SagaChoiceKnown(entry, option))
        {
            return "evidence";
        }

        if (option.PersonalCost > 0
            && (CharacterById(entry.Hero) is not { IsAlive: true } payer || payer.Silver < option.PersonalCost))
        {
            return "personalSilver";
        }

        if (option.RequestsPublicRelief && _beatDefs[entry.Beat].When.Hardship is { } hardship
            && StoryReliefObstacle(entry, hardship) is { } reliefObstacle)
        {
            return reliefObstacle;
        }

        if (option.RequiresReliefPassage)
        {
            SagaCondition when = _beatDefs[entry.Beat].When;
            if (when.WartimeFoodFrom is not { } road || !_regionIndex.TryGetValue(road, out int supply)
                || (uint)entry.Region >= (uint)_regions.Length
                || TradeWarClosureBetween(supply, entry.Region) != WartimeTradeClosure.HostileCourts
                || !MarketFoodAt(entry.Region).InCrisis)
            {
                return "reliefBorder";
            }

            if (CharacterById(entry.Hero) is not { } courier
                || !CanSponsorFrontierRelief(ServiceOf(courier), _regions[supply].Owner, _regions[entry.Region].Owner))
            {
                return "reliefNeutral";
            }
        }

        if (option.RationCost > 0)
        {
            if (CharacterById(entry.Hero) is not { } donor || LocationOf(donor) != entry.Region || !AtRestForSaga(donor))
            {
                return "rationVisit";
            }

            if (DailyOf(donor.Id) is not { } pack || pack.Rations < option.RationCost)
            {
                return "packedRations";
            }
        }

        if (option.WonderTerms is not null)
        {
            if (_victor >= 0 || !CompletedWorkAt(entry.Court, entry.Region))
            {
                return "work";
            }

            if (SagaWonderTermsOf(entry.Court) is not null)
            {
                return "workTerms";
            }
        }

        if (option.ConstructionTrial is not null || option.ConstructionHold is not null)
        {
            if (_victor >= 0 || !BuildingWorkAt(entry.Court, entry.Region)
                || (option.ConstructionHold is { } hold && Day >= entry.Day + hold.Days))
            {
                return "work";
            }

            if (ConstructionTermsApplied(entry))
            {
                return "workTerms";
            }

            if (option.ConstructionTrial is { } trial && _factions[entry.Court].Silver < trial.Cost)
            {
                return "silver";
            }
        }

        if (option.JoinSubjectHouse
            && (CharacterById(entry.Hero) is not { } heir || CharacterById(entry.Subject) is not { } head
                || !AtRestForSaga(heir) || LocationOf(heir) != entry.Region || !CanJoinSubjectHouse(heir, head, entry.Region)))
        {
            return "houseOffer";
        }

        if (option.TaxEdict is { } edict)
        {
            if (!_regionIndex.TryGetValue(edict.Region, out int city) || _regions[city].Owner != entry.Court || CityAt(city) is null)
            {
                return "held";
            }

            return _factions[entry.Court].Silver < edict.Cost ? "silver" : null;
        }

        if (option.PeaceTribute is { } tribute)
        {
            SagaBeatDef beat = _beatDefs[entry.Beat];
            if ((uint)entry.Region >= (uint)_regions.Length || _regions[entry.Region].Owner != entry.Court)
            {
                return "held";
            }

            if (beat.When.AtWarWithSeat is not { } seat || SagaWarOpponent(entry.Court, seat) < 0)
            {
                return "peaceOffer";
            }

            return _factions[entry.Court].Silver < tribute ? "silver" : null;
        }

        return option.ObservanceAid is { } aid ? ObservanceAidObstacle(entry, aid) : RegionalJudgmentObstacle(entry, option);
    }

    /// <summary>Why the court cannot apply the regional part of this answer, or null when it can.</summary>
    public string? RegionalJudgmentObstacle(SagaEntry entry, SagaOption option)
    {
        if (option.RegionalJudgment is not { } judgment)
        {
            return null;
        }

        if (!ValidFaction(entry.Court) || (uint)entry.Region >= (uint)_regions.Length || _regions[entry.Region].Owner != entry.Court)
        {
            return "held";
        }

        SagaCondition when = _beatDefs[entry.Beat].When;
        if (when.SponsoredWonder is not null && (_victor >= 0 || !CompletedWorkAt(entry.Court, entry.Region)))
        {
            return "work";
        }

        if (judgment.ReliefDays > 0 && when.Hardship is { } hardship
            && !_hardships.Any(active => active.Region == entry.Region && active.Until > Day && HardshipList[active.Def].Id == hardship))
        {
            return "spared";
        }

        if (_factions[entry.Court].Silver < judgment.Cost)
        {
            return "silver";
        }

        if (judgment.Grain > 0 && _regions[entry.Region].Food < judgment.Grain + judgment.GrainReserve)
        {
            return "judgmentGrain";
        }

        if (judgment.GrainDestination is { } destination)
        {
            if (!_regionIndex.TryGetValue(destination, out int receivingTown)
                || !ValidFaction(_regions[receivingTown].Owner) || !RefugePassageOpen(entry.Region, receivingTown))
            {
                return "grainRoute";
            }

            if (_regions[receivingTown].Food + judgment.Grain > FoodCap(receivingTown))
            {
                return "grainCapacity";
            }
        }

        return null;
    }

    private void ApplyRegionalJudgment(SagaEntry entry, SagaBeatDef beat, SagaRegionalJudgment judgment)
    {
        _factions[entry.Court].Silver -= judgment.Cost;
        _regions[entry.Region].Food -= judgment.Grain;
        if (judgment.GrainDestination is { } destination)
        {
            _regions[_regionIndex[destination]].Food += judgment.Grain;
        }

        RegionRealm realm = _regionRealm[entry.Region];
        realm.Order = Math.Clamp(realm.Order + judgment.Order, 0, MaxOrder);
        if (judgment.ReliefDays <= 0 || beat.When.Hardship is not { } hardship)
        {
            return;
        }

        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == entry.Region && _hardships[i].Until > Day && HardshipList[_hardships[i].Def].Id == hardship)
            {
                RelieveHardship(i, judgment.ReliefDays, entry.Court);
                break;
            }
        }
    }

    /// <summary>The answer takes effect: the keeper remembers it (later beats may follow it), and its renown, silver, stress and lore land.</summary>
    private void ApplySagaChoice(int index, int option)
    {
        SagaEntry entry = _sagaLog[index];
        SagaBeatDef beat = _beatDefs[entry.Beat];
        SagaOption chosen = beat.Options[option];
        if (chosen.RationCost > 0)
        {
            DailyOf(entry.Hero)!.Rations -= chosen.RationCost;
        }

        if (chosen.ObservanceAid is { } aid)
        {
            FestivalDef festival = FestivalDefs.First(item => item.Id == beat.When.MissedLocalFestival);
            _regions[entry.Region].Food -= aid.Grain;
            ShareObservance(entry.Region, _regions[entry.Region].Owner, festival, festival.Observance!);
        }

        if (chosen.RequestsPublicRelief && beat.When.Hardship is { } hardship
            && OpenStoryRelief(entry, hardship) is null && StoryReliefCrisis(entry, hardship) is { } crisis)
        {
            PostReliefFor(entry.Court, crisis, entry.Hero);
        }

        if (chosen.RegionalJudgment is { } judgment)
        {
            ApplyRegionalJudgment(entry, beat, judgment);
        }

        if (chosen.JoinSubjectHouse && CharacterById(entry.Hero) is { } heir && CharacterById(entry.Subject) is { } head)
        {
            JoinAsHouseHeir(heir, head);
        }

        if (chosen.TaxEdict is { } edict)
        {
            _factions[entry.Court].Silver -= edict.Cost;
            CityTax(new CityTaxCommand
            {
                Tick = Tick, PlayerId = entry.Court, Sequence = 0, Region = _regionIndex[edict.Region], Tax = edict.Tax, Level = edict.Level,
            });
        }

        if (chosen.PeaceTribute is { } tribute && beat.When.AtWarWithSeat is { } seat)
        {
            MakePeace(entry.Court, SagaWarOpponent(entry.Court, seat), tribute);
        }

        if (chosen.WonderTerms is { } terms)
        {
            RegionRealm realm = _regionRealm[entry.Region];
            realm.Order = Math.Clamp(realm.Order + terms.Order, 0, MaxOrder);
        }

        if (chosen.ConstructionTrial is { } trial)
        {
            _factions[entry.Court].Silver -= trial.Cost;
            _regionRealm[entry.Region].ProjectDays += trial.Days;
        }

        _sagaChosen[index] = option;
        SagaKeeper? keeper = beat.Scope == SagaScope.Hero ? KeeperOf(HeroKeeperBase + entry.Hero) : KeeperOf(entry.Court);
        if (keeper is not null)
        {
            keeper.Choices[entry.Beat] = option;
        }

        Character? person = beat.Scope == SagaScope.Hero ? CharacterById(entry.Hero) : ValidFaction(entry.Court) ? RulerOf(entry.Court) : null;
        if (person is { IsAlive: true })
        {
            person.Fame = Math.Max(0, person.Fame + chosen.Fame);
            if (chosen.Piety != 0)
            {
                AddPiety(person, chosen.Piety);
            }

            if (chosen.Repute != 0 && entry.Region >= 0)
            {
                AddRepute(person, entry.Region, chosen.Repute);
            }

            if (chosen.Stress != 0)
            {
                AddStress(person, chosen.Stress);
            }

            if (beat.Scope == SagaScope.Hero)
            {
                person.Silver = Math.Max(0, person.Silver + chosen.Silver - chosen.PersonalCost);
                if (chosen.SubjectRelation != 0 && CharacterById(entry.Subject) is { IsAlive: true } subject)
                {
                    subject.ChangeRelation(person.Id, chosen.SubjectRelation);
                }
            }
        }


        if (beat.Scope == SagaScope.Court && ValidFaction(entry.Court))
        {
            _factions[entry.Court].Silver = Math.Max(0, _factions[entry.Court].Silver + chosen.Silver);
        }

        for (int i = 0; i < chosen.Lore.Count && keeper is not null; i++)
        {
            Learn(keeper, LoreIndex(chosen.Lore[i]), entry.Region);
        }

        if (option == 0 && beat.Id == GateTestimony) ReadKeeperNotice(entry);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SagaChosen, entry.Region, -1, -1, entry.Court, entry.Hero, Amount: option, Value: entry.Beat));
    }

    private int SagaSponsorOf(int hero, ContentId source)
    {
        int beat = BeatIndex(source);
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            if (entry.Hero == hero && entry.Beat == beat && _sagaChosen[i] >= 0)
            {
                return entry.Court;
            }
        }

        return -1;
    }

    private bool BuildingWorkAt(int faction, int region) =>
        ValidFaction(faction) && (uint)region < (uint)_regions.Length && _regions[region].Owner == faction
        && _regionRealm[region].Project is >= 0 and var project && _regionRealm[region].ProjectDays > 0
        && _buildingDefs[project].Wonder && _buildingDefs[project].Culture == _factions[faction].Culture;

    private int ConstructionProgressDays(int faction, int region)
    {
        RegionRealm realm = _regionRealm[region];
        return BuildDays(faction, realm.Project) - realm.ProjectDays;
    }

    private bool ConstructionTermsApplied(SagaEntry entry)
    {
        for (int i = 0; i < _sagaLog.Count; i++)
        {
            SagaEntry prior = _sagaLog[i];
            int choice = _sagaChosen[i];
            if (prior.Beat == entry.Beat && prior.Region == entry.Region && prior.Court == entry.Court
                && (uint)choice < (uint)_beatDefs[prior.Beat].Options.Count
                && _beatDefs[prior.Beat].Options[choice] is { ConstructionTrial: not null } or { ConstructionHold: not null })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Days left before a hold expires, unless its reply arrives sooner.</summary>
    public int ConstructionHoldDays(int region)
    {
        if (_victor >= 0 || (uint)region >= (uint)_regions.Length)
        {
            return 0;
        }

        int sponsor = _regions[region].Owner;
        if (!BuildingWorkAt(sponsor, region))
        {
            return 0;
        }

        int days = 0;
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            if (Day - entry.Day >= SagaConstructionHold.MaxDays)
            {
                break;
            }

            int choice = _sagaChosen[i];
            if (entry.Region == region && entry.Court == sponsor && (uint)choice < (uint)_beatDefs[entry.Beat].Options.Count
                && _beatDefs[entry.Beat].Options[choice].ConstructionHold is { } hold
                && !BeatHappened(BeatIndex(hold.ReleaseBeat), sponsor, entry.Hero))
            {
                days = Math.Max(days, entry.Day + hold.Days - Day);
            }
        }

        return days;
    }

    private bool CanStartSagaHardship(SagaBeatDef beat, int index, int region) =>
        beat.StartsHardship is null || !_sagaLog.Any(prior => prior.Beat == index && prior.Region == region);

    private bool CompletedWorkAt(int faction, int region) =>
        ValidFaction(faction) && (uint)region < (uint)_regions.Length && _regions[region].Owner == faction
        && _factionRealm[faction].WonderDay >= 0 && _regionRealm[region].Buildings.Any(building =>
            _buildingDefs[building].Wonder && _buildingDefs[building].Culture == _factions[faction].Culture);


    private SagaWonderTerms? SagaWonderTermsOf(int faction)
    {
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            int option = _sagaChosen[i];
            if (entry.Court == faction && (uint)option < (uint)_beatDefs[entry.Beat].Options.Count
                && _beatDefs[entry.Beat].Options[option].WonderTerms is { } terms && CompletedWorkAt(entry.Court, entry.Region))
            {
                return terms;
            }
        }

        return null;
    }

    private int SagaGreatWorkDays(int faction)
    {
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            int option = _sagaChosen[i];
            if (entry.Court == faction && (uint)option < (uint)_beatDefs[entry.Beat].Options.Count
                && _beatDefs[entry.Beat].Options[option].GreatWorkDays is int days)
            {
                return days;
            }
        }

        return 0;
    }

    /// <summary>A hero hears a tale of the codex from someone in a scene of the town or the road.</summary>
    private void HearTale(Character person, ContentId lore, int region)
    {
        if (!IsHero(person.Id))
        {
            return;
        }

        SagaKeeper? keeper = KeeperOf(HeroKeeperBase + person.Id);
        if (keeper is null)
        {
            keeper = NewKeeper(HeroKeeperBase + person.Id, person.Culture);
            AddKeeper(keeper);
        }

        Learn(keeper, LoreIndex(lore), region);
    }

    /// <summary>A court (or, when <paramref name="court"/> is -1, a hero) learns a lore entry.</summary>
    internal void TeachLore(int court, int hero, int lore, int region)
    {
        if (court >= 0)
        {
            if (KeeperOf(court) is { } keeper)
            {
                Learn(keeper, lore, region);
            }

            return;
        }

        if (CharacterById(hero) is { } person)
        {
            HearTale(person, _loreDefs[lore].Id, region);
        }
    }

    private void Learn(SagaKeeper keeper, int lore, int region, bool quiet = false)
    {
        if (lore < 0 || keeper.Lore[lore])
        {
            return;
        }

        keeper.Lore[lore] = true;
        if (!quiet)
        {
            bool isHero = keeper.Key >= HeroKeeperBase;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.LoreFound, region, -1, -1, isHero ? -1 : keeper.Key, isHero ? keeper.Key - HeroKeeperBase : -1, Value: lore));
        }
    }

    /// <summary>Courts find the lore of the regions they hold and of the peoples living there; heroes, of where they stand.</summary>
    private void DiscoverLore()
    {
        // Learn only sets a lore flag and appends an event. Reuse the same
        // ascending list of holdings for every tale of this court today.
        Span<int> holdings = _regions.Length <= 512 ? stackalloc int[_regions.Length] : new int[_regions.Length];
        for (int k = 0; k < _keepers.Count; k++)
        {
            SagaKeeper keeper = _keepers[k];
            Character? hero = keeper.Key >= HeroKeeperBase ? CharacterById(keeper.Key - HeroKeeperBase) : null;
            if (keeper.Key >= HeroKeeperBase && hero is not { IsAlive: true })
            {
                continue;
            }

            int count = 0;
            if (hero is null)
            {
                for (int r = 0; r < _regions.Length; r++)
                {
                    if (_regions[r].Owner == keeper.Key)
                    {
                        holdings[count++] = r;
                    }
                }

                if (count == 0)
                {
                    continue;
                }
            }

            int at = hero is not null ? LocationOf(hero) : -1;
            int faith = hero is not null ? FaithOf(hero) : FaithOfFaction(keeper.Key);
            for (int i = 0; i < _loreDefs.Length; i++)
            {
                if (keeper.Lore[i])
                {
                    continue;
                }

                int found = FoundAt(i, keeper.Key, at, faith, holdings[..count]);
                if (found >= 0)
                {
                    Learn(keeper, i, found);
                }
            }
        }
    }

    /// <summary>Whether a faith (an index of FaithList, or -1) belongs to one of the families that tell the lore.</summary>
    private bool TellsOwnFaith(LoreDef lore, int faith) =>
        faith >= 0 && lore.FaithFamilies.Count > 0 && lore.FaithFamilies.Contains(_faithDefs[faith].Family);

    /// <summary>The region where the court or hero finds the lore today, or -1.</summary>
    private int FoundAt(int lore, int key, int heroAt, int ownFaith, ReadOnlySpan<int> holdings)
    {
        int[] regions = _loreRegions[lore];
        int people = _lorePeople[lore];
        LoreDef def = _loreDefs[lore];
        if (def.FaithFamilies.Count > 0 && !TellsOwnFaith(def, ownFaith))
        {
            // Other believers' tales are heard by living among them: a hero where they stand, a court in the regions it rules.
            if (key >= HeroKeeperBase)
            {
                if (heroAt >= 0 && TellsOwnFaith(def, FaithOfRegion(heroAt)))
                {
                    return heroAt;
                }
            }
            else
            {
                foreach (int r in holdings)
                {
                    if (TellsOwnFaith(def, FaithOfRegion(r)))
                    {
                        return r;
                    }
                }
            }
        }

        if (regions.Length == 0 && people < 0)
        {
            return -1;
        }

        if (key >= HeroKeeperBase)
        {
            if (heroAt < 0)
            {
                return -1;
            }

            if (people >= 0 && RegionPeoples(heroAt).Contains(people))
            {
                return heroAt;
            }

            if (Array.BinarySearch(regions, heroAt) < 0)
            {
                return -1;
            }

            // A site can also teach the very lore its discovery grants (e.g. a wild well).
            if (_arrivalBeats.TryGetValue(heroAt, out List<int>? beats)
                && CharacterById(key - HeroKeeperBase) is { } hero && !StandingForDailySaga(hero))
            {
                foreach (int b in beats)
                {
                    if (_beatDefs[b].Lore.Contains(def.Id))
                    {
                        return -1;
                    }
                }
            }

            return heroAt;
        }

        for (int i = 0; i < regions.Length; i++)
        {
            if (_regions[regions[i]].Owner == key)
            {
                return regions[i];
            }
        }

        if (people >= 0)
        {
            foreach (int r in holdings)
            {
                if (RegionPeoples(r).Contains(people))
                {
                    return r;
                }
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteSagaHash(StateHasher hasher)
    {
        hasher.Add(_strifeBase);
        for (int i = 0; i < _chainOff.Length; i++)
        {
            hasher.Add(_chainOff[i] ? 1 : 0);
        }

        hasher.Add(_sagaPending.Count);
        for (int i = 0; i < _sagaPending.Count; i++)
        {
            hasher.Add(_sagaPending[i].Entry);
            hasher.Add(_sagaPending[i].Deadline);
        }

        for (int i = 0; i < _sagaChosen.Count; i++)
        {
            hasher.Add(_sagaChosen[i]);
        }

        hasher.Add(_worldBeats.Length);
        for (int b = 0; b < _worldBeats.Length; b++)
        {
            hasher.Add(_worldBeats[b] ? 1 : 0);
        }

        hasher.Add(_keepers.Count);
        for (int k = 0; k < _keepers.Count; k++)
        {
            SagaKeeper keeper = _keepers[k];
            hasher.Add(keeper.Key);
            for (int i = 0; i < keeper.Lore.Length; i++)
            {
                hasher.Add(keeper.Lore[i] ? 1 : 0);
            }

            for (int b = 0; b < keeper.Beats.Length; b++)
            {
                hasher.Add(keeper.Beats[b] ? 1 : 0);
                hasher.Add(keeper.Choices[b]);
            }
        }

        hasher.Add(_sagaLog.Count);
        for (int i = 0; i < _sagaLog.Count; i++)
        {
            SagaEntry entry = _sagaLog[i];
            hasher.Add(entry.Day);
            hasher.Add(entry.Beat);
            hasher.Add(entry.Court);
            hasher.Add(entry.Hero);
            hasher.Add(entry.Region);
        }

        for (int i = 0; i < _sagaLog.Count; i++)
        {
            if (_sagaLog[i].Subject >= 0)
            {
                hasher.Add(i);
                hasher.Add(_sagaLog[i].Subject);
            }
        }
    }

    private const uint SagaSubjectsTag = 0x4A425553; // SUBJ

    private void SaveSagaSubjects(SimWriter writer)
    {
        int count = _sagaLog.Count(entry => entry.Subject >= 0);
        if (count == 0)
        {
            return;
        }

        writer.WriteUInt32(SagaSubjectsTag);
        writer.WriteInt32(count);
        foreach (SagaEntry entry in _sagaLog)
        {
            if (entry.Subject >= 0)
            {
                writer.WriteInt32(entry.Hero);
                writer.WriteString(_beatDefs[entry.Beat].Id.Value);
                writer.WriteInt32(entry.Subject);
            }
        }
    }

    private void LoadSagaSubjects(SimReader reader)
    {
        if (!reader.TryReadTag(SagaSubjectsTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count <= 0 || count > reader.Remaining / (sizeof(int) * 3))
        {
            throw new InvalidDataException("Invalid saga subject count.");
        }

        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            ContentId beat = ContentId.Parse(reader.ReadString());
            int subject = reader.ReadInt32();
            if (subject == hero || CharacterById(hero) is null || CharacterById(subject) is null)
            {
                throw new InvalidDataException("Invalid saga subject.");
            }

            int index = LatestHeroSagaEntry(BeatIndex(beat), hero);
            if (index >= 0)
            {
                if (_sagaLog[index].Subject >= 0)
                {
                    throw new InvalidDataException("Duplicate saga subject.");
                }

                _sagaLog[index] = _sagaLog[index] with { Subject = subject };
            }
        }
    }

    // Ids, not indices, so a snapshot survives lore and beats added to the content since it was taken.
    private void SaveSagaState(SimWriter writer)
    {
        writer.WriteInt32(_strifeBase);
        writer.WriteString(_era?.Value ?? string.Empty);
        WriteFlags(writer, _chainOff, _chainDefs, d => d.Id);
        writer.WriteInt32(_beatDefs.Length);
        WriteFlags(writer, _worldBeats, _beatDefs, d => d.Id);
        writer.WriteInt32(_keepers.Count);
        for (int k = 0; k < _keepers.Count; k++)
        {
            writer.WriteInt32(_keepers[k].Key);
            WriteFlags(writer, _keepers[k].Lore, _loreDefs, d => d.Id);
            WriteFlags(writer, _keepers[k].Beats, _beatDefs, d => d.Id);
            int[] choices = _keepers[k].Choices;
            writer.WriteInt32(choices.Count(c => c >= 0));
            for (int b = 0; b < choices.Length; b++)
            {
                if (choices[b] >= 0)
                {
                    writer.WriteString(_beatDefs[b].Id.Value);
                    writer.WriteInt32(choices[b]);
                }
            }
        }

        writer.WriteInt32(_sagaLog.Count);
        for (int i = 0; i < _sagaLog.Count; i++)
        {
            SagaEntry entry = _sagaLog[i];
            writer.WriteInt32(entry.Day);
            writer.WriteString(_beatDefs[entry.Beat].Id.Value);
            writer.WriteInt32(entry.Court);
            writer.WriteInt32(entry.Hero);
            writer.WriteInt32(entry.Region);
            writer.WriteInt32(_sagaChosen[i]);
        }

        writer.WriteInt32(_sagaPending.Count);
        for (int i = 0; i < _sagaPending.Count; i++)
        {
            writer.WriteInt32(_sagaPending[i].Entry);
            writer.WriteInt32(_sagaPending[i].Deadline);
        }
    }

    private static void WriteFlags<T>(SimWriter writer, bool[] flags, T[] defs, Func<T, ContentId> id)
    {
        int count = 0;
        for (int i = 0; i < flags.Length; i++)
        {
            count += flags[i] ? 1 : 0;
        }

        writer.WriteInt32(count);
        for (int i = 0; i < flags.Length; i++)
        {
            if (flags[i])
            {
                writer.WriteString(id(defs[i]).Value);
            }
        }
    }

    private void LoadSagaState(SimReader reader)
    {
        _strifeBase = reader.ReadInt32();
        string era = reader.ReadString();
        _era = era.Length > 0 ? ContentId.Parse(era) : null;
        Array.Clear(_chainOff);
        ReadFlags(reader, _chainOff, id => Array.FindIndex(_chainDefs, d => d.Id == id));
        reader.ReadInt32();
        Array.Clear(_worldBeats);
        ReadFlags(reader, _worldBeats, BeatIndex);
        _keepers.Clear();
        int keepers = reader.ReadInt32();
        for (int k = 0; k < keepers; k++)
        {
            var keeper = new SagaKeeper(reader.ReadInt32(), _loreDefs.Length, _beatDefs.Length);
            ReadFlags(reader, keeper.Lore, LoreIndex);
            ReadFlags(reader, keeper.Beats, BeatIndex);
            int choices = reader.ReadInt32();
            for (int c = 0; c < choices; c++)
            {
                int beat = BeatIndex(ContentId.Parse(reader.ReadString()));
                int option = reader.ReadInt32();
                if (beat >= 0)
                {
                    keeper.Choices[beat] = option;
                }
            }

            AddKeeper(keeper);
        }

        _sagaLog.Clear();
        _sagaChosen.Clear();
        _sagaPending.Clear();
        _sagaRoadMeals.Clear();
        var kept = new List<int>();
        int entries = reader.ReadInt32();
        for (int i = 0; i < entries; i++)
        {
            int day = reader.ReadInt32();
            int beat = BeatIndex(ContentId.Parse(reader.ReadString()));
            int court = reader.ReadInt32();
            int hero = reader.ReadInt32();
            int region = reader.ReadInt32();
            int chosen = reader.ReadInt32();
            kept.Add(beat >= 0 ? _sagaLog.Count : -1);
            if (beat >= 0)
            {
                _sagaLog.Add(new SagaEntry(day, beat, court, hero, region));
                RememberSagaRoadMeal(beat, region);
                _sagaChosen.Add(chosen);
            }
        }

        int pending = reader.ReadInt32();
        for (int i = 0; i < pending; i++)
        {
            int entry = reader.ReadInt32();
            int deadline = reader.ReadInt32();
            if (entry >= 0 && entry < kept.Count && kept[entry] >= 0)
            {
                _sagaPending.Add(new SagaPending(kept[entry], deadline));
            }
        }
    }

    private static void ReadFlags(SimReader reader, bool[] flags, Func<ContentId, int> index)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int at = index(ContentId.Parse(reader.ReadString()));
            if (at >= 0)
            {
                flags[at] = true;
            }
        }
    }
}
