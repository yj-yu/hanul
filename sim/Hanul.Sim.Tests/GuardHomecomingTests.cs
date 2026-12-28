using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class GuardHomecomingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly SavedGuardReturn Guard = new(ContentId.Parse("core:unit/hanmoe_infantry"), 30, 2, true, false);

    [Fact]
    public void OnlyAnExplicitEscortChangesTheSaveFormatAndItLeavesTheWorldUntouched()
    {
        var (world, header, report) = Fixture();
        var extras = new CampaignSaveExtras(["흰뫼 물가로 돌아왔다."], [], BattleReviews: [report]);
        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var prior = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(7, prior.Header.Version);
        Assert.Null(Assert.Single(prior.Extras.BattleReviews!).GuardReturn);
        Assert.Equal(legacy, CampaignSaveFile.Write(prior.Header, prior.Extras, prior.World));

        var escorted = report with { BattleId = 2, GuardReturn = Guard with { LedHome = true } };
        byte[] file = CampaignSaveFile.Write(header, extras with { BattleReviews = [report, escorted] }, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(37, loaded.Header.Version);
        Assert.Equal(new[] { report, escorted }, loaded.Extras.BattleReviews);
        Assert.Equal(Hash(prior.World), Hash(loaded.World));
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
    }

    [Fact]
    public void TheGuardCanReturnAfterOrdersExpireAndIsForgottenAfterTwoWeeks()
    {
        var (world, header, report) = Fixture();
        var escorted = report with { BattleId = 2, GuardReturn = Guard };
        var extras = new CampaignSaveExtras([], [], BattleReviews: [report, escorted]);
        Assert.False(escorted.HasRecentGuardReturn(-1));
        Assert.Equal(escorted, Assert.Single(At(14 * CampaignWorld.TicksPerDay)));
        Assert.Empty(At(14 * CampaignWorld.TicksPerDay + 1));

        IReadOnlyList<SavedBattleReview> At(int tick)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);
            byte[] bytes = CampaignSaveFile.Write(header, extras, world);
            return CampaignSaveFile.Restore(Content.Value, bytes).Extras.BattleReviews!;
        }
    }

    [Fact]
    public void ImpossibleGuardReportsAreRejectedOnWriteAndRead()
    {
        var (world, header, report) = Fixture();
        foreach (var invalid in new[] { Guard with { Unit = default }, Guard with { Survivors = report.Remaining + 1 },
            Guard with { Wounded = -1 }, Guard with { Wounded = Guard.Survivors + 1 } })
            Assert.Throws<InvalidDataException>(() => Write(invalid));

        byte[] bytes = Write(Guard);
        ReadOnlySpan<byte> unit = "core:unit/hanmoe_infantry"u8;
        int offset = bytes.AsSpan().IndexOf(unit);
        Assert.True(offset >= 0);
        bytes[offset + unit.Length] = 0;
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, bytes));

        byte[] Write(SavedGuardReturn guard) => CampaignSaveFile.Write(header,
            new CampaignSaveExtras([], [], BattleReviews: [report with { GuardReturn = guard }]), world);
    }

    [Fact]
    public void CompanyReviewWithNoPayRecordRoundTripsAndRejectsDuplicateOrImpossibleLosses()
    {
        var (world, header, report) = Fixture();
        var ally = world.People.First(p => p.IsAlive && p.Id != report.Commander);
        ally.Battles++;
        var survivor = new SavedComrade(ally.Id, CompanionFate.Survived);
        var captive = survivor with { Fate = CompanionFate.Captured };
        var lost = report with { WinningArmy = world.Armies.First(a => a.Id != report.Army).Id, Company = [captive] };
        var bytes = Write(lost);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(41, restored.Header.Version);
        Assert.Equal(captive, Assert.Single(Assert.Single(restored.Extras.BattleReviews!).Company));
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Throws<InvalidDataException>(() => Write(report with { Company = [captive] }));
        Assert.Throws<InvalidDataException>(() => Write(lost with { Company = [survivor, captive] }));
        Assert.Throws<InvalidDataException>(() => Write(lost with { Company = [survivor with { Person = report.Commander }] }));

        byte[] Write(SavedBattleReview review) => CampaignSaveFile.Write(header,
            new CampaignSaveExtras([], [], BattleReviews: [review]), world);
    }

    private static (CampaignWorld, CampaignSaveHeader, SavedBattleReview) Fixture()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 19, 0, -1, Content.Value.Version, "Test", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army mine = world.Armies.First(army => army.Faction == 0 && army.General >= 0 && !army.Militia);
        var report = new SavedBattleReview(1, world.Tick, mine.Node, mine.Id, mine.General, 64, 61, mine.Id,
            -1, BattleReviewCommanderStatus.None, -1);
        return (world, header, report);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
