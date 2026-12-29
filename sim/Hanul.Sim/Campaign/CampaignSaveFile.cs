using System.Buffers.Binary;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// What a save slot says about itself before it is opened: how to rebuild the world it came from (scenario, the two
/// border cultures, seed), whose side the player was on, and display text for the load list. The display text is
/// written by the client; nothing here is read by the simulation.
/// </summary>
public sealed record CampaignSaveHeader(
    string Scenario,
    string Left,
    string Right,
    ulong Seed,
    int PlayerFaction,
    int HeroId,
    string ContentVersion,
    string Title,
    string Subtitle,
    string SavedAt,
    int Tick,
    int Version = CampaignSaveFile.Version)
{
    public bool HeroMode => HeroId >= 0;
}

/// <summary>Player metadata carried alongside the simulation's snapshot.</summary>
public sealed record CampaignSaveExtras(IReadOnlyList<string> Chronicle, IReadOnlyList<int> AnsweredBattles,
    CampaignRoadPlan? RoadPlan = null, Guid? AnnalsRunId = null, IReadOnlyList<SavedFrontierRelief>? FrontierRelief = null,
    IReadOnlyList<SavedConversationTurn>? Conversations = null, IReadOnlyList<SavedBattleResult>? BattleResults = null,
    IReadOnlyList<SavedBattleReview>? BattleReviews = null, IReadOnlyList<SavedArmyManeuver>? ArmyManeuvers = null,
    IReadOnlyList<SavedSupplyMarch>? SupplyMarches = null, SavedDojoVisit? DojoVisit = null,
    IReadOnlyDictionary<int, int>? ChronicleLocations = null,
    IReadOnlyDictionary<int, IReadOnlyList<int>>? ChroniclePeople = null,
    SavedFamilyVisit? FamilyVisit = null, SavedTrainingVisit? TrainingVisit = null, SavedBattleTechnique? BattleTechnique = null,
    SavedRumourVisit? RumourVisit = null, IReadOnlyList<SavedRumourNote>? RumourNotes = null,
    CampaignDelegation Delegation = CampaignDelegation.None, int DelegatedRoutineMonth = -1,
    int Steward = -1, int FieldAdvisor = -1, SavedSeasonalRoadWait? SeasonalRoadWait = null)
{
    public SavedBattlePledge? BattlePledge { get; init; }
    public SavedStreetNews? StreetNews { get; init; }
    public SavedNewsLeg? NewsLeg { get; init; }
    public IReadOnlyList<CompanionPay>? CompanyPay { get; init; }
    public SavedHostStop? HostStop { get; init; }
    public SavedRiceHandoff? RiceHandoff { get; init; }
    public SavedBowlRound? BowlRound { get; init; }
    public SavedInnLunch? InnLunch { get; init; }
    public SavedShiftWalk? ShiftWalk { get; init; }
    public SavedMarketLeg? MarketLeg { get; init; }
    public SavedRoadFooting? RoadFooting { get; init; }
    public SavedSearchLeg? SearchLeg { get; init; }
    public SavedSearchWatch? SearchWatch { get; init; }
    public SavedLocalStep? LocalStep { get; init; }
    public IReadOnlyList<SavedSharedBreak> SharedBreaks { get; init; } = [];
    public IReadOnlyList<RallyCrew> RallyCrews { get; init; } = [];
}

/// <summary>Local land coordinates in sixteenths of a pixel. Never advance the paid journey from these.</summary>
public readonly record struct SavedRoadFooting(int Hero, int Way, int Departure, int Walked,
    int X16, int Y16, int Gather, int Searcher, int SiteX16, int SiteY16)
{
    public const int NoGather = -2;

    /// <summary>The player left the road before the next simulation tick.</summary>
    public bool PendingHalt { get; init; }

    // The end tick of the accepted harvest. This is just the player's intent.
    // Movement still needs a fresh quote at the actual point on the road.
    public int ReturnAfterWork { get; init; }

    public bool CanReturnAfterWork(CampaignWorld world, int heroId)
    {
        if (ReturnAfterWork <= 0 || Gather == NoGather || Walked <= 0 || !Fits(world, heroId)
            || !world.IsHero(Hero) || world.CharacterById(Hero) is not { } hero
            || world.IsAsleep(hero) || world.IsAfloat(hero) || world.TravelObstacle(hero, hero.Region) != null
            || world.LifeOf(Hero)?.BusyUntil != ReturnAfterWork
            || world.WayfarerOf(Hero) is not { Gathers: > 0 } bag) return false;

        var wild = world.WildOf(world.Ways[Way]);
        var gather = Gather < 0 ? null : wild.Gathers[Gather];
        int item = world.CommodityIndexOf(gather?.Commodity ?? wild.Remains!.Commodity);
        long start = ReturnAfterWork - (long)(gather?.Hours ?? wild.Remains!.Hours) * CampaignWorld.TicksPerHour;
        return start >= (long)Departure + Walked && start < world.Tick && item >= 0 && bag.Satchel[item] > 0
            && (world.Tick < ReturnAfterWork || world.QuoteRoadReturn(hero) != null);
    }

    // An obsolete reservation must not undo a valid stop or restore its loot.
    internal SavedRoadFooting? Resolve(CampaignWorld world, int heroId) =>
        !Fits(world, heroId) ? null : ReturnAfterWork == 0 || CanReturnAfterWork(world, heroId)
            ? this : this with { ReturnAfterWork = 0 };

    public bool Fits(CampaignWorld world, int heroId) =>
        Hero == heroId && world.CharacterById(Hero) is { IsAlive: true } person
        && (PendingHalt
            ? Gather == NoGather && ReturnAfterWork == 0 && world.PendingHaltStamp(person) == (Departure, Walked)
            : world.RoadHaltStamp(person) == (Departure, Walked))
        && (uint)Way < world.Ways.Count && world.WayOfTraveller(person) == Way
        && world.WildOf(world.Ways[Way]) is { Sea: false } wild
        && X16 is >= 0 and <= 1500 * 16 && Y16 is >= 0 and <= 420 * 16
        && SiteX16 is >= 0 and <= 1500 * 16 && SiteY16 is >= 0 and <= 420 * 16
        && Gather >= NoGather && Gather < wild.Gathers.Count && (Gather != -1 || wild.Remains != null)
        && (Searcher == -1 || Searcher >= 0 && Searcher != Hero && world.CharacterById(Searcher) != null
            || SearchNeighbour.TryRead(Searcher, out _) && world.IsHero(Hero) && wild.Remains != null
                && world.RallyAt(person.Region) is { Won: false } report && (report.Local || report.Offer.Hero == Hero)
                && report.Offer.Way == Way && report.Offer.To == person.TravelTo
                && Departure / CampaignWorld.TicksPerDay >= report.Offer.Day && world.Day - report.Offer.Day is 0 or 1);

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Way);
        writer.WriteInt32(Departure);
        writer.WriteInt32(Walked);
        writer.WriteInt32(X16);
        writer.WriteInt32(Y16);
        writer.WriteInt32(Gather);
        writer.WriteInt32(Searcher);
        writer.WriteInt32(SiteX16);
        writer.WriteInt32(SiteY16);
    }

    internal static SavedRoadFooting Read(SimReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>A completed handoff at the market. The rally has already settled the grain and casualties.</summary>
public sealed record SavedRiceHandoff(int Hero, int Region, int Day, int Giver, int Receiver)
{
    public bool Fits(CampaignWorld world, int heroId)
    {
        // Remember who was there even if they have since gone to work or left town.
        // Both workers may be anonymous on a personal escort. Only the
        // named captain can hand out the local watch's measure.
        bool Worker(int id) => id == -1 || id != Hero && world.CharacterById(id) != null;
        return Hero == heroId && world.IsHero(Hero) && world.CharacterById(Hero) is { IsAlive: true }
            && world.HasTown(Region) && world.RiceDelivery(Hero, Region, Day) is { } report
            && (!report.Local || Giver == report.Offer.Hero)
            && Worker(Giver) && Worker(Receiver) && (Giver == -1 || Giver != Receiver);
    }
}

/// <summary>The home a resident heads to after collecting a bowl.</summary>
public readonly record struct BowlHome(int X, int Y);

/// <summary>One neighbour who took a dish home, including the appearance used to recognise them.</summary>
public sealed record SavedBowlBearer(BowlHome Home, int Serial, int Look, BowlHome? Work, bool Returned);

/// <summary>The household errands outlive the dinner guest's stop and the hero's stay in town.</summary>
public sealed record SavedBowlRound(int Hero, int Region, int Day, ulong Layout, SavedBowlBearer First,
    SavedBowlBearer? Second, bool BeforeDawn = false)
{
    public int ReturnDay => BeforeDawn ? Day : Day + 1;

    public bool Fits(CampaignWorld world, int heroId)
    {
        if (Hero != heroId || !world.IsHero(Hero) || world.CharacterById(Hero) is not { IsAlive: true }
            || !world.HasTown(Region) || Day < 0 || Day > world.Day || world.Day > ReturnDay) return false;

        // The town view additionally checks the layout, doors and available sprite rows.
        var plan = world.TownPlanOf(Region);
        bool Valid(SavedBowlBearer person) => person.Serial >= 0 && person.Look is >= 0 and <= ushort.MaxValue
            && plan.InBounds(person.Home.X, person.Home.Y)
            && (person.Work is not { } work || plan.InBounds(work.X, work.Y));
        return First != null && Valid(First) && (Second == null
            || Valid(Second) && Second.Home != First.Home && Second.Serial != First.Serial);
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Region);
        writer.WriteInt32(Day);
        writer.WriteUInt64(Layout);
        WriteBearer(First);
        writer.WriteBool(Second != null);
        if (Second != null) WriteBearer(Second);
        writer.WriteBool(BeforeDawn);

        void WriteBearer(SavedBowlBearer person)
        {
            writer.WriteInt32(person.Home.X);
            writer.WriteInt32(person.Home.Y);
            writer.WriteInt32(person.Serial);
            writer.WriteInt32(person.Look);
            writer.WriteBool(person.Work.HasValue);
            if (person.Work is { } work)
            {
                writer.WriteInt32(work.X);
                writer.WriteInt32(work.Y);
            }
            writer.WriteBool(person.Returned);
        }
    }

    internal static SavedBowlRound Read(SimReader reader)
    {
        BowlHome ReadDoor() => new(reader.ReadInt32(), reader.ReadInt32());
        SavedBowlBearer ReadBearer() => new(ReadDoor(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadBool() ? ReadDoor() : null, reader.ReadBool());
        return new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadUInt64(),
            ReadBearer(), reader.ReadBool() ? ReadBearer() : null, reader.ReadBool());
    }
}

/// <summary>A worker's midday break at the inn can continue while the hero is away.</summary>
public sealed record SavedInnLunch(int Hero, int Region, ulong Layout, int Tick, int ElapsedMs,
    int Serial, int Look, BowlHome? Home, BowlHome Work, BowlHome Inn)
{
    public const int DurationMs = 36_000;

    // Each campaign minute away uses one second of the break. Tick anchors
    // the elapsed time already observed in town, including a paused clock.
    public int ElapsedAt(int tick)
    {
        long away = Math.Max(0L, (long)tick - Tick);
        return (int)Math.Clamp(ElapsedMs + away * 60_000 / CampaignWorld.TicksPerHour, 0, DurationMs);
    }

    public bool Fits(CampaignWorld world, int heroId)
    {
        if (Hero != heroId || !world.IsHero(Hero) || world.CharacterById(Hero) is not { IsAlive: true }
            || !world.HasTown(Region) || Tick < 0 || Tick > world.Tick || world.HourOfDay != 12
            || Tick / CampaignWorld.TicksPerHour != world.Tick / CampaignWorld.TicksPerHour
            || ElapsedMs < 0 || ElapsedAt(world.Tick) >= DurationMs
            || Serial is < 0 or > ushort.MaxValue || Look is < 0 or > ushort.MaxValue)
        {
            return false;
        }

        // The town view matches the layout signature, doors and sprite row.
        TownPlan plan = world.TownPlanOf(Region);
        return plan.InBounds(Work.X, Work.Y) && plan.InBounds(Inn.X, Inn.Y)
            && (Home is not { } home || plan.InBounds(home.X, home.Y));
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Region);
        writer.WriteUInt64(Layout);
        writer.WriteInt32(Tick);
        writer.WriteInt32(ElapsedMs);
        writer.WriteInt32(Serial);
        writer.WriteInt32(Look);
        writer.WriteBool(Home.HasValue);
        if (Home is { } home)
        {
            WriteDoor(home);
        }
        WriteDoor(Work);
        WriteDoor(Inn);

        void WriteDoor(BowlHome door)
        {
            writer.WriteInt32(door.X);
            writer.WriteInt32(door.Y);
        }
    }

    internal static SavedInnLunch Read(SimReader reader)
    {
        BowlHome ReadDoor() => new(reader.ReadInt32(), reader.ReadInt32());
        return new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadUInt64(), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadBool() ? ReadDoor() : null, ReadDoor(), ReadDoor());
    }
}

/// <summary>A worker between doors during the midday break or after the evening shift.
/// Position is in 1/256 tiles. A null next step means the worker is resting at the stop.</summary>
public sealed record SavedShiftWalk(int Hero, int Region, ulong Layout, int Tick, int Serial, int Look,
    BowlHome? Home, BowlHome Work, BowlHome Stop, BowlHome? Next, int X256, int Y256, int WaitMs,
    bool Returning, string Venue)
{
    // Keep the on-disk indexes stable. The yard and alley are not workplaces.
    private static readonly string[] Venues = ["home", "plaza", "tavern", "market", "smithy", "temple",
        "school", "office", "harbour", "barracks"];

    // Shared breaks use the existing workplace codes. Home and plaza are destinations only.
    internal static string? TradeAt(int code) => code is >= 2 and <= 9 ? Venues[code] : null;

    internal static byte? TradeCode(string trade)
    {
        int code = Array.IndexOf(Venues, trade);
        return TradeAt(code) != null ? (byte)code : null;
    }

    public bool Fits(CampaignWorld world, int heroId)
    {
        if (Hero != heroId || !world.IsHero(Hero) || world.CharacterById(Hero) is not { IsAlive: true }
            || !world.HasTown(Region) || Tick < 0 || Tick > world.Tick || Tick / CampaignWorld.TicksPerDay != world.Day
            || Serial is < 0 or > ushort.MaxValue || Look is < 0 or > ushort.MaxValue
            || WaitMs is < 0 or > 18_000 || !Venues.Contains(Venue))
        {
            return false;
        }

        const int hour = CampaignWorld.TicksPerHour;
        int saved = Tick % CampaignWorld.TicksPerDay;
        int now = world.Tick % CampaignWorld.TicksPerDay;
        bool lunch = saved >= 12 * hour && now < 13 * hour;
        bool evening = saved >= 17 * hour && now < 19 * hour + hour / 2;
        bool validStop = Returning ? lunch && Venue is not ("home" or "plaza")
            : lunch && Venue is "tavern" or "market" or "plaza"
            || evening && (Venue is "market" or "plaza" || Venue == "home" && Home.HasValue);
        if (!validStop)
        {
            return false;
        }

        // The town view checks the layout, the actual doors and whether the route is still open.
        TownPlan plan = world.TownPlanOf(Region);
        return X256 >= 0 && Y256 >= 0 && plan.InBounds(X256 / 256, Y256 / 256)
            && plan.InBounds(Work.X, Work.Y) && plan.InBounds(Stop.X, Stop.Y)
            && (Home is not { } home || plan.InBounds(home.X, home.Y))
            && (Next is { } next ? plan.InBounds(next.X, next.Y) : Stop == new BowlHome(X256 / 256, Y256 / 256));
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Region);
        writer.WriteUInt64(Layout);
        writer.WriteInt32(Tick);
        writer.WriteInt32(Serial);
        writer.WriteInt32(Look);
        writer.WriteBool(Home.HasValue);
        if (Home is { } home)
        {
            WriteTile(home);
        }
        WriteTile(Work);
        WriteTile(Stop);
        writer.WriteBool(Next.HasValue);
        if (Next is { } next)
        {
            WriteTile(next);
        }
        writer.WriteInt32(X256);
        writer.WriteInt32(Y256);
        writer.WriteInt32(WaitMs);
        writer.WriteBool(Returning);
        writer.WriteByte((byte)Array.IndexOf(Venues, Venue));

        void WriteTile(BowlHome tile)
        {
            writer.WriteInt32(tile.X);
            writer.WriteInt32(tile.Y);
        }
    }

    internal static SavedShiftWalk? Read(SimReader reader)
    {
        BowlHome ReadTile() => new(reader.ReadInt32(), reader.ReadInt32());
        int hero = reader.ReadInt32(), region = reader.ReadInt32();
        ulong layout = reader.ReadUInt64();
        int tick = reader.ReadInt32(), serial = reader.ReadInt32(), look = reader.ReadInt32();
        BowlHome? home = reader.ReadBool() ? ReadTile() : null;
        BowlHome work = ReadTile(), stop = ReadTile();
        BowlHome? next = reader.ReadBool() ? ReadTile() : null;
        int x = reader.ReadInt32(), y = reader.ReadInt32(), wait = reader.ReadInt32();
        bool returning = reader.ReadBool();
        int venue = reader.ReadByte();
        return venue < Venues.Length ? new(hero, region, layout, tick, serial, look, home, work, stop,
            next, x, y, wait, returning, Venues[venue]) : null;
    }
}

/// <summary>The local guide's last stop on the day of the welcome. Only the town view uses it.</summary>
public sealed record SavedHostStop(int Hero, int Person, int Region, int Day, ulong Layout, int X, int Y, string? Venue)
{
    // The index is the on-disk value. Keep existing entries in order.
    private static readonly string?[] Venues = [null, "tavern", "market", "office", "temple", "school"];

    public BowlHome? FirstBowl { get; init; }
    public BowlHome? SecondBowl { get; init; }

    private bool ReturningDishes(CampaignWorld world) =>
        Venue is "market" or "temple" or "office" or "school" && world.SharedTableToday(Hero, Person, Region);

    public bool Fits(CampaignWorld world, int heroId)
    {
        // The prologue permits a full town visit while ClaimHeroCommand is
        // still queued. Only the opening player's stop may precede that claim.
        bool awaitingClaim = world.Tick == 0 && world.Heroes.Count == 0 && Hero >= 0
            && (world.CreatedHero < 0 || world.CreatedHero == Hero);
        if (Hero != heroId || (!awaitingClaim && !world.IsHero(Hero)) || Hero == Person || world.IsHero(Person)
            || Day != world.Day || !world.HasTown(Region) || Array.IndexOf(Venues, Venue) < 0
            || world.CharacterById(Hero) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Follows: < 0 } hero
            || hero.Post == CharacterPost.Prisoner || world.IsJailed(hero))
            return false;

        if (Person == -1)
        {
            // A porter can only be returning the dishes after the meal
            // for this very escort. Never give the role a private home.
            if (Venue != "tavern" && !ReturningDishes(world) || !world.IsHero(Hero)
                || world.RiceDelivery(Hero, Region, Day) == null)
                return false;
        }
        else if (world.CharacterById(Person) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Follows: < 0, Army: < 0 } host
            || host.Region != Region || world.IsOfficer(host) || !host.IsAdultAt(Day, world.DaysPerYear)
            || host.Post == CharacterPost.Prisoner || world.IsJailed(host))
        {
            return false;
        }

        Army? army = world.ArmyById(hero.Army) ?? world.OfficerArmyOf(hero);
        return (army is null ? hero.Region == Region : army.IsAlive && army.State == ArmyState.Idle && army.Node == Region)
            && world.TownPlanOf(Region).InBounds(X, Y);
    }

    internal SavedHostStop? Resolve(CampaignWorld world, int heroId)
    {
        if (!Fits(world, heroId)) return null;
        if (FirstBowl == null && SecondBowl == null) return this;

        // Keep a valid street stop even if its collection order is unusable.
        TownPlan plan = world.TownPlanOf(Region);
        if (ReturningDishes(world) && FirstBowl is { } first && plan.InBounds(first.X, first.Y)
            && (SecondBowl is not { } second || second != first && plan.InBounds(second.X, second.Y)))
            return this;
        return this with { FirstBowl = null, SecondBowl = null };
    }

    internal void Write(SimWriter writer, bool withBowls)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Person);
        writer.WriteInt32(Region);
        writer.WriteInt32(Day);
        writer.WriteUInt64(Layout);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteByte((byte)Array.IndexOf(Venues, Venue));
        if (!withBowls) return;
        WriteBowl(FirstBowl);
        WriteBowl(SecondBowl);

        void WriteBowl(BowlHome? bowl)
        {
            writer.WriteBool(bowl.HasValue);
            if (bowl is not { } home) return;
            writer.WriteInt32(home.X);
            writer.WriteInt32(home.Y);
        }
    }

    internal static SavedHostStop? Read(SimReader reader, bool withBowls)
    {
        int hero = reader.ReadInt32(), person = reader.ReadInt32(), region = reader.ReadInt32(), day = reader.ReadInt32();
        ulong layout = reader.ReadUInt64();
        int x = reader.ReadInt32(), y = reader.ReadInt32();
        int venue = reader.ReadByte();
        BowlHome? first = ReadBowl(), second = ReadBowl();
        return venue < Venues.Length ? new SavedHostStop(hero, person, region, day, layout, x, y, Venues[venue])
            { FirstBowl = first, SecondBowl = second } : null;

        BowlHome? ReadBowl() => withBowls && reader.ReadBool() ? new BowlHome(reader.ReadInt32(), reader.ReadInt32()) : null;
    }
}

/// <summary>The last tip heard in person. Preserve the reported place even if the subject moves.</summary>
public readonly record struct SavedStreetNews(int Tick, int Hero, int Speaker, RumorKind Kind, int Region,
    int Other, int Detail, int Detail2)
{
    internal bool Fits(CampaignWorld world, int heroId)
    {
        if (Tick < 0 || Tick > world.Tick || Hero != heroId || !world.IsHero(Hero)
            || world.CharacterById(Hero) is not { IsAlive: true } || Speaker == Hero || world.CharacterById(Speaker) is null
            || (uint)Region >= world.RegionCount) return false;

        // Validate the original references here. The client checks whether the news
        // still holds before showing a route, without changing the conversation.
        return Kind switch
        {
            RumorKind.Outlaws => world.ArmyById(Detail) is not null && Detail2 >= 0
                && (Other == -1 || world.CharacterById(Other) is not null),
            RumorKind.Talent => Other != Hero && world.CharacterById(Other) is not null && Detail == -1 && Detail2 == -1,
            RumorKind.Treasure => Other == -1 && world.ItemById(Detail) is not null && Detail2 == -1,
            RumorKind.War => Other == -1 && (uint)Detail < world.Factions.Count
                && (uint)Detail2 < world.Factions.Count && Detail != Detail2,
            RumorKind.Cache => Other == -1 && Detail == Region && Detail2 == -1,
            RumorKind.Wealth => Other == -1 && Detail >= 0 && Detail2 == -1,
            RumorKind.Hardship => Other == -1 && (uint)Detail < world.HardshipList.Count && Detail2 >= 0,
            _ => false,
        };
    }
}

/// <summary>A market guide may accompany one actual journey, never a proposed walk.</summary>
public readonly record struct SavedMarketLeg(int From, int To, int ArrivalTick = -1)
{
    public bool Fits(CampaignWorld world, int hero) =>
        new SavedNewsLeg(From, To, -1, ArrivalTick).Fits(world, hero)
        && world.CityAt(From) != null && world.CityAt(To) != null && world.WayBetween(From, To) >= 0;
}

/// <summary>One confirmed leg following a tip, on foot (-1) or leading the named army.</summary>
public readonly record struct SavedNewsLeg(int From, int To, int Army, int ArrivalTick = -1)
{
    public bool Fits(CampaignWorld world, int hero)
    {
        if (From == To || (uint)From >= world.RegionCount || (uint)To >= world.RegionCount
            || Army < -1 || !world.IsHero(hero) || world.CharacterById(hero) is not { IsAlive: true } rider
            || rider.Army != Army) return false;

        bool arrived = ArrivalTick >= 0 && world.Tick - ArrivalTick is >= 0 and < CampaignWorld.TicksPerDay;
        if (Army == -1)
        {
            if (!world.TravelLinksOf(From).Contains(To)) return false;
            if (rider.TravelTo >= 0) return ArrivalTick == -1 && rider.Region == From && rider.TravelTo == To;
            // A cancelled ride or a different approach to the same town is not this arrival.
            var legs = world.RecentRoadLegs(hero);
            // Arrival is written during Step, before Advance increments the clock.
            return arrived && rider.Region == To && legs.Count > 0 && legs[0].Arrival == ArrivalTick - 1
                && legs[0].From == From && legs[0].To == To;
        }

        int way = world.WayBetween(From, To);
        if (way < 0 || world.WildOf(world.Ways[way]).Sea
            || world.ArmyById(Army) is not { IsAlive: true, AtSea: false } army || army.General != hero)
            return false;

        // While passing through a node the edge still names the previous leg.
        if (army.State == ArmyState.Marching)
            return ArrivalTick == -1 && (army.Node >= 0
                ? army.Node == From && army.Path.Count > 0 && army.Path[0] == To
                : army.EdgeFrom == From && army.EdgeTo == To);
        return arrived && army.State == ArmyState.Idle && army.Node == To && army.Path.Count == 0
            && army.EdgeFrom == From && army.EdgeTo == To && army.Progress.Sign == 0;
    }
}

/// <summary>The rumour a traveller intends to investigate in a particular town.</summary>
public readonly record struct SavedRumourVisit(int Hero, int Region, int Rumour)
{
    public bool Fits(CampaignWorld world, int hero)
    {
        int id = Rumour;
        int destination = Region;
        return Hero == hero && world.IsHero(hero) && world.CharacterById(hero) is { IsAlive: true } traveller
            && world.Rumours.Any(rumour => rumour.Id == id
                && (rumour.Region == destination || world.CanCheckRumourWitness(traveller, rumour, destination)
                    || world.RumourReportOf(hero, id) is { Kind: MemoryKind.RumourFabricated, Region: var town }
                        && town == destination && world.IsRumourWitnessTown(rumour, destination)));
    }
}

/// <summary>An account the player wrote down in the town where it was heard.</summary>
public readonly record struct SavedRumourNote(int Rumour, int HeardAt)
{
    public const int Limit = 6;

    public bool Fits(CampaignWorld world, Character hero, Rumour rumour) =>
        Rumour == rumour.Id && world.IsHero(hero.Id) && hero.IsAlive
        && !rumour.Debunked && world.Day - rumour.Day <= CampaignWorld.RumourDays && rumour.Planter != hero.Id
        && world.HasTown(HeardAt) && world.RumourKnownAt(rumour, HeardAt);
}

/// <summary>The technique selected for one pending campaign battle.</summary>
public readonly record struct SavedBattleTechnique(int Battle, BattleTechniqueChoice Choice)
{
    internal bool FitsBattle(CampaignWorld world, int hero, int faction, PendingBattle battle) =>
        Battle == battle.Id && (Choice.ArmyId == battle.ArmyA || Choice.ArmyId == battle.ArmyB)
        && world.ArmyById(Choice.ArmyId) is { IsAlive: true } army
        && (hero >= 0 ? army.General == hero && world.IsHero(hero) : faction >= 0 && army.Faction == faction)
        && world.CharacterById(army.General) is { IsAlive: true } person && world.FitsTechniqueChoice(army, Choice)
        && (Choice.SignaturePath.HasValue || world.GeneralTrainingOf(person) is { Learned: true });
}

/// <summary>A promise made by the player's army before entering one pending battle.</summary>
public readonly record struct SavedBattlePledge(int Battle, PledgeChoice Choice)
{
    internal bool FitsBattle(CampaignWorld world, CampaignSaveHeader header, PendingBattle battle) =>
        Battle == battle.Id && (Choice.Army == battle.ArmyA || Choice.Army == battle.ArmyB)
        && world.ArmyById(Choice.Army) is { IsAlive: true } army
        && (header.HeroMode ? army.General == header.HeroId && world.IsHero(header.HeroId)
            : header.PlayerFaction >= 0 && army.Faction == header.PlayerFaction)
        && world.PledgeFor(battle, Choice) is not null;
}

/// <summary>The outcome of a fight already played while the campaign waits for another battle at the same tick.</summary>
public sealed record SavedBattleResult(int BattleId, int Winner, IReadOnlyList<int> SurvivorsA, IReadOnlyList<int> SurvivorsB, bool PlayerReview)
{
    public IReadOnlyList<BattleTechniquePractice> TechniquePractice { get; init; } = [];
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsA { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsB { get; init; } = [];
    public PledgeChoice? Pledge { get; init; }

    public BattleResultCommand Command(int tick, int playerId, int sequence) => new()
    {
        Tick = tick,
        PlayerId = playerId,
        Sequence = sequence,
        BattleId = BattleId,
        Winner = Winner,
        SurvivorsA = SurvivorsA,
        SurvivorsB = SurvivorsB,
        TechniquePractice = TechniquePractice,
        TechniqueUses = TechniqueUses,
        SevereWoundsA = SevereWoundsA,
        SevereWoundsB = SevereWoundsB,
        Pledge = Pledge,
    };
}

public enum SavedArmyManeuverKind : byte { March, Halt, Pursue }

/// <summary>A player's army order waiting for the next campaign tick.</summary>
public readonly record struct SavedArmyManeuver(SavedArmyManeuverKind Kind, int Army, int Target = -1, int Via = -1,
    IReadOnlyList<int>? FixedPath = null)
{
    public static SavedArmyManeuver? FromCommand(CampaignWorld world, SimCommand command) => command switch
    {
        ArmyMoveCommand move when world.TryGetRegionIndex(move.Target, out int target)
            && (move.Via is null || world.TryGetRegionIndex(move.Via.Value, out _))
            => new SavedArmyManeuver(SavedArmyManeuverKind.March, move.ArmyId, target,
                move.Via is { } via ? world.RegionIndexOf(via) : -1, move.FixedPath),
        ArmyHaltCommand halt => new SavedArmyManeuver(SavedArmyManeuverKind.Halt, halt.ArmyId,
            halt.SupplyMarch?.Camp ?? -1, FixedPath: halt.SupplyMarch?.Path),
        ArmyPursueCommand pursue => new SavedArmyManeuver(SavedArmyManeuverKind.Pursue, pursue.ArmyId, pursue.TargetArmyId),
        _ => null,
    };

    public SimCommand Command(CampaignWorld world, int playerId, int sequence) => Kind switch
    {
        SavedArmyManeuverKind.March => new ArmyMoveCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army,
            Target = world.RegionData(Target).Id, Via = Via >= 0 ? world.RegionData(Via).Id : null, FixedPath = FixedPath,
        },
        SavedArmyManeuverKind.Halt => new ArmyHaltCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army,
            SupplyMarch = FixedPath is { } path ? new SavedSupplyMarch(Army, Target, path) : null,
        },
        SavedArmyManeuverKind.Pursue => new ArmyPursueCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army, TargetArmyId = Target,
        },
        _ => throw new InvalidDataException("Unknown saved army order."),
    };
}

/// <summary>The untraveled part of a march set aside for a supply stop.</summary>
public sealed record SavedSupplyMarch(int Army, int Camp, IReadOnlyList<int> Path);

public enum CompanionFate : byte { Survived, Captured, Fallen }
public readonly record struct SavedComrade(int Person, CompanionFate Fate);

public enum BattleReviewCommanderStatus : byte { None, Killed, Captured, Escaped }

/// <summary>The escort met in this battle. The report identifies its army and commander.</summary>
public readonly record struct SavedGuardReturn(ContentId Unit, int Survivors, int Wounded, bool AtWater, bool UnderAttack, bool LedHome = false);

/// <summary>The player's report of a resolved battle, kept outside the simulation snapshot.</summary>
public sealed record SavedBattleReview(int BattleId, int Tick, int Region, int Army, int Commander, int Deployed,
    int Remaining, int WinningArmy, int RetreatTo, BattleReviewCommanderStatus CommanderStatus, int EscapeRegion, int PursuitArmy = -1)
{
    public const int Limit = 6;
    public const int Lifetime = 2 * CampaignWorld.TicksPerDay;
    public const int TechniqueLifetime = 14 * CampaignWorld.TicksPerDay;
    public const int GuardReturnLifetime = 14 * CampaignWorld.TicksPerDay;
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public BattleWoundImpact? Wounds { get; init; }
    public SavedGuardReturn? GuardReturn { get; init; }
    public IReadOnlyList<SavedComrade> Company { get; init; } = [];

    public bool HasRecentTechniqueUse(int tick) => TechniqueUses.Count > 0 && tick - Tick is >= 0 and <= TechniqueLifetime;
    public bool HasRecentGuardReturn(int tick) => GuardReturn.HasValue && tick - Tick is >= 0 and <= GuardReturnLifetime;
}

/// <summary>A dialogue line the player actually heard, kept outside the simulation.</summary>
public readonly record struct SavedConversationTurn(int Tick, int Actor, int Person, string Name, string Question, string Answer)
{
    public const int MaxTurns = 24;
    public const int MaxTurnsPerPair = 5;
    public const int MaxNameLength = 256;
    public const int MaxQuestionLength = 768;
    public const int MaxAnswerLength = 4096;
}

/// <summary>A recent market posting shown in the player's town and relief card.</summary>
public readonly record struct SavedFrontierRelief(int Tick, int Wagon, int From, int To, ContentId Commodity, int Units);

/// <summary>A hero's pinned route and optional later destination. These are player plans, not simulation orders.</summary>
public sealed record CampaignRoadPlan(int Hero, int Origin, IReadOnlyList<int> Stops, RoadLead? Lead, int NextDestination = -1,
    RoadContinuationPreference NextPreference = RoadContinuationPreference.Fastest)
{
    public RoadRestStop? Shelter { get; init; }
}

/// <summary>A paused or active wait at the next crossing of a pinned journey.</summary>
public readonly record struct SavedSeasonalRoadWait(int Hero, int Region, int Destination, int Opening)
{
    internal SavedSeasonalRoadWait? Resolve(CampaignWorld world, int heroId, CampaignRoadPlan? road)
    {
        if (Hero != heroId || !world.IsHero(Hero) || Opening < world.Tick
            || world.CharacterById(Hero) is not { IsAlive: true, TravelTo: < 0 } hero || hero.Region != Region
            || road is not { Stops.Count: > 0 } plan || plan.Hero != Hero
            || (uint)Destination >= (uint)world.RegionCount || world.SeasonalCrossingSeason(Region, Destination) is null)
            return null;

        int next = Region == plan.Origin ? plan.Stops[0] : -1;
        for (int i = 0; i < plan.Stops.Count - 1 && next < 0; i++)
        {
            if (plan.Stops[i] == Region)
                next = plan.Stops[i + 1];
        }

        if (next != Destination || plan.Stops[^1] == Region
            || world.ForecastSeasonalWaitEnd(hero, Destination, Opening) is not int departure)
            return null;

        return this with { Opening = departure };
    }
}

/// <summary>A school the player intends to visit on a pinned journey or has just reached.</summary>
public readonly record struct SavedDojoVisit(int Hero, int Region, ContentId School, string? Technique = null);

/// <summary>The relative the player intended to meet at the journey's destination.</summary>
public readonly record struct SavedFamilyVisit(int Hero, int Region, int Person)
{
    public bool FitsJourney(CampaignWorld world, int heroId, CampaignRoadPlan? road) =>
        Hero == heroId && world.IsHero(Hero) && world.CharacterById(Hero) is { IsAlive: true } hero
        && Person != Hero && world.CharacterById(Person) is { IsAlive: true } && world.HasTown(Region)
        && (world.LocationOf(hero) == Region && hero.TravelTo < 0 || road?.Stops[^1] == Region);
}

/// <summary>A lesson the player intends to take upon arrival.</summary>
public readonly record struct SavedTrainingVisit(int Hero, int Region, ContentId Activity, string? Technique = null)
{
    public bool FitsJourney(CampaignWorld world, int heroId, CampaignRoadPlan? road) =>
        Hero == heroId && world.IsHero(Hero) && world.CharacterById(Hero) is { IsAlive: true } hero
        && world.HasTown(Region)
        && (world.LocationOf(hero) == Region && hero.TravelTo < 0
            || road is { Stops.Count: > 0 } plan && plan.Hero == Hero && plan.Stops[^1] == Region);
}

/// <summary>
/// The on-disk form of a campaign in progress: a magic number, the format version, the header, the client's extras and
/// the world's own snapshot. A world is restored by building it from the same setup and loading the snapshot into it,
/// so a save stays small and the world's rules for <see cref="CampaignWorld.Load"/> stay the single source of truth.
/// </summary>
public static class CampaignSaveFile
{
    /// <summary>The latest campaign save envelope.</summary>
    public const int Version = SignGuideVersion;
    private const int OriginalVersion = 1;
    private const int RoadPlanVersion = 2;
    private const int AnnalsVersion = 3;
    private const int FrontierReliefVersion = 4;
    private const int ConversationVersion = 5;
    private const int BattleResultsVersion = 6;
    private const int BattleReviewsVersion = 7;
    private const int ArmyManeuversVersion = 8;
    private const int SupplyMarchesVersion = 9;
    private const int DojoVisitVersion = 10;
    private const int ChronicleLocationsVersion = 11;
    private const int ChroniclePeopleVersion = 12;
    private const int FamilyVisitVersion = 13;
    private const int TrainingVisitVersion = 14;
    private const int BattleTechniqueVersion = 15;
    private const int BattleSignatureVersion = 16;
    private const int BattlePracticeVersion = 17;
    private const int RumourVisitVersion = 18;
    private const int BattleWoundsVersion = 19;
    private const int RumourNotesVersion = 20;
    private const int BattlePursuitVersion = 21;
    private const int BattleSignatureSlotVersion = 22;
    private const int OnwardRoadPreferenceVersion = 23;
    private const int DelegationVersion = 24;
    private const int CautiousOnwardRoadVersion = 25;
    private const int NamedDelegationVersion = 26;
    private const int SecondBattleSignatureVersion = 27;
    private const int BattleTechniqueReviewVersion = 28;
    private const int BattleTechniqueProfileVersion = 29;
    private const int SeasonalRoadWaitVersion = 30;
    private const int BattleReviewWoundsVersion = 31;
    private const int RoadShelterPlanVersion = 32;
    private const int BattleTechniqueEffectsVersion = 33;
    private const int TrainingVisitTechniqueVersion = 34;
    private const int BattleChargeMitigationVersion = 35;
    private const int BattlePledgeVersion = 36;
    private const int GuardReturnVersion = 37;
    private const int StreetNewsVersion = 38;
    private const int NewsLegVersion = 39;
    private const int CompanyPayVersion = 40;
    private const int CompanyBattleVersion = 41;
    private const int HostStopVersion = 42;
    private const int RiceHandoffVersion = 43;
    private const int BowlReturnVersion = 44;
    private const int BowlRoundVersion = 45;
    private const int InnLunchVersion = 46;
    private const int ShiftWalkVersion = 47;
    private const int MarketLegVersion = 48;
    private const int MarketPackVersion = 49;
    private const int DamagedRallyVersion = 50;
    private const int RoadFootingVersion = 51;
    private const int SearchWatchVersion = 52;
    private const int LocalWatchVersion = 53;
    private const int ReturnAfterWorkVersion = 54;
    private const int LocalStepVersion = 55;
    private const int SharedBreakVersion = 56;
    private const int RallyCrewVersion = 57;
    private const int WaypostVersion = 58;
    private const int EscortPostVersion = 59;
    // Exactly this version appends the five meeting fields to a local step.
    private const int SquareWalkVersion = 60;
    private const int SignGuideVersion = 61;
    private const int MaxChroniclePeoplePerLine = 4;

    private const uint Magic = 0x5653_4E48; // "HNSV" little-endian

    public static byte[] Write(CampaignSaveHeader header, CampaignSaveExtras extras, CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(extras);
        ArgumentNullException.ThrowIfNull(world);
        var writer = new SimWriter(64 * 1024);
        if (extras.AnnalsRunId == Guid.Empty)
        {
            throw new ArgumentException("An annals campaign identifier cannot be empty.", nameof(extras));
        }

        writer.WriteUInt32(Magic);
        bool hasSupplyRoutes = extras.SupplyMarches is { Count: > 0 }
            || (extras.ArmyManeuvers?.Any(order => order.FixedPath is not null) ?? false);
        SavedRumourNote[]? notes = ValidRumourNotes(world, header.HeroId, extras.RumourNotes);
        bool hasTechniqueProfiles = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Profile.HasValue)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Profile.HasValue)) == true;
        SavedSeasonalRoadWait? seasonalWait = extras.SeasonalRoadWait?.Resolve(world, header.HeroId, extras.RoadPlan);
        bool hasTechniqueEffects = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Effects != default)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Effects != default)) == true;
        bool hasChargeMitigation = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Effects.ChargeHitsWeakened > 0)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Effects.ChargeHitsWeakened > 0)) == true;
        SavedBattlePledge? pledge = PendingPledge(world, header, extras.AnsweredBattles, extras.BattleResults, extras.BattlePledge);
        SavedStreetNews? streetNews = extras.StreetNews is { } tip && tip.Fits(world, header.HeroId) ? tip : null;
        SavedNewsLeg? newsLeg = ConfirmedNewsLeg(world, streetNews, extras.NewsLeg);
        var pay = ValidCompanyPay(world, header.HeroId, extras.CompanyPay);
        SavedHostStop? hostStop = extras.HostStop?.Resolve(world, header.HeroId);
        SavedRiceHandoff? handoff = extras.RiceHandoff is { } rice && rice.Fits(world, header.HeroId) ? rice : null;
        SavedBowlRound? round = extras.BowlRound is { } bowls && bowls.Fits(world, header.HeroId) ? bowls : null;
        SavedInnLunch? lunch = extras.InnLunch is { } guest && guest.Fits(world, header.HeroId) ? guest : null;
        SavedShiftWalk? walk = lunch == null && extras.ShiftWalk is { } shift && shift.Fits(world, header.HeroId) ? shift : null;
        SavedMarketLeg? market = newsLeg == null && extras.RoadPlan == null && extras.MarketLeg is { } guide
            && guide.Fits(world, header.HeroId) ? guide : null;
        SavedRoadFooting? footing = extras.RoadFooting?.Resolve(world, header.HeroId);
        SavedSearchWatch? watch = extras.SearchWatch is { } witness && witness.Fits(world, header.HeroId) ? witness : null;
        SavedLocalStep? local = ResolveLocalStep(extras.LocalStep, world, header.HeroId, extras.RoadPlan, streetNews, hostStop);
        // A v51 halt already identifies its bearer. Only a lantern left
        // waiting by the wreck can add anything to that record.
        SavedSearchLeg? search = local == null && market == null && newsLeg == null && extras.RoadPlan == null
            && extras.SearchLeg is { } rider && rider.Fits(world, header.HeroId)
            && (footing == null || rider.AtSite && footing.Value.Searcher == rider.Searcher) ? rider : null;
        var sharedBreaks = SavedSharedBreak.Normalize(world, header.HeroId, extras.SharedBreaks);
        var crews = RallyCrew.Restore(world, header.HeroId, extras.RallyCrews, handoff);
        int version = local?.Waypost?.Guide != null || search != null || footing is { PendingHalt: true } ? SignGuideVersion
            : local?.Square != null ? SquareWalkVersion
            : local?.Escort != null ? EscortPostVersion
            : local?.Waypost != null ? WaypostVersion
            : crews.Count > 0 ? RallyCrewVersion
            : sharedBreaks.Count > 0 ? SharedBreakVersion
            : local != null ? LocalStepVersion
            : footing is { ReturnAfterWork: > 0 } ? ReturnAfterWorkVersion
            : world.HasLocalWatch() ? LocalWatchVersion
            : watch != null ? SearchWatchVersion
            : footing.HasValue ? RoadFootingVersion
            : world.HasDamagedRally() ? DamagedRallyVersion
            : world.HasRecordedMarketPack() ? MarketPackVersion
            : market.HasValue ? MarketLegVersion
            : walk != null ? ShiftWalkVersion
            : lunch != null ? InnLunchVersion
            : round != null ? BowlRoundVersion
            : hostStop?.FirstBowl != null ? BowlReturnVersion
            : handoff != null ? RiceHandoffVersion
            : hostStop != null ? HostStopVersion
            : extras.BattleReviews?.Any(r => r.Company.Count != 0) == true ? CompanyBattleVersion
            : pay is { Length: > 0 } ? CompanyPayVersion
            : newsLeg.HasValue ? NewsLegVersion
            : streetNews.HasValue ? StreetNewsVersion
            : extras.BattleReviews?.Any(report => report.GuardReturn.HasValue) == true ? GuardReturnVersion
            : pledge.HasValue || extras.BattleResults?.Any(result => result.Pledge.HasValue) == true ? BattlePledgeVersion
            : hasChargeMitigation ? BattleChargeMitigationVersion
            : extras.DojoVisit?.Technique is not null || extras.TrainingVisit?.Technique is not null ? TrainingVisitTechniqueVersion
            : hasTechniqueEffects ? BattleTechniqueEffectsVersion
            : extras.RoadPlan?.Shelter is not null ? RoadShelterPlanVersion
            : extras.BattleReviews?.Any(report => report.Wounds.HasValue) == true ? BattleReviewWoundsVersion
            : seasonalWait.HasValue ? SeasonalRoadWaitVersion
            : hasTechniqueProfiles ? BattleTechniqueProfileVersion
            : extras.BattleReviews?.Any(report => report.TechniqueUses.Count > 0) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Count > 0) == true ? BattleTechniqueReviewVersion
            : extras.BattleTechnique?.Choice.SecondSignaturePath is not null ? SecondBattleSignatureVersion
            : extras.Steward >= 0 || extras.FieldAdvisor >= 0 ? NamedDelegationVersion
            : extras.RoadPlan is { NextDestination: >= 0, NextPreference: RoadContinuationPreference.FewerBanditReports }
            ? CautiousOnwardRoadVersion
            : extras.Delegation != CampaignDelegation.None ? DelegationVersion
            : extras.RoadPlan is { NextDestination: >= 0, NextPreference: RoadContinuationPreference.LowestToll } ? OnwardRoadPreferenceVersion
            : extras.BattleTechnique?.Choice.SignatureSlot is not null ? BattleSignatureSlotVersion
            : extras.BattleReviews?.Any(report => report.PursuitArmy >= 0) == true ? BattlePursuitVersion
            : notes is { Length: > 0 } ? RumourNotesVersion
            : extras.BattleResults?.Any(result => result.SevereWoundsA.Count > 0 || result.SevereWoundsB.Count > 0) == true ? BattleWoundsVersion
            : extras.RumourVisit.HasValue ? RumourVisitVersion
            : extras.BattleResults?.Any(result => result.TechniquePractice.Count > 0) == true ? BattlePracticeVersion
            : extras.BattleTechnique?.Choice.SignaturePath is not null ? BattleSignatureVersion
            : extras.BattleTechnique is not null ? BattleTechniqueVersion
            : extras.TrainingVisit is not null ? TrainingVisitVersion
            : extras.FamilyVisit is not null ? FamilyVisitVersion
            : extras.ChroniclePeople is { Count: > 0 } ? ChroniclePeopleVersion
            : extras.ChronicleLocations is { Count: > 0 } ? ChronicleLocationsVersion
            : extras.DojoVisit is not null ? DojoVisitVersion
            : hasSupplyRoutes ? SupplyMarchesVersion
            : extras.ArmyManeuvers is { Count: > 0 } ? ArmyManeuversVersion
            : extras.BattleReviews is { Count: > 0 } ? BattleReviewsVersion
            : extras.BattleResults is { Count: > 0 } ? BattleResultsVersion
            : extras.Conversations is { Count: > 0 } ? ConversationVersion
            : extras.FrontierRelief is { Count: > 0 } ? FrontierReliefVersion
            : extras.AnnalsRunId is not null ? AnnalsVersion
            : extras.RoadPlan is not null ? RoadPlanVersion : OriginalVersion;
        writer.WriteInt32(version);
        writer.WriteString(header.Scenario);
        writer.WriteString(header.Left);
        writer.WriteString(header.Right);
        writer.WriteUInt64(header.Seed);
        writer.WriteInt32(header.PlayerFaction);
        writer.WriteInt32(header.HeroId);
        writer.WriteString(header.ContentVersion);
        writer.WriteString(header.Title);
        writer.WriteString(header.Subtitle);
        writer.WriteString(header.SavedAt);
        writer.WriteInt32(world.Tick);

        writer.WriteInt32(extras.Chronicle.Count);
        for (int i = 0; i < extras.Chronicle.Count; i++)
        {
            writer.WriteString(extras.Chronicle[i]);
        }

        writer.WriteInt32(extras.AnsweredBattles.Count);
        for (int i = 0; i < extras.AnsweredBattles.Count; i++)
        {
            writer.WriteInt32(extras.AnsweredBattles[i]);
        }

        if (version >= FrontierReliefVersion)
        {
            writer.WriteBool(extras.AnnalsRunId.HasValue);
        }
        if (extras.AnnalsRunId is Guid run)
        {
            writer.WriteString(run.ToString("N"));
        }
        if (version >= AnnalsVersion)
        {
            writer.WriteBool(extras.RoadPlan is not null);
        }

        if (extras.RoadPlan is { } plan)
        {
            WriteRoadPlan(writer, plan, version);
        }

        if (version >= FrontierReliefVersion)
        {
            WriteFrontierRelief(writer, extras.FrontierRelief ?? Array.Empty<SavedFrontierRelief>());
        }
        if (version >= ConversationVersion)
        {
            WriteConversations(writer, extras.Conversations ?? Array.Empty<SavedConversationTurn>());
        }
        if (version >= BattleResultsVersion)
        {
            IReadOnlyList<SavedBattleResult> results = extras.BattleResults ?? Array.Empty<SavedBattleResult>();
            ValidateBattleResults(world, header, results);
            WriteBattleResults(writer, results, version);
        }
        if (version >= BattleReviewsVersion)
        {
            WriteBattleReviews(writer, extras.BattleReviews ?? Array.Empty<SavedBattleReview>(), version, world.Content);
        }
        if (version >= ArmyManeuversVersion)
        {
            WriteArmyManeuvers(writer, extras.ArmyManeuvers ?? Array.Empty<SavedArmyManeuver>(), version >= SupplyMarchesVersion);
        }
        if (version >= SupplyMarchesVersion)
        {
            WriteSupplyMarches(writer, extras.SupplyMarches ?? Array.Empty<SavedSupplyMarch>());
        }
        if (version >= ChronicleLocationsVersion)
        {
            writer.WriteBool(extras.DojoVisit.HasValue);
        }
        if (extras.DojoVisit is { } visit)
        {
            writer.WriteInt32(visit.Hero);
            writer.WriteInt32(visit.Region);
            writer.WriteString(visit.School.ToString());
            if (version >= TrainingVisitTechniqueVersion)
                writer.WriteString(visit.Technique ?? string.Empty);
        }
        if (version >= ChronicleLocationsVersion)
        {
            WriteChronicleLocations(writer, extras.ChronicleLocations, extras.Chronicle.Count, world.RegionCount);
        }
        if (version >= ChroniclePeopleVersion)
        {
            WriteChroniclePeople(writer, extras.ChroniclePeople, extras.Chronicle.Count);
        }
        if (version >= TrainingVisitVersion)
        {
            writer.WriteBool(extras.FamilyVisit.HasValue);
        }
        if (extras.FamilyVisit is { } family)
        {
            writer.WriteInt32(family.Hero);
            writer.WriteInt32(family.Region);
            writer.WriteInt32(family.Person);
        }
        if (version >= BattleTechniqueVersion)
        {
            writer.WriteBool(extras.TrainingVisit.HasValue);
        }
        if (extras.TrainingVisit is { } training)
        {
            writer.WriteInt32(training.Hero);
            writer.WriteInt32(training.Region);
            writer.WriteString(training.Activity.ToString());
            if (version >= TrainingVisitTechniqueVersion)
                writer.WriteString(training.Technique ?? string.Empty);
        }
        if (version >= BattlePracticeVersion)
            writer.WriteBool(extras.BattleTechnique.HasValue);
        if (extras.BattleTechnique is { } technique)
        {
            writer.WriteInt32(technique.Battle);
            writer.WriteInt32(technique.Choice.ArmyId);
            writer.WriteBool(technique.Choice.EquipSignature);
            if (version >= BattlePracticeVersion)
                writer.WriteBool(technique.Choice.SignaturePath.HasValue);
            if (technique.Choice.SignaturePath is { } signature)
                writer.WriteString(signature.Value);
            if (version >= BattleSignatureSlotVersion)
                writer.WriteInt32(technique.Choice.SignatureSlot ?? -1);
            if (version >= SecondBattleSignatureVersion)
            {
                writer.WriteBool(technique.Choice.SecondSignaturePath.HasValue);
                if (technique.Choice.SecondSignaturePath is { } second)
                    writer.WriteString(second.Value);
            }
        }
        if (version >= BattleWoundsVersion)
            writer.WriteBool(extras.RumourVisit.HasValue);
        if (extras.RumourVisit is { } rumour)
        {
            writer.WriteInt32(rumour.Hero);
            writer.WriteInt32(rumour.Region);
            writer.WriteInt32(rumour.Rumour);
        }
        if (version >= RumourNotesVersion)
        {
            writer.WriteInt32(notes?.Length ?? 0);
            foreach (SavedRumourNote note in notes ?? [])
            {
                writer.WriteInt32(note.Rumour);
                writer.WriteInt32(note.HeardAt);
            }
        }
        if (version >= DelegationVersion)
        {
            writer.WriteInt32((int)extras.Delegation);
            writer.WriteInt32(extras.DelegatedRoutineMonth);
        }

        if (version >= NamedDelegationVersion)
        {
            writer.WriteInt32(extras.Steward);
            writer.WriteInt32(extras.FieldAdvisor);
        }

        if (version >= SeasonalRoadWaitVersion)
            writer.WriteBool(seasonalWait.HasValue);
        if (seasonalWait is { } wait)
        {
            writer.WriteInt32(wait.Hero);
            writer.WriteInt32(wait.Region);
            writer.WriteInt32(wait.Destination);
            writer.WriteInt32(wait.Opening);
        }
        if (version >= BattlePledgeVersion)
            writer.WriteBool(pledge.HasValue);
        if (pledge is { } promise)
        {
            writer.WriteInt32(promise.Battle);
            WritePledge(writer, promise.Choice);
        }
        if (version >= StreetNewsVersion)
            writer.WriteBool(streetNews.HasValue);
        if (streetNews is { } news)
        {
            writer.WriteInt32(news.Tick);
            writer.WriteInt32(news.Hero);
            writer.WriteInt32(news.Speaker);
            writer.WriteByte((byte)news.Kind);
            writer.WriteInt32(news.Region);
            writer.WriteInt32(news.Other);
            writer.WriteInt32(news.Detail);
            writer.WriteInt32(news.Detail2);
        }
        if (version >= NewsLegVersion)
            writer.WriteBool(newsLeg.HasValue);
        if (newsLeg is { } leg)
        {
            writer.WriteInt32(leg.From);
            writer.WriteInt32(leg.To);
            writer.WriteInt32(leg.Army);
            writer.WriteInt32(leg.ArrivalTick);
        }

        if (version >= CompanyPayVersion)
        {
            pay ??= [];
            writer.WriteInt32(pay.Length);
            foreach (var item in pay)
            {
                writer.WriteInt32(item.Person);
                writer.WriteInt32(item.Region);
                writer.WriteInt32(item.Tick);
                writer.WriteInt32(item.Wage);
                writer.WriteBool(item.Paid);
                writer.WriteBool(item.Left);
            }
        }
        if (version >= HostStopVersion)
        {
            writer.WriteBool(hostStop != null);
            hostStop?.Write(writer, version >= BowlReturnVersion);
        }
        if (version >= RiceHandoffVersion)
        {
            writer.WriteBool(handoff != null);
            if (handoff != null)
            {
                writer.WriteInt32(handoff.Region);
                writer.WriteInt32(handoff.Day);
                writer.WriteInt32(handoff.Giver);
                writer.WriteInt32(handoff.Receiver);
            }
        }
        if (version >= BowlRoundVersion)
        {
            writer.WriteBool(round != null);
            round?.Write(writer);
        }
        if (version >= InnLunchVersion)
        {
            writer.WriteBool(lunch != null);
            lunch?.Write(writer);
        }
        if (version >= ShiftWalkVersion)
        {
            writer.WriteBool(walk != null);
            walk?.Write(writer);
        }
        // A completed sale survives after the guide has left the street.
        // v48 always included a guide. v49 can contain just the road ledger.
        if (version >= MarketPackVersion) writer.WriteBool(market.HasValue);
        if (market is { } trader)
        {
            writer.WriteInt32(trader.From);
            writer.WriteInt32(trader.To);
            writer.WriteInt32(trader.ArrivalTick);
        }
        if (version >= RoadFootingVersion)
        {
            writer.WriteBool(footing.HasValue);
            footing?.Write(writer);
            if (version >= SignGuideVersion && footing is { } stop) writer.WriteBool(stop.PendingHalt);
        }
        if (version >= LocalWatchVersion) writer.WriteBool(watch != null);
        watch?.Write(writer);
        if (version >= ReturnAfterWorkVersion) writer.WriteInt32(footing?.ReturnAfterWork ?? 0);
        if (version >= LocalStepVersion)
        {
            writer.WriteBool(local != null);
            local?.Write(writer, version >= SignGuideVersion);
            if (version >= SignGuideVersion && local == null)
            {
                writer.WriteBool(search.HasValue);
                if (footing == null) search?.Write(writer);
            }
        }
        if (version >= SharedBreakVersion)
        {
            writer.WriteByte((byte)sharedBreaks.Count);
            foreach (var meeting in sharedBreaks) meeting.Write(writer);
        }
        if (version >= RallyCrewVersion)
        {
            writer.WriteInt32(crews.Count);
            foreach (var crew in crews)
            {
                writer.WriteInt32(crew.Town);
                writer.WriteInt32(crew.Start);
                writer.WriteInt32(crew.Until);
                writer.WriteInt32(crew.Giver);
                writer.WriteInt32(crew.Receiver);
            }
        }
        world.Save(writer);
        return writer.ToArray();
    }

    /// <summary>Reads only the header, for the load list. Throws <see cref="InvalidDataException"/> on a file that is not a save.</summary>
    public static CampaignSaveHeader ReadHeader(ReadOnlyMemory<byte> data) => ReadHeader(new SimReader(data));

    /// <summary>The setup the saved world was built from, so <see cref="Restore"/> has a world of the right shape to load into.</summary>
    public static CampaignSetup SetupFor(ContentDatabase content, CampaignSaveHeader header)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(header);
        ContentId scenario = ContentId.Parse(header.Scenario);
        return scenario == CampaignSetup.BorderWarScenario
            ? CampaignSetup.BorderWar(content, header.Seed, ContentId.Parse(header.Left), ContentId.Parse(header.Right))
            : CampaignSetup.FromScenario(content, scenario, header.Seed);
    }

    /// <summary>Rebuilds the saved world and returns it with the header and extras.</summary>
    public static (CampaignSaveHeader Header, CampaignSaveExtras Extras, CampaignWorld World, CampaignSetup Setup) Restore(ContentDatabase content, ReadOnlyMemory<byte> data) =>
        RestoreCore(content, data, null);

    /// <summary>
    /// Converts a known offline Cheonchu save through round 170 once. Both lines share envelope versions.
    /// Main, gateward-145 and converted saves must use ordinary Restore.
    /// </summary>
    public static byte[] ConvertOfflineCheonchu(ContentDatabase content, ReadOnlyMemory<byte> data)
    {
        // Use the normal parser to locate only the kind fields, preserving even noncanonical extras.
        // Field kitchens validate the last pledge while loading, so decode before their section is read.
        byte[] converted = data.ToArray();
        RestoreCore(content, data, ReadOfflineKind);
        return converted;

        MemoryKind ReadOfflineKind(SimReader reader)
        {
            int offset = reader.Position;
            int id = reader.ReadInt32();
            if (id is >= 0 and <= 110)
            {
                return (MemoryKind)id;
            }

            // The offline line assigned 111 to the first pledge before main added the inherited accord.
            MemoryKind kind = id switch
            {
                111 => MemoryKind.BattlePledgeKept,
                112 => MemoryKind.BattlePledgeBroken,
                113 => MemoryKind.WitnessedBattlePledgeKept,
                114 => MemoryKind.WitnessedBattlePledgeBroken,
                115 => MemoryKind.FieldKitchenWounded,
                116 => MemoryKind.FieldKitchenVillage,
                117 => MemoryKind.WitnessedKitchenWounded,
                118 => MemoryKind.WitnessedKitchenVillage,
                119 => MemoryKind.KitchenRecipient,
                120 => MemoryKind.KitchenWatchKept,
                121 => MemoryKind.KitchenWatchReceived,
                122 => MemoryKind.RescuedByCompanion,
                123 => MemoryKind.RescuedLeader,
                124 => MemoryKind.SetOutTogether,
                _ => throw new InvalidDataException($"Unknown offline Cheonchu memory kind {id}."),
            };
            BinaryPrimitives.WriteInt32LittleEndian(converted.AsSpan(offset), (int)kind);
            return kind;
        }
    }

    private static (CampaignSaveHeader Header, CampaignSaveExtras Extras, CampaignWorld World, CampaignSetup Setup)
        RestoreCore(ContentDatabase content, ReadOnlyMemory<byte> data, Func<SimReader, MemoryKind>? readMemoryKind)
    {
        ArgumentNullException.ThrowIfNull(content);
        var reader = new SimReader(data);
        CampaignSaveHeader header = ReadHeader(reader);
        int lines = ReadCount(reader);
        var chronicle = new List<string>(lines);
        for (int i = 0; i < lines; i++)
        {
            chronicle.Add(reader.ReadString());
        }

        int answered = ReadCount(reader);
        var battles = new List<int>(answered);
        for (int i = 0; i < answered; i++)
        {
            battles.Add(reader.ReadInt32());
        }

        CampaignSetup setup = SetupFor(content, header);
        CampaignWorld world = CampaignWorld.Create(setup);
        CampaignRoadPlan? plan = null;
        Guid? annalsRunId = null;
        IReadOnlyList<SavedFrontierRelief>? relief = null;
        List<SavedConversationTurn>? conversations = null;
        IReadOnlyList<SavedBattleResult>? battleResults = null;
        List<SavedBattleReview>? battleReviews = null;
        List<SavedArmyManeuver>? armyManeuvers = null;
        List<SavedSupplyMarch>? supplyMarches = null;
        SavedDojoVisit? dojoVisit = null;
        IReadOnlyDictionary<int, int>? chronicleLocations = null;
        IReadOnlyDictionary<int, IReadOnlyList<int>>? chroniclePeople = null;
        SavedFamilyVisit? familyVisit = null;
        SavedTrainingVisit? trainingVisit = null;
        SavedBattleTechnique? battleTechnique = null;
        SavedRumourVisit? rumourVisit = null;
        SavedRumourNote[]? rumourNotes = null;
        CampaignDelegation delegation = CampaignDelegation.None;
        int delegatedRoutineMonth = -1;
        int steward = -1;
        int fieldAdvisor = -1;
        SavedSeasonalRoadWait? seasonalWait = null;
        SavedBattlePledge? pledge = null;
        SavedStreetNews? streetNews = null;
        SavedNewsLeg? newsLeg = null;
        CompanionPay[]? pay = null;
        SavedHostStop? hostStop = null;
        SavedRiceHandoff? handoff = null;
        SavedBowlRound? round = null;
        SavedInnLunch? lunch = null;
        SavedShiftWalk? walk = null;
        SavedRoadFooting? footing = null;
        SavedSearchLeg? search = null;
        SavedSearchWatch? watch = null;
        SavedMarketLeg? market = null;
        SavedLocalStep? local = null;
        List<SavedSharedBreak>? sharedBreaks = null;
        List<RallyCrew>? crews = null;
        try
        {
            bool hasPlan = header.Version == RoadPlanVersion;
            if (header.Version >= AnnalsVersion)
            {
                bool hasAnnals = header.Version == AnnalsVersion || reader.ReadBool();
                if (hasAnnals)
                {
                    if (!Guid.TryParseExact(reader.ReadString(), "N", out Guid run) || run == Guid.Empty)
                    {
                        throw new InvalidDataException("The saved campaign has an invalid annals identifier.");
                    }
                    annalsRunId = run;
                }
                hasPlan = reader.ReadBool();
            }

            if (hasPlan)
            {
                plan = ReadRoadPlan(reader, header, world);
            }

            if (header.Version >= FrontierReliefVersion)
            {
                relief = ReadFrontierRelief(reader, header, world);
            }
            if (header.Version >= ConversationVersion)
            {
                conversations = ReadConversations(reader, header.Tick);
            }
            if (header.Version >= BattleResultsVersion)
            {
                battleResults = ReadBattleResults(reader, header.Version);
            }
            if (header.Version >= BattleReviewsVersion)
            {
                battleReviews = ReadBattleReviews(reader, header.Version, content);
            }
            if (header.Version >= ArmyManeuversVersion)
            {
                armyManeuvers = ReadArmyManeuvers(reader, header.Version >= SupplyMarchesVersion);
            }
            if (header.Version >= SupplyMarchesVersion)
            {
                supplyMarches = ReadSupplyMarches(reader);
            }

            if (header.Version == DojoVisitVersion || (header.Version >= ChronicleLocationsVersion && reader.ReadBool()))
            {
                int hero = reader.ReadInt32();
                int region = reader.ReadInt32();
                if (!ContentId.TryParse(reader.ReadString(), out ContentId dojo))
                    throw new InvalidDataException("The save has an invalid school identifier.");
                string? skill = header.Version >= TrainingVisitTechniqueVersion ? reader.ReadString(160) : null;
                dojoVisit = new SavedDojoVisit(hero, region, dojo, string.IsNullOrEmpty(skill) ? null : skill);
            }

            if (header.Version >= ChronicleLocationsVersion)
            {
                chronicleLocations = ReadChronicleLocations(reader, lines, world.RegionCount);
            }
            if (header.Version >= ChroniclePeopleVersion)
            {
                chroniclePeople = ReadChroniclePeople(reader, lines);
            }
            if (header.Version == FamilyVisitVersion || header.Version >= TrainingVisitVersion && reader.ReadBool())
            {
                familyVisit = new SavedFamilyVisit(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            }
            if (header.Version == TrainingVisitVersion || header.Version >= BattleTechniqueVersion && reader.ReadBool())
            {
                int hero = reader.ReadInt32();
                int town = reader.ReadInt32();
                if (!ContentId.TryParse(reader.ReadString(), out ContentId activity))
                    throw new InvalidDataException("The save has an invalid activity identifier.");
                string? skill = header.Version >= TrainingVisitTechniqueVersion ? reader.ReadString(160) : null;
                trainingVisit = new SavedTrainingVisit(hero, town, activity, string.IsNullOrEmpty(skill) ? null : skill);
            }
            if (header.Version >= BattleTechniqueVersion && (header.Version < BattlePracticeVersion || reader.ReadBool()))
            {
                int battle = reader.ReadInt32();
                int army = reader.ReadInt32();
                bool equip = reader.ReadBool();
                ContentId? signature = null;
                if (header.Version >= BattleSignatureVersion && (header.Version < BattlePracticeVersion || reader.ReadBool()))
                {
                    if (!equip || !ContentId.TryParse(reader.ReadString(), out ContentId path) || path.Category != "skillpath")
                        throw new InvalidDataException("The save has an invalid battle technique identifier.");
                    signature = path;
                }
                int slot = header.Version >= BattleSignatureSlotVersion ? reader.ReadInt32() : -1;
                if (slot < -1 || slot >= GeneralArchetype.MaxSkills)
                    throw new InvalidDataException("The save has an invalid battle technique slot.");
                ContentId? second = null;
                if (header.Version >= SecondBattleSignatureVersion && reader.ReadBool())
                {
                    if (signature is null || slot < 0 || !ContentId.TryParse(reader.ReadString(), out ContentId secondPath)
                        || secondPath.Category != "skillpath")
                        throw new InvalidDataException("The save has an invalid second battle technique identifier.");
                    second = secondPath;
                }
                battleTechnique = new SavedBattleTechnique(battle, new BattleTechniqueChoice(army, equip, signature,
                    slot >= 0 ? slot : null, second));
            }
            if (header.Version >= RumourVisitVersion
                && (header.Version < BattleWoundsVersion || reader.ReadBool()))
                rumourVisit = new SavedRumourVisit(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= RumourNotesVersion)
            {
                int count = reader.ReadInt32();
                if (count is < 0 or > SavedRumourNote.Limit)
                    throw new InvalidDataException("The save has an invalid rumour note count.");
                rumourNotes = new SavedRumourNote[count];
                for (int i = 0; i < count; i++)
                    rumourNotes[i] = new SavedRumourNote(reader.ReadInt32(), reader.ReadInt32());
            }
            if (header.Version >= DelegationVersion)
            {
                delegation = (CampaignDelegation)reader.ReadInt32();
                delegatedRoutineMonth = reader.ReadInt32();
                if ((delegation & ~CampaignDelegation.All) != 0 || delegatedRoutineMonth < -1)
                    throw new InvalidDataException("The save has invalid delegation settings.");
            }

            if (header.Version >= NamedDelegationVersion)
            {
                steward = reader.ReadInt32();
                fieldAdvisor = reader.ReadInt32();
                if (steward < -1 || fieldAdvisor < -1)
                    throw new InvalidDataException("The save has an invalid advisor identifier.");
            }

            if (header.Version >= SeasonalRoadWaitVersion && reader.ReadBool())
                seasonalWait = new SavedSeasonalRoadWait(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= BattlePledgeVersion && reader.ReadBool())
                pledge = new SavedBattlePledge(reader.ReadInt32(), ReadPledge(reader));
            if (header.Version >= StreetNewsVersion && reader.ReadBool())
                streetNews = new SavedStreetNews(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                    (RumorKind)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= NewsLegVersion && reader.ReadBool())
                newsLeg = new SavedNewsLeg(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

            if (header.Version >= CompanyPayVersion)
            {
                int count = ReadCount(reader);
                if (count > CompanionPay.Limit) throw new InvalidDataException("Too many companion payments.");
                pay = new CompanionPay[count];
                for (int i = 0; i < count; ++i)
                    pay[i] = new(header.HeroId, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                        reader.ReadInt32(), reader.ReadBool(), reader.ReadBool());
            }
            if (header.Version >= HostStopVersion && reader.ReadBool())
            {
                hostStop = SavedHostStop.Read(reader, header.Version >= BowlReturnVersion);
            }
            if (header.Version >= RiceHandoffVersion && reader.ReadBool())
                handoff = new(header.HeroId, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= BowlRoundVersion && reader.ReadBool())
                round = SavedBowlRound.Read(reader);
            if (header.Version >= InnLunchVersion && reader.ReadBool())
            {
                lunch = SavedInnLunch.Read(reader);
            }
            if (header.Version >= ShiftWalkVersion && reader.ReadBool())
            {
                walk = SavedShiftWalk.Read(reader);
            }
            if (header.Version == MarketLegVersion || header.Version >= MarketPackVersion && reader.ReadBool())
                market = new SavedMarketLeg(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= RoadFootingVersion && reader.ReadBool())
            {
                footing = SavedRoadFooting.Read(reader);
                if (header.Version >= SignGuideVersion)
                    footing = footing.Value with { PendingHalt = reader.ReadBool() };
            }
            if (header.Version >= SearchWatchVersion && (header.Version < LocalWatchVersion || reader.ReadBool()))
                watch = SavedSearchWatch.Read(reader);
            if (header.Version >= ReturnAfterWorkVersion)
            {
                int until = reader.ReadInt32();
                if (footing is { } feet) footing = feet with { ReturnAfterWork = until };
            }
            if (header.Version >= LocalStepVersion && reader.ReadBool())
                local = SavedLocalStep.Read(reader, header.Version >= WaypostVersion, header.Version >= EscortPostVersion,
                    withSquare: header.Version == SquareWalkVersion, allowGuide: header.Version >= SignGuideVersion);
            if (header.Version >= SignGuideVersion && local == null && reader.ReadBool())
                search = footing is { } stop
                    ? new SavedSearchLeg(stop.Hero, stop.Way, stop.Departure, stop.Searcher, AtSite: true)
                    : SavedSearchLeg.Read(reader);
            if (header.Version >= SharedBreakVersion)
            {
                int count = reader.ReadByte();
                if (count > SavedSharedBreak.Limit)
                    throw new InvalidDataException("Too many shared breaks in the save.");
                sharedBreaks = new List<SavedSharedBreak>(count);
                for (int i = 0; i < count; i++)
                    if (SavedSharedBreak.Read(reader) is { } meeting) sharedBreaks.Add(meeting);
            }
            if (header.Version >= RallyCrewVersion)
            {
                int count = reader.ReadInt32();
                if ((uint)count > world.Regions.Count)
                    throw new InvalidDataException("Invalid market crew count in save.");
                crews = new List<RallyCrew>(count);
                for (int i = 0; i < count; i++)
                    crews.Add(new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
            }
            world.LoadSnapshot(reader, readMemoryKind);
            delegatedRoutineMonth = Math.Min(delegatedRoutineMonth, world.MonthIndex(world.Day));
            if (battleResults is not null)
            {
                ValidateBattleResults(world, header, battleResults);
            }
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The saved world does not fit this build of the game.", ex);
        }

        if (world.Tick != header.Tick)
        {
            throw new InvalidDataException($"The saved world stops at tick {world.Tick}, but its header says {header.Tick}.");
        }

        conversations?.RemoveAll(turn => world.CharacterById(turn.Actor) is null || world.CharacterById(turn.Person) is null);
        if (battleReviews is not null)
        {
            var seen = new HashSet<int>();
            battleReviews = battleReviews.Where(report => ValidBattleReview(world, report) && seen.Add(report.BattleId))
                .OrderBy(report => report.Tick).ToList();
        }
        CampaignRoadPlan? road = ValidateRoadPlan(world, plan);
        hostStop = hostStop?.Resolve(world, header.HeroId);
        if (streetNews is { } tip && !tip.Fits(world, header.HeroId)) streetNews = null;
        if (lunch != null && !lunch.Fits(world, header.HeroId))
        {
            lunch = null;
        }
        return (header, new CampaignSaveExtras(chronicle, battles, road, annalsRunId, relief, conversations,
            battleResults, battleReviews, armyManeuvers?.Where(order => ValidArmyManeuver(world, order)).ToArray(),
            supplyMarches?.Where(plan => ValidSupplyMarch(world, plan)).ToArray(),
            dojoVisit is { } visit && ValidDojoVisit(world, header.HeroId, road, visit) ? visit : null,
            chronicleLocations, chroniclePeople,
            familyVisit is { } family && family.FitsJourney(world, header.HeroId, road) ? family : null,
            trainingVisit is { } training && content.TryGetActivity(training.Activity, out _)
                && training.FitsJourney(world, header.HeroId, road) ? training : null,
            battleTechnique is { } technique && !battles.Contains(technique.Battle)
                && battleResults?.Any(result => result.BattleId == technique.Battle) != true
                && world.PendingBattles.Any(battle => technique.FitsBattle(world, header.HeroId, header.PlayerFaction, battle))
                ? technique : null,
            rumourVisit is { } rumour && rumour.Fits(world, header.HeroId) ? rumour : null,
            ValidRumourNotes(world, header.HeroId, rumourNotes), delegation, delegatedRoutineMonth,
            world.CharacterById(steward) is not null ? steward : -1,
            world.CharacterById(fieldAdvisor) is not null ? fieldAdvisor : -1,
            seasonalWait?.Resolve(world, header.HeroId, road))
        {
            BattlePledge = PendingPledge(world, header, battles, battleResults, pledge),
            StreetNews = streetNews,
            NewsLeg = ConfirmedNewsLeg(world, streetNews, newsLeg),
            CompanyPay = ValidCompanyPay(world, header.HeroId, pay),
            HostStop = hostStop,
            RiceHandoff = handoff != null && handoff.Fits(world, header.HeroId) ? handoff : null,
            BowlRound = round != null && round.Fits(world, header.HeroId) ? round : null,
            InnLunch = lunch,
            MarketLeg = market is { } guide && newsLeg == null && road == null && guide.Fits(world, header.HeroId)
                ? guide : null,
            SearchWatch = watch != null && watch.Fits(world, header.HeroId) ? watch : null,
            RoadFooting = footing?.Resolve(world, header.HeroId),
            SearchLeg = search is { } rider && market == null && newsLeg == null && road == null
                && (footing == null || footing.Value.Fits(world, header.HeroId)) && rider.Fits(world, header.HeroId) ? rider : null,
            LocalStep = ResolveLocalStep(local, world, header.HeroId, road, streetNews, hostStop),
            SharedBreaks = SavedSharedBreak.Normalize(world, header.HeroId, sharedBreaks),
            RallyCrews = RallyCrew.Restore(world, header.HeroId, crews, handoff),
            ShiftWalk = lunch == null && walk != null && walk.Fits(world, header.HeroId) ? walk : null,
        }, world, setup);
    }

    private static CompanionPay[]? ValidCompanyPay(CampaignWorld world, int hero, IReadOnlyList<CompanionPay>? pay) =>
        pay is { Count: > 0 } && world.IsHero(hero) && world.CharacterById(hero) is { IsAlive: true }
            ? pay.Where(item => item.Fits(world, hero)).OrderByDescending(item => item.Tick).ThenBy(item => item.Person)
                .DistinctBy(item => item.Person).Take(CompanionPay.Limit).ToArray()
            : null;

    private static SavedLocalStep? ResolveLocalStep(SavedLocalStep? saved, CampaignWorld world, int hero,
        CampaignRoadPlan? road, SavedStreetNews? news, SavedHostStop? recentHost)
    {
        var step = saved?.Resolve(world, hero, road, recentHost);
        if (step?.Waypost?.Guide is not { Kind: SavedGuideKind.News } lead) return step;
        return news is { Kind: not RumorKind.War } tip && tip.Speaker == lead.Person && tip.Hero == hero
            && tip.Region != step.Region && world.Tick - tip.Tick is >= 0 and < CampaignWorld.TicksPerDay
            ? step : lead.OnAtlas ? null : step with { Waypost = null };
    }

    private static SavedNewsLeg? ConfirmedNewsLeg(CampaignWorld world, SavedStreetNews? news, SavedNewsLeg? leg) =>
        news is { Kind: not RumorKind.War } tip && leg is { } step
        && step.From != tip.Region && (step.ArrivalTick == -1 || step.ArrivalTick >= tip.Tick)
        && step.Fits(world, tip.Hero) ? step : null;

    private static SavedBattlePledge? PendingPledge(CampaignWorld world, CampaignSaveHeader header,
        IReadOnlyList<int> answered, IReadOnlyList<SavedBattleResult>? results, SavedBattlePledge? pledge) =>
        pledge is { } choice && !answered.Contains(choice.Battle)
        && results?.Any(result => result.BattleId == choice.Battle) != true
        && world.PendingBattles.Any(battle => choice.FitsBattle(world, header, battle)) ? choice : null;

    private static void WritePledge(SimWriter writer, PledgeChoice pledge)
    {
        writer.WriteInt32(pledge.Army);
        writer.WriteByte((byte)pledge.Kind);
    }

    private static PledgeChoice ReadPledge(SimReader reader) =>
        new(reader.ReadInt32(), (BattlePledge)reader.ReadByte());

    private static SavedRumourNote[]? ValidRumourNotes(CampaignWorld world, int heroId, IReadOnlyList<SavedRumourNote>? notes)
    {
        if (notes is null || world.CharacterById(heroId) is not { IsAlive: true } hero)
            return null;

        return notes.Where(note => world.Rumours.Any(rumour => note.Fits(world, hero, rumour)))
            .DistinctBy(note => note.Rumour).Take(SavedRumourNote.Limit).ToArray();
    }

    private static void WriteChronicleLocations(SimWriter writer, IReadOnlyDictionary<int, int>? locations, int lines, int regions)
    {
        writer.WriteInt32(locations?.Count ?? 0);
        if (locations is null)
        {
            return;
        }

        foreach ((int line, int region) in locations.OrderBy(location => location.Key))
        {
            if ((uint)line >= (uint)lines || (uint)region >= (uint)regions)
            {
                throw new ArgumentException("A chronicle location must refer to a saved line and a region in the campaign.", nameof(locations));
            }

            writer.WriteInt32(line);
            writer.WriteInt32(region);
        }
    }

    private static Dictionary<int, int> ReadChronicleLocations(SimReader reader, int lines, int regions)
    {
        int count = ReadCount(reader);
        if (count > lines || count > reader.Remaining / (2 * sizeof(int)))
        {
            throw new InvalidDataException("The save has an invalid number of chronicle locations.");
        }

        var locations = new Dictionary<int, int>(count);
        for (int i = 0; i < count; i++)
        {
            int line = reader.ReadInt32();
            int region = reader.ReadInt32();
            if ((uint)line < (uint)lines && (uint)region < (uint)regions)
            {
                locations.TryAdd(line, region);
            }
        }

        return locations;
    }

    private static void WriteChroniclePeople(SimWriter writer, IReadOnlyDictionary<int, IReadOnlyList<int>>? people, int lines)
    {
        writer.WriteInt32(people?.Count ?? 0);
        if (people is null)
        {
            return;
        }

        foreach ((int line, IReadOnlyList<int> named) in people.OrderBy(item => item.Key))
        {
            if ((uint)line >= (uint)lines || named.Count is < 1 or > MaxChroniclePeoplePerLine || named.Any(id => id < 0))
            {
                throw new ArgumentException("Invalid people for a saved chronicle line.", nameof(people));
            }

            writer.WriteInt32(line);
            writer.WriteInt32(named.Count);
            foreach (int person in named)
            {
                writer.WriteInt32(person);
            }
        }
    }

    private static Dictionary<int, IReadOnlyList<int>> ReadChroniclePeople(SimReader reader, int lines)
    {
        int count = ReadCount(reader);
        if (count > lines || count > reader.Remaining / (3 * sizeof(int)))
        {
            throw new InvalidDataException("The save has an invalid number of chronicle lines naming people.");
        }

        var people = new Dictionary<int, IReadOnlyList<int>>(count);
        for (int i = 0; i < count; i++)
        {
            int line = reader.ReadInt32();
            int names = ReadCount(reader);
            if ((uint)line >= (uint)lines || names is < 1 or > MaxChroniclePeoplePerLine || names > reader.Remaining / sizeof(int))
            {
                throw new InvalidDataException("The save has invalid people for a saved chronicle line.");
            }

            var named = new int[names];
            for (int n = 0; n < names; n++)
            {
                named[n] = reader.ReadInt32();
            }

            if (named.Any(id => id < 0) || !people.TryAdd(line, named))
            {
                throw new InvalidDataException("The save has invalid people for a saved chronicle line.");
            }
        }

        return people;
    }

    private static void WriteBattleResults(SimWriter writer, IReadOnlyList<SavedBattleResult> results, int version)
    {
        writer.WriteInt32(results.Count);
        foreach (SavedBattleResult result in results)
        {
            writer.WriteInt32(result.BattleId);
            writer.WriteInt32(result.Winner);
            writer.WriteBool(result.PlayerReview);
            WriteRoster(result.SurvivorsA);
            WriteRoster(result.SurvivorsB);
            if (version >= BattlePracticeVersion)
            {
                writer.WriteInt32(result.TechniquePractice.Count);
                foreach (BattleTechniquePractice practice in result.TechniquePractice)
                {
                    writer.WriteInt32(practice.Army);
                    writer.WriteString(practice.Skill);
                    writer.WriteInt32(practice.Points);
                }
            }
            if (version >= BattleWoundsVersion)
            {
                WriteRoster(result.SevereWoundsA);
                WriteRoster(result.SevereWoundsB);
            }
            if (version >= BattleTechniqueReviewVersion)
                WriteTechniqueUses(writer, result.TechniqueUses, version);
            if (version >= BattlePledgeVersion)
                writer.WriteBool(result.Pledge.HasValue);
            if (result.Pledge is { } pledge)
                WritePledge(writer, pledge);
        }

        void WriteRoster(IReadOnlyList<int> roster)
        {
            writer.WriteInt32(roster.Count);
            foreach (int count in roster)
                writer.WriteInt32(count);
        }
    }

    private static IReadOnlyList<SavedBattleResult> ReadBattleResults(SimReader reader, int version)
    {
        int count = ReadCount(reader);
        const int minimumResultBytes = sizeof(int) * 4 + sizeof(byte);
        if (count > reader.Remaining / minimumResultBytes)
            throw new InvalidDataException("The save has a truncated set of battle results.");

        var results = new List<SavedBattleResult>(count);
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int winner = reader.ReadInt32();
            bool playerReview = reader.ReadBool();
            var result = new SavedBattleResult(id, winner, ReadRoster(), ReadRoster(), playerReview);
            if (version >= BattlePracticeVersion)
            {
                int length = reader.ReadInt32();
                if (length is < 0 or > Battle.General.MaxSkills * 2)
                    throw new InvalidDataException("The save has an invalid set of battle practice results.");
                var practice = new BattleTechniquePractice[length];
                for (int j = 0; j < length; j++)
                    practice[j] = new BattleTechniquePractice(reader.ReadInt32(), reader.ReadString(160), reader.ReadInt32());
                result = result with { TechniquePractice = practice };
            }
            if (version >= BattleWoundsVersion)
                result = result with { SevereWoundsA = ReadRoster(), SevereWoundsB = ReadRoster() };
            if (version >= BattleTechniqueReviewVersion)
                result = result with { TechniqueUses = ReadTechniqueUses(reader, version) };
            if (version >= BattlePledgeVersion && reader.ReadBool())
                result = result with { Pledge = ReadPledge(reader) };
            results.Add(result);
        }
        return results;

        int[] ReadRoster()
        {
            int length = ReadCount(reader);
            if (length > reader.Remaining / sizeof(int))
                throw new InvalidDataException("The save has a truncated battle roster.");

            var survivors = new int[length];
            for (int j = 0; j < survivors.Length; j++)
                survivors[j] = reader.ReadInt32();
            return survivors;
        }
    }

    private static void ValidateBattleResults(CampaignWorld world, CampaignSaveHeader header, IReadOnlyList<SavedBattleResult> results)
    {
        var pending = world.PendingBattles.ToDictionary(battle => battle.Id);
        var seen = new HashSet<int>();
        foreach (SavedBattleResult result in results)
        {
            if (!seen.Add(result.BattleId) || !pending.TryGetValue(result.BattleId, out PendingBattle? battle)
                || result.Winner is < 0 or > BattleOutcome.Draw)
            {
                throw new InvalidDataException("The save has an invalid or duplicate result for a waiting battle.");
            }
            if (result.Pledge is { } pledge && (!result.PlayerReview
                || !new SavedBattlePledge(result.BattleId, pledge).FitsBattle(world, header, battle)))
                throw new InvalidDataException("The saved battle pledge does not belong to the player's army in this battle.");

            Assault? assault = CampaignBattles.AssaultOf(world, battle);
            ValidateRoster(battle.ArmyA, result.SurvivorsA, assault);
            ValidateRoster(battle.ArmyB, result.SurvivorsB, assault);
            ValidateWounds(result.SurvivorsA, result.SevereWoundsA);
            ValidateWounds(result.SurvivorsB, result.SevereWoundsB);
            var practice = new HashSet<(int Army, string Skill)>();
            if (result.TechniquePractice.Count > Battle.General.MaxSkills * 2
                || result.TechniquePractice.Any(effort => effort.Army is < 0 or > 1
                    || string.IsNullOrWhiteSpace(effort.Skill) || System.Text.Encoding.UTF8.GetByteCount(effort.Skill) > 160
                    || effort.Points is < 1 or > BattleTechniquePractice.MaxPoints || !practice.Add((effort.Army, effort.Skill))))
                throw new InvalidDataException("The save has invalid battle practice results.");
        }

        static void ValidateWounds(IReadOnlyList<int> survivors, IReadOnlyList<int> wounds)
        {
            if (wounds.Count == 0)
                return;
            if (wounds.Count != survivors.Count)
                throw new InvalidDataException("The saved wounds do not match the battle roster.");
            for (int i = 0; i < wounds.Count; i++)
            {
                if (wounds[i] < 0 || wounds[i] > survivors[i])
                    throw new InvalidDataException("The saved wounded count exceeds that squad's survivors or is negative.");
            }
        }

        void ValidateRoster(int armyId, IReadOnlyList<int> survivors, Assault? assault)
        {
            if (world.ArmyById(armyId) is not { } army || survivors.Count < army.Squads.Count)
                throw new InvalidDataException("The saved battle result does not match its army.");

            int i = 0;
            for (; i < army.Squads.Count; i++)
                ValidateCount(survivors[i], army.Squads[i].Count);

            if (survivors.Count == i)
                return;

            if (assault is not { Manor: int manor, Defender: var defender } || defender != armyId
                || world.ManorById(manor) is not { } site)
            {
                throw new InvalidDataException("The saved battle result has unexpected garrison troops.");
            }

            IReadOnlyList<(ContentId Unit, int Count)> garrison = world.GarrisonBlocks(site, army.Culture);
            if (survivors.Count != i + garrison.Count)
                throw new InvalidDataException("The saved battle result does not match its garrison.");

            foreach (var (_, count) in garrison)
                ValidateCount(survivors[i++], count);
        }

        static void ValidateCount(int survivors, int deployed)
        {
            if (survivors < 0 || survivors > deployed)
                throw new InvalidDataException("The saved battle result has an invalid number of survivors.");
        }
    }

    private static void WriteArmyManeuvers(SimWriter writer, IReadOnlyList<SavedArmyManeuver> orders, bool fixedPaths)
    {
        writer.WriteInt32(orders.Count);
        foreach (SavedArmyManeuver order in orders)
        {
            writer.WriteByte((byte)order.Kind);
            writer.WriteInt32(order.Army);
            writer.WriteInt32(order.Target);
            writer.WriteInt32(order.Via);
            if (fixedPaths)
                WriteMarchPath(writer, order.FixedPath ?? Array.Empty<int>());
        }
    }

    private static List<SavedArmyManeuver> ReadArmyManeuvers(SimReader reader, bool fixedPaths)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / (sizeof(byte) + 3 * sizeof(int)))
            throw new InvalidDataException("The save has a truncated list of army orders.");

        var orders = new List<SavedArmyManeuver>(count);
        for (int i = 0; i < count; i++)
        {
            var order = new SavedArmyManeuver((SavedArmyManeuverKind)reader.ReadByte(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            int[]? route = fixedPaths ? ReadMarchPath(reader) : null;
            orders.Add(route is { Length: > 0 } ? order with { FixedPath = route } : order);
        }
        return orders;
    }

    private static bool ValidArmyManeuver(CampaignWorld world, SavedArmyManeuver order) =>
        world.ArmyById(order.Army) is { IsAlive: true } && order.Kind switch
        {
            SavedArmyManeuverKind.March => (uint)order.Target < (uint)world.RegionCount
                && (order.Via == -1 || (uint)order.Via < (uint)world.RegionCount)
                && (order.FixedPath is not { } path || (order.Via == -1 && ValidMarchPath(world, path) && path[^1] == order.Target)),
            SavedArmyManeuverKind.Halt => order.FixedPath is not { } path
                || ((uint)order.Target < (uint)world.RegionCount && ValidMarchPath(world, path)),
            SavedArmyManeuverKind.Pursue => world.ArmyById(order.Target) is { IsAlive: true },
            _ => false,
        };

    private static void WriteSupplyMarches(SimWriter writer, IReadOnlyList<SavedSupplyMarch> plans)
    {
        writer.WriteInt32(plans.Count);
        foreach (SavedSupplyMarch plan in plans)
        {
            writer.WriteInt32(plan.Army);
            writer.WriteInt32(plan.Camp);
            WriteMarchPath(writer, plan.Path);
        }
    }

    private static List<SavedSupplyMarch> ReadSupplyMarches(SimReader reader)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / (3 * sizeof(int)))
            throw new InvalidDataException("The save has a truncated list of supply stops.");

        var plans = new List<SavedSupplyMarch>(count);
        for (int i = 0; i < count; i++)
            plans.Add(new SavedSupplyMarch(reader.ReadInt32(), reader.ReadInt32(), ReadMarchPath(reader)));
        return plans;
    }

    private static void WriteMarchPath(SimWriter writer, IReadOnlyList<int> path)
    {
        writer.WriteInt32(path.Count);
        foreach (int region in path)
            writer.WriteInt32(region);
    }

    private static int[] ReadMarchPath(SimReader reader)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / sizeof(int))
            throw new InvalidDataException("The save has a truncated march route.");

        var path = new int[count];
        for (int i = 0; i < count; i++)
            path[i] = reader.ReadInt32();
        return path;
    }

    private static bool ValidSupplyMarch(CampaignWorld world, SavedSupplyMarch plan) =>
        world.ArmyById(plan.Army) is { IsAlive: true } && (uint)plan.Camp < (uint)world.RegionCount
        && ValidMarchPath(world, plan.Path);

    private static bool ValidMarchPath(CampaignWorld world, IReadOnlyList<int> path) =>
        path.Count > 0 && path.Count <= 2 * world.RegionCount && path.All(region => (uint)region < (uint)world.RegionCount);

    private static void WriteBattleReviews(SimWriter writer, IReadOnlyList<SavedBattleReview> reports, int version, ContentDatabase content)
    {
        if (reports.Count > SavedBattleReview.Limit)
            throw new ArgumentException("Too many saved battle reviews.", nameof(reports));

        writer.WriteInt32(reports.Count);
        foreach (SavedBattleReview report in reports)
        {
            writer.WriteInt32(report.BattleId);
            writer.WriteInt32(report.Tick);
            writer.WriteInt32(report.Region);
            writer.WriteInt32(report.Army);
            writer.WriteInt32(report.Commander);
            writer.WriteInt32(report.Deployed);
            writer.WriteInt32(report.Remaining);
            writer.WriteInt32(report.WinningArmy);
            writer.WriteInt32(report.RetreatTo);
            writer.WriteByte((byte)report.CommanderStatus);
            writer.WriteInt32(report.EscapeRegion);
            if (version >= BattlePursuitVersion)
                writer.WriteInt32(report.PursuitArmy);
            if (version >= BattleTechniqueReviewVersion)
                WriteTechniqueUses(writer, report.TechniqueUses, version);
            if (version >= BattleReviewWoundsVersion)
            {
                writer.WriteBool(report.Wounds.HasValue);
                if (report.Wounds is { } wounds)
                {
                    ValidateBattleReviewWounds(report, wounds);
                    writer.WriteInt32(wounds.Wounded);
                    writer.WriteInt32(wounds.MoraleLoss);
                    writer.WriteInt32(wounds.FatigueGain);
                    writer.WriteInt32(wounds.FatigueBefore);
                }
            }
            if (version >= GuardReturnVersion)
            {
                writer.WriteBool(report.GuardReturn.HasValue);
                if (report.GuardReturn is { } guard)
                {
                    ValidateGuardReturn(content, report, guard);
                    writer.WriteString(guard.Unit.Value);
                    writer.WriteInt32(guard.Survivors);
                    writer.WriteInt32(guard.Wounded);
                    writer.WriteBool(guard.AtWater);
                    writer.WriteBool(guard.UnderAttack);
                    writer.WriteBool(guard.LedHome);
                }
            }
            if (version >= CompanyBattleVersion)
            {
                CheckCompany(report, report.Company);
                writer.WriteInt32(report.Company.Count);
                foreach (var comrade in report.Company)
                {
                    writer.WriteInt32(comrade.Person);
                    writer.WriteByte((byte)comrade.Fate);
                }
            }
        }
    }

    private static List<SavedBattleReview> ReadBattleReviews(SimReader reader, int version, ContentDatabase content)
    {
        int count = ReadCount(reader);
        if (count > SavedBattleReview.Limit)
            throw new InvalidDataException("The save has too many battle reviews.");

        var reports = new List<SavedBattleReview>(count);
        for (int i = 0; i < count; i++)
        {
            var report = new SavedBattleReview(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                (BattleReviewCommanderStatus)reader.ReadByte(), reader.ReadInt32(),
                version >= BattlePursuitVersion ? reader.ReadInt32() : -1);
            if (version >= BattleTechniqueReviewVersion)
                report = report with { TechniqueUses = ReadTechniqueUses(reader, version) };
            if (version >= BattleReviewWoundsVersion && reader.ReadBool())
            {
                var wounds = new BattleWoundImpact(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                ValidateBattleReviewWounds(report, wounds);
                report = report with { Wounds = wounds };
            }
            if (version >= GuardReturnVersion && reader.ReadBool())
            {
                if (!ContentId.TryParse(reader.ReadString(), out ContentId unit))
                    throw new InvalidDataException("The save has an invalid guard unit id.");
                var guard = new SavedGuardReturn(unit, reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool(), reader.ReadBool(), reader.ReadBool());
                ValidateGuardReturn(content, report, guard);
                report = report with { GuardReturn = guard };
            }
            if (version >= CompanyBattleVersion)
            {
                int size = ReadCount(reader);
                if (size > CampaignWorld.MaxCompanions)
                    throw new InvalidDataException("Too many companions in battle report.");
                var company = new SavedComrade[size];
                for (int j = 0; j < size; j++)
                    company[j] = new SavedComrade(reader.ReadInt32(), (CompanionFate)reader.ReadByte());
                CheckCompany(report, company);
                report = report with { Company = company };
            }
            reports.Add(report);
        }
        return reports;
    }

    private static void CheckCompany(SavedBattleReview report, IReadOnlyList<SavedComrade> company)
    {
        if (company.Count > CampaignWorld.MaxCompanions)
            throw new InvalidDataException("Too many companions in battle report.");
        int last = -1;
        foreach (var item in company)
        {
            // The roster is in character order. Only the routed side can lose a companion.
            if (item.Person <= last || item.Person == report.Commander || report.Commander < 0
                || item.Fate > CompanionFate.Fallen || report.WinningArmy < 0
                || item.Fate != CompanionFate.Survived && report.WinningArmy == report.Army)
                throw new InvalidDataException("Invalid companion in battle report.");
            last = item.Person;
        }
    }

    private static void ValidateGuardReturn(ContentDatabase content, SavedBattleReview report, SavedGuardReturn guard)
    {
        if (report.Commander < 0 || guard.Unit.Category != "unit" || !content.TryGetUnit(guard.Unit, out _)
            || guard.Survivors <= 0 || guard.Survivors > report.Remaining || guard.Wounded < 0 || guard.Wounded > guard.Survivors)
            throw new InvalidDataException("The save has an invalid returning guard in a battle review.");
    }

    private static void ValidateBattleReviewWounds(SavedBattleReview report, BattleWoundImpact wounds)
    {
        var (maxMoraleLoss, maxFatigueGain) = CampaignWorld.BattleWoundBurden(wounds.Wounded, report.Remaining);
        if (wounds.Wounded <= 0 || wounds.Wounded > report.Remaining || wounds.MoraleLoss < 0 || wounds.MoraleLoss > maxMoraleLoss
            || wounds.FatigueGain < 0 || wounds.FatigueGain > maxFatigueGain
            || wounds.FatigueBefore < 0 || wounds.FatigueBefore > CampaignWorld.MaxFatigue - wounds.FatigueGain)
            throw new InvalidDataException("The save has invalid returning wounds in a battle review.");
    }

    private static void WriteTechniqueUses(SimWriter writer, IReadOnlyList<BattleTechniqueUse> uses, int version)
    {
        if (!ValidTechniqueUses(uses))
            throw new ArgumentException("Invalid saved technique records.", nameof(uses));

        writer.WriteInt32(uses.Count);
        foreach (BattleTechniqueUse use in uses)
        {
            writer.WriteByte((byte)use.Army);
            writer.WriteString(use.Skill);
            writer.WriteString(use.Names.Ko);
            writer.WriteString(use.Names.En);
            writer.WriteInt32(use.Casts);
            writer.WriteInt32(use.EffectiveCasts);
            writer.WriteInt32(use.DecisiveCasts);
            if (version < BattleTechniqueProfileVersion)
                continue;
            writer.WriteBool(use.Profile.HasValue);
            if (use.Profile is { } profile)
            {
                writer.WriteByte((byte)profile.Rank);
                writer.WriteInt32(profile.Power);
                writer.WriteInt32(profile.Duration);
                writer.WriteFix64(profile.Radius);
                writer.WriteInt32(profile.Cooldown);
                writer.WriteInt32(profile.Stamina);
                writer.WriteByte((byte)profile.Flourish);
            }
            if (version >= BattleTechniqueEffectsVersion)
            {
                BattleTechniqueEffects effects = use.Effects;
                writer.WriteInt32(effects.Formations);
                writer.WriteInt32(effects.SoldiersHit);
                writer.WriteInt32(effects.CommandersHit);
                writer.WriteInt32(effects.Treated);
                writer.WriteInt32(effects.SevereWoundsCleared);
                writer.WriteInt32(effects.Steadied);
                writer.WriteInt32(effects.WaveringCrossings);
                writer.WriteInt32(effects.RoutCrossings);
                if (version >= BattleChargeMitigationVersion)
                {
                    writer.WriteInt32(effects.ChargeHitsWeakened);
                    writer.WriteInt32(effects.ChargeDamagePrevented);
                }
            }
        }
    }

    private static IReadOnlyList<BattleTechniqueUse> ReadTechniqueUses(SimReader reader, int version)
    {
        int count = ReadCount(reader);
        if (count > Battle.General.MaxSkills * 2)
            throw new InvalidDataException("Too many recorded techniques.");

        if (count == 0)
            return [];

        var uses = new BattleTechniqueUse[count];
        for (int i = 0; i < count; i++)
        {
            int side = reader.ReadByte();
            string skill = reader.ReadString(160);
            var names = new LocalizedText { Ko = reader.ReadString(256), En = reader.ReadString(256) };
            var use = new BattleTechniqueUse(side, skill, names, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (version >= BattleTechniqueProfileVersion && reader.ReadBool())
            {
                use = use with { Profile = new BattleTechniqueProfile(reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(),
                    reader.ReadFix64(), reader.ReadInt32(), reader.ReadInt32(), (SkillFlourish)reader.ReadByte()) };
            }
            if (version >= BattleTechniqueEffectsVersion)
                use = use with { Effects = new BattleTechniqueEffects(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                    reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                    version >= BattleChargeMitigationVersion ? reader.ReadInt32() : 0,
                    version >= BattleChargeMitigationVersion ? reader.ReadInt32() : 0) };
            uses[i] = use;
        }

        if (!ValidTechniqueUses(uses))
            throw new InvalidDataException("Invalid saved technique records.");
        return uses;
    }

    private static bool ValidTechniqueUses(IReadOnlyList<BattleTechniqueUse> uses)
    {
        if (uses.Count > Battle.General.MaxSkills * 2)
            return false;

        var seen = new HashSet<(int Army, string Skill)>();
        return uses.All(use => use.Army is 0 or 1 && seen.Add((use.Army, use.Skill))
            && ValidLabel(use.Skill, 160) && use.Names is { } names && ValidLabel(names.Ko, 256) && ValidLabel(names.En, 256)
            && use.DecisiveCasts >= 0 && use.EffectiveCasts >= use.DecisiveCasts && use.Casts >= use.EffectiveCasts
            && use.Effects.Fits(use.EffectiveCasts)
            && (use.Profile is not { } profile || profile.Rank is >= 0 and <= SkillPaths.MaxRank
                && profile.Power >= 0 && profile.Duration >= 0 && profile.Radius > Fix64.Zero
                && profile.Cooldown >= 0 && profile.Stamina >= 0 && Enum.IsDefined(profile.Flourish)))
            && uses.Count(use => use.Army == 0) <= Battle.General.MaxSkills
            && uses.Count(use => use.Army == 1) <= Battle.General.MaxSkills;

        static bool ValidLabel(string value, int maxBytes) => !string.IsNullOrWhiteSpace(value)
            && System.Text.Encoding.UTF8.GetByteCount(value) <= maxBytes;
    }

    private static bool ValidBattleReview(CampaignWorld world, SavedBattleReview report) =>
        report.BattleId >= 0 && report.Tick >= 0 && report.Tick <= world.Tick
        && (world.Tick - report.Tick <= SavedBattleReview.Lifetime || report.HasRecentTechniqueUse(world.Tick)
            || report.HasRecentGuardReturn(world.Tick))
        && (uint)report.Region < (uint)world.RegionCount && world.ArmyById(report.Army) is not null
        && (report.Commander == -1 || world.CharacterById(report.Commander) is not null)
        && report.Company.All(c => world.CharacterById(c.Person) is { Battles: > 0 } p
            && (c.Fate != CompanionFate.Fallen || p.DeathDay == report.Tick / CampaignWorld.TicksPerDay))
        && report.Deployed >= 0 && report.Remaining >= 0
        && (report.WinningArmy == -1 || world.ArmyById(report.WinningArmy) is not null)
        && (report.RetreatTo == -1 || (uint)report.RetreatTo < (uint)world.RegionCount)
        && (report.PursuitArmy == -1 || (report.WinningArmy == report.Army && report.RetreatTo >= 0
            && report.PursuitArmy != report.Army && world.ArmyById(report.PursuitArmy) is not null))
        && report.CommanderStatus is >= BattleReviewCommanderStatus.None and <= BattleReviewCommanderStatus.Escaped
        && (report.EscapeRegion == -1 || (uint)report.EscapeRegion < (uint)world.RegionCount);

    private static void WriteConversations(SimWriter writer, IReadOnlyList<SavedConversationTurn> turns)
    {
        if (turns.Count > SavedConversationTurn.MaxTurns)
        {
            throw new ArgumentException("Too many saved conversation turns.", nameof(turns));
        }

        writer.WriteInt32(turns.Count);
        foreach (SavedConversationTurn turn in turns)
        {
            if (turn.Name.Length > SavedConversationTurn.MaxNameLength || turn.Question.Length > SavedConversationTurn.MaxQuestionLength
                || turn.Answer.Length > SavedConversationTurn.MaxAnswerLength)
            {
                throw new ArgumentException("A saved conversation line is too long.", nameof(turns));
            }

            writer.WriteInt32(turn.Tick);
            writer.WriteInt32(turn.Actor);
            writer.WriteInt32(turn.Person);
            writer.WriteString(turn.Name);
            writer.WriteString(turn.Question);
            writer.WriteString(turn.Answer);
        }
    }

    private static List<SavedConversationTurn> ReadConversations(SimReader reader, int latestTick)
    {
        int count = ReadCount(reader);
        if (count > SavedConversationTurn.MaxTurns)
        {
            throw new InvalidDataException("The save has too many conversation turns.");
        }

        var turns = new List<SavedConversationTurn>(count);
        for (int i = 0; i < count; i++)
        {
            int tick = reader.ReadInt32();
            int actor = reader.ReadInt32();
            int person = reader.ReadInt32();
            string name = reader.ReadString(3 * SavedConversationTurn.MaxNameLength);
            string question = reader.ReadString(3 * SavedConversationTurn.MaxQuestionLength);
            string answer = reader.ReadString(3 * SavedConversationTurn.MaxAnswerLength);
            if (tick >= 0 && tick <= latestTick && actor >= 0 && person >= 0 && actor != person
                && name.Length is > 0 and <= SavedConversationTurn.MaxNameLength
                && question.Length is > 0 and <= SavedConversationTurn.MaxQuestionLength
                && answer.Length is > 0 and <= SavedConversationTurn.MaxAnswerLength)
            {
                turns.Add(new SavedConversationTurn(tick, actor, person, name, question, answer));
            }
        }
        return turns;
    }

    private static void WriteFrontierRelief(SimWriter writer, IReadOnlyList<SavedFrontierRelief> postings)
    {
        writer.WriteInt32(postings.Count);
        foreach (SavedFrontierRelief posting in postings)
        {
            writer.WriteInt32(posting.Tick);
            writer.WriteInt32(posting.Wagon);
            writer.WriteInt32(posting.From);
            writer.WriteInt32(posting.To);
            writer.WriteString(posting.Commodity.Value);
            writer.WriteInt32(posting.Units);
        }
    }

    private static IReadOnlyList<SavedFrontierRelief> ReadFrontierRelief(
        SimReader reader, CampaignSaveHeader header, CampaignWorld world)
    {
        int count = ReadCount(reader);
        if (count > world.RegionCount * 2)
        {
            throw new InvalidDataException("The save has too many frontier relief receipts.");
        }

        var postings = new List<SavedFrontierRelief>(count);
        for (int i = 0; i < count; i++)
        {
            int tick = reader.ReadInt32();
            int wagon = reader.ReadInt32();
            int from = reader.ReadInt32();
            int to = reader.ReadInt32();
            string commodity = reader.ReadString();
            int units = reader.ReadInt32();
            if (tick >= 0 && tick <= header.Tick && wagon >= 0 && from != to &&
                (uint)from < (uint)world.RegionCount && (uint)to < (uint)world.RegionCount &&
                ContentId.TryParse(commodity, out ContentId id) && world.CommodityIndexOf(id) >= 0)
            {
                postings.Add(new SavedFrontierRelief(tick, wagon, from, to, id, units));
            }
        }
        return postings;
    }

    private static void WriteRoadPlan(SimWriter writer, CampaignRoadPlan plan, int version)
    {
        writer.WriteInt32(plan.Hero);
        writer.WriteInt32(plan.Origin);
        writer.WriteInt32(plan.Stops.Count);
        foreach (int stop in plan.Stops)
        {
            writer.WriteInt32(stop);
        }

        writer.WriteInt32(plan.NextDestination);
        if (version >= CautiousOnwardRoadVersion)
            writer.WriteInt32((int)plan.NextPreference);
        else if (version >= OnwardRoadPreferenceVersion)
            writer.WriteBool(plan.NextPreference == RoadContinuationPreference.LowestToll);
        writer.WriteInt32(plan.Lead is { } lead ? (int)lead.Kind : -1);
        if (plan.Lead is { } saved)
        {
            writer.WriteInt32(saved.Id);
            writer.WriteInt32(saved.Region);
            writer.WriteInt32(saved.TravelHours ?? -1);
            writer.WriteInt32(saved.NextRegion);
            writer.WriteInt32(saved.DueDay ?? -1);
        }
        if (version >= RoadShelterPlanVersion)
        {
            writer.WriteInt32(plan.Shelter?.Region ?? -1);
            if (plan.Shelter is { } shelter)
                writer.WriteInt32((int)shelter.Kind);
        }
    }

    private static CampaignRoadPlan? ReadRoadPlan(SimReader reader, CampaignSaveHeader header, CampaignWorld world)
    {
        int hero = reader.ReadInt32();
        int origin = reader.ReadInt32();
        int length = reader.ReadInt32();
        if (length < 1 || length > world.RegionCount || length > reader.Remaining / sizeof(int))
        {
            throw new InvalidDataException("The saved journey has an invalid number of stops.");
        }

        var stops = new int[length];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = reader.ReadInt32();
        }

        int nextDestination = reader.ReadInt32();
        RoadContinuationPreference preference = header.Version >= CautiousOnwardRoadVersion
            ? (RoadContinuationPreference)reader.ReadInt32()
            : header.Version >= OnwardRoadPreferenceVersion && reader.ReadBool()
                ? RoadContinuationPreference.LowestToll : RoadContinuationPreference.Fastest;
        if (!Enum.IsDefined(preference))
            throw new InvalidDataException("The saved journey has an invalid continuation preference.");
        int kind = reader.ReadInt32();
        RoadLead? lead = null;
        if (kind != -1)
        {
            int id = reader.ReadInt32();
            int region = reader.ReadInt32();
            int hours = reader.ReadInt32();
            int next = reader.ReadInt32();
            int due = reader.ReadInt32();
            if (Enum.IsDefined((RoadLeadKind)kind) && region == stops[^1])
            {
                lead = new RoadLead((RoadLeadKind)kind, id, region, hours < 0 ? null : hours, next, due < 0 ? null : due);
            }
        }
        RoadRestStop? shelter = null;
        if (header.Version >= RoadShelterPlanVersion && reader.ReadInt32() is >= 0 and var shelterRegion)
            shelter = new RoadRestStop(shelterRegion, (RoadRestStopKind)reader.ReadInt32());

        if (hero < 0 || hero != header.HeroId || !ValidRegion(origin) || stops.Any(stop => !ValidRegion(stop)))
        {
            return null;
        }

        bool hasNext = ValidRegion(nextDestination) && nextDestination != stops[^1];
        return new CampaignRoadPlan(hero, origin, stops, lead, hasNext ? nextDestination : -1,
            hasNext ? preference : RoadContinuationPreference.Fastest) { Shelter = shelter };

        bool ValidRegion(int region) => (uint)region < (uint)world.RegionCount;
    }

    private static CampaignRoadPlan? ValidateRoadPlan(CampaignWorld world, CampaignRoadPlan? plan)
    {
        if (plan is null || !world.IsHero(plan.Hero) || world.CharacterById(plan.Hero) is not { IsAlive: true } hero
            || world.ExplorerOf(plan.Hero) is not { } explorer || explorer.Regions[plan.Origin] == RegionKnowledge.Unknown)
        {
            return null;
        }

        // A reroute can return through the start after the leg already under way has landed.
        bool finishingFirstLeg = hero.Region == plan.Origin && hero.TravelTo == plan.Stops[0]
            || hero.Region == plan.Stops[0] && hero.TravelTo < 0;
        var distinct = new HashSet<int>();
        if (!finishingFirstLeg)
            distinct.Add(plan.Origin);
        int previous = plan.Origin;
        foreach (int stop in plan.Stops)
        {
            if (!distinct.Add(stop) || explorer.Regions[stop] == RegionKnowledge.Unknown || !world.TravelLinksOf(previous).Contains(stop))
            {
                return null;
            }

            previous = stop;
        }

        if (plan.Shelter is { } shelter && (shelter.Region == plan.Stops[^1]
            || (shelter.Region != plan.Origin || hero.Region != plan.Origin || hero.TravelTo >= 0) && !plan.Stops.Contains(shelter.Region)
            || !world.KnownRoadRestStops(hero).Contains(shelter)))
            plan = plan with { Shelter = null };
        return plan.NextDestination >= 0 && explorer.Regions[plan.NextDestination] == RegionKnowledge.Unknown
            ? plan with { NextDestination = -1, NextPreference = RoadContinuationPreference.Fastest }
            : plan;
    }
    private static bool ValidDojoVisit(CampaignWorld world, int heroId, CampaignRoadPlan? road, SavedDojoVisit visit) =>
        visit.Hero == heroId && world.IsHero(heroId) && world.CharacterById(heroId) is { IsAlive: true } hero
        && (uint)visit.Region < (uint)world.RegionCount
        && (world.LocationOf(hero) == visit.Region || road?.Stops[^1] == visit.Region)
        && world.DojoIndexOf(visit.School) is >= 0 and var dojo && world.DojosAt(visit.Region).Contains(dojo);

    private static CampaignSaveHeader ReadHeader(SimReader reader)
    {
        try
        {
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Not a Hanul save.");
            }

            int version = reader.ReadInt32();
            if (version is < OriginalVersion or > Version)
            {
                throw new InvalidDataException($"Save format {version} is not readable by this build (format {Version}).");
            }

            return new CampaignSaveHeader(
                Scenario: reader.ReadString(),
                Left: reader.ReadString(),
                Right: reader.ReadString(),
                Seed: reader.ReadUInt64(),
                PlayerFaction: reader.ReadInt32(),
                HeroId: reader.ReadInt32(),
                ContentVersion: reader.ReadString(),
                Title: reader.ReadString(),
                Subtitle: reader.ReadString(),
                SavedAt: reader.ReadString(),
                Tick: reader.ReadInt32(),
                Version: version);
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The save is cut short or damaged.", ex);
        }
    }

    private static int ReadCount(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > reader.Remaining)
        {
            throw new InvalidDataException("The save is cut short or damaged.");
        }

        return count;
    }
}
