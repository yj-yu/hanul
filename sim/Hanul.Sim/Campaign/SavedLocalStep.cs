using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum SavedLocalScene : byte
{
    Field = 1,
    Street = 2,
    Room = 3,
}

/// <summary>A field guide facing a neighbouring sign. Beyond is the barred crossing
/// shown on a detour. Neither leg is a travel order.</summary>
public sealed record SavedWaypost(int Region, int Beyond = -1, bool Returning = false)
{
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
        return Beyond == -1 || !Returning && world.HasTown(Beyond) && world.CanMarkCrossingBypass(hero, Region, Beyond);
    }
}

/// <summary>A stationary hero's feet in sixteenths of a local pixel. Turns are tenths of a degree
/// relative to the local scene. A guide can be restored without starting a walk.</summary>
public sealed record SavedLocalStep(int Hero, int Region, int Tick, SavedLocalScene Scene, ulong Layout,
    int X16, int Y16, int Door = -1, bool FromField = false, int OutdoorTurn = 0, int RoomTurn = 0,
    SavedWaypost? Waypost = null)
{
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
            SavedLocalScene.Field => !FromField && Layout == 0 && Door == -1 && X16 < 960 * 16 && Y16 < 600 * 16,
            SavedLocalScene.Street => Door == -1 && world.TownPlanOf(Region).InBounds(X16 / 256, Y16 / 256),
            SavedLocalScene.Room => Door >= 0,
            _ => false,
        };
    }

    /// <summary>Keep valid feet when a guide has gone stale. An existing road plan supplies its own guide.</summary>
    public SavedLocalStep? Resolve(CampaignWorld world, int heroId, CampaignRoadPlan? road = null)
    {
        if (!Fits(world, heroId)) return null;
        if (Waypost == null) return this;
        return Scene == SavedLocalScene.Field && road == null && world.CharacterById(Hero) is { } hero
            && Waypost.Fits(world, hero) ? this : this with { Waypost = null };
    }

    private const byte HasWaypost = 8;
    private const byte Returning = 16;

    internal void Write(SimWriter writer)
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
        writer.WriteByte(flags);
        if (OutdoorTurn != 0) writer.WriteInt32(OutdoorTurn);
        if (RoomTurn != 0) writer.WriteInt32(RoomTurn);
        if (Waypost is { } post)
        {
            writer.WriteInt32(post.Region);
            writer.WriteInt32(post.Beyond);
        }
    }

    internal static SavedLocalStep Read(SimReader reader, bool allowWaypost)
    {
        var step = new SavedLocalStep(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            (SavedLocalScene)reader.ReadByte(), reader.ReadUInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
        byte flags = reader.ReadByte();
        if (flags > (allowWaypost ? 31 : 7) || (flags & (HasWaypost | Returning)) == Returning)
            throw new InvalidDataException("Unknown local view flags.");
        return step with
        {
            FromField = (flags & 1) != 0,
            OutdoorTurn = (flags & 2) != 0 ? reader.ReadInt32() : 0,
            RoomTurn = (flags & 4) != 0 ? reader.ReadInt32() : 0,
            Waypost = (flags & HasWaypost) != 0
                ? new SavedWaypost(reader.ReadInt32(), reader.ReadInt32(), (flags & Returning) != 0) : null,
        };
    }
}
