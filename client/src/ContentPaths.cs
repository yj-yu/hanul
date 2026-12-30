using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Godot;
using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Content;
using Hanul.Sim.Content.Json;

namespace Hanul.Client;

/// <summary>
/// Locates the content root. In the editor it is the repository's content/ folder next to the Godot
/// project; in an exported build it ships beside the executable so mods can drop packs in.
/// </summary>
public static class ContentPaths
{
    private const string Resource = "Hanul.Client.content.zip";
    private static readonly bool Bundled = typeof(ContentPaths).Assembly.GetManifestResourceNames().Contains(Resource);
    private static readonly Lazy<ContentDatabase> BuiltIn = new(() => ContentDatabase.Load(Files()));
    private static readonly Lazy<ActionContent> Actions = new(() =>
        new ActionContent(Read<IntentDef>("intents"), Read<BuiltinActionDef>("actions")));
    private static readonly Lazy<IReadOnlyList<TopicDef>> Topics = new(() => Read<TopicDef>("topics"));

    static ContentPaths()
    {
        if (!Bundled) return;
        ContentJson.Options.TypeInfoResolver = PackJson.Default.WithAddedModifier(PackJson.KeepDefaults);
        ContentJson.Options.MakeReadOnly();
    }

    // Only the installed pack is immutable. Keep the exact relative names and bytes used for
    // the desktop content hash, without extracting thousands of tiny files into the save area.
    private static IEnumerable<ContentFile> Files(string? folder = null)
    {
        using var data = typeof(ContentPaths).Assembly.GetManifestResourceStream(Resource)!;
        using var zip = new ZipArchive(data, ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            if (folder is not null && (entry.FullName.Split('/') is not [_, var name, _] || name != folder))
            {
                continue;
            }
            using var input = entry.Open();
            byte[] bytes = new byte[checked((int)entry.Length)];
            input.ReadExactly(bytes);
            yield return new ContentFile(entry.FullName, bytes);
        }
    }

    private static T[] Read<T>(string folder)
    {
        var reader = (JsonTypeInfo<T>)ContentJson.Options.GetTypeInfo(typeof(T));
        return Files(folder).Select(file => JsonSerializer.Deserialize(file.Bytes.Span, reader)
            ?? throw new InvalidDataException(file.RelativePath)).ToArray();
    }

    internal static ActionContent LoadActions() => Bundled ? Actions.Value : ActionContent.LoadDirectory(Resolve());

    internal static IReadOnlyList<TopicDef> LoadTopics() => Bundled ? Topics.Value : FreeTalk.LoadTopics(Resolve());

    internal static Func<IReadOnlyList<TopicDef>> TopicLoader()
    {
        if (Bundled) return () => Topics.Value;
        string root = Resolve();
        return () => FreeTalk.LoadTopics(root);
    }

    internal static ContentDatabase Load() => Bundled ? BuiltIn.Value : ContentDatabase.LoadDirectory(Resolve());

    internal static Func<ContentDatabase> Loader()
    {
        if (Bundled) return () => BuiltIn.Value;
        string root = Resolve();
        return () => ContentDatabase.LoadDirectory(root);
    }

    // A title visit and its setup screens share one set of rules. Parse the JSON
    // alongside the opening vista. Resolve and all Godot objects stay on the main thread.
    private static Task<ContentDatabase>? _selection;
    internal static bool SelectionReady => _selection is { IsCompletedSuccessfully: true };

    internal static void PrepareSelection()
    {
        if (_selection is { IsCompleted: false }) return;
        _selection = Task.Run(Loader());
    }

    internal static ContentDatabase Selection =>
        (_selection ??= Task.FromResult(Load())).GetAwaiter().GetResult();

    // No permanent directory cache. The next title visit can pick up edited packs.
    // A load or a campaign battle already has the database of its living world.
    internal static ContentDatabase StartScene(ContentDatabase? current)
    {
        var selected = _selection;
        _selection = null;
        return current ?? selected?.GetAwaiter().GetResult() ?? Load();
    }

    private static string Resolve()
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
