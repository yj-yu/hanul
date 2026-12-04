using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 계절 축제: on the festival's day of its season every court of its cultures that has a ruler, a seat and the silver
/// keeps it. Its people's cares ease, and when the festival has a contest everyone grown and free standing in the
/// seat that day (courtiers, guests from courts at peace, wandering heroes) is measured on its ability; the best takes
/// the purse and the renown. The festival keeps no state of its own: the calendar says when, and the contest is
/// settled without a random draw (ability, then a fixed mix of person and day) so it shifts no other dice.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Highest bonus the day's luck adds to a contestant's ability.</summary>
    public const int FestivalLuck = 20;

    private FestivalDef[]? _festivalDefs;

    /// <summary>The festivals of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<FestivalDef> FestivalDefs => _festivalDefs ??= Content.Festivals.ToArray();

    private Dictionary<(int A, int B), FestivalDef[]>? _markedObservanceRoutes;

    private FestivalDef? RouteMarkingAt(int from, int to, int day)
    {
        _markedObservanceRoutes ??= FestivalDefs
            .Where(festival => festival.Observance is { Route: { } route } local
                && _regionIndex.ContainsKey(local.Region) && _regionIndex.ContainsKey(route.To))
            .GroupBy(festival => RoadPair(_regionIndex[festival.Observance!.Region], _regionIndex[festival.Observance.Route!.To]))
            .ToDictionary(group => group.Key, group => group.OrderBy(festival => festival.Observance!.Route!.TimePercent).ToArray());

        if (!_markedObservanceRoutes.TryGetValue(RoadPair(from, to), out FestivalDef[]? markings)
            || SeasonOf(day).Season is not { } season)
        {
            return null;
        }

        foreach (FestivalDef marking in markings)
        {
            if (marking.Season == season.Id && ObservanceSite(marking.Observance!) >= 0)
            {
                return marking;
            }
        }

        return null;

        static (int A, int B) RoadPair(int a, int b) => (Math.Min(a, b), Math.Max(a, b));
    }

    /// <summary>Indices of the festivals that fall on the given day of the war.</summary>
    public List<int> FestivalsOn(int day)
    {
        var due = new List<int>();
        (Season? season, int dayOfSeason) = SeasonOf(day);
        if (season is null)
        {
            return due;
        }

        for (int i = 0; i < FestivalDefs.Count; i++)
        {
            FestivalDef festival = FestivalDefs[i];
            if (festival.Season == season.Id && festival.Day == dayOfSeason + 1
                && (festival.Observance is null || ObservanceSite(festival.Observance, day) >= 0))
            {
                due.Add(i);
            }
        }

        return due;
    }

    /// <summary>The next festival the court keeps, as (festival index, day), searching a year ahead from the day; (-1, -1) for none.</summary>
    public (int Festival, int Day) NextFestival(int faction, int fromDay) => NextFestival(faction, fromDay, contestOnly: false);

    private (int Festival, int Day) NextFestival(int faction, int fromDay, bool contestOnly)
    {
        for (int day = fromDay; day < fromDay + DaysPerYear; day++)
        {
            foreach (int i in FestivalsOn(day))
            {
                if ((!contestOnly || FestivalDefs[i].Contest is not null) && Keeps(faction, FestivalDefs[i], day))
                {
                    return (i, day);
                }
            }
        }

        return (-1, -1);
    }

    /// <summary>True when the court keeps the festival or governs its inherited place.</summary>
    public bool Keeps(int faction, FestivalDef def) => Keeps(faction, def, Day + 1);

    private bool Keeps(int faction, FestivalDef def, int day)
    {
        if (!ValidFaction(faction) || (def.Cultures.Count > 0 && !def.Cultures.Contains(_factions[faction].Culture)))
        {
            return false;
        }

        return def.Observance is not { } local || (ObservanceSite(local, day) is >= 0 and var site && _regions[site].Owner == faction);
    }

    /// <summary>Whether this place keeps the festival, including a local observance on its ancestral site.</summary>
    public bool KeepsFestivalHere(int region, FestivalDef festival) =>
        festival.Observance is { } local ? ObservanceSite(local) == region && region >= 0
            : (uint)region < (uint)_regions.Length && Keeps(_regions[region].Owner, festival);

    /// <summary>The annual observances this place keeps, with their dates in the current calendar.</summary>
    public IEnumerable<(FestivalDef Festival, Season Season)> LocalObservancesAt(int region)
    {
        if (Calendar is not { } calendar || (uint)region >= (uint)_regions.Length)
        {
            yield break;
        }

        foreach (FestivalDef festival in FestivalDefs)
        {
            if (festival.Observance is { } local && ObservanceSite(local) == region
                && calendar.Seasons.FirstOrDefault(season => season.Id == festival.Season && festival.Day <= season.Days) is { } date)
            {
                yield return (festival, date);
            }
        }
    }

    private (int Festival, int Day)? NextLocalObservance(int region, ContentId id)
    {
        if (Calendar is not { } calendar)
        {
            return null;
        }

        for (int index = 0; index < FestivalDefs.Count; index++)
        {
            FestivalDef def = FestivalDefs[index];
            if (def.Id != id || def.Observance is not { } local || (uint)region >= (uint)_regions.Length || _regionData[region].Id != local.Region)
            {
                continue;
            }

            int yearDay = 0;
            foreach (Season season in calendar.Seasons)
            {
                if (season.Id == def.Season && def.Day <= season.Days)
                {
                    int yearLength = calendar.YearDays;
                    int remaining = yearDay + def.Day - 1 - (_daysBeforeStart + Day) % yearLength;
                    int date = Day + (remaining + yearLength) % yearLength;
                    // The day's ceremonies run before the saga. An outcome witnessed today can only change future ceremonies.
                    if (date == Day && ObservanceSite(local, date) != region)
                    {
                        date += yearLength;
                    }

                    return ObservanceSite(local, date) == region ? (index, date) : null;
                }

                yearDay += season.Days;
            }
            break;
        }

        return null;
    }

    private int ObservanceSite(LocalObservance local, int? day = null)
    {
        if (!_regionIndex.TryGetValue(local.Region, out int site) || _regionData[site].IsSea)
        {
            return -1;
        }

        bool observed = CurrentObservanceOutcome(local, site, day ?? Day + 1) is { } witnessed
            ? _beatDefs[witnessed.Beat].Id == local.Outcome
            : HasRegionalLegacyOutcome(local.Region, local.Outcome);
        return observed ? site : -1;
    }

    private bool KnowsObservance(Character hero, int region, ContentId festival)
    {
        if (FestivalDefs.FirstOrDefault(def => def.Id == festival)?.Observance is not { } local
            || (uint)region >= (uint)_regions.Length || _regionData[region].Id != local.Region)
        {
            return false;
        }

        if (CurrentObservanceOutcome(local, region, Day + 1) is { } witnessed)
        {
            if (_beatDefs[witnessed.Beat].Id != local.Outcome)
            {
                return false;
            }

            if (BeatHappened(witnessed.Beat, -1, hero.Id))
            {
                return true;
            }
        }

        return ReadAgeInscription(hero, region, local.Outcome, []);
    }

    private SagaEntry? CurrentObservanceOutcome(LocalObservance local, int site, int beforeDay)
    {
        if (!local.CurrentAge || !_content.TryGetSagaBeat(local.Outcome, out SagaBeatDef? outcome)
            || outcome?.AnnalsEcho is not { } echo)
        {
            return null;
        }

        int choice = BeatIndex(echo.Beat);
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry result = _sagaLog[i];
            if (result.Day >= beforeDay || _beatDefs[result.Beat].AnnalsEcho?.Beat != echo.Beat)
            {
                continue;
            }

            // The choice establishes the custom in its home town even if its first result was witnessed elsewhere.
            int origin = LatestHeroSagaEntry(choice, result.Hero);
            if (origin >= 0 && origin < i && _sagaLog[origin].Region == site)
            {
                return result;
            }
        }

        return null;
    }

    /// <summary>A contestant's score: their ability plus the day's luck, a fixed mix of who they are and the day.</summary>
    public int FestivalScore(Character person, FestivalDef def, int day) =>
        EffectiveAbility(person, AbilityOf(def.Contest ?? "charm")) + (((person.Id * 7) + (day * 13) + def.Day) % (FestivalLuck + 1));

    private bool FestivalToday(int region, ContentId festival, CampaignEventKind kind) => _events.Any(entry => entry.Tick == Tick
        && entry.Kind == kind && entry.Region == region && FestivalDefs[entry.Value].Id == festival);

    private void FestivalsDaily(int day)
    {
        foreach (int i in FestivalsOn(day))
        {
            if (FestivalDefs[i].Observance is { } local)
            {
                int site = ObservanceSite(local, day);
                if (site >= 0)
                {
                    KeepObservance(i, site, local);
                }
                continue;
            }

            for (int f = 0; f < _factions.Length; f++)
            {
                KeepFestival(f, i, day);
            }
        }
    }

    private void KeepObservance(int index, int site, LocalObservance local)
    {
        FestivalDef festival = FestivalDefs[index];
        int owner = _regions[site].Owner;
        if (festival.Cost > 0)
        {
            if (!ValidFaction(owner) || FestivalHost(owner, site, festival) != FestivalHostStatus.Funded)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.LocalObservanceMissed, site, -1, -1, owner, Value: index, Amount: festival.Cost));
                return;
            }
            _factions[owner].Silver -= festival.Cost;
        }

        RegionRealm realm = _regionRealm[site];
        realm.Order = Math.Clamp(realm.Order + local.Order, 0, MaxOrder);
        ShareObservance(site, owner, festival, local);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FestivalKept, site, -1, -1, owner, Value: index, Amount: festival.Cost));
    }

    private string? ObservanceAidObstacle(SagaEntry entry, SagaObservanceAid aid)
    {
        var region = _regions[entry.Region];
        if (CharacterById(entry.Hero) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0 } hero
            || LocationOf(hero) != entry.Region || IsJailed(hero)
            || (ValidFaction(hero.Faction) && ValidFaction(region.Owner) && AtWar(hero.Faction, region.Owner)))
        {
            return "observanceVisit";
        }

        if (aid.Grain > 0 && (!ValidFaction(entry.Court) || region.Owner != entry.Court))
        {
            return "held";
        }

        ContentId? festival = _beatDefs[entry.Beat].When.MissedLocalFestival;
        for (int i = _sagaLog.Count - 1; i >= 0 && _sagaLog[i].Day >= entry.Day; i--)
        {
            SagaEntry prior = _sagaLog[i];
            SagaBeatDef beat = _beatDefs[prior.Beat];
            if (prior.Day == entry.Day && prior.Region == entry.Region && _sagaChosen[i] is >= 0 and var answer
                && beat.When.MissedLocalFestival == festival && beat.Options[answer].ObservanceAid is not null)
            {
                return "observanceShared";
            }
        }

        return region.Food < aid.Grain ? "observanceGrain" : null;
    }

    private void ShareObservance(int site, int owner, FestivalDef festival, LocalObservance local)
    {
        foreach (Character person in _people)
        {
            if (!person.IsAlive || person.Post == CharacterPost.Prisoner || person.TravelTo >= 0
                || IsJailed(person) || person.HeldBy >= 0 || LocationOf(person) != site
                || (ValidFaction(owner) && ValidFaction(person.Faction) && AtWar(person.Faction, owner)))
            {
                continue;
            }

            if (festival.Calm > 0)
            {
                AddStress(person, -festival.Calm);
            }

            if (local.Rations > 0 && DailyOf(person.Id) is { } provisions)
            {
                provisions.Rations = Math.Min(MaxRations, provisions.Rations + local.Rations);
            }
        }
    }

    private void KeepFestival(int f, int index, int day)
    {
        FestivalDef def = FestivalDefs[index];
        int seat = CapitalOf(f);
        if (!Keeps(f, def) || FestivalHost(f, seat, def) != FestivalHostStatus.Funded)
        {
            return;
        }

        _factions[f].Silver -= def.Cost;
        for (int p = 0; p < _people.Count; p++)
        {
            Character person = _people[p];
            if (person.IsAlive && person.Faction == f && person.Post != CharacterPost.Prisoner && def.Calm > 0)
            {
                AddStress(person, -def.Calm);
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FestivalKept, seat, -1, -1, f, Value: index, Amount: def.Cost));
        if (def.Contest is null)
        {
            return;
        }

        Character? best = null;
        Character? second = null;
        int bestScore = int.MinValue;
        int secondScore = int.MinValue;
        for (int p = 0; p < _people.Count; p++)
        {
            Character person = _people[p];
            if (!CanEnterFestivalContest(person, f) || LocationOf(person) != seat)
            {
                continue;
            }

            int score = FestivalScore(person, def, day);
            if (score > bestScore)
            {
                second = best;
                secondScore = bestScore;
                best = person;
                bestScore = score;
            }
            else if (score > secondScore)
            {
                second = person;
                secondScore = score;
            }
        }

        if (best is null)
        {
            return;
        }

        _factions[f].Silver -= def.Purse;
        best.Silver += def.Purse;
        best.Fame += def.Fame;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FestivalContestWon, seat, -1, -1, f, best.Id, second?.Id ?? -1, Value: index, Amount: def.Purse));
    }
}
