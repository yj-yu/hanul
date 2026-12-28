using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

internal static class OfflineCheonchuFixture
{
    private static readonly Lazy<ContentDatabase> Catalog = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    internal static ContentDatabase Content => Catalog.Value;

    internal static byte[] Original(string name)
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", name + ".hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return bytes.ToArray();
    }

    internal static byte[] Import(string name) => Import(Original(name));
    internal static byte[] Import(byte[] data) => CampaignSaveFile.ConvertOfflineCheonchu(Content, data);
}

public sealed class OfflineCheonchuSaveTests
{
    [Theory]
    [InlineData("Maenaru-60900", 1, 10)]
    [InlineData("Maenaru-514160", 12, 3)]
    [InlineData("Baeksu-565200", 37, 4)]
    [InlineData("Taegyeong-573334", 37, 4)]
    [InlineData("Taegyeong-583201", 37, 4)]
    [InlineData("Taegyeong-583203-filed", 37, 4)]
    [InlineData("Taegyeong-584210-home", 37, 4)]
    public void OfflinePledgesAndWitnessesSurviveStandardReload(string name, int version, int changed)
    {
        byte[] original = OfflineCheonchuFixture.Original(name);
        byte[] source = original.ToArray();
        byte[] converted = OfflineCheonchuFixture.Import(source);
        Assert.Equal(original, source);
        Assert.Equal(original.Length, converted.Length);
        Assert.Equal(changed, original.Zip(converted).Count(pair => pair.First != pair.Second));

        var (header, extras, world, _) = CampaignSaveFile.Restore(OfflineCheonchuFixture.Content, converted);
        Assert.Equal(version, header.Version);
        Assert.Equal(CampaignSaveFile.ReadHeader(original), header);
        Assert.Contains(new Memory(0, MemoryKind.WitnessedBattlePledgeKept, 2, 1, (int)BattlePledge.Homecoming),
            world.SoulOf(0)!.Memories);
        var hero = world.SoulOf(2)!.Memories;
        if (name == "Maenaru-60900")
        {
            Assert.Contains(new Memory(0, MemoryKind.BattlePledgeKept, 0, 1, (int)BattlePledge.Homecoming), hero);
            Assert.Contains(new Memory(0, MemoryKind.BattlePledgeBroken, 5, 6, (int)BattlePledge.Victory), hero);
            Assert.Contains(new Memory(0, MemoryKind.KitchenWatchReceived, 5, 6, 6), hero);
        }
        else if (name == "Maenaru-514160")
        {
            Assert.Contains(new Memory(0, MemoryKind.WitnessedKitchenVillage, 2, 1, 33), world.SoulOf(0)!.Memories);
            Assert.Contains(new Memory(0, MemoryKind.KitchenWatchReceived, 5, 6, 6), hero);
        }
        else
        {
            Assert.Contains(new Memory(142, MemoryKind.BattlePledgeBroken, 4, 1, (int)BattlePledge.Homecoming), hero);
            Assert.Contains(new Memory(142, MemoryKind.WitnessedBattlePledgeBroken, 2, 1, (int)BattlePledge.Homecoming),
                world.SoulOf(4)!.Memories);
        }
        Assert.Equal(converted, CampaignSaveFile.Write(header, extras, world));
    }

    private static CampaignSaveHeader Header() => new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, 0, -1, OfflineCheonchuFixture.Content.Version, "", "", "", 0);

    [Fact]
    public void OnlyMemoryKindsChangeIncludingTheLastOfflineTravelRecord()
    {
        var content = OfflineCheonchuFixture.Content;
        var header = Header();
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(content, header));
        var memories = world.SoulOf(2)!.Memories;
        memories.Clear();
        // The unrelated numeric fields overlap the old kind ids on purpose.
        for (int id = 110; id <= 124; id++)
        {
            memories.Add(new Memory(0, (MemoryKind)id, 0, 1, id));
        }
        byte[] offline = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world);
        var restored = CampaignSaveFile.Restore(content, OfflineCheonchuFixture.Import(offline));
        var actual = restored.World.SoulOf(2)!.Memories;
        Assert.Equal(MemoryKind.AcceptedAfterHouseLesson, actual[0].Kind);
        Assert.Equal(MemoryKind.SetOutTogether, actual[^1].Kind);
        Assert.Equal(memories.Select(m => m.Value), actual.Select(m => m.Value));
        Assert.Equal(Enumerable.Range(112, 14), actual.Skip(1).Select(m => (int)m.Kind));
        Assert.Throws<InvalidDataException>(() => OfflineCheonchuFixture.Import(
            CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World)));
    }

    [Fact]
    public void StandardSavesKeepTheInheritedAccordAndCurrentPledges()
    {
        var content = OfflineCheonchuFixture.Content;
        var header = Header();
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(content, header));
        var accord = new Memory(0, MemoryKind.FaithKeptByInheritedAccord, 0, 1, 1);
        var kept = new Memory(0, MemoryKind.BattlePledgeKept, 0, 1, 1);
        Assert.Equal(111, (int)accord.Kind);
        Assert.Equal(112, (int)kept.Kind);
        world.SoulOf(2)!.Remember(accord);
        world.SoulOf(2)!.Remember(kept);
        byte[] bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world);
        var restored = CampaignSaveFile.Restore(content, bytes);
        Assert.Contains(accord, restored.World.SoulOf(2)!.Memories);
        Assert.Contains(kept, restored.World.SoulOf(2)!.Memories);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
    }
}
