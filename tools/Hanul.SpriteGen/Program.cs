using System.Globalization;
using System.Text.Json;
using Hanul.Sim.Content;
using Hanul.SpriteGen;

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

foreach (Culture culture in content.Cultures)
{
    foreach (UnitType unit in content.UnitsOf(culture.Id))
    {
        Write(unit.Id.Value, unit.Id.Name + ".png", unit.Sprite, SpritePalette.For(culture, MountCoat.ForMount(unit.Sprite.Mount, parts)));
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
        Write(unit.Id.Value, unit.Id.Name + ".png", unit.Sprite, SpritePalette.For(people, MountCoat.ForMount(unit.Sprite.Mount, parts)));
    }
}

// Townsfolk: one sheet per culture with a row per look from sprites/folk.json, in the culture's colours and
// with the head its own soldiers wear (fox, jackal, giant ...); hair gives way to their ears.
FolkLook[] looks = FolkLook.Load(contentRoot);
var folkSheets = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (Culture culture in content.Cultures)
{
    string? head = content.UnitsOf(culture.Id).Select(u => u.Sprite.Head).FirstOrDefault(h => h is not null);
    // On a non-human head hair gives way to the ears the culture's general wears (fox, jackal), else to nothing.
    string? ears = culture.GeneralSprite?.Helmet is { } helm && helm.EndsWith("_ears", StringComparison.Ordinal) ? helm : null;
    var rows = new List<Rgba[,]>();
    foreach (FolkLook look in looks)
    {
        string hat = head is not null && look.Hat.StartsWith("hair_", StringComparison.Ordinal) ? ears ?? "bare" : look.Hat;
        var kit = new SpriteKit { Body = look.Body, Helmet = hat, Weapon = look.Tool, Head = head };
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
};
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(outDir, "atlas.json"), JsonSerializer.Serialize(document, options) + "\n");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spritegen: {written} sheets from {parts.Count} parts -> {outDir}"));
return 0;
