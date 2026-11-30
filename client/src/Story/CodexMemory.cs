using System.Collections.Generic;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The codex the player carries between games: every entry they have come to know in any war stays readable from the
/// title's world section, kept in user://codex.cfg. Common lore and each land's own lore are open there from the start.
/// </summary>
public static class CodexMemory
{
    private const string Path = "user://codex.cfg";
    private static HashSet<string>? _known;

    /// <summary>Entries opened from the title, so the "new" marks clear there too.</summary>
    public static HashSet<int> Read { get; } = new();

    private static HashSet<string> Known
    {
        get
        {
            if (_known is null)
            {
                _known = new HashSet<string>();
                var file = new ConfigFile();
                if (file.Load(Path) == Error.Ok)
                {
                    foreach (string id in (string[])file.GetValue("codex", "known", System.Array.Empty<string>()))
                    {
                        _known.Add(id);
                    }
                }
            }

            return _known;
        }
    }

    /// <summary>Whether the title's codex shows the entry: common or a land's own lore, or found in some game before.</summary>
    public static bool Shows(LoreDef lore) => lore.Known || lore.Cultures.Count > 0 || Known.Contains(lore.Id.ToString());

    /// <summary>Whether the entry was found in a game (and is not open to everyone from the start).</summary>
    public static bool Found(LoreDef lore) => Known.Contains(lore.Id.ToString());

    /// <summary>Remembers the entries a game's viewer knows; writes only when something new was learned.</summary>
    public static void Remember(IEnumerable<LoreDef> lore)
    {
        bool added = false;
        foreach (LoreDef def in lore)
        {
            if (!def.Known && Known.Add(def.Id.ToString()))
            {
                added = true;
            }
        }

        if (!added)
        {
            return;
        }

        var file = new ConfigFile();
        file.Load(Path);
        var list = new List<string>(Known);
        list.Sort(System.StringComparer.Ordinal);
        file.SetValue("codex", "known", list.ToArray());
        file.Save(Path);
    }
}
