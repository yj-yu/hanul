using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignPledgeSaveTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(false, BattlePledge.Homecoming)]
    [InlineData(true, BattlePledge.Victory)]
    public void PendingAndPlayedPledgesSurviveOnlyAtTheirOwnStage(bool heroMode, BattlePledge kind)
    {
        var (world, header, battle, result) = Fixture(heroMode);
        var choice = new PledgeChoice(battle.ArmyB, kind);
        var waiting = new CampaignSaveExtras([], []) { BattlePledge = new SavedBattlePledge(battle.Id, choice) };
        var before = RoundTrip(waiting, 36);
        Assert.Equal(waiting.BattlePledge, before.BattlePledge);
        Assert.Empty(before.BattleResults!);

        var played = waiting with { AnsweredBattles = [battle.Id], BattleResults = [result with { Pledge = choice }] };
        var after = RoundTrip(played, 36);
        Assert.Null(after.BattlePledge);
        var queued = Assert.Single(after.BattleResults!);
        Assert.Equal(choice, queued.Pledge);
        Assert.Equal(choice, queued.Command(world.Tick, -1, 0).Pledge);
        var plain = RoundTrip(played with { BattleResults = [result] }, 6);
        Assert.Null(plain.BattlePledge);
        Assert.Null(Assert.Single(plain.BattleResults!).Pledge);

        CampaignSaveExtras RoundTrip(CampaignSaveExtras extras, int version)
        {
            byte[] bytes = CampaignSaveFile.Write(header, extras, world);
            var restored = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(version, restored.Header.Version);
            Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
            return restored.Extras;
        }
    }

    [Fact]
    public void MaenaruEncounterResumesAsTheSameHeroAndCanContinueInTheRegularBorderWar()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Maenaru", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).AtMaenaru());
        int ferry = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        Army mine = world.Armies.Single(a => a.Faction == 0 && a.Node == ferry);
        int commander = mine.General;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(commander), Sequence = 0, CharacterId = commander, Needs = true,
        }]);
        header = header with { HeroId = commander, Tick = world.Tick };
        PendingBattle battle = Assert.Single(world.PendingBattles);
        Assert.Equal(ferry, battle.Region);
        var pledge = new PledgeChoice(mine.Id, BattlePledge.Homecoming);
        PledgeOffer offer = world.PledgeFor(battle, pledge)!.Value;
        Assert.Equal((95, 72), (offer.Deployed, offer.Required));
        Assert.True(offer.Witness >= 0);
        var extras = new CampaignSaveExtras([], []) { BattlePledge = new SavedBattlePledge(battle.Id, pledge) };
        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(offer, restored.World.PledgeFor(Assert.Single(restored.World.PendingBattles), pledge));
        var command = CampaignBattles.FightHeadless(restored.World, battle, 12000, -1, 0, pledge: pledge);
        restored.World.Advance([command]);
        Assert.True(restored.World.IsHero(commander));
        Assert.Empty(restored.World.PendingBattles);
        Assert.NotNull(restored.World.RememberedPledge(offer.Witness, commander));
        byte[] played = CampaignSaveFile.Write(header with { Tick = restored.World.Tick }, new CampaignSaveExtras([], []), restored.World);
        var after = CampaignSaveFile.Restore(Content.Value, played);
        Assert.Null(after.Extras.BattlePledge);
        Assert.Equal(restored.World.RememberedPledge(offer.Witness, commander), after.World.RememberedPledge(offer.Witness, commander));
    }

    [Fact]
    public void ForeignOrInvalidPledgesAreDiscardedBeforeBattleAndRejectedInResults()
    {
        var (world, header, battle, result) = Fixture(false);
        var choice = new PledgeChoice(battle.ArmyB, BattlePledge.Homecoming);
        var waiting = new CampaignSaveExtras([], []);
        byte[] plain = CampaignSaveFile.Write(header, waiting, world);
        foreach (var invalid in new[] { choice with { Army = battle.ArmyA }, choice with { Army = -1 },
            choice with { Kind = BattlePledge.None }, choice with { Kind = (BattlePledge)255 } })
        {
            var extras = waiting with { BattlePledge = new SavedBattlePledge(battle.Id, invalid) };
            Assert.Equal(plain, CampaignSaveFile.Write(header, extras, world));
            Reject(result with { Pledge = invalid });
        }
        var stale = waiting with { BattlePledge = new SavedBattlePledge(battle.Id + 1, choice) };
        Assert.Equal(plain, CampaignSaveFile.Write(header, stale, world));
        Reject(result with { Pledge = choice, PlayerReview = false });
        Reject(result with { Pledge = choice, BattleId = battle.Id + 1 });

        void Reject(SavedBattleResult played) =>
            Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Write(header,
                new CampaignSaveExtras([], [played.BattleId], BattleResults: [played]), world));
    }

    private static (CampaignWorld, CampaignSaveHeader, PendingBattle, SavedBattleResult) Fixture(bool heroMode)
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 19, 0, -1, Content.Value.Version, "Test", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army mine = world.Armies.First(a => a.Faction == 0 && a.General >= 0 && !a.Militia);
        Army enemy = world.Armies.First(a => a.Faction == 1 && a.General >= 0 && !a.Militia);
        if (heroMode)
        {
            world.Advance([new ClaimHeroCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(mine.General), Sequence = 0, CharacterId = mine.General,
            }]);
            header = header with { PlayerFaction = -1, HeroId = mine.General, Tick = world.Tick };
        }
        var battle = new PendingBattle(90, enemy.Id, mine.Id, world.LandRegions.First(), world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(battle);
        var result = new SavedBattleResult(battle.Id, BattleOutcome.Draw, enemy.Squads.Select(s => s.Count).ToArray(),
            mine.Squads.Select(s => s.Count).ToArray(), PlayerReview: true);
        return (world, header, battle, result);
    }
}
