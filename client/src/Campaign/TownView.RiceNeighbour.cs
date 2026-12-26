using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Give residents already on this street first refusal. Only fill a
    // visitor slot if nobody present can take the measure from the porter.
    private Npc? RiceNeighbour(Npc lead)
    {
        if (_run is not { } run || WatchReport is not { Won: true, Grain: > 0 } report) return null;
        // A return visit can restore only the person who actually took the
        // rice. A missing neighbour does not pass the job to someone else.
        var prior = run.RecentRiceHandoff(_region);
        if (prior is { Receiver: < 0 }) return null;
        // Gate walks and the trader's return are staged after the watch.
        // Leave both appointments their own people on a local delivery.
        int greeter = report.Local && run.WalkThroughGate == _region && run.WalkToVenue == null
            ? run.GateHostAt(_region) : -1;
        int buyer = report.Local && StallCargo is { MarketSold: false } cargo ? cargo.MarketBuyer : -1;
        Character? best = null;
        int score = int.MinValue;
        Npc? here = null;
        foreach (var npc in _npcs)
        {
            if (npc.Id < 0 || WaitingForDeliveryTalk(npc) || npc == _caller?.Speaker
                || npc == _approachingLead?.Speaker || npc == _roadTalk?.Speaker
                || !FreeForRice(npc, lead) || run.World.CharacterById(npc.Id) is not { } person) continue;
            if (Consider(person)) here = npc;
        }
        if (here != null || !HasVisitorSpace()) return here;

        foreach (var person in run.World.People)
        {
            if (person.Region != _region || _npcs.Exists(n => n.Id == person.Id)) continue;
            Consider(person);
        }
        if (best == null) return null;
        AddNamedResident(best);
        // Spawning can reveal a prior engagement, e.g. bringing news.
        return FreeForRice(_npcs[^1], lead) ? _npcs[^1] : null;

        bool Consider(Character person)
        {
            if (person.Id == greeter || person.Id == buyer || prior != null && person.Id != prior.Receiver) return false;
            if (RiceDuty(person, lead) is not int priority || priority < score
                || priority == score && best != null && person.Id >= best.Id) return false;
            best = person;
            score = priority;
            return true;
        }
    }

    private Npc? LocalRicePorter(Npc lead)
    {
        // The watch has come home already. Prefer a neighbour without an
        // upcoming shift, leaving the lunch guest and bowl bearers in place.
        return _npcs.Where(n => n.Id < 0 && FreeForRice(n, lead) && SearchDutyFree(n)
            && n.AfterWorkRoute == null && !WaitingForDeliveryTalk(n) && !BusyAtStop(n)
            && n != _caller?.Speaker && n != _followedWorker && n != _doorWorker)
            .OrderBy(n => n.Work.HasValue).FirstOrDefault();
    }

    // Recheck the same appointment on a world tick, without making a new
    // choice as people walk in and out of range or stop to talk.
    private bool CanReceiveRice(Npc npc, Npc lead) => FreeForRice(npc, lead)
        && _run?.World.CharacterById(npc.Id) is { } person && RiceDuty(person, lead) != null;

    private bool FreeForRice(Npc npc, Npc lead) => npc != lead && npc != _parted?.Person
        && npc != _unloader && npc != _hostTrip?.Walker && npc != _errandWalk?.Leader
        && !HasBasket(npc) && CanWaitForVisitor(npc) && CanGiveLocalLead(npc);

    private int? RiceDuty(Character person, Npc lead)
    {
        if (_run is not { } run || WatchReport is not { Won: true, Grain: > 0 } report
            || person.Id == lead.Id || person.Governs >= 0 || person.Army >= 0 || person.Follows >= 0
            || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier)
            || person.Stress >= 70 || !CanShowResident(person) || IsPassGuest(person.Id)) return null;
        var world = run.World;
        if (world.CharacterById(report.Offer.Hero) is not { } escort
            || world.IsHero(person.Id) || world.IsOfficer(person) || world.IsAsleep(person)
            || world.IsBusy(person) || world.IsWorkingMarketShift(person) || world.MissionOf(person.Id) != null
            || run.WalkToContactId == person.Id || world.KitchenVisitFor(run.HeroId)?.Visitor == person.Id
            || run.OngoingConversation(run.HeroId) == person.Id || run.DayPay(person.Id) is { Left: true }
            || run.SagaGreetingsAt(_region).ContainsKey(person.Id)
            || world.SpouseVisitFor(run.HeroId) is { Finished: false } visit
                && (person.Id == visit.Host || person.Id == visit.Visitor || person.Id == visit.Cover
                    || person.Id == visit.OtherVisitor || person.Id == visit.Friend)
            || world.TestimonyFor(run.HeroId) is { Stage: not TestimonyStage.Closed } hearing
                && (person.Id == hearing.Witness || person.Id == hearing.Listener)
            || escort.Nemesis == person.Id || person.Nemesis == escort.Id) return null;
        int owner = world.Regions[_region].Owner;
        if (owner >= 0 && person.Faction >= 0 && world.AtWar(owner, person.Faction)) return null;

        int trust = world.OpinionOf(person, escort);
        if (trust <= -30) return null;
        bool family = false;
        if (world.CharacterById(lead.Id) is { } porter)
        {
            int regard = world.OpinionOf(person, porter);
            if (regard <= -30 || person.Nemesis == porter.Id || porter.Nemesis == person.Id) return null;
            family = person.Spouse == porter.Id || person.House >= 0 && person.House == porter.House;
            // The local captain is both the escort and the giver.
            if (porter.Id != escort.Id) trust += regard;
        }
        // Family can ask a less charitable neighbour to help. A household
        // short of a meal has a reason to come even without personal ties.
        var nature = world.PersonalityOf(person);
        int need = person.Silver < CampaignWorld.MealPrice ? 20 : 0;
        int will = nature.Compassion + nature.Honor + trust + need - person.Stress / 2;
        if (will < (family ? -30 : 20)) return null;
        return will + (family ? 50 : 0);
    }
}
