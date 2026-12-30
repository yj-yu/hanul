using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
#if !GODOT_MOBILE
using Hanul.Sense;
#endif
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

    // The session outlives individual campaigns. Only the main thread starts
    // jobs and handles root exit. Workers never wait on the Godot main loop.
    private static readonly CancellationTokenSource SenseExit = new();
    private static Task _senseJobs = Task.CompletedTask;
#if !GODOT_MOBILE
    private static SenseTransformer? _senseSession;
#endif
    private static Task<CachedEncoder?>? _encoder;
    private Task<(ActionSearch Search, FreeTalk Talk)?>? _deep;

    /// <summary>Whether the transformer answers typed words now (otherwise the table does).</summary>
    public bool SenseIsDeep => DeepSense is not null;

    private (ActionSearch Search, FreeTalk Talk)? DeepSense => _deep is { IsCompletedSuccessfully: true } task ? task.Result : null;

    /// <summary>Starts opening the transformer and building this run's search and talk on it, off the main thread.</summary>
    public void WarmSense()
    {
        if (_deep is not null || SenseExit.IsCancellationRequested)
        {
            return;
        }

        string cache = ProjectSettings.GlobalizePath(CachePath);
        CancellationToken stop = SenseExit.Token;
        if (_encoder is null)
        {
            if (Engine.GetMainLoop() is not SceneTree tree)
            {
                return;
            }

            tree.Root.TreeExiting += CloseSense;
            _encoder = TrackSense(OpenEncoder(cache, stop));
        }

        Task<CachedEncoder?> encoder = _encoder;
        WarmMeanings(encoder, cache, stop);
        ActionCatalog catalog = Advisor.Catalog;
        var loadTopics = ContentPaths.TopicLoader();
        _deep = TrackSense(Task.Run<(ActionSearch, FreeTalk)?>(async () =>
        {
            if (await encoder.ConfigureAwait(false) is not { } model)
            {
                return null;
            }

            stop.ThrowIfCancellationRequested();
            var search = new ActionSearch(catalog, model);
            stop.ThrowIfCancellationRequested();
            FreeTalk talk = FreeTalk.For(loadTopics(), model);
            SaveCache(model, cache, stop);
            return (search, talk);
        }, stop));
    }

    // A second campaign may already be warming while an earlier one drains.
    // The non-generic join keeps no results from completed searches.
    private static Task<T> TrackSense<T>(Task<T> job)
    {
        _senseJobs = Task.WhenAll(_senseJobs, job);
        return job;
    }

    private static void CloseSense()
    {
        if (SenseExit.IsCancellationRequested)
        {
            return;
        }

        SenseExit.Cancel();
        // Let the current native batch and any cache rename finish before
        // releasing ONNX. A timed wait could unload it under a live Run.
        try
        {
            _senseJobs.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // Expected when quitting during the first search or conversation.
        }
        catch (Exception e)
        {
            GD.PushWarning($"sentence transformer stopped with an error: {e.Message}");
        }
        finally
        {
            _encoder = null;
#if !GODOT_MOBILE
            _senseSession?.Dispose();
            _senseSession = null;
#endif
            SenseExit.Dispose();
        }
    }

    private static Task<CachedEncoder?> OpenEncoder(string cache, CancellationToken stop)
    {
#if GODOT_MOBILE
        // Use the offline sense.bin table. Desktop ONNX binaries cannot run on the phone.
        return Task.FromResult<CachedEncoder?>(null);
#else
        if (!Godot.FileAccess.FileExists(ModelPath) || !Godot.FileAccess.FileExists(VocabPath))
        {
            return Task.FromResult<CachedEncoder?>(null);
        }

        int threads = Math.Clamp(System.Environment.ProcessorCount / 2, 1, 4);
        return Task.Run<CachedEncoder?>(() =>
        {
            try
            {
                byte[] model = Godot.FileAccess.GetFileAsBytes(ModelPath);
                stop.ThrowIfCancellationRequested();
                byte[] vocab = Godot.FileAccess.GetFileAsBytes(VocabPath);
                _senseSession = SenseTransformer.Load(model, vocab, threads, stop);
                stop.ThrowIfCancellationRequested();
                var encoder = new CachedEncoder(_senseSession);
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
                _senseSession?.Dispose();
                _senseSession = null;
                stop.ThrowIfCancellationRequested();
                GD.PushWarning($"sentence transformer not available, the word table answers instead: {e.Message}");
                return null;
            }
        }, stop);
#endif
    }

    private static readonly object CacheGate = new();

    private static void SaveCache(CachedEncoder encoder, string path, CancellationToken stop)
    {
        lock (CacheGate)
        {
            stop.ThrowIfCancellationRequested();
            SaveCacheLocked(encoder, path);
        }
    }

    private static void SaveCacheLocked(CachedEncoder encoder, string path)
    {
        if (!encoder.Changed)
        {
            return;
        }

        try
        {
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
