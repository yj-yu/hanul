using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WorldLegacyFileTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hanul-annals-");

    [Fact]
    public void RecordingAfterRecoveryPreservesTheLastGoodBackup()
    {
        string path = Path.Combine(_directory.FullName, "annals.hleg");
        WorldLegacyFile.Record(path, _ => Age("first"));
        WorldLegacyFile.Record(path, _ => Age("middle"));
        byte[] lastGoodBackup = File.ReadAllBytes(path + ".bak");
        File.WriteAllBytes(path, new byte[] { 3, 2, 1 });

        WorldLegacy recovered = WorldLegacyFile.Read(path, out bool usedBackup);
        Assert.True(usedBackup);
        Assert.Equal("first", Assert.Single(recovered.Ages).Key);
        WorldLegacyFile.Record(path, _ => Age("recovered"));
        Assert.Equal(lastGoodBackup, File.ReadAllBytes(path + ".bak"));
        Assert.Equal(new[] { "first", "recovered" }, WorldLegacyFile.Read(path, out usedBackup).Ages.Select(age => age.Key));
        Assert.False(usedBackup);
    }

    [Fact]
    public void BothUnreadableCopiesAreRetained()
    {
        string path = Path.Combine(_directory.FullName, "annals.hleg");
        byte[] damaged = { 1 };
        byte[] damagedBackup = { 2 };
        File.WriteAllBytes(path, damaged);
        File.WriteAllBytes(path + ".bak", damagedBackup);

        Assert.Throws<InvalidDataException>(() => WorldLegacyFile.Read(path, out _));
        Assert.Throws<InvalidDataException>(() => WorldLegacyFile.Record(path, _ => Age("new")));
        Assert.Equal(damaged, File.ReadAllBytes(path));
        Assert.Equal(damagedBackup, File.ReadAllBytes(path + ".bak"));
    }

    [Fact]
    public void ANewArchiveCopiesItsSourceAndUsesAnExclusiveWriter()
    {
        string path = Path.Combine(_directory.FullName, "annals.hleg");
        var inherited = new WorldLegacy(new[] { Age("first") });
        WorldLegacy result = WorldLegacyFile.Record(path, _ => Age("second"), inherited);
        Assert.Equal(new[] { "first", "second" }, result.Ages.Select(age => age.Key));
        Assert.Single(inherited.Ages);

        using var activeWriter = new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<IOException>(() => WorldLegacyFile.Record(path, _ => Age("third")));
        Assert.Equal(result.ToBytes(), File.ReadAllBytes(path));
    }

    [Fact]
    public void AnAgeCanKeepItsOriginalEightDecisionsAndLaterTestimony()
    {
        var names = new LocalizedText { Ko = "Witness", En = "Witness" };
        AgeDecision[] decisions = Enumerable.Range(0, 9).Select(index => new AgeDecision(
            ContentId.Parse($"core:saga/witness_{index}"), ContentId.Parse("core:region/baramjae"), names, names, names,
            ContentId.Parse($"core:saga/outcome_{index}"))).ToArray();

        byte[] old = new WorldLegacy(new[] { Age("eight") with { Decisions = decisions[..8] } }).ToBytes();
        Assert.Equal(5, BinaryPrimitives.ReadInt32LittleEndian(old.AsSpan(sizeof(uint))));
        Assert.Equal(old, WorldLegacy.FromBytes(old).ToBytes());

        byte[] expanded = new WorldLegacy(new[] { Age("nine") with { Decisions = decisions } }).ToBytes();
        Assert.Equal(6, BinaryPrimitives.ReadInt32LittleEndian(expanded.AsSpan(sizeof(uint))));
        Assert.Equal(decisions, Assert.Single(WorldLegacy.FromBytes(expanded).Ages).Decisions);
        Assert.Equal(expanded, WorldLegacy.FromBytes(expanded).ToBytes());

        BinaryPrimitives.WriteInt32LittleEndian(expanded.AsSpan(sizeof(uint)), 5);
        Assert.Throws<InvalidDataException>(() => WorldLegacy.FromBytes(expanded));
    }

    private static AgeRecord Age(string key) =>
        new(0, key, "core:scenario/border_war", 4, AgeEnding.LaidDown,
            new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
            Array.Empty<AgeRelic>(), Array.Empty<AgeField>());

    public void Dispose()
    {
        foreach (FileInfo path in _directory.GetFiles())
        {
            path.Delete();
        }

        _directory.Delete();
    }
}
