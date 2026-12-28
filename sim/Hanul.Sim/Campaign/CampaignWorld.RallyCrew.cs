using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>The paid local pair. Start is the activity tick and Until is the first tick off work.</summary>
public readonly record struct RallyCrew(int Town, int Start, int Until, int Giver, int Receiver)
{
    // This is a link between two existing records. Never pay another wage
    // or issue another load of grain while restoring the link.
    internal static IReadOnlyList<RallyCrew> Restore(CampaignWorld world, int hero, IReadOnlyList<RallyCrew>? records,
        SavedRiceHandoff? handoff)
    {
        if (records is not { Count: > 0 }) return [];
        List<RallyCrew> kept = [];
        foreach (var crew in records)
        {
            if (kept.Any(other => other.Town == crew.Town)
                || handoff != null && handoff.Region == crew.Town && handoff.Day == crew.Start / CampaignWorld.TicksPerDay
                    && handoff.Fits(world, hero)
                || !world.HasRallyCrew(hero, crew)) continue;
            kept.Add(crew);
        }
        return kept;
    }
}

public sealed partial class CampaignWorld
{
    /// <summary>Snapshot before advancing the bell. A battle on the bell itself is too late.</summary>
    public IReadOnlyList<RallyReport> RalliesBeforeMarket(int hero)
    {
        if (_rallies.Count == 0 || (Tick + 1) % TicksPerDay != MarketCrewHour * TicksPerHour) return [];
        return _rallies.Values.Where(r => r is { Won: true, Local: false, Grain: > 0 }
            && r.Offer.Day == Day && r.Offer.Hero == hero && !WatchMealServed(r)).ToArray();
    }

    /// <summary>Ask just after the morning step. A later visit cannot volunteer an earlier shift.</summary>
    public RallyCrew? OpeningRallyCrew(RallyReport report)
    {
        int town = report.Offer.Town;
        if (Tick % TicksPerDay != MarketCrewHour * TicksPerHour || RallyAt(town) != report) return null;

        // ChooseMarketCrew calls the earlier of the two residents in ID order the lead.
        // Use their saved work records, since the town news can scroll away or be reloaded.
        foreach (var person in _people)
        {
            if (person.Region != town || ActiveMarketPartnerOf(person) is not int partner
                || partner <= person.Id || LifeOf(person.Id) is not { } life) continue;
            var crew = new RallyCrew(town, Tick - 1, life.BusyUntil, person.Id, partner);
            if (CanKeepRallyCrew(report, crew)) return crew;
        }
        return null;
    }

    /// <summary>The finished sacks stay at this market for the same day as any other delivery.</summary>
    public bool HasRallyCrew(int hero, RallyCrew crew) =>
        RallyAt(crew.Town) is { } report && report.Offer.Hero == hero
        && VerifiedRallyCrew(report, crew, finished: Tick > crew.Until);

    /// <summary>Validate the same two workers through the release tick, including after a load.</summary>
    public bool CanKeepRallyCrew(RallyReport report, RallyCrew crew) =>
        VerifiedRallyCrew(report, crew, finished: false);

    private bool VerifiedRallyCrew(RallyReport report, RallyCrew crew, bool finished)
    {
        int town = crew.Town;
        int day = crew.Start / TicksPerDay;
        if (report is not { Won: true, Local: false, Grain: > 0 } || report.Offer.Town != town
            || report.Offer.Day != day || RallyAt(town) != report || WatchMealServed(report)
            || !IsHero(report.Offer.Hero) || CharacterById(report.Offer.Hero) is not { IsAlive: true } escort
            || crew.Start < 0 || Tick <= crew.Start || (!finished && Tick > crew.Until)
            || crew.Until / TicksPerDay != day || Tick - (long)crew.Until >= TicksPerDay
            || crew.Start % TicksPerDay != MarketCrewHour * TicksPerHour - 1
            || (day + town) % MarketCrewInterval != 0
            || !_content.TryGetActivity(MarketShiftActivity, out var work)
            || work is not { Venue: "market", Hours: > 0, Crime: false, Check: null, Cost: 0 }
            || crew.Until != crew.Start + (long)work.Hours * TicksPerHour
            || crew.Giver >= crew.Receiver || IsHero(crew.Giver) || IsHero(crew.Receiver)
            || CharacterById(crew.Giver) is not { } giver
            || CharacterById(crew.Receiver) is not { } receiver
            || RecentMarketDelivery(giver, town) is not { } load || load.Partner != receiver.Id
            || load.Day != day || load.Until != crew.Until) return false;
        if (finished) return true;
        if (CityAt(town) is not { Peril: 0, Hard: 0 } || _regions[town].CapturingFaction >= 0 || WarIn(town)) return false;

        return giver.Nemesis != receiver.Id && receiver.Nemesis != giver.Id
            && giver.RelationWith(receiver.Id) >= 0 && receiver.RelationWith(giver.Id) >= 0
            && Available(giver) && Available(receiver);

        // RecentMarketDelivery checks both receipts. After clocking out it still describes
        // the sacks even when a porter has left, fallen asleep or accepted another job.
        bool Available(Character person)
        {
            int id = person.Id;
            int owner = _regions[town].Owner;
            if (person.Region != town || !HasOwnWill(person) || !Mingles(person) || !MayTravel(person)
                || IsAsleep(person) || LifeOf(id)?.BusyUntil != crew.Until || person.Stress >= 70
                || owner >= 0 && person.Faction >= 0 && AtWar(owner, person.Faction)
                || person.Nemesis == escort.Id || escort.Nemesis == id || OpinionOf(person, escort) <= -30
                || Awaiting(id) || EncounterOf(id) != null || MissionOf(id) != null || CourseOf(id) != null
                || OathOf(id) != null || AteWithSomeone(id) || SoulOf(id) is not { } soul
                || InnStaysOrReturns(soul) || PendingGuestWelcome(soul) != null || ReliefReturnIntentOf(soul) != null)
                return false;

            foreach (var visit in _spouseVisits)
                if (!visit.Finished && (visit.Host == id || visit.Visitor == id || visit.Friend == id
                    || visit.OtherVisitor == id || visit.Cover == id)) return false;
            foreach (var visit in _kitchenVisits)
                if (visit.Visitor == id) return false;
            foreach (var hearing in _testimonies)
                if (hearing.Stage != TestimonyStage.Closed && (hearing.Witness == id || hearing.Listener == id)) return false;
            return true;
        }
    }
}
