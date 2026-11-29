using Hanul.Sim.Content;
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

/// <summary>Everything a saved campaign holds besides the world: the header, the chronicle lines and the battles already answered.</summary>
public sealed record CampaignSaveExtras(IReadOnlyList<string> Chronicle, IReadOnlyList<int> AnsweredBattles);

/// <summary>
/// The on-disk form of a campaign in progress: a magic number, the format version, the header, the client's extras and
/// the world's own snapshot. A world is restored by building it from the same setup and loading the snapshot into it,
/// so a save stays small and the world's rules for <see cref="CampaignWorld.Load"/> stay the single source of truth.
/// </summary>
public static class CampaignSaveFile
{
    /// <summary>Bump when the layout of this file changes; a world snapshot from another build is caught by its own reader.</summary>
    public const int Version = 1;

    private const uint Magic = 0x5653_4E48; // "HNSV" little-endian

    public static byte[] Write(CampaignSaveHeader header, CampaignSaveExtras extras, CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(extras);
        ArgumentNullException.ThrowIfNull(world);
        var writer = new SimWriter(64 * 1024);
        writer.WriteUInt32(Magic);
        writer.WriteInt32(Version);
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
    public static (CampaignSaveHeader Header, CampaignSaveExtras Extras, CampaignWorld World, CampaignSetup Setup) Restore(ContentDatabase content, ReadOnlyMemory<byte> data)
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
        try
        {
            world.Load(reader);
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The saved world does not fit this build of the game.", ex);
        }

        if (world.Tick != header.Tick)
        {
            throw new InvalidDataException($"The saved world stops at tick {world.Tick}, but its header says {header.Tick}.");
        }

        return (header, new CampaignSaveExtras(chronicle, battles), world, setup);
    }

    private static CampaignSaveHeader ReadHeader(SimReader reader)
    {
        try
        {
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Not a Hanul save.");
            }

            int version = reader.ReadInt32();
            if (version != Version)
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
