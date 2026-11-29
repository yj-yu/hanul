using System.Globalization;
using System.Text.Json;
using Hanul.Sim.Content;
using Hanul.SpriteGen;

// hanul-spritegen --content <dir> --out <dir>
string? contentRoot = null;
string? outDir = null;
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
        default:
            Console.Error.WriteLine($"Unknown argument '{args[i]}'. Usage: hanul-spritegen --content <dir> --out <dir>");
            return 2;
    }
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

var document = new
{
    frameSize = SpriteComposer.FrameSize,
    frames = SpriteComposer.FrameNames,
    sheets = atlas,
};
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(outDir, "atlas.json"), JsonSerializer.Serialize(document, options) + "\n");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"spritegen: {written} sheets from {parts.Count} parts -> {outDir}"));
return 0;
