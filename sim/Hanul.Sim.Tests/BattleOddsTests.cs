using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The attack estimate shown before an order: it leans the way the battle rules lean.</summary>
public class BattleOddsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void TwinSquadsAreAnEvenFight()
    {
        UnitType foot = Unit("core:unit/hanmoe_infantry");

        BattleOdds odds = BattleOddsEstimator.Estimate(new[] { new OddsSide(foot, 100, 100) }, new OddsSide(foot, 100, 100));

        Assert.Equal(50, odds.Percent);
        Assert.Equal(OddsVerdict.Even, odds.Verdict);
    }

    [Fact]
    public void DoubleTheMenWinsAndSaysWhy()
    {
        UnitType foot = Unit("core:unit/hanmoe_infantry");

        BattleOdds odds = BattleOddsEstimator.Estimate(new[] { new OddsSide(foot, 200, 100) }, new OddsSide(foot, 100, 100));

        Assert.Equal(OddsVerdict.Favourable, odds.Verdict);
        Assert.True(odds.Percent >= 75, $"two to one should be a clear edge, got {odds.Percent}%");
        Assert.True((odds.Reasons & OddsReason.Numbers) != 0);
    }

    [Fact]
    public void HorseRunningOntoPikesIsWorseThanHorseOnFootmen()
    {
        UnitType horse = Unit("core:unit/cheonwon_cavalry");
        UnitType pike = Unit("core:unit/hanmoe_spear");
        UnitType foot = Unit("core:unit/hanmoe_infantry");

        BattleOdds intoPikes = BattleOddsEstimator.Estimate(new[] { new OddsSide(horse, 100, 100) }, new OddsSide(pike, 100, 100));
        BattleOdds intoFoot = BattleOddsEstimator.Estimate(new[] { new OddsSide(horse, 100, 100) }, new OddsSide(foot, 100, 100));
        BattleOdds pikesOnHorse = BattleOddsEstimator.Estimate(new[] { new OddsSide(pike, 100, 100) }, new OddsSide(horse, 100, 100));

        Assert.True((intoPikes.Reasons & OddsReason.HorseOnPikes) != 0);
        Assert.True((intoFoot.Reasons & OddsReason.Charge) != 0);
        Assert.True((pikesOnHorse.Reasons & OddsReason.PikesOnHorse) != 0);
        Assert.True(intoFoot.Percent > intoPikes.Percent, $"horse into footmen {intoFoot.Percent}% vs into pikes {intoPikes.Percent}%");
    }

    [Fact]
    public void ShakenFoesAreEasierAndFlagged()
    {
        UnitType foot = Unit("core:unit/hanmoe_infantry");

        BattleOdds steady = BattleOddsEstimator.Estimate(new[] { new OddsSide(foot, 100, 100) }, new OddsSide(foot, 100, 100));
        BattleOdds shaken = BattleOddsEstimator.Estimate(new[] { new OddsSide(foot, 100, 100) }, new OddsSide(foot, 100, 30));

        Assert.True(shaken.Percent > steady.Percent);
        Assert.True((shaken.Reasons & OddsReason.TheyWaver) != 0);
    }

    [Fact]
    public void NoAttackersMeansNoChance()
    {
        UnitType foot = Unit("core:unit/hanmoe_infantry");

        BattleOdds odds = BattleOddsEstimator.Estimate(Array.Empty<OddsSide>(), new OddsSide(foot, 50, 100));

        Assert.Equal(0, odds.Percent);
        Assert.Equal(OddsVerdict.Unfavourable, odds.Verdict);
    }

    private static UnitType Unit(string id) => Content.Value.GetUnit(ContentId.Parse(id));
}
