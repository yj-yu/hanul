using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Shared.Protocol;

/// <summary>
/// Everything a client needs to build the same <see cref="BattleWorld"/> the server runs, before it loads
/// the server's snapshot into it. For now battles are standard skirmishes; the descriptor grows when the
/// world server starts handing over real armies.
/// </summary>
public sealed record BattleDescriptor(ulong Seed, ContentId LeftCulture, ContentId RightCulture, int Scale)
{
    public BattleSetup ToSetup(ContentDatabase content) => BattleSetup.Skirmish(content, Seed, LeftCulture, RightCulture, Scale);

    public void Write(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(Seed);
        writer.WriteString(LeftCulture.Value);
        writer.WriteString(RightCulture.Value);
        writer.WriteInt32(Scale);
    }

    public static BattleDescriptor Read(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return new BattleDescriptor(
            reader.ReadUInt64(),
            ContentId.Parse(reader.ReadString()),
            ContentId.Parse(reader.ReadString()),
            reader.ReadInt32());
    }
}
