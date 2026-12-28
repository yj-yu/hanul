using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Locates the content root. In the editor it is the repository's content/ folder next to the Godot
/// project; in an exported build it ships beside the executable so mods can drop packs in.
/// </summary>
public static class ContentPaths
{
    // A title visit and its setup screens share one set of rules. Parse the JSON
    // alongside the opening vista. Resolve and all Godot objects stay on the main thread.
    private static Task<ContentDatabase>? _selection;
    internal static bool SelectionReady => _selection is { IsCompletedSuccessfully: true };

    internal static void PrepareSelection()
    {
        if (_selection is { IsCompleted: false }) return;
        string root = Resolve();
        _selection = Task.Run(() => ContentDatabase.LoadDirectory(root));
    }

    internal static ContentDatabase Selection =>
        (_selection ??= Task.FromResult(ContentDatabase.LoadDirectory(Resolve()))).GetAwaiter().GetResult();

    // No permanent directory cache. The next title visit can pick up edited packs.
    // A load or a campaign battle already has the database of its living world.
    internal static ContentDatabase StartScene(ContentDatabase? current)
    {
        var selected = _selection;
        _selection = null;
        return current ?? selected?.GetAwaiter().GetResult() ?? ContentDatabase.LoadDirectory(Resolve());
    }

    public static string Resolve()
    {
        string exeDir = OS.GetExecutablePath().GetBaseDir();
        string besideExecutable = System.IO.Path.Combine(exeDir, "content");
        // macOS: the executable sits in Hanul.app/Contents/MacOS; content ships beside the .app bundle.
        string besideBundle = System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..", "..", "..", "content"));
        string besideProject = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "content"));
        // A shared editor installation can sit inside a different checkout with its own content pack.
        string[] candidates = OS.HasFeature("editor")
            ? [besideProject, besideExecutable, besideBundle]
            : [besideExecutable, besideBundle, besideProject];

        foreach (string candidate in candidates)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(candidate, "core", "pack.json")))
            {
                return candidate;
            }
        }

        throw new System.IO.DirectoryNotFoundException(
            "content/core/pack.json not found beside the executable or the project.");
    }
}
