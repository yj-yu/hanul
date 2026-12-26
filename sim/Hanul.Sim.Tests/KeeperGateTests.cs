using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class KeeperGateTests
{
    // The player just asked Dayul for the gatekeeper's address in the actual campaign.
    private static Session AtGate()
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Taegyeong-583201.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return PassCommandTests.Load(bytes.ToArray());
    }

    private static OpenKeeperGateCommand Knock(Session run, KeeperGateOffer offer) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 1,
        Offer = offer, Reply = offer.Kitchen ? offer.Pattern : offer.Pattern ^ 15,
    };

    [Fact]
    public void TheActualAddressOpensOneHearingEvenAcrossAReload()
    {
        var run = AtGate();
        var w = run.World;
        var offer = Assert.IsType<KeeperGateOffer>(w.KeeperGateFor(run.Hero));
        Assert.Equal((run.Hero, 1, 9, 44, 21, 14, false),
            (offer.Hero, offer.Army, offer.Region, offer.Entry, offer.Host, offer.House, offer.Kitchen));
        Assert.Equal(1, w.SagaChosen(offer.Entry));
        Assert.InRange(offer.Pattern, 0, 15);
        var visit = Assert.Single(w.PromisedSagaVisits(run.Hero), v => v.SourceEntry == offer.Entry);
        Assert.True(w.Day < visit.EarliestDay);
        var replay = run.Reload();
        Assert.Equal(offer, replay.World.KeeperGateFor(run.Hero));
        var knock = Knock(run, offer);
        var second = knock with { Sequence = 2 };
        int index = w.SagaLog.Count;
        w.Advance([knock, second]);
        Assert.True(w.CityOrderApplied(knock));
        Assert.False(w.CityOrderApplied(second));
        replay.World.Advance([knock]);
        Assert.Equal(replay.Hash(), run.Hash());
        Assert.Equal(index + 1, w.SagaLog.Count);
        var entry = w.SagaLog[index];
        Assert.Equal(ContentId.Parse("core:saga/lh3_adoption"), w.SagaBeats[entry.Beat].Id);
        Assert.Equal((run.Hero, offer.Host, offer.Region), (entry.Hero, entry.Subject, entry.Region));
        Assert.DoesNotContain(w.PromisedSagaVisits(run.Hero), v => v.SourceEntry == offer.Entry);

        var restored = run.Reload().World;
        Assert.Null(restored.KeeperGateFor(run.Hero));
        restored.Advance([knock with { Tick = restored.Tick }]);
        Assert.Equal(index + 1, restored.SagaLog.Count);
        Assert.True(restored.SagaWaits(index));
    }

    [Fact]
    public void AWrongReplyOrSwappedInvitationLeavesTheDoorClosed()
    {
        var run = AtGate();
        var control = run.Reload();
        var w = run.World;
        var offer = Assert.IsType<KeeperGateOffer>(w.KeeperGateFor(run.Hero));
        var knock = Knock(run, offer);
        OpenKeeperGateCommand[] invalid =
        [
            knock with { PlayerId = CampaignWorld.HeroPlayerId(offer.Host) },
            knock with { Sequence = 2, Reply = offer.Pattern },
            knock with { Sequence = 3, Reply = knock.Reply | 16 },
            knock with { Sequence = 4, Offer = offer with { Host = 82 } },
            knock with { Sequence = 5, Offer = offer with { Kitchen = true }, Reply = offer.Pattern },
            knock with { Sequence = 6, Offer = offer with { Pattern = offer.Pattern ^ 1 }, Reply = knock.Reply ^ 1 },
        ];
        w.Advance(invalid);
        control.World.Advance([]);
        Assert.All(invalid, command => Assert.False(w.CityOrderApplied(command)));
        Assert.Equal(control.Hash(), run.Hash());
        Assert.Equal(offer, w.KeeperGateFor(run.Hero));
    }

    [Fact]
    public void TheKitchenEchoesEachKnockWhileTheWatchChangesSides()
    {
        var run = AtGate();
        var watch = Assert.IsType<KeeperGateOffer>(run.World.KeeperGateFor(run.Hero));
        Assert.False(watch.Kitchen);
        var kitchen = watch with { Kitchen = true };
        Assert.Equal(0b1001, kitchen.Pattern);
        Assert.Equal(kitchen.Pattern, kitchen.Answer);
        Assert.Equal(0b0110, watch.Answer);
    }

    [Fact]
    public void PublishingDoesNotCompelAHostilePatronToVisit()
    {
        var run = AtGate();
        var w = run.World;
        var offer = Assert.IsType<KeeperGateOffer>(w.KeeperGateFor(run.Hero));
        int index = w.SagaLog.Count;
        w.Advance([Knock(run, offer)]);
        int patronId = Assert.IsType<ArchiveReceipt>(w.ArchiveReceiptFor(run.Hero)).Patron;
        var patron = w.CharacterById(patronId)!;
        var host = w.CharacterById(offer.Host)!;
        patron.ChangeRelation(host.Id, -200);
        Assert.True(w.OpinionOf(patron, host) < 0);
        var before = (patron.RelationWith(host.Id), host.RelationWith(patron.Id));
        w.Advance([new ChooseSagaCommand
        {
            Tick = w.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 2, Entry = index, Option = 0,
        }]);
        Assert.Equal(0, w.SagaChosen(index));
        Assert.Equal(before, (patron.RelationWith(host.Id), host.RelationWith(patron.Id)));
        Assert.Null(run.Reload().World.KeeperConversation(index));
    }

    [Fact]
    public void AHostWhoNamedAnHeirCanNoLongerReceiveThatKnock()
    {
        var run = AtGate();
        var w = run.World;
        var offer = Assert.IsType<KeeperGateOffer>(w.KeeperGateFor(run.Hero));
        int before = w.SagaLog.Count;
        var house = w.HouseById(offer.House)!;
        house.Heir = run.Hero;
        Assert.NotEqual(offer, w.KeeperGateFor(run.Hero));
        w.Advance([Knock(run, offer)]);
        Assert.Equal(before, w.SagaLog.Count);
        Assert.Equal(run.Hero, house.Heir);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void TheForeignWitnessMayPublishOrFileButCannotTakeTheHouse(int answer)
    {
        var run = AtGate();
        var w = run.World;
        var offer = Assert.IsType<KeeperGateOffer>(w.KeeperGateFor(run.Hero));
        var hero = w.CharacterById(run.Hero)!;
        var host = w.HouseById(offer.House)!;
        Assert.NotEqual(host.Culture, hero.Culture);
        var family = (hero.House, hero.FamilyName, w.HouseOf(hero)!.Head, host.Head, host.Heir);
        int index = w.SagaLog.Count;
        w.Advance([Knock(run, offer)]);
        var entry = w.SagaLog[index];
        var options = w.SagaBeats[entry.Beat].Options;
        Assert.False(w.SagaChoiceKnown(entry, options[1]));
        var adoption = new ChooseSagaCommand
        {
            Tick = w.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 2, Entry = index, Option = 1,
        };
        w.Advance([adoption]);
        Assert.True(w.SagaWaits(index));
        Assert.True(w.SagaChoiceKnown(entry, options[answer]));
        w.Advance([adoption with { Tick = w.Tick, Sequence = 3, Option = answer }]);
        Assert.Equal(family, (hero.House, hero.FamilyName, w.HouseOf(hero)!.Head, host.Head, host.Heir));

        var restored = run.Reload().World;
        Assert.Equal(answer, restored.SagaChosen(index));
        if (answer == 0)
        {
            var talk = restored.KeeperConversation(index);
            Assert.True(talk.HasValue);
            Assert.Equal(new[] { 21, 82 }, new[] { talk.Value.A, talk.Value.B }.Order().ToArray());
            Assert.Equal(restored.Day, talk.Value.Day);
            Assert.Equal(w.KeeperConversation(index), talk);
        }
        else Assert.Null(restored.KeeperConversation(index));
        Assert.False(restored.SagaWaits(index));
        Assert.Null(restored.KeeperGateFor(run.Hero));
        Assert.Contains(restored.PromisedSagaVisits(run.Hero), v => v.SourceEntry == index && v.Region == offer.Region);
    }
}
