using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Hanul.Sense;
using Hanul.Shared.Actions;
using Hanul.Shared.Sense;
using Hanul.Shared.Talk;

namespace Hanul.Client.Campaign;

/// <summary>
/// The sentence transformer behind typed understanding: opened once per game on a background thread, its vectors of the
/// content's fixed phrases kept in user://sense_cache.bin, and a run's action search and free talk rebuilt on it in the
/// background. Until it is warm (or when ONNX Runtime cannot run on this machine) the distilled table answers.
/// </summary>
public sealed partial class CampaignRun
{
    private const string ModelPath = "res://assets/sense/sense.onnx";
    private const string VocabPath = "res://assets/sense/sense.vocab";
    private const string CachePath = "user://sense_cache.bin";

    private static Task<CachedEncoder?>? _encoder;
    private Task<(ActionSearch Search, FreeTalk Talk)?>? _deep;

    /// <summary>Whether the transformer answers typed words now (otherwise the table does).</summary>
    public bool SenseIsDeep => DeepSense is not null;

    private (ActionSearch Search, FreeTalk Talk)? DeepSense => _deep is { IsCompletedSuccessfully: true } task ? task.Result : null;

    /// <summary>Starts opening the transformer and building this run's search and talk on it, off the main thread.</summary>
    public void WarmSense()
    {
        if (_deep is not null)
        {
            return;
        }

        _encoder ??= OpenEncoder();
        Task<CachedEncoder?> encoder = _encoder;
        WarmMeanings(encoder);
        ActionCatalog catalog = Advisor.Catalog;
        string content = ContentPaths.Resolve();
        _deep = Task.Run<(ActionSearch, FreeTalk)?>(async () =>
        {
            if (await encoder.ConfigureAwait(false) is not { } model)
            {
                return null;
            }

            var search = new ActionSearch(catalog, model);
            FreeTalk talk = FreeTalk.For(FreeTalk.LoadTopics(content), model);
            SaveCache(model);
            return (search, talk);
        });
    }

    private static Task<CachedEncoder?> OpenEncoder()
    {
        if (!Godot.FileAccess.FileExists(ModelPath) || !Godot.FileAccess.FileExists(VocabPath))
        {
            return Task.FromResult<CachedEncoder?>(null);
        }

        string cache = ProjectSettings.GlobalizePath(CachePath);
        int threads = Math.Clamp(System.Environment.ProcessorCount / 2, 1, 4);
        return Task.Run<CachedEncoder?>(() =>
        {
            try
            {
                byte[] model = Godot.FileAccess.GetFileAsBytes(ModelPath);
                byte[] vocab = Godot.FileAccess.GetFileAsBytes(VocabPath);
                var encoder = new CachedEncoder(SenseTransformer.Load(model, vocab, threads));
                if (File.Exists(cache))
                {
                    using FileStream stream = File.OpenRead(cache);
                    encoder.Load(stream);
                }

                return encoder;
            }
            catch (Exception e) when (e is DllNotFoundException or TypeInitializationException or InvalidDataException or IOException
                or EntryPointNotFoundException or BadImageFormatException or OutOfMemoryException
                or Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
            {
                GD.PushWarning($"sentence transformer not available, the word table answers instead: {e.Message}");
                return null;
            }
        });
    }

    private static readonly object CacheGate = new();

    private static void SaveCache(CachedEncoder encoder)
    {
        lock (CacheGate)
        {
            SaveCacheLocked(encoder);
        }
    }

    private static void SaveCacheLocked(CachedEncoder encoder)
    {
        if (!encoder.Changed)
        {
            return;
        }

        try
        {
            string path = ProjectSettings.GlobalizePath(CachePath);
            string temp = path + ".tmp";
            using (FileStream stream = File.Create(temp))
            {
                encoder.Save(stream);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch (IOException e)
        {
            GD.PushWarning($"sense cache not saved: {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            GD.PushWarning($"sense cache not saved: {e.Message}");
        }
    }
}
