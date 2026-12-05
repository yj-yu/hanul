using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CivilianCostumePolicyTests
{
    private sealed record Sheet(string Name, int Rows = 4, int Columns = 9);

    private static (Sheet? Front, Sheet? Rear) Resolve(Dictionary<(string, string, bool), Sheet> assets,
        string role = "pilgrim", bool female = false) =>
        CivilianCostumePolicy.Resolve("moraeiri", role, female,
            (culture, costume, rear) => assets.GetValueOrDefault((culture, costume, rear)),
            (front, rear) => front.Rows == rear.Rows && front.Columns == rear.Columns,
            sheet => CivilianCostumePolicy.HasWalkingFrames(sheet.Columns * 40, sheet.Rows * 40, 40));

    private static void AddPair(Dictionary<(string, string, bool), Sheet> assets, string culture, string costume)
    {
        assets[(culture, costume, false)] = new Sheet(costume + "-front");
        assets[(culture, costume, true)] = new Sheet(costume + "-rear");
    }

    [Fact]
    public void CompleteLocalGenderedRoleWins()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>();
        AddPair(assets, "moraeiri", "pilgrim_female");
        AddPair(assets, "moraeiri", "pilgrim");
        AddPair(assets, "moraeiri", "commoner");
        var pair = Resolve(assets, female: true);
        Assert.Equal("pilgrim_female-front", pair.Front?.Name);
        Assert.Equal("pilgrim_female-rear", pair.Rear?.Name);
    }

    [Fact]
    public void OneSidedGenderedRoleDoesNotMixWithNeutral()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>();
        assets[("moraeiri", "pilgrim_male", false)] = new Sheet("unpaired");
        AddPair(assets, "moraeiri", "pilgrim");
        var pair = Resolve(assets);
        Assert.Equal("pilgrim-front", pair.Front?.Name);
        Assert.Equal("pilgrim-rear", pair.Rear?.Name);
    }

    [Fact]
    public void MissingRearKeepsLocalSpeciesBeforeSharedOutfit()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>();
        assets[("moraeiri", "pilgrim", false)] = new Sheet("unpaired");
        AddPair(assets, "moraeiri", "commoner");
        AddPair(assets, "hanmoe", "pilgrim");
        var pair = Resolve(assets);
        Assert.Equal("commoner-front", pair.Front?.Name);
        Assert.Equal("commoner-rear", pair.Rear?.Name);
    }

    [Fact]
    public void DifferentPaletteCountsPreferCompatiblePair()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>
        {
            [("moraeiri", "pilgrim", false)] = new Sheet("front", 4),
            [("moraeiri", "pilgrim", true)] = new Sheet("rear", 1),
        };
        AddPair(assets, "moraeiri", "elder");
        var pair = Resolve(assets);
        Assert.Equal("elder-front", pair.Front?.Name);
        Assert.Equal("elder-rear", pair.Rear?.Name);
    }

    [Theory]
    [InlineData(false, "male")]
    [InlineData(true, "female")]
    public void SharedCommonerPairWinsOverUnrelatedIndividualFallbacks(bool female, string gender)
    {
        var assets = new Dictionary<(string, string, bool), Sheet>
        {
            [("moraeiri", "pilgrim", false)] = new Sheet("local-front"),
            [("hanmoe", "elder", true)] = new Sheet("shared-rear"),
        };
        AddPair(assets, "hanmoe", "commoner_" + gender);

        var pair = Resolve(assets, female: female);

        Assert.Equal("commoner_" + gender + "-front", pair.Front?.Name);
        Assert.Equal("commoner_" + gender + "-rear", pair.Rear?.Name);
    }

    [Fact]
    public void SharedRolePairStillWinsOverSharedCommoner()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>();
        AddPair(assets, "hanmoe", "pilgrim");
        AddPair(assets, "hanmoe", "commoner_male");

        var pair = Resolve(assets);

        Assert.Equal("pilgrim-front", pair.Front?.Name);
        Assert.Equal("pilgrim-rear", pair.Rear?.Name);
    }

    [Theory]
    [InlineData(360, 40, 40, true)]
    [InlineData(640, 160, 40, true)]
    [InlineData(320, 160, 40, false)]
    [InlineData(361, 160, 40, false)]
    [InlineData(360, 39, 40, false)]
    [InlineData(360, 161, 40, false)]
    [InlineData(360, 0, 40, false)]
    [InlineData(360, 160, 0, false)]
    [InlineData(-360, 160, 40, false)]
    public void WalkingSheetRequiresWholeFrames(int width, int height, int size, bool expected)
    {
        Assert.Equal(expected, CivilianCostumePolicy.HasWalkingFrames(width, height, size));
    }

    [Fact]
    public void MatchingButIncompleteRoleSheetsYieldToCompleteLocalCostume()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>
        {
            [("moraeiri", "pilgrim", false)] = new Sheet("short-front", Columns: 8),
            [("moraeiri", "pilgrim", true)] = new Sheet("short-rear", Columns: 8),
        };
        AddPair(assets, "moraeiri", "commoner");
        var pair = Resolve(assets);
        Assert.Equal("commoner-front", pair.Front?.Name);
        Assert.Equal("commoner-rear", pair.Rear?.Name);
    }

    [Fact]
    public void InvalidLoneSheetIsNotUsedAsAnIndividualFallback()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>
        {
            [("moraeiri", "pilgrim", false)] = new Sheet("short-front", Columns: 8),
            [("hanmoe", "pilgrim", true)] = new Sheet("shared-rear"),
        };
        var pair = Resolve(assets);
        Assert.Null(pair.Front);
        Assert.Equal("shared-rear", pair.Rear?.Name);
    }

    [Fact]
    public void IncompleteCatalogRetainsIndividualFallbacks()
    {
        var assets = new Dictionary<(string, string, bool), Sheet>
        {
            [("moraeiri", "pilgrim", false)] = new Sheet("local-front"),
            [("hanmoe", "pilgrim", true)] = new Sheet("shared-rear"),
        };
        var pair = Resolve(assets);
        Assert.Equal("local-front", pair.Front?.Name);
        Assert.Equal("shared-rear", pair.Rear?.Name);
        Assert.Equal((null, null), Resolve(new Dictionary<(string, string, bool), Sheet>()));
    }
}
