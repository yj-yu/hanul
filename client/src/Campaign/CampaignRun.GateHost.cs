using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // The hero is still spending time with this person. A generic busy flag
    // (work, jail, injury...) is not evidence of a shared conversation. Check
    // the existing cooldown, time window and saved reply in either language.
    internal int OngoingConversation(int hero)
    {
        if (World.LifeOf(hero) is not { Asked.Count: > 0 } life || life.BusyUntil <= World.Tick)
            return -1;

        int began = life.BusyUntil - CampaignWorld.InteractionHours * CampaignWorld.TicksPerHour;
        LifeAsked last = life.Asked[^1];
        if (began < 0 || began >= World.Tick || last.Day != began / CampaignWorld.TicksPerDay
            || (uint)last.Interaction >= World.InteractionList.Count) return -1;

        var names = World.InteractionList[last.Interaction].Names;
        foreach (var turn in ConversationsWith(hero, last.Other))
        {
            if (turn.Tick <= began) break;
            if (turn.Question == names.Ko || turn.Question == names.En) return last.Other;
        }
        return -1;
    }

    // Only the destination remembers this meeting. The caller still checks
    // presence and duties, including arrivals later than the player.
    internal bool ArrivedTogether(int person, int region) =>
        World.SoulOf(person)?.Memories.Any(m => m.Kind == MemoryKind.SetOutTogether
            && m.Other == HeroId && m.Value == region && World.Day - m.Day is >= 0 and <= 2) == true;

    // Never schedule a second welcome on a quick trip out of the gate.
    // As in a loaded town we retain the stop, not a route through old tiles.
    internal SavedHostStop? LastHostStop { get; set; }
    internal SavedBowlRound? BowlRound { get; set; }

    internal SavedHostStop? RecentHost(int region) =>
        LastHostStop is { } stop && stop.Region == region && stop.Fits(World, HeroId) ? stop : null;

    // Ask once on entry. An idle army can bring its commander home, but nobody
    // riding in the column can already be waiting inside the gate.
    internal int GateHostAt(int region)
    {
        if (Autoplay || region < 0 || RecentHost(region) != null || Hero is not { } hero || StationaryTownOf(hero) != region
            || hero.Post == CharacterPost.Prisoner || World.IsJailed(hero) || World.IsAsleep(hero))
            return -1;

        bool occupied = World.IsBusy(hero);
        int partner = occupied ? OngoingConversation(hero.Id) : -1;
        if (occupied && partner < 0) return -1;

        if (DutyAt(region).Contested || LetterForOffice(region) != null || ReturningPorters(region) != null)
            return -1;
        int side = World.ServiceOf(hero);
        int owner = World.Regions[region].Owner;
        if (side >= 0 && owner >= 0 && World.AtWar(side, owner)) return -1;

        bool ownCourt = side >= 0 && owner == side && World.RulerOf(side)?.Id == hero.Id;
        var greetings = SagaGreetingsAt(region);
        int? volunteer = World.KitchenVisitFor(hero.Id)?.Visitor;
        var visit = World.SpouseVisitFor(hero.Id);
        var hearing = World.TestimonyFor(hero.Id);
        // Once friends, family and duties have had first choice, a fellow
        // traveller may carry a lantern for a lone stranger. The escort
        // ends at the square. Only an actual invitation can take them on.
        bool alone = !occupied && hero.Post == CharacterPost.Drifter && hero.Army < 0
            && World.CompanionCount(hero.Id) == 0 && NewsArrival == null;
        // The last unpaid companion still has a word at this gate.
        bool visiting = alone && side < 0 && owner >= 0 && hero.Follows < 0 && StrandedAt(region) < 0
            && WalkToContactId == null && WalkToVenue == null && !WalkToKeeper && ReturnToPost == null
            && FamilyVisit?.Region != region && WorkMeeting(region) == null && ReturnedSearcher(region) == -1
            && AwaitingBattle == null && World.MissionOf(hero.Id) == null && World.Regions[region].CapturingFaction < 0
            && World.ReputeIn(hero.Id, region) >= 0 && OpenForLocalWelcome(hero, region, owner);
        bool arrival = visiting && FirstVisitToday(region);
        int local = -1;
        (bool Supper, int Opinion) welcome = default;
        int stranger = -1, willingness = 0;
        int host = -1;
        (int Priority, int Opinion) best = default;
        foreach (Character person in World.People)
        {
            if (occupied && person.Id != partner || DayPay(person.Id) is { Left: true }) continue;
            bool otherCourt = person.Faction >= 0 && person.Faction != side;
            if (person.Region != region || person.Id == hero.Id || person.Army >= 0 || person.Follows >= 0
                || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.Governor or CharacterPost.General)
                || otherCourt && (!visiting || person.Faction != owner || person.Post != CharacterPost.Courtier || person.Governs >= 0)
                || World.IsHero(person.Id) || World.IsOfficer(person)
                || !person.IsAdultAt(World.Day, World.DaysPerYear) || StationaryTownOf(person) != region
                || World.IsBusy(person) || World.IsAsleep(person) || World.MissionOf(person.Id) != null
                || person.Nemesis == hero.Id || hero.Nemesis == person.Id
                || person.RelationWith(hero.Id) < 0 || hero.RelationWith(person.Id) < 0)
                continue;

            // Leave named speakers and anyone covering a shift at their own meeting.
            if (greetings.ContainsKey(person.Id) || volunteer == person.Id
                || visit is { Finished: false } v && (person.Id == v.Host || person.Id == v.Visitor || person.Id == v.Cover)
                || hearing is { Stage: not TestimonyStage.Closed } t && (person.Id == t.Witness || person.Id == t.Listener))
                continue;

            // A local may light the way, never offer service on behalf of their court.
            if (otherCourt)
            {
                if (host < 0 && stranger < 0 && LocalWelcome(person, hero, region, arrival) is { } offer
                    && (local < 0 || offer.CompareTo(welcome) > 0))
                    (local, welcome) = (person.Id, offer);
                continue;
            }

            int priority = World.BondOf(person, hero) switch
            {
                BondKind.Spouse => 5,
                BondKind.Kin or BondKind.Sworn => 4,
                BondKind.Lover or BondKind.Friend or BondKind.Comrade or BondKind.Mentor => 3,
                BondKind.Rival => 0,
                _ when ArrivedTogether(person.Id, region) => 2,
                _ when World.SoulOf(person.Id)?.Memories.Any(m => m.Other == hero.Id && m.Kind is
                    MemoryKind.Befriended or MemoryKind.FoughtBeside or MemoryKind.ReputationDefended
                    or MemoryKind.PersonalSupportReceived or MemoryKind.HonoredMyFallen) == true => 2,
                _ when ownCourt && person.Faction == side && (person.Post == CharacterPost.Courtier
                    || person.Post == CharacterPost.Governor && person.Governs == region) => 1,
                _ => 0,
            };
            if (priority == 0)
            {
                if (alone && host < 0 && person.Post == CharacterPost.Drifter
                    && World.BondOf(person, hero) == BondKind.None && World.OpinionOf(person, hero) >= 0
                    && World.CompanionObstacle(hero, person) == null)
                {
                    int chance = World.CompanionChance(hero, person);
                    if (chance >= 50 && chance > willingness) (stranger, willingness) = (person.Id, chance);
                }
                continue;
            }

            // People are in ID order. Keep the first equally willing resident across reloads.
            int opinion = World.OpinionOf(person, hero);
            if (opinion < 0 || (priority, opinion).CompareTo(best) <= 0) continue;
            best = (priority, opinion);
            host = person.Id;
        }
        if (stranger < 0) stranger = local;
        // A worker we already know is waiting in the square. Leave an
        // actual homecoming or appointment ahead of this ordinary return.
        if (host < 0 && stranger >= 0 && (IncomingPorter(region) >= 0
            || World.ReturningMarketDelivery(hero, region) is { } load
                && World.CharacterById(load.Partner) is { } hand && CanFinishDelivery(hand, region, personal: true)))
            return -1;
        return host >= 0 ? host : stranger;
    }

    // DutyAt does not expose another court's guard. Outlaws do not count
    // towards InvaderStrengthAt but a battle or a raid still closes this gate.
    private bool OpenForLocalWelcome(Character hero, int region, int owner)
    {
        var armies = World.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            var army = armies[i];
            if (army.Node == region && army.IsAlive && (army.Raiding || army.State == ArmyState.InBattle
                || !army.Outlaw && army.Strength > 0 && World.HostileTo(army, owner))) return false;
        }

        // Mirror the watch that takes this crossing in TownView.AssembleWatch.
        // A completed search, unloaded cart or local patrol at the market
        // leaves room for a welcome. A second lit invitation would go nowhere.
        if (World.RallyAt(region) is not { } report || World.Day - report.Offer.Day is < 0 or > 1
            || !report.Local && report.Offer.Hero != hero.Id) return true;
        if (!report.Won)
            return SearchWatchFinished(region) || (uint)report.Offer.Way >= (uint)World.Ways.Count
                || World.Ways[report.Offer.Way].Remains < CampaignWorld.SpentStock;
        return report.Local || MarketGrain(region) != null
            || World.SoulOf(hero.Id)?.Memories.Any(m => m.Kind == MemoryKind.SharedMarketShift
                && m.Region == region && m.Day >= report.Offer.Day && m.Day <= World.Day) == true;
    }

    private bool FirstVisitToday(int region)
    {
        // The opening walk can finish before ClaimHeroCommand runs.
        if (AwaitingInitialClaim) return true;
        if (Explorer is not { } explorer) return false;
        var journal = explorer.Journal;
        for (int i = journal.Count - 1; i >= 0 && journal[i].Day == World.Day; i--)
            if (journal[i].Region == region && journal[i].Kind is JournalKind.Began or JournalKind.Region)
                return true;
        return false;
    }

    private (bool Supper, int Opinion)? LocalWelcome(Character person, Character hero, int region, bool arrival)
    {
        // A seat, a chat or a missed supper is not a shared meal.
        bool dined = World.Day > 0 && World.SharedTable(new TableMeal(hero.Id, person.Id, region, World.Day - 1, Rice: false));
        if (!arrival && !dined || !CanMeetHere(person, region, afterShift: false)
            || !World.MayCouncil(person, person.Faction) || World.RegencyOf(person.Faction)?.Regent == person.Id
            || person.Stress >= 80 || OnSearchShift(region, person.Id)
            || RecentRiceHandoff(region) is { } hand && hand.Day == World.Day && hand.Receiver == person.Id
            || World.RallyAt(region) is { Local: true, Won: true } cart && cart.Offer.Hero == person.Id
                && World.Day - cart.Offer.Day is 0 or 1
            || World.SoulOf(person.Id) is not { } soul || soul.LastWith(hero.Id, MemoryKind.Quarrelled) >= World.Day - 1
            || World.BondOf(person, hero) is BondKind.Rival or BondKind.Nemesis) return null;

        // Seated ministers keep office hours. Watch and military duties extend through the night.
        int seat = World.SeatOf(person);
        if (seat >= 0 && (!World.IsNight || World.SeatList[seat].Id.Name is "watch" or "marshal")) return null;

        if (!dined && (person.HasTrait(CharacterTrait.Cruel) || !person.HasTrait(CharacterTrait.Kind)
            && !soul.Quirks.Any(q => (uint)q < World.QuirkList.Count && World.QuirkList[q].Id.Name == "generous_host")))
            return null;

        int fear = World.FearOf(person, hero);
        if (fear >= CampaignWorld.TerrifiedMargin || person.HasTrait(CharacterTrait.Cautious)
            && fear > CampaignWorld.IntimidatedMargin && person.RelationWith(hero.Id) == 0) return null;
        int regard = World.OpinionOf(person, hero);
        return regard >= 0 ? (dined, regard) : null;
    }
}
