using System.Text.Json;

namespace Hanul.SpriteGen;

/// <summary>One townsfolk outfit from a pack's sprites/folk.json: the parts it wears and who wears it.</summary>
public sealed record FolkLook(string Id, string Sex, string Body, string Hat, string Tool)
{
    /// <summary>Every pack's looks in pack order; a later pack's look with the same id replaces the earlier one.</summary>
    public static FolkLook[] Load(string contentRoot)
    {
        var looks = new List<FolkLook>();
        foreach (string pack in Directory.GetDirectories(contentRoot).OrderBy(p => p, StringComparer.Ordinal))
        {
            string file = Path.Combine(pack, "sprites", "folk.json");
            if (!File.Exists(file))
            {
                continue;
            }

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (JsonElement look in doc.RootElement.GetProperty("looks").EnumerateArray())
            {
                string Text(string name) => look.GetProperty(name).GetString() ?? throw new FormatException($"{file}: look needs '{name}'.");
                var parsed = new FolkLook(Text("id"), Text("sex"), Text("body"), Text("hat"), Text("tool"));
                looks.RemoveAll(l => l.Id == parsed.Id);
                looks.Add(parsed);
            }
        }

        return looks.ToArray();
    }
}
