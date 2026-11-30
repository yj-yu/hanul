using Hanul.Client.KeyMap;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The client's key table (compiled in from client/src/KeyMap) must give each key one meaning per screen.</summary>
public sealed class HotkeyTableTests
{
    [Fact]
    public void NoTwoCommandsShareAKeyInTheSameScreen()
    {
        Assert.Empty(HotkeyTable.Conflicts());
    }

    [Fact]
    public void EveryBindingHasAKeyAndKoreanWords()
    {
        foreach (HotkeyDef def in HotkeyTable.All)
        {
            Assert.NotEmpty(HotkeyTable.KeysOf(def));
            Assert.Matches("[가-힣]", def.Label);
        }
    }

    [Fact]
    public void AKeyTakenTwiceInOneScreenIsReported()
    {
        // The check must bite: the map's halt key reused for a hero command is caught, an army-only one is not.
        HotkeyDef[] clash = { new("hero.x", HotkeyScope.HeroMap, "H", "엑스") };
        Assert.Contains(HotkeyTable.Conflicts(HotkeyTable.All.Concat(clash).ToList()), p => p.Contains("hero.x", StringComparison.Ordinal));
        HotkeyDef[] separate = { new("call.x", HotkeyScope.BattleCall, "H", "엑스") };
        Assert.Empty(HotkeyTable.Conflicts(HotkeyTable.All.Concat(separate).ToList()));
    }

    [Fact]
    public void EveryMapCommandSitsUnderADockMenuAndNoBattleKeyDoes()
    {
        foreach (HotkeyDef def in HotkeyTable.All)
        {
            bool map = def.Scope is HotkeyScope.Map or HotkeyScope.ArmyMap or HotkeyScope.HeroMap;
            Assert.True(map == (def.Group != MenuGroup.None), def.Id);
        }
    }

    [Fact]
    public void EveryMapCommandSaysWhatItIsForSoTheCommandBarCanFindIt()
    {
        foreach (HotkeyDef def in HotkeyTable.All.Where(d => d.Group != MenuGroup.None))
        {
            Assert.True(HotkeyMeanings.Of.TryGetValue(def.Id, out string[]? words) && words.Length >= 2 && words.All(w => w.Length > 0), def.Id);
        }

        Assert.All(HotkeyMeanings.Of.Keys, id => Assert.NotNull(HotkeyTable.Find(id)));
    }
}
