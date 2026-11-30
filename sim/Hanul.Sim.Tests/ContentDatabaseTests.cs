using System.Text;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class ContentDatabaseTests
{
    [Fact]
    public void LoadsTheCorePackFromTheRepository()
    {
        ContentDatabase db = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);

        Assert.Equal("core@1", db.Version);
        Assert.Equal(21, db.Cultures.Count());
        Assert.Equal(8, db.Peoples.Count());
        Assert.Equal(113, db.Units.Count());
        Assert.Equal(16, db.Peoples.Sum(p => db.UnitsOf(p.Id).Count));

        UnitType archer = db.GetUnit(ContentId.Parse("core:unit/hanmoe_archer"));
        Assert.Equal(UnitRole.Archer, archer.Role);
        Assert.Equal(Fix64.FromInt(9), archer.Stats.Range);
        Assert.Equal(26, archer.Stats.Ammo);
        Assert.True(archer.Stats.IsRanged);
        Assert.Equal("한뫼 각궁수", archer.Names.Ko);
        Assert.Equal("horn_bow", archer.Sprite.Weapon);

        UnitType infantry = db.GetUnit(ContentId.Parse("core:unit/hanmoe_infantry"));
        Assert.Equal(Fix64.Parse("1.6"), infantry.Stats.Speed);
        Assert.Equal(Fix64.Parse("0.08"), infantry.Stats.SpeedPerTick);
        Assert.False(infantry.Stats.IsRanged);

        Culture hanmoe = db.GetCulture(ContentId.Parse("core:culture/hanmoe"));
        Assert.Equal("mountain", hanmoe.Banner);
        Assert.Equal("#78A99A", hanmoe.Palette.Base);
        Assert.Contains("하늬", hanmoe.NameRules.Given.Parts);

        IReadOnlyList<UnitType> hanmoeUnits = db.UnitsOf(hanmoe.Id);
        Assert.Equal(6, hanmoeUnits.Count);
        Assert.Equal(hanmoeUnits.OrderBy(u => u.Id).Select(u => u.Id), hanmoeUnits.Select(u => u.Id));
    }

    [Fact]
    public void FingerprintIsStableAcrossLoads()
    {
        ContentDatabase a = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        ContentDatabase b = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        Assert.Equal(a.Fingerprint, b.Fingerprint);
        Assert.NotEqual(0UL, a.Fingerprint);
    }

    [Fact]
    public void AcceptsNumberTokensForFixedPointFields()
    {
        ContentDatabase db = ContentDatabase.Load(MiniPack(speedJson: "1.5"));
        UnitType unit = db.GetUnit(ContentId.Parse("mini:unit/test_unit"));
        Assert.Equal(Fix64.FromFraction(3, 2), unit.Stats.Speed);
    }

    [Fact]
    public void RejectsUnknownCultureReference()
    {
        var files = MiniPack(speedJson: "\"1.5\"", cultureRef: "mini:culture/nowhere");
        ContentException ex = Assert.Throws<ContentException>(() => ContentDatabase.Load(files));
        Assert.Contains("nowhere", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsIdThatDoesNotMatchFileName()
    {
        var files = MiniPack(speedJson: "\"1.5\"", unitFileName: "wrong_name");
        ContentException ex = Assert.Throws<ContentException>(() => ContentDatabase.Load(files));
        Assert.Contains("wrong_name", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsMissingRequiredField()
    {
        var files = MiniPack(speedJson: "\"1.5\"", dropHp: true);
        Assert.Throws<ContentException>(() => ContentDatabase.Load(files));
    }

    private static List<ContentFile> MiniPack(
        string speedJson,
        string cultureRef = "mini:culture/test_culture",
        string unitFileName = "test_unit",
        bool dropHp = false)
    {
        string pack = """
            { "id": "mini", "namespace": "mini", "version": "0.0.1", "contentVersion": 7,
              "names": { "ko": "미니", "en": "Mini" } }
            """;
        string culture = """
            { "id": "mini:culture/test_culture",
              "names": { "ko": "시험", "en": "Test" }, "adjective": { "ko": "시험", "en": "Test" },
              "palette": { "base": "#000000", "accent1": "#111111", "accent2": "#222222", "dark": "#333333", "light": "#444444" },
              "banner": "star",
              "nameRules": { "given": { "parts": ["아", "라"], "minParts": 1, "maxParts": 2 },
                             "place": { "parts": ["바", "람"], "minParts": 1, "maxParts": 2 } },
              "units": ["mini:unit/test_unit"] }
            """;
        string hp = dropHp ? string.Empty : "\"hp\": 100,";
        string unit = $$"""
            { "id": "mini:unit/test_unit", "culture": "{{cultureRef}}", "role": "heavy_infantry",
              "names": { "ko": "시험병", "en": "Test unit" },
              "stats": { {{hp}} "attack": 10, "defense": 5, "speed": {{speedJson}}, "range": "1.2", "morale": 50, "cost": 10, "upkeep": 1 },
              "sprite": { "body": "b", "helmet": "h", "weapon": "w" } }
            """;
        return new List<ContentFile>
        {
            new("mini/pack.json", Encoding.UTF8.GetBytes(pack)),
            new("mini/cultures/test_culture.json", Encoding.UTF8.GetBytes(culture)),
            new($"mini/units/{unitFileName}.json", Encoding.UTF8.GetBytes(unit)),
        };
    }
}

internal static class RepoPaths
{
    public static string ContentRoot => Path.Combine(RepoRoot, "content");

    public static string RepoRoot
    {
        get
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir, "Hanul.sln")))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir);
            }

            throw new InvalidOperationException("Could not find the repository root (Hanul.sln) above the test binary.");
        }
    }
}
