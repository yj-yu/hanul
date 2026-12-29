using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum SavedLocalScene : byte
{
    Field = 1,
    Street = 2,
    Room = 3,
}

/// <summary>Whose directions were accepted on foot, before the rider commits to a crossing.</summary>
public enum SavedGuideKind : byte
{
    Market = 1, News = 2, Search = 3,
    // Directions from a resident. No contract, stock or travelling merchant.
    MarketTip = 4, InnTip = 5,
}

public sealed record SavedSignGuide(SavedGuideKind Kind, int Person = -1, bool OnAtlas = false, bool Landed = false)
{
    // A searcher can still be rounding the wheel when the hero stops.
    // This is just a position, never an instruction to walk or to ride.
    public (int X16, int Y16)? SearchFoot { get; init; }

    private const byte HasFoot = 32;
    private const byte AtSign = 64;
    private const byte Atlas = 128;

    internal void Write(SimWriter writer)
    {
        // A 960 by 600 field at sixteenths fits in two unsigned halves.
        var foot = Kind == SavedGuideKind.Search && SearchFoot is { } p && SavedLocalStep.InField(p.X16, p.Y16)
            ? SearchFoot : null;
        writer.WriteByte((byte)((byte)Kind | (OnAtlas ? Atlas : 0) | (Landed ? AtSign : 0) | (foot != null ? HasFoot : 0)));
        writer.WriteInt32(Person);
        if (foot is { } at) writer.WriteInt32(at.X16 | (at.Y16 << 16));
    }

    internal static SavedSignGuide? Read(SimReader reader)
    {
        byte tag = reader.ReadByte();
        if (tag == 0) return null;
        var guide = new SavedSignGuide((SavedGuideKind)(tag & ~(Atlas | AtSign | HasFoot)), reader.ReadInt32(),
            (tag & Atlas) != 0, (tag & AtSign) != 0);
        if ((tag & HasFoot) == 0) return guide;
        int packed = reader.ReadInt32();
        int x = packed & ushort.MaxValue, y = packed >> 16;
        return guide.Kind == SavedGuideKind.Search && SavedLocalStep.InField(x, y)
            ? guide with { SearchFoot = (x, y) } : guide;
    }

    // Neither a name nor a footprint proves the invitation is still valid.
    // The report, duty and market conditions come from the restored world.
    internal bool Fits(CampaignWorld world, Character hero, int to, int way)
    {
        if (Person == hero.Id) return false;
        if (Kind == SavedGuideKind.Market)
            return Person == -1 && way >= 0 && world.CityAt(hero.Region) != null && world.CityAt(to) != null;
        if (Kind == SavedGuideKind.News)
            return Person >= 0 && world.CharacterById(Person) != null;
        if (Kind is SavedGuideKind.MarketTip or SavedGuideKind.InnTip)
            return world.HasTown(hero.Region) && (Person == -1 || Person >= 0 && world.CharacterById(Person) != null);
        return Kind == SavedGuideKind.Search && SearchFits(world, hero, to, way, Person);
    }

    internal static bool SearchFits(CampaignWorld world, Character hero, int to, int way, int person, int? departure = null)
    {
        if (person == hero.Id || (uint)way >= world.Ways.Count || world.RallyAt(hero.Region) is not { Won: false } loss
            || !loss.Local && loss.Offer.Hero != hero.Id || loss.Offer.To != to || loss.Offer.Way != way
            || departure is int start && start / CampaignWorld.TicksPerDay < loss.Offer.Day
            || world.Day - loss.Offer.Day is < 0 or > 1 || world.Ways[way].Remains < CampaignWorld.SpentStock
            || world.WildOf(world.Ways[way]).Remains == null) return false;
        return SearchNeighbour.TryRead(person, out _)
            || person >= 0 && world.CharacterById(person) is { IsAlive: true, HeldBy: < 0, Army: < 0, Follows: < 0, TravelTo: < 0 } bearer
                && bearer.Region == hero.Region && !world.IsJailed(bearer) && !world.IsBusy(bearer);
    }
}

/// <summary>The same lantern on one accepted leg. The rider's position and clock belong to the world.</summary>
public readonly record struct SavedSearchLeg(int Hero, int Way, int Departure, int Searcher, bool AtSite = false)
{
    public bool Fits(CampaignWorld world, int heroId) =>
        Hero == heroId && world.IsHero(Hero)
        && world.CharacterById(Hero) is { IsAlive: true, HeldBy: < 0, Army: < 0, Follows: < 0, TravelTo: >= 0 } hero
        && world.OnSearchRoad(hero, Departure) && world.WayOfTraveller(hero) == Way
        && SavedSignGuide.SearchFits(world, hero, hero.TravelTo, Way, Searcher, Departure);

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Way);
        writer.WriteInt32(Departure);
        writer.WriteInt32(Searcher);
        writer.WriteBool(AtSite);
    }

    internal static SavedSearchLeg Read(SimReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool());
}

/// <summary>A field guide facing a neighbouring sign. Beyond is the barred crossing
/// shown on a detour. Neither leg is a travel order.</summary>
public sealed record SavedWaypost(int Region, int Beyond = -1, bool Returning = false)
{
    public SavedSignGuide? Guide { get; init; }

    internal bool Fits(CampaignWorld world, Character hero)
    {
        if (world.IsBusy(hero) || !world.HasTown(Region) || !world.TravelLinksOf(hero.Region).Contains(Region))
            return false;
        // Tidal flats between two towns have a footpath. A boat has no land post.
        int way = world.WayBetween(hero.Region, Region);
        if (way >= 0 && world.WildOf(world.Ways[way]) is { Sea: true, Tidal: false }) return false;

        // A closed crossing has an unnamed sign even before the far bank is known.
        // At the opening the player can still be waiting for their first map.
        string? obstacle = world.TravelObstacle(hero, Region);
        if (obstacle is not (null or "seasonal_crossing")
            || obstacle == null && world.ExplorerOf(hero.Id)?.Regions[Region] == RegionKnowledge.Unknown)
            return false;
        if (Guide != null) return !Returning && Beyond == -1 && obstacle == null && Guide.Fits(world, hero, Region, way);
        return Beyond == -1 || !Returning && world.HasTown(Beyond) && world.CanMarkCrossingBypass(hero, Region, Beyond);
    }
}

/// <summary>A paused relief column, before the player confirms the fight. Trail runs
/// from the newest footprint to the oldest, measured from the head of the file.</summary>
public sealed record SavedEscortPost(RallyOffer Offer, bool Ready, int HeadX16, int HeadY16,
    int CartX16, int CartY16, int FlagX16, int FlagY16, int JoinX16, int JoinY16, int Travel16,
    IReadOnlyList<(int X16, int Y16)> Trail)
{
    public const int MaxTrail = 40;
    public const int MaxTravel16 = 102 * 16;
    // A paused look at the atlas must not pull the player back into the field on load.
    public bool OnAtlas { get; init; }

    internal bool Fits(CampaignWorld world, Character hero, SavedLocalStep step)
    {
        // The hero can step away from a halted column. Only a ready escort
        // puts them at its head. The client checks the sign and walkable ground.
        if (Ready && (OnAtlas || HeadX16 != step.X16 || HeadY16 != step.Y16)
            || !SavedLocalStep.InField(HeadX16, HeadY16) || !SavedLocalStep.InField(CartX16, CartY16)
            || !SavedLocalStep.InField(FlagX16, FlagY16) || !SavedLocalStep.InField(JoinX16, JoinY16)
            || Travel16 is < 0 or > MaxTravel16 || Trail is not { Count: <= MaxTrail }) return false;
        foreach (var (x, y) in Trail)
            if (!SavedLocalStep.InField(x, y)) return false;
        return world.QuoteRally(hero) == Offer;
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Offer.Hero);
        writer.WriteInt32(Offer.Town);
        writer.WriteInt32(Offer.To);
        writer.WriteInt32(Offer.Way);
        writer.WriteInt32(Offer.Day);
        writer.WriteInt32(Offer.Guards);
        writer.WriteInt32(HeadX16);
        writer.WriteInt32(HeadY16);
        writer.WriteInt32(CartX16);
        writer.WriteInt32(CartY16);
        writer.WriteInt32(FlagX16);
        writer.WriteInt32(FlagY16);
        // During the first steps, the wheels are still leaving their parking
        // spot. The leader's trail alone cannot reconstruct that approach.
        writer.WriteInt32(JoinX16);
        writer.WriteInt32(JoinY16);
        writer.WriteInt32(Travel16);
        writer.WriteByte(checked((byte)Trail.Count));
        foreach (var (x, y) in Trail)
        {
            writer.WriteInt32(x);
            writer.WriteInt32(y);
        }
    }

    internal static SavedEscortPost Read(SimReader reader, bool ready)
    {
        var offer = new RallyOffer(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
        int headX = reader.ReadInt32(), headY = reader.ReadInt32();
        int cartX = reader.ReadInt32(), cartY = reader.ReadInt32();
        int flagX = reader.ReadInt32(), flagY = reader.ReadInt32();
        int joinX = reader.ReadInt32(), joinY = reader.ReadInt32(), travel = reader.ReadInt32();
        int count = reader.ReadByte();
        if (count > MaxTrail) throw new InvalidDataException("Too many escort footprints in the save.");
        var trail = new (int X16, int Y16)[count];
        for (int i = 0; i < count; i++)
            trail[i] = (reader.ReadInt32(), reader.ReadInt32());
        return new(offer, ready, headX, headY, cartX, cartY, flagX, flagY, joinX, joinY, travel, trail);
    }
}

/// <summary>A stationary hero's feet in sixteenths of a local pixel. Turns are tenths of a degree
/// relative to the local scene. A guide can be restored without starting a walk.</summary>
public sealed record SavedLocalStep(int Hero, int Region, int Tick, SavedLocalScene Scene, ulong Layout,
    int X16, int Y16, int Door = -1, bool FromField = false, int OutdoorTurn = 0, int RoomTurn = 0,
    SavedWaypost? Waypost = null, SavedEscortPost? Escort = null, SavedSquareWalk? Square = null)
{
    internal static bool InField(int x16, int y16) => (uint)x16 < 960 * 16 && (uint)y16 < 600 * 16;

    public bool Fits(CampaignWorld world, int heroId)
    {
        // Like a host's first stop, the visit can precede the queued opening claim.
        bool awaitingClaim = world.Tick == 0 && world.Heroes.Count == 0 && Hero >= 0
            && (world.CreatedHero < 0 || world.CreatedHero == Hero);
        if (Hero != heroId || (!awaitingClaim && !world.IsHero(Hero)) || Tick != world.Tick
            || !world.HasTown(Region)
            || world.CharacterById(Hero) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Follows: < 0, Army: < 0 } hero
            || hero.Region != Region || hero.Post == CharacterPost.Prisoner || world.IsJailed(hero)
            || world.IsAsleep(hero) || world.IsOfficer(hero)
            || world.PendingBattles.Any(b => world.ArmyById(b.ArmyA)?.General == Hero || world.ArmyById(b.ArmyB)?.General == Hero)
            || X16 is < 0 or > ushort.MaxValue || Y16 is < 0 or > ushort.MaxValue
            || OutdoorTurn is < -1800 or >= 1800 || RoomTurn is < -1800 or >= 1800
            || Scene != SavedLocalScene.Room && RoomTurn != 0)
            return false;

        // Only the view can verify the layout signature, usable door and walkable floor.
        return Scene switch
        {
            SavedLocalScene.Field => !FromField && Layout == 0 && Door == -1 && InField(X16, Y16),
            SavedLocalScene.Street => Door == -1 && world.TownPlanOf(Region).InBounds(X16 / 256, Y16 / 256),
            SavedLocalScene.Room => Door >= 0,
            _ => false,
        };
    }

    /// <summary>Keep valid feet when a guide has gone stale. An existing road plan supplies its own guide.</summary>
    public SavedLocalStep? Resolve(CampaignWorld world, int heroId, CampaignRoadPlan? road = null,
        SavedHostStop? recentHost = null)
    {
        if (!Fits(world, heroId)) return null;
        if (Square != null)
        {
            if (road == null && recentHost == null && Square.Fits(world, this)) return this;
            // A cancelled welcome owns neither the player's feet nor another guide.
            return (this with { Square = null }).Resolve(world, heroId, road);
        }
        if (Waypost == null && Escort == null) return this;
        if (Scene == SavedLocalScene.Field && road == null && world.CharacterById(Hero) is { } hero)
        {
            if (Waypost != null && Waypost.Fits(world, hero))
                return Escort == null ? this : this with { Escort = null };
            if (Waypost == null && Escort != null && Escort.Fits(world, hero, this)) return this;
        }
        // A stale atlas pin should not pull the player into the field.
        if (Waypost?.Guide is { OnAtlas: true }) return null;
        return this with { Waypost = null, Escort = null };
    }

    private const byte HasWaypost = 8;
    private const byte Returning = 16;
    private const byte HasEscort = 32;
    private const byte EscortReady = 64;
    private const byte EscortOnAtlas = 128;

    internal void Write(SimWriter writer, bool includeGuide = false)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Region);
        writer.WriteInt32(Tick);
        writer.WriteByte((byte)Scene);
        writer.WriteUInt64(Layout);
        writer.WriteInt32(X16);
        writer.WriteInt32(Y16);
        writer.WriteInt32(Door);
        // A straight-ahead visit needs no extra view data.
        byte flags = (byte)((FromField ? 1 : 0) | (OutdoorTurn != 0 ? 2 : 0) | (RoomTurn != 0 ? 4 : 0));
        if (Waypost != null) flags |= HasWaypost;
        if (Waypost is { Returning: true }) flags |= Returning;
        if (Escort != null) flags |= HasEscort;
        if (Escort is { Ready: true }) flags |= EscortReady;
        if (Escort is { OnAtlas: true }) flags |= EscortOnAtlas;
        writer.WriteByte(flags);
        if (OutdoorTurn != 0) writer.WriteInt32(OutdoorTurn);
        if (RoomTurn != 0) writer.WriteInt32(RoomTurn);
        if (Waypost is { } post)
        {
            writer.WriteInt32(post.Region);
            writer.WriteInt32(post.Beyond);
            if (post.Guide is { } guide) guide.Write(writer);
            else if (includeGuide) writer.WriteByte(0);
        }
        Escort?.Write(writer);
        Square?.Write(writer);
    }

    internal static SavedLocalStep Read(SimReader reader, bool allowWaypost, bool allowEscort = false,
        bool withSquare = false, bool allowGuide = false)
    {
        var step = new SavedLocalStep(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            (SavedLocalScene)reader.ReadByte(), reader.ReadUInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
        byte flags = reader.ReadByte();
        if (!allowEscort && flags > (allowWaypost ? 31 : 7)
            || (flags & (HasWaypost | Returning)) == Returning
            || (flags & (HasEscort | EscortReady)) == EscortReady
            || (flags & (HasEscort | EscortOnAtlas)) == EscortOnAtlas)
            throw new InvalidDataException("Unknown local view flags.");
        return step with
        {
            FromField = (flags & 1) != 0,
            OutdoorTurn = (flags & 2) != 0 ? reader.ReadInt32() : 0,
            RoomTurn = (flags & 4) != 0 ? reader.ReadInt32() : 0,
            Waypost = (flags & HasWaypost) != 0
                ? new SavedWaypost(reader.ReadInt32(), reader.ReadInt32(), (flags & Returning) != 0)
                {
                    Guide = allowGuide ? SavedSignGuide.Read(reader) : null,
                } : null,
            Escort = (flags & HasEscort) != 0 ? SavedEscortPost.Read(reader, (flags & EscortReady) != 0)
                with { OnAtlas = (flags & EscortOnAtlas) != 0 } : null,
            Square = withSquare ? SavedSquareWalk.Read(reader) : null,
        };
    }
}
