using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum SavedLocalScene : byte
{
    Field = 1,
    Street = 2,
    Room = 3,
}

/// <summary>A stationary hero's feet in sixteenths of a local pixel. Turns are tenths of a degree
/// relative to the local scene. Never a screen position, a destination or a move.</summary>
public sealed record SavedLocalStep(int Hero, int Region, int Tick, SavedLocalScene Scene, ulong Layout,
    int X16, int Y16, int Door = -1, bool FromField = false, int OutdoorTurn = 0, int RoomTurn = 0)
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
        writer.WriteByte(flags);
        if (OutdoorTurn != 0) writer.WriteInt32(OutdoorTurn);
        if (RoomTurn != 0) writer.WriteInt32(RoomTurn);
    }

    internal static SavedLocalStep Read(SimReader reader)
    {
        var step = new SavedLocalStep(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            (SavedLocalScene)reader.ReadByte(), reader.ReadUInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
        byte flags = reader.ReadByte();
        if (flags > 7) throw new InvalidDataException("Unknown local view flags.");
        return step with
        {
            FromField = (flags & 1) != 0,
            OutdoorTurn = (flags & 2) != 0 ? reader.ReadInt32() : 0,
            RoomTurn = (flags & 4) != 0 ? reader.ReadInt32() : 0,
        };
    }
}
