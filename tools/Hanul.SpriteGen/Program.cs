using System.Globalization;
using System.Text.Json;
using Hanul.Shared.Presentation;
using Hanul.Sim.Content;
using Hanul.SpriteGen;

// Raw sheet filter for build pipelines. Use the same registration as the native texture cache.
if (args is ["--directional", string sheet, string widthArg, string heightArg])
{
    int width = int.Parse(widthArg, CultureInfo.InvariantCulture);
    int height = int.Parse(heightArg, CultureInfo.InvariantCulture);
    if (width is not (360 or 800) || height is <= 0 or > 2560 || height % 40 != 0)
    {
        return 2;
    }

    byte[] raw = new byte[width * height * 4];
    Console.OpenStandardInput().ReadExactly(raw);
    FigureProportions.Fit(sheet, raw, width, height);
    Console.OpenStandardOutput().Write(raw);
    return 0;
}

// hanul-spritegen --content <dir> --out <dir>
string? contentRoot = null;
string? outDir = null;
string? facePreview = null;
string facesJson = "client/assets/faces/faces.json";
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--content":
            contentRoot = args[++i];
            break;
        case "--out":
            outDir = args[++i];
            break;
        case "--face-preview":
            facePreview = args[++i];
            break;
        case "--faces":
            facesJson = args[++i];
            break;
        default:
            Console.Error.WriteLine($"Unknown argument '{args[i]}'. Usage: hanul-spritegen --content <dir> --out <dir>");
            return 2;
    }
}

if (contentRoot is not null && facePreview is not null)
{
    FacePreview.Write(ContentDatabase.LoadDirectory(contentRoot), facesJson, facePreview, 7);
    return 0;
}

if (contentRoot is null || outDir is null)
{
    Console.Error.WriteLine("Usage: hanul-spritegen --content <dir> --out <dir>");
    return 2;
}

ContentDatabase content = ContentDatabase.LoadDirectory(contentRoot);
PartLibrary parts = PartLibrary.Load(contentRoot);
BattleArt? battleArt = BattleArt.Load(contentRoot);
Directory.CreateDirectory(Path.Combine(outDir, "units"));

var atlas = new SortedDictionary<string, string>(StringComparer.Ordinal);
int written = 0;

void Write(string key, string fileName, SpriteKit kit, SpritePalette palette)
{
    Rgba[,] sheet = SpriteComposer.Sheet(kit, parts, palette);
    string relative = Path.Combine("units", fileName).Replace('\\', '/');
    string path = Path.Combine(outDir, relative);
    File.WriteAllBytes(path, PngWriter.Encode(sheet));
    File.WriteAllText(path + ".import", "[remap]\n\nimporter=\"keep\"\n");
    atlas[key] = relative;
    written++;
}

// A soldier sheet: one row per look (skin, accents, steel or iron, and the helmet's `_v2` part on the third row when
// one is drawn), so the soldiers of a squad differ the way men of one levy do.
void WriteSoldiers(UnitType unit, Func<int, SpritePalette> palette)
{
    SpriteKit kit = unit.Sprite;
    var rows = new List<Rgba[,]>();
    for (int v = 0; v < SpritePalette.Variants; v++)
    {
        // Row 2 wears the file leader's helmet and rows 1 and 3 carry the other pattern of weapon, where those parts exist.
        SpriteKit look = v == 2 && parts.Has(kit.Helmet + "_v2") ? kit with { Helmet = kit.Helmet + "_v2" } : kit;
        if (v % 2 == 1 && parts.Has(kit.Weapon + "_v2"))
        {
            look = look with { Weapon = kit.Weapon + "_v2" };
        }
        SpritePalette colors = palette(v);
        rows.Add(battleArt is not null && unit.Id.Value.StartsWith("core:unit/", StringComparison.Ordinal)
            ? battleArt.Sheet(unit.Id.Value, look, parts, colors, v, unit.Stats.IsRanged)
            : SpriteComposer.Sheet(look, parts, colors));
    }

    string relative = "units/" + unit.Id.Name + ".png";
    string path = Path.Combine(outDir, relative);
    File.WriteAllBytes(path, PngWriter.Encode(SpriteComposer.Stack(rows)));
    File.WriteAllText(path + ".import", "[remap]\n\nimporter=\"keep\"\n");
    atlas[unit.Id.Value] = relative;
    written++;
}

foreach (Culture culture in content.Cultures)
{
    foreach (UnitType unit in content.UnitsOf(culture.Id))
    {
        MountCoat coat = MountCoat.ForMount(unit.Sprite.Mount, parts);
        WriteSoldiers(unit, v => SpritePalette.Variant(culture, coat, v));
    }

    if (culture.GeneralSprite is not null)
    {
        Write(culture.Id.Value + "#general", "general_" + culture.Id.Name + ".png", culture.GeneralSprite, SpritePalette.For(culture, MountCoat.ForMount(culture.GeneralSprite.Mount, parts)));
    }
}

// The peoples' mercenary bands: the same kits, coloured with the people's palette and skin.
foreach (Folk people in content.Peoples)
{
    foreach (UnitType unit in content.UnitsOf(people.Id))
    {
        MountCoat coat = MountCoat.ForMount(unit.Sprite.Mount, parts);
        WriteSoldiers(unit, v => SpritePalette.Variant(people, coat, v));
    }
}

// Townsfolk: one sheet per culture with a row per look from sprites/folk.json, in the culture's colours and
// with the head its own soldiers wear (fox, jackal, giant ...); hair gives way to their ears.
FolkLook[] looks = FolkLook.Load(contentRoot);
var folkSheets = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (Culture culture in content.Cultures)
{
    string? head = content.UnitsOf(culture.Id).Select(u => u.Sprite.Head).FirstOrDefault(h => h is not null && h != "none");
    // On a non-human head hair gives way to the ears the culture's general wears (fox, jackal), else to nothing.
    string? ears = culture.GeneralSprite?.Helmet is { } helm && helm.EndsWith("_ears", StringComparison.Ordinal) ? helm : null;
    var rows = new List<Rgba[,]>();
    foreach (FolkLook look in looks)
    {
        string hat = head is not null && look.Hat.StartsWith("hair_", StringComparison.Ordinal) ? ears ?? "bare" : look.Hat;
        var kit = new SpriteKit { Body = Giant(head) ?? look.Body, Helmet = hat, Weapon = look.Tool, Head = head };
        rows.Add(SpriteComposer.Sheet(kit, parts, SpritePalette.For(culture, MountCoat.ForMount(null))));
    }

    if (rows.Count == 0)
    {
        continue;
    }

    string relative = "units/folk_" + culture.Id.Name + ".png";
    File.WriteAllBytes(Path.Combine(outDir, relative), PngWriter.Encode(SpriteComposer.Stack(rows)));
    File.WriteAllText(Path.Combine(outDir, relative) + ".import", "[remap]\n\nimporter=\"keep\"\n");
    folkSheets[culture.Id.Value] = relative;
    written++;
}

// Commanders: eight looks per culture built from the general's kit, some bare-headed with a hair style, some in the
// helmets and arms of the culture's own soldiers, so generals on the campaign map do not all look alike. The client
// picks a row from the person's face genes and repaints skin and hair with the person's own colours.
var commanderSheets = new SortedDictionary<string, string>(StringComparer.Ordinal);
var recolour = new SortedDictionary<string, object>(StringComparer.Ordinal);
foreach (Culture culture in content.Cultures)
{
    if (culture.GeneralSprite is not { } general)
    {
        continue;
    }

    UnitType[] units = content.UnitsOf(culture.Id).Where(u => u.Sprite.Mount is null).ToArray();
    SpriteKit Of(UnitRole role) => (units.FirstOrDefault(u => u.Role == role) ?? units.FirstOrDefault())?.Sprite ?? general;
    SpriteKit foot = Of(UnitRole.Infantry);
    SpriteKit spear = Of(UnitRole.Spear);
    SpriteKit archer = Of(UnitRole.Archer);
    string? head = units.Select(u => u.Sprite.Head).FirstOrDefault(h => h is not null && h != "none");
    bool human = head is null;
    string? ears = general.Helmet.EndsWith("_ears", StringComparison.Ordinal) ? general.Helmet : null;
    string Hair(string style, string fallback) => human ? style : ears ?? fallback;
    SpriteKit[] kits =
    {
        general,
        general with { Helmet = Hair("hair_topknot", foot.Helmet) },
        general with { Helmet = foot.Helmet },
        general with { Body = spear.Body, Weapon = foot.Weapon },
        general with { Helmet = Hair("hair_elder", archer.Helmet) },
        general with { Helmet = Hair("hair_bun", general.Helmet) },
        general with { Helmet = Hair("hair_band", archer.Helmet), Weapon = spear.Weapon },
        general with { Helmet = Hair("hair_short", spear.Helmet), Body = foot.Body },
    };
    // Human generals also get one bare-headed row per portrait hair style (rows from HairRowStart on), so the client
    // can dress each general's figure in the hair their painted portrait shows.
    if (human)
    {
        kits = kits.Concat(HairRows.Select(style => general with { Helmet = style }))
            .Concat(BeardRows.Select(beard => general with { Helmet = beard })).ToArray();
    }

    SpritePalette palette = SpritePalette.For(culture, MountCoat.ForMount(general.Mount, parts));
    var rows = kits.Select(k => SpriteComposer.Sheet(k with { Head = head ?? k.Head, Body = Giant(head) ?? k.Body }, parts, palette)).ToList();
    string relative = "units/commanders_" + culture.Id.Name + ".png";
    File.WriteAllBytes(Path.Combine(outDir, relative), PngWriter.Encode(SpriteComposer.Stack(rows)));
    File.WriteAllText(Path.Combine(outDir, relative) + ".import", "[remap]\n\nimporter=\"keep\"\n");
    commanderSheets[culture.Id.Value] = relative;
    // Every culture's tones are listed so the client can repaint a general in their portrait's colours. Peoples with
    // their own heads have no hair rows ("own"); a furred head (fox, jackal) takes its fur from the portrait's hair.
    recolour[culture.Id.Value] = new
    {
        skin = new[] { palette['s'].Hex, palette['S'].Hex, palette['p'].Hex },
        hair = new[] { palette['n'].Hex, palette['N'].Hex },
        cloth = new[] { palette['c'].Hex, palette['C'].Hex },
        trim = new[] { palette['b'].Hex, palette['B'].Hex, palette['d'].Hex },
        own = !human,
        fur = ears is not null,
    };

    written++;
}

var document = new
{
    frameSize = SpriteComposer.FrameSize,
    frames = SpriteComposer.FrameNames,
    sheets = atlas,
    folk = new
    {
        looks = looks.Select(l => new { id = l.Id, sex = l.Sex }).ToArray(),
        sheets = folkSheets,
    },
    commanders = new
    {
        rows = 8,
        male = new[] { 0, 1, 2, 3, 6, 7 },
        female = new[] { 5, 0, 2, 3 },
        elder = 4,
        hairRows = HairRows.Select((part, i) => (part, i)).ToDictionary(p => p.part, p => HairRowStart + p.i),
        hairOf = ChibiHairOf,
        bareRow = HairRowStart + Array.IndexOf(HairRows, "bare"),
        beardRows = BeardRows.Select((part, i) => (part, i)).ToDictionary(p => p.part, p => HairRowStart + HairRows.Length + p.i),
        beardOf = ChibiBeardOf,
        sheets = commanderSheets,
        recolour,
    },
};
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(outDir, "atlas.json"), JsonSerializer.Serialize(document, options) + "\n");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spritegen: {written} sheets from {parts.Count} parts -> {outDir}"));
return 0;

// A giant's head sits on a giant's body: the peoples whose soldiers are giants dress their townsfolk and generals in it.
static string? Giant(string? head) => head == "giant_head" ? "giant_hide" : null;

/// <summary>Where the commanders' hair rows start, and the hair parts in row order.</summary>
internal static partial class Program
{
    internal const int HairRowStart = 8;

    internal static readonly string[] HairRows =
    {
        "hair_short", "hair_crop", "hair_topknot", "hair_spiky", "bare", "hair_side_part", "hair_steppe", "hair_tied",
        "hair_long", "hair_hime", "hair_bob", "hair_ponytail", "hair_twin_buns", "hair_braids", "hair_curly", "hair_wolf",
        "hair_bun", "hair_twintails",
    };

    /// <summary>
    /// Beard rows follow the hair rows: a bare head wearing only the beard, so the client lifts the beard off the bare
    /// row and lays it over any hair row.
    /// </summary>
    internal static readonly string[] BeardRows =
    {
        "beard_full", "beard_moustache", "beard_goatee", "beard_long", "beard_chops", "beard_braided",
    };

    /// <summary>The figure's beard that stands for each portrait beard (none and stubble have none).</summary>
    internal static readonly SortedDictionary<string, string> ChibiBeardOf = new(StringComparer.Ordinal)
    {
        ["full"] = "beard_full", ["moustache"] = "beard_moustache", ["goatee"] = "beard_goatee", ["long"] = "beard_long",
        ["chops"] = "beard_chops", ["braided"] = "beard_braided",
    };

    /// <summary>The figure's hair part that stands for each portrait hair style (FaceChoice.Hair and the bank's tags).</summary>
    internal static readonly SortedDictionary<string, string> ChibiHairOf = new(StringComparer.Ordinal)
    {
        ["short"] = "hair_short", ["crop"] = "hair_crop", ["topknot"] = "hair_topknot", ["spiky"] = "hair_spiky",
        ["bald"] = "bare", ["side_part"] = "hair_side_part", ["steppe"] = "hair_steppe", ["long_tied"] = "hair_tied",
        ["swept_back"] = "hair_tied", ["long"] = "hair_long", ["wavy"] = "hair_long", ["side_long"] = "hair_long",
        ["hime"] = "hair_hime", ["bob"] = "hair_bob", ["ponytail"] = "hair_ponytail", ["twin_buns"] = "hair_twin_buns",
        ["braids"] = "hair_braids", ["curly"] = "hair_curly", ["mane"] = "hair_curly", ["shaggy"] = "hair_wolf",
        ["wolf"] = "hair_wolf", ["half_up"] = "hair_bun", ["updo"] = "hair_bun", ["twin_tails"] = "hair_twintails",
    };
}
