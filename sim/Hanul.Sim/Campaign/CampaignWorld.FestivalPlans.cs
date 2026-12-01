using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public enum FestivalHostStatus
{
    Funded,
    NoSeat,
    NoRuler,
    ShortOfSilver,
}

public enum FestivalArrivalStatus
{
    AtSeat,
    BeforeCutoff,
    MissesCutoff,
    NotEligible,
    NoDirectEstimate,
}

public readonly record struct FestivalContestPlan(int Court, int Festival, int Day, int Seat, int RequiredSilver, Ability Discipline, FestivalHostStatus Host)
{
    // DailyUpkeep runs on the last tick of this day, before TravellersStep.
    public long CutoffTick => (Day + 1L) * CampaignWorld.TicksPerDay - 1;
}

public readonly record struct FestivalArrivalEstimate(FestivalArrivalStatus Status, int ArrivalTick = -1);

public sealed partial class CampaignWorld
{
    public (int Festival, int Day) NextFestivalContest(int faction, int fromDay) =>
        NextFestival(faction, fromDay, contestOnly: true);

    /// <summary>The host requirements as of now, independent of income or events before the advertised day.</summary>
    public FestivalContestPlan? FestivalContestOf(int faction, int index, int day)
    {
        if ((uint)index >= (uint)FestivalDefs.Count || FestivalDefs[index] is not { Contest: not null } def || !Keeps(faction, def))
        {
            return null;
        }

        (Season? season, int dayOfSeason) = SeasonOf(day);
        if (season?.Id != def.Season || def.Day != dayOfSeason + 1)
        {
            return null;
        }

        int seat = CapitalOf(faction);
        return new FestivalContestPlan(faction, index, day, seat, FestivalCost(def), AbilityOf(def.Contest), FestivalHost(faction, seat, def));
    }

    /// <summary>A hero's current contest eligibility and immediate one-leg ride, before any future delays.</summary>
    public FestivalArrivalEstimate FestivalArrivalOf(Character hero, FestivalContestPlan plan)
    {
        if (!CanEnterFestivalContest(hero, plan.Court))
        {
            return new FestivalArrivalEstimate(FestivalArrivalStatus.NotEligible);
        }

        if (plan.Seat < 0)
        {
            return new FestivalArrivalEstimate(FestivalArrivalStatus.NoDirectEstimate);
        }

        int where = LocationOf(hero);
        int eta;
        if (hero.TravelTo >= 0)
        {
            if (hero.TravelTo != plan.Seat || !MayTravel(hero) || IsHalted(hero))
            {
                return new FestivalArrivalEstimate(FestivalArrivalStatus.NoDirectEstimate);
            }

            eta = Math.Max(Tick, hero.ArriveTick);
        }
        else if (where == plan.Seat)
        {
            return new FestivalArrivalEstimate(FestivalArrivalStatus.AtSeat);
        }
        else if (QuoteRoadDeparture(hero, plan.Seat) is { } ride)
        {
            eta = Tick + ride.TravelTicks;
        }
        else
        {
            return new FestivalArrivalEstimate(FestivalArrivalStatus.NoDirectEstimate);
        }

        return new FestivalArrivalEstimate(eta < plan.CutoffTick ? FestivalArrivalStatus.BeforeCutoff : FestivalArrivalStatus.MissesCutoff, eta);
    }

    private static int FestivalCost(FestivalDef def) => def.Cost + (def.Contest is null ? 0 : def.Purse);

    private FestivalHostStatus FestivalHost(int faction, int seat, FestivalDef def)
    {
        if (seat < 0)
        {
            return FestivalHostStatus.NoSeat;
        }

        if (RulerOf(faction) is null)
        {
            return FestivalHostStatus.NoRuler;
        }

        return _factions[faction].Silver >= FestivalCost(def) ? FestivalHostStatus.Funded : FestivalHostStatus.ShortOfSilver;
    }

    private bool CanEnterFestivalContest(Character person, int faction) =>
        person.IsAlive && person.IsAdultAt(Day, DaysPerYear) && person.Post is not (CharacterPost.Prisoner or CharacterPost.Child)
        && (person.Faction < 0 || person.Faction == faction || !AtWar(person.Faction, faction));
}
