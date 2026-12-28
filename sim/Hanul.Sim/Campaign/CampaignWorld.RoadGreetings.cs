using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A greeting applies to the traveller's present leg rather than a future journey by the same person.</summary>
public readonly record struct RoadGreeting(int Person, int Way, int Destination, int Arrival);

/// <summary>One unit of food offered to a traveller on their present leg.</summary>
public readonly record struct RoadFoodGift(RoadGreeting Contact, int Commodity);

/// <summary>What a traveler can offer for a remembered gift on this leg.</summary>
public readonly record struct RoadFoodRepayment(RoadGreeting Contact, int GiftDay, bool Provisions = true,
    int WarningWay = -1, int DirectionsTo = -1);

public enum RoadFoodReply { Provisions, Warning, Directions }

/// <summary>A guide can hear about a place they recommended, and may know a public well there.</summary>
public readonly record struct RoadGuideReunion(RoadGreeting Contact, int Destination, int NoteDay, bool CanAskAboutWell);

public sealed partial class CampaignWorld
{
    private const int RoadGreetingRange = 55;
    private const int RoadGreetingRestDays = 3;
    private const int RoadRecognitionDays = 24;
    public const int RoadFoodRepaymentRations = 2;
    public const int RoadGuideTrustForWell = 12;

    /// <summary>The traveler still remembers meeting this hero on the road.</summary>
    public bool RemembersRoadGreeting(int person, int hero) =>
        SoulOf(person)?.LastWith(hero, MemoryKind.MetOnRoad) is int day
        && day >= 0 && Day - day is >= 0 and < RoadRecognitionDays;

    /// <summary>Whether two independent riders are close enough along their common land journey to greet.</summary>
    public RoadGreeting? QuoteRoadGreeting(Character hero, Character other) =>
        SoulOf(hero.Id)?.LastWith(other.Id, MemoryKind.MetOnRoad) >= Day - RoadGreetingRestDays + 1
            ? null
            : QuoteRoadContact(hero, other);

    /// <summary>Whether the travellers can hear each other on the road, independent of greeting cooldowns or supplies.</summary>
    public bool CanTalkOnRoad(Character hero, Character other) => QuoteRoadContact(hero, other).HasValue;

    /// <summary>While stopped, offer one unit from the largest edible stack in the hero's satchel.</summary>
    public RoadFoodGift? QuoteRoadFoodGift(Character hero, Character other)
    {
        if (WayfarerOf(hero.Id) is not { Halted: true } cargo || IsHero(other.Id) ||
            SoulOf(other.Id)?.LastWith(hero.Id, MemoryKind.ReceivedRoadFood) >= Day - RoadGreetingRestDays + 1 ||
            QuoteRoadContact(hero, other) is not { } contact)
        {
            return null;
        }

        int commodity = LargestEdibleStack(cargo);
        return commodity >= 0 ? new RoadFoodGift(contact, commodity) : null;
    }

    private int LargestEdibleStack(Wayfarer cargo)
    {
        int commodity = -1;
        int units = 0;
        for (int i = 0; i < cargo.Satchel.Length; i++)
        {
            if (cargo.Satchel[i] > units && TrailFood(i))
            {
                commodity = i;
                units = cargo.Satchel[i];
            }
        }

        return commodity;
    }

    /// <summary>A traveler can repay a remembered meal after setting out from a different place.</summary>
    public RoadFoodRepayment? QuoteRoadFoodRepayment(Character hero, Character other) =>
        RoadFoodRepaymentFor(hero, other)?.Offer;

    private (RoadFoodRepayment Offer, Memory Gift)? RoadFoodRepaymentFor(Character hero, Character other)
    {
        if (IsAsleep(hero) || IsHero(other.Id) || SoulOf(other.Id) is not { } soul
            || QuoteRoadContact(hero, other) is not { } contact)
            return null;

        foreach (Memory gift in RecentRoadAccounts(soul, MemoryKind.ReceivedRoadFood, MemoryKind.RoadFoodDiscussed))
        {
            if (gift.Other != hero.Id || gift.Region == other.Region)
                continue;

            // Keep enough silver for the giver's own next meal.
            bool provisions = DailyOf(hero.Id) is { Rations: <= 1 } && FeelsNeeds(hero)
                && other.Silver >= (RoadFoodRepaymentRations + 1) * MealPrice;
            int warning = RoadFoodWarningWay(hero, other, contact.Way);
            int directions = RoadFoodDirectionsTo(hero, other, contact.Way);
            if (provisions || warning >= 0 || directions >= 0)
                return (new RoadFoodRepayment(contact, gift.Day, provisions, warning, directions), gift);
            break;
        }
        return null;
    }

    private int RoadFoodWarningWay(Character hero, Character traveller, int currentWay)
    {
        if (hero.TravelTo != traveller.Region || ExplorerOf(hero.Id) is not { } explorer)
            return -1;

        Dictionary<int, int> known = KnownBanditReports(explorer);
        bool UnreportedCamp(int way) => way >= 0 && _ways[way].Camp > 0 && !known.ContainsKey(way);
        // An oncoming rider can describe the part of the current road they already crossed.
        if (UnreportedCamp(currentWay) && RoadGreetingProgress(traveller) >= 500 && RoadGreetingProgress(hero) < 500)
            return currentWay;

        // Otherwise ask about roads out of the settlement the other rider just left.
        foreach (int way in _wayOf[traveller.Region])
        {
            if (way != currentWay && UnreportedCamp(way))
                return way;
        }
        return -1;
    }

    private int RoadFoodDirectionsTo(Character hero, Character traveller, int currentWay)
    {
        if (hero.TravelTo != traveller.Region || ExplorerOf(hero.Id) is not { } explorer)
            return -1;

        int destination = -1;
        foreach (int way in _wayOf[traveller.Region])
        {
            if (way < 0 || way == currentWay || WildOf(_ways[way]).Sea)
                continue;

            int next = _ways[way].Other(traveller.Region);
            if (_sea[next] || explorer.Regions[next] != RegionKnowledge.Unknown)
                continue;

            if (HasTown(next))
                return next;
            if (destination < 0)
                destination = next;
        }

        return destination;
    }

    // Match this departure, not an old acquaintance now bound for the same town.
    // Delays and stops on the hero's side do not wait for the other walker.
    public bool SharedGateRoad(Character hero, Character other)
    {
        if (!_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) || !OnRecordedLeg(hero, leg)
            || leg.CliffPath || leg.RetreatLeadTicks != 0 || other.Region != leg.From || other.TravelTo != leg.To
            || other.ArriveTick <= Tick || !MayTravel(other) || SoulOf(other.Id) is not { } soul)
            return false;
        var meeting = new Memory(leg.Departure / TicksPerDay, MemoryKind.SetOutTogether, hero.Id, leg.From, leg.To);
        return soul.Memories.Contains(meeting) && other.ArriveTick == leg.Departure + TravelTicksAt(leg.From, leg.To, leg.Departure);
    }

    private RoadGreeting? QuoteRoadContact(Character hero, Character other)
    {
        if (!IsHero(hero.Id) || hero.Id == other.Id || !MayTravel(hero) || !MayTravel(other) ||
            IsBusy(hero) || IsBusy(other) ||
            WayfarerOf(hero.Id) is { Held: true } || WayfarerOf(other.Id) is { Held: true })
        {
            return null;
        }

        int way = WayOfTraveller(hero);
        if (way < 0 || WayOfTraveller(other) != way ||
            (WildOf(_ways[way]).Sea && !(WildOf(_ways[way]).Tidal && SharedGateRoad(hero, other))) ||
            hero.ArriveTick <= Tick || other.ArriveTick <= Tick)
        {
            return null;
        }

        int myProgress = RoadGreetingProgress(hero);
        int theirProgress = RoadGreetingProgress(other);
        if (hero.Region != other.Region)
        {
            theirProgress = 1000 - theirProgress;
        }

        return Math.Abs(myProgress - theirProgress) <= RoadGreetingRange
            ? new RoadGreeting(other.Id, way, other.TravelTo, other.ArriveTick)
            : null;
    }

    /// <summary>Current progress in per mille for an active road traveller, in their direction of travel.
    /// Use the same read-only estimate for presentation and contact eligibility.</summary>
    public int RoadGreetingProgress(Character person)
    {
        if (RecordedRoadProgress(person) is int progress)
        {
            return progress;
        }

        int from = person.Region;
        int to = person.TravelTo;
        int duration = IsHero(person.Id) ? RideTicks(person, from, to) : TravelTicks(from, to);
        long remaining = (long)person.ArriveTick - Tick;
        return (int)Math.Clamp(1000L - remaining * 1000L / Math.Max(1, duration), 0L, 1000L);
    }

    /// <summary>A new meeting with the same guide after visiting the recorded destination.</summary>
    public RoadGuideReunion? QuoteRoadGuideReunion(Character hero, Character guide)
    {
        if (IsHero(guide.Id) || IsAsleep(hero) || IsAsleep(guide) || Awaiting(hero.Id)
            || QuoteRoadContact(hero, guide) is not { } contact)
            return null;

        foreach (JournalEntry note in UnfinishedRoadDirections(hero, guide.Id))
        {
            var well = new RoadRestStop(note.Region, RoadRestStopKind.PublicWell);
            bool canAsk = guide.RelationWith(hero.Id) >= RoadGuideTrustForWell && ValidRoadRestStop(well.Region, well.Kind)
                && !KnownRoadRestStops(hero).Contains(well);
            return new RoadGuideReunion(contact, note.Region, note.Day, canAsk);
        }

        return null;
    }

    private void TellRoadGuideOnTheWay(TellRoadGuideOnTheWayCommand command)
    {
        RoadGuideReunion reunion = command.Reunion;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(reunion.Contact.Person) is not { } guide
            || QuoteRoadGuideReunion(hero, guide) != reunion
            || command.AskAboutWell && !reunion.CanAskAboutWell)
            return;

        Explorer map = ExplorerFor(hero);
        EnsureSouls();
        RememberDirectionsReunion(hero, map, guide.Id, reunion.Destination, reunion.NoteDay, hero.Region);
        if (command.AskAboutWell)
        {
            AddJournal(map, JournalKind.RoadRestStopRecorded, reunion.Destination, guide.Id, (int)RoadRestStopKind.PublicWell);
        }
        else
        {
            guide.ChangeRelation(hero.Id, 3);
            AddStress(hero, -2);
        }

        int learnedWell = command.AskAboutWell ? 1 : 0;
        SoulOf(guide.Id)?.Remember(new Memory(Day, MemoryKind.RoadDirectionsStoryHeard, hero.Id, reunion.Destination, learnedWell));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoadDirectionsStoryShared, reunion.Destination, -1, -1, -1,
            hero.Id, guide.Id, Value: reunion.Contact.Way, Amount: learnedWell));
    }

    private void GreetRoadRider(GreetRoadRiderCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero ||
            CharacterById(command.Greeting.Person) is not { } traveller ||
            QuoteRoadGreeting(hero, traveller) != command.Greeting)
        {
            return;
        }

        RoadGreeting greeting = command.Greeting;
        EnsureSouls();
        hero.ChangeRelation(traveller.Id, 1);
        traveller.ChangeRelation(hero.Id, 1);
        SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.MetOnRoad, traveller.Id, hero.Region, greeting.Way));
        SoulOf(traveller.Id)?.Remember(new Memory(Day, MemoryKind.MetOnRoad, hero.Id, traveller.Region, greeting.Way));
        AddJournal(ExplorerFor(hero), JournalKind.NamedRoadGreeting, greeting.Destination, traveller.Id, greeting.Way);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.NamedRoadGreeting, greeting.Destination, -1, -1, -1,
            hero.Id, traveller.Id, Value: greeting.Way));
    }

    private void AcceptRoadFoodRepayment(AcceptRoadFoodRepaymentCommand command)
    {
        RoadFoodRepayment offer = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(offer.Contact.Person) is not { } traveller
            || RoadFoodRepaymentFor(hero, traveller) is not { } repayment || repayment.Offer != offer)
            return;

        CampaignEventKind kind;
        int amount;
        int region = hero.Region;
        switch (command.Reply)
        {
            case RoadFoodReply.Warning when offer.WarningWay >= 0:
                kind = CampaignEventKind.RoadFoodWarningShared;
                amount = offer.WarningWay;
                if (amount == offer.Contact.Way)
                    AddJournal(ExplorerFor(hero), JournalKind.BanditWitnessReport, traveller.Region, site: traveller.Id, value: amount);
                else
                    AddJournal(ExplorerFor(hero), JournalKind.BanditReport, traveller.Region, value: amount);
                break;
            case RoadFoodReply.Provisions when offer.Provisions:
                kind = CampaignEventKind.RoadFoodRepaid;
                amount = RoadFoodRepaymentRations;
                traveller.Silver -= amount * MealPrice;
                DailyOf(hero.Id)!.Rations += amount;
                break;
            case RoadFoodReply.Directions when offer.DirectionsTo >= 0 && ExplorerOf(hero.Id) is { } explorer:
                kind = CampaignEventKind.RoadFoodDirectionsShared;
                region = offer.DirectionsTo;
                amount = traveller.Region;
                See(explorer, region, RegionKnowledge.Known);
                AddJournal(explorer, JournalKind.RoadFoodDirections, region, traveller.Id, amount);
                break;
            default:
                return;
        }

        RememberRoadAccount(traveller.Id, hero.Id, repayment.Gift, MemoryKind.RoadFoodDiscussed);
        _events.Add(new CampaignEvent(Tick, kind, region, -1, -1, -1,
            hero.Id, traveller.Id, Value: offer.Contact.Way, Amount: amount));
    }

    private void GiveRoadFood(GiveRoadFoodCommand command)
    {
        RoadFoodGift gift = command.Gift;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero ||
            CharacterById(gift.Contact.Person) is not { } traveller ||
            QuoteRoadFoodGift(hero, traveller) != gift)
        {
            return;
        }

        EnsureSouls();
        WayfarerOf(hero.Id)!.Satchel[gift.Commodity]--;
        traveller.ChangeRelation(hero.Id, 3);
        SoulOf(traveller.Id)?.Remember(new Memory(Day, MemoryKind.ReceivedRoadFood, hero.Id, traveller.Region, gift.Commodity));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoadFoodGiven, gift.Contact.Destination, -1, -1, -1,
            hero.Id, traveller.Id, Value: gift.Contact.Way, Amount: gift.Commodity));
    }
}
