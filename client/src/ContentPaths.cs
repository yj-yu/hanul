using Godot;

namespace Hanul.Client;

/// <summary>
/// Locates the content root. In the editor it is the repository's content/ folder next to the Godot
/// project; in an exported build it ships beside the executable so mods can drop packs in.
/// </summary>
public static class ContentPaths
{
    public static string Resolve()
    {
        string exeDir = OS.GetExecutablePath().GetBaseDir();
        string[] candidates =
        {
            System.IO.Path.Combine(exeDir, "content"),
            // macOS: the executable sits in Hanul.app/Contents/MacOS; content ships beside the .app bundle.
            System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..", "..", "..", "content")),
            System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "content")),
        };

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
