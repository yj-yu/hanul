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
        int stranger = -1, willingness = 0;
        int host = -1;
        (int Priority, int Opinion) best = default;
        foreach (Character person in World.People)
        {
            if (occupied && person.Id != partner || DayPay(person.Id) is { Left: true }) continue;
            if (person.Region != region || person.Id == hero.Id || person.Army >= 0 || person.Follows >= 0
                || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.Governor or CharacterPost.General)
                || person.Faction >= 0 && person.Faction != side || World.IsHero(person.Id) || World.IsOfficer(person)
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
        // A worker we already know is waiting in the square. Leave an
        // actual homecoming or appointment ahead of this ordinary return.
        if (host < 0 && stranger >= 0 && (IncomingPorter(region) >= 0
            || World.ReturningMarketDelivery(hero, region) is { } load
                && World.CharacterById(load.Partner) is { } hand && CanFinishDelivery(hand, region, personal: true)))
            return -1;
        return host >= 0 ? host : stranger;
    }
}
