using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Shared.Protocol;

/// <summary>
/// Everything a client needs to build the same <see cref="BattleWorld"/> the server runs, before it loads
/// the server's snapshot into it. For now battles are standard skirmishes; the descriptor grows when the
/// world server starts handing over real armies.
/// </summary>
public sealed record BattleDescriptor(ulong Seed, ContentId LeftCulture, ContentId RightCulture, int Scale, Terrain? Terrain = null, BattleWeather Weather = BattleWeather.Clear, bool Siege = false, int SiegeDays = 0)
{
    private const byte NoTerrain = 255;

    public BattleSetup ToSetup(ContentDatabase content) => Siege
        ? BattleSetup.Siege(content, Seed, LeftCulture, RightCulture, Scale, Terrain, Weather, SiegeKit.ForDays(SiegeDays))
        : BattleSetup.Skirmish(content, Seed, LeftCulture, RightCulture, Scale, Terrain, Weather);

    public void Write(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(Seed);
        writer.WriteString(LeftCulture.Value);
        writer.WriteString(RightCulture.Value);
        writer.WriteInt32(Scale);
        writer.WriteByte(Terrain is null ? NoTerrain : (byte)Terrain.Value);
        writer.WriteByte((byte)Weather);
        writer.WriteBool(Siege);
        writer.WriteInt32(SiegeDays);
    }

    public static BattleDescriptor Read(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ulong seed = reader.ReadUInt64();
        var left = ContentId.Parse(reader.ReadString());
        var right = ContentId.Parse(reader.ReadString());
        int scale = reader.ReadInt32();
        byte terrain = reader.ReadByte();
        var weather = (BattleWeather)reader.ReadByte();
        bool siege = reader.ReadBool();
        int siegeDays = reader.ReadInt32();
        return new BattleDescriptor(seed, left, right, scale, terrain == NoTerrain ? null : (Terrain)terrain, weather, siege, siegeDays);
    }
}
