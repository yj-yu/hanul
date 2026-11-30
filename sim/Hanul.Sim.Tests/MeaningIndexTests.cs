using Hanul.Client.KeyMap;
using Hanul.Shared.Sense;
using Hanul.Sim.Content;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>The command bar's search: screens and codex entries found by what they are for, names found by their letters.</summary>
public sealed class MeaningIndexTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<List<MeaningEntry>> Entries = new(BuildEntries);
    private static readonly Lazy<MeaningIndex> Table = new(() => new MeaningIndex(Entries.Value, SenseModels.Table.Value));
    private static readonly Lazy<MeaningIndex> Deep = new(() => new MeaningIndex(Entries.Value, SenseModels.Transformer.Value));
    private readonly ITestOutputHelper _out;

    public MeaningIndexTests(ITestOutputHelper output)
    {
        _out = output;
    }

    public static TheoryData<string, string> Wishes => new()
    {
        { "게임 저장", "map.save" },
        { "지금까지 한 걸 남겨 두고 싶어", "map.save" },
        { "save my progress", "map.save" },
        { "내 신하들과 가족을 보고 싶다", "map.court" },
        { "who serves at my court", "map.court" },
        { "종교와 성지", "map.faith" },
        { "세금을 올리고 싶어", "map.realm" },
        { "법을 바꾸고 싶다", "map.council" },
        { "괴물을 잡으러 가자", "hero.hunt" },
        { "물건을 팔고 싶어", "hero.market" },
        { "옛날이야기와 역사책", "map.codex" },
        { "slow down time", "map.speed1" },
        { "여우와 혼인한 나무꾼 이야기", "core:lore/fox_wife" },
        { "해적들", "core:lore/black_sails_league" },
        { "the story of the crocodiles", "core:lore/mousedeer_crossing" },
        { "아내가 남편을 찾아 울어 성벽이 무너진 이야기", "core:lore/tears_wall" },
    };

    [Theory]
    [MemberData(nameof(Wishes))]
    public void TheTransformerFindsWhatTheWordsMean(string words, string handle) => Finds(Deep.Value, words, handle, 3);

    [Fact]
    public void TheTableFindsMostOfThemAndNamesAlwaysFindThemselves()
    {
        int found = 0;
        foreach (object[] row in Wishes)
        {
            List<MeaningHit> hits = Table.Value.Search((string)row[0], 3);
            found += hits.Any(h => h.Entry.Handle == (string)row[1]) ? 1 : 0;
        }

        _out.WriteLine($"table: {found}/{Wishes.Count()}");
        Assert.True(found * 2 >= Wishes.Count(), $"the table found only {found}");

        foreach (MeaningIndex index in new[] { Table.Value, Deep.Value })
        {
            Finds(index, "긴 평화", "core:lore/era_09_long_peace", 1);
            Finds(index, "Kurokawa", "core:lore/house_kurokawa", 1);
            Finds(index, "쿠로카", "core:lore/house_kurokawa", 1);
            Assert.Empty(index.Search("   "));
        }
    }

    [Fact]
    public void NonsenseFindsNothingMuch()
    {
        foreach (MeaningIndex index in new[] { Table.Value, Deep.Value })
        {
            List<MeaningHit> hits = index.Search("ㅁㄴㅇㄹ qwzx", 3);
            _out.WriteLine(string.Join(", ", hits.Select(h => $"{h.Entry.Handle} {h.Score:0.00}")));
            Assert.Empty(hits);
        }
    }

    private void Finds(MeaningIndex index, string words, string handle, int top)
    {
        List<MeaningHit> hits = index.Search(words, top);
        _out.WriteLine($"{words}: {string.Join(", ", hits.Select(h => $"{h.Entry.Handle} {h.Score:0.00}"))}");
        Assert.Contains(hits, h => h.Entry.Handle == handle);
    }

    private static List<MeaningEntry> BuildEntries()
    {
        var entries = new List<MeaningEntry>();
        foreach (HotkeyDef def in HotkeyTable.In(HotkeyScope.Map, HotkeyScope.HeroMap))
        {
            if (def.Group != MenuGroup.None && HotkeyMeanings.Of.TryGetValue(def.Id, out string[]? words))
            {
                entries.Add(new MeaningEntry(MeaningKind.Menu, def.Id, def.Label, words, Array.Empty<string>()));
            }
        }

        foreach (string file in Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core", "lore"), "*.json").Order(StringComparer.Ordinal))
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            var root = json.RootElement;
            string ko = root.GetProperty("names").GetProperty("ko").GetString()!;
            string summary = root.GetProperty("summary").GetProperty("ko").GetString()!;
            string en = root.GetProperty("names").GetProperty("en").GetString()!;
            entries.Add(new MeaningEntry(MeaningKind.Lore, root.GetProperty("id").GetString()!, ko, new[] { ko, summary }, new[] { en }));
        }

        return entries;
    }
}
