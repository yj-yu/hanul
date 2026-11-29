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
            if (FestivalDefs[i].Season == season.Id && FestivalDefs[i].Day == dayOfSeason + 1)
            {
                due.Add(i);
            }
        }

        return due;
    }

    /// <summary>The next festival the court keeps, as (festival index, day), searching a year ahead from the day; (-1, -1) for none.</summary>
    public (int Festival, int Day) NextFestival(int faction, int fromDay)
    {
        for (int day = fromDay; day < fromDay + DaysPerYear; day++)
        {
            foreach (int i in FestivalsOn(day))
            {
                if (Keeps(faction, FestivalDefs[i]))
                {
                    return (i, day);
                }
            }
        }

        return (-1, -1);
    }

    /// <summary>True when the court's culture keeps the festival.</summary>
    public bool Keeps(int faction, FestivalDef def) =>
        faction >= 0 && faction < _factions.Length && (def.Cultures.Count == 0 || def.Cultures.Contains(_factions[faction].Culture));

    /// <summary>A contestant's score: their ability plus the day's luck, a fixed mix of who they are and the day.</summary>
    public int FestivalScore(Character person, FestivalDef def, int day) =>
        EffectiveAbility(person, AbilityOf(def.Contest ?? "charm")) + (((person.Id * 7) + (day * 13) + def.Day) % (FestivalLuck + 1));

    private void FestivalsDaily(int day)
    {
        foreach (int i in FestivalsOn(day))
        {
            for (int f = 0; f < _factions.Length; f++)
            {
                KeepFestival(f, i, day);
            }
        }
    }

    private void KeepFestival(int f, int index, int day)
    {
        FestivalDef def = FestivalDefs[index];
        int seat = CapitalOf(f);
        if (!Keeps(f, def) || seat < 0 || RulerOf(f) is null || _factions[f].Silver < def.Cost + (def.Contest is null ? 0 : def.Purse))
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
            if (!person.IsAlive || !person.IsAdultAt(Day, DaysPerYear) || person.Post is CharacterPost.Prisoner or CharacterPost.Child
                || LocationOf(person) != seat || (person.Faction >= 0 && person.Faction != f && AtWar(person.Faction, f)))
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
