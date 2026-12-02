using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CivilianCostumePolicyTests
{
    private sealed record Sheet(string Name, int Rows = 4);

    private static (Sheet? Front, Sheet? Rear) Resolve(Dictionary<(string, string, bool), Sheet> assets,
        string role = "pilgrim", bool female = false) =>
        CivilianCostumePolicy.Resolve("moraeiri", role, female,
            (culture, costume, rear) => assets.GetValueOrDefault((culture, costume, rear)),
            (front, rear) => front.Rows == rear.Rows);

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
