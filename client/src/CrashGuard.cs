using System.IO;
using System.Text;
using System.Threading.Tasks;
using Godot;

namespace Hanul.Client;

/// <summary>
/// Keeps what a player needs for a bug report: every engine or script error of the run goes to
/// user://logs/errors.log with the build, the system and the graphics card at the top, an exception that would end the
/// process goes to user://logs/crash.log, and a marker file tells the next start that the last run never closed
/// cleanly, so the title can say so and point at the logs instead of the player guessing.
/// </summary>
public static partial class CrashGuard
{
    private const int MaxErrorsPerRun = 200;
    private static readonly object Gate = new();
    private static bool _installed;
    private static string _logDir = string.Empty;
    private static string _marker = string.Empty;
    private static int _errors;
    private static string? _sceneFailed;

    /// <summary>True when the previous run ended without closing (a crash, a kill, or power lost).</summary>
    public static bool PreviousRunEnded { get; private set; }

    /// <summary>Errors logged so far in this run.</summary>
    public static int ErrorsThisRun
    {
        get
        {
            lock (Gate)
            {
                return _errors;
            }
        }
    }

    /// <summary>The folder holding godot.log, errors.log and crash.log, as a path the system's file browser opens.</summary>
    public static string LogFolder => _logDir;

    public static void Install(SceneTree tree)
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        _logDir = ProjectSettings.GlobalizePath("user://logs");
        _marker = ProjectSettings.GlobalizePath("user://running.lock");
        try
        {
            Directory.CreateDirectory(_logDir);
            PreviousRunEnded = File.Exists(_marker);
            File.WriteAllText(_marker, $"{Version} {System.DateTime.UtcNow:O}\n");
            File.WriteAllText(ErrorsPath, Header());
        }
        catch (IOException ex)
        {
            GD.PushWarning($"Crash guard could not write its files: {ex.Message}");
        }
        catch (System.UnauthorizedAccessException ex)
        {
            GD.PushWarning($"Crash guard could not write its files: {ex.Message}");
        }

        // A normal quit takes the root out of the tree; a crash never gets that far, so the marker stays behind.
        tree.Root.TreeExiting += ClearMarker;
        System.AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject?.ToString() ?? "unknown");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Append(ErrorsPath, "[task] " + e.Exception);
            e.SetObserved();
        };
        OS.AddLogger(new ErrorLogger());
        tree.Root.CallDeferred(Node.MethodName.AddChild, new Watch());
    }

    /// <summary>Set when a screen threw while opening and the guard took the player back to the title.</summary>
    public static bool SceneFailedToOpen { get; private set; }

    /// <summary>Forgets the last run's crash (and a screen that failed to open) once the player has been told.</summary>
    public static void Acknowledge()
    {
        PreviousRunEnded = false;
        SceneFailedToOpen = false;
    }

    private static string ErrorsPath => Path.Combine(_logDir, "errors.log");

    private static string Version => $"v{ProjectSettings.GetSetting("application/config/version")}";

    private static string Header()
    {
        var text = new StringBuilder();
        text.Append("Heavenspire ").Append(Version).Append(" · ").Append(System.DateTime.UtcNow.ToString("O")).Append('\n');
        text.Append(OS.GetName()).Append(' ').Append(OS.GetVersion()).Append(" · ").Append(OS.GetProcessorName()).Append('\n');
        text.Append(RenderingServer.GetVideoAdapterVendor()).Append(' ').Append(RenderingServer.GetVideoAdapterName())
            .Append(" · ").Append(RenderingServer.GetCurrentRenderingDriverName()).Append('\n');
        text.Append("args: ").Append(string.Join(' ', OS.GetCmdlineUserArgs())).Append("\n\n");
        return text.ToString();
    }

    private static void Crash(string what)
    {
        Append(Path.Combine(_logDir, "crash.log"), $"{Version} {System.DateTime.UtcNow:O}\n{what}\n");
    }

    private static void ClearMarker()
    {
        try
        {
            File.Delete(_marker);
        }
        catch (IOException)
        {
            // Nothing to do: the next start will only show the notice once more.
        }
    }

    /// <summary>Appends with plain file IO: Godot's own file calls would log, and logging from the logger recurses.</summary>
    private static void Append(string path, string line)
    {
        lock (Gate)
        {
            try
            {
                File.AppendAllText(path, line.EndsWith('\n') ? line : line + "\n");
            }
            catch (IOException)
            {
            }
            catch (System.UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Receives the engine's error stream (C# exceptions caught in callbacks arrive here as errors too).</summary>
    private sealed partial class ErrorLogger : Logger
    {
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if (errorType == (int)ErrorType.Warning)
            {
                return;
            }

            lock (Gate)
            {
                _errors++;
                if (_errors > MaxErrorsPerRun)
                {
                    return;
                }
            }

            string message = string.IsNullOrEmpty(rationale) ? code : rationale;
            if (message.Contains("._Ready()", System.StringComparison.Ordinal))
            {
                // A screen that throws while it is built would leave the player on a black window.
                lock (Gate)
                {
                    _sceneFailed ??= message;
                }
            }

            Append(ErrorsPath, $"[{(ErrorType)errorType}] {message}\n    at {function} ({file}:{line})");
        }

        public override void _LogMessage(string message, bool error)
        {
        }
    }

    /// <summary>Watches on the main thread for a screen that failed to open and takes the player back to the title.</summary>
    private sealed partial class Watch : Node
    {
        public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

        public override void _Process(double delta)
        {
            string? failed;
            lock (Gate)
            {
                failed = _sceneFailed;
                _sceneFailed = null;
            }

            if (failed is null)
            {
                return;
            }

            string scene = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
            if (scene == Main.TitleScenePath || OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--map-screenshot", System.StringComparison.Ordinal) || a.StartsWith("--screenshot=", System.StringComparison.Ordinal) || a.StartsWith("--setup-screenshot", System.StringComparison.Ordinal)))
            {
                // The title itself failing has nowhere better to go, and a screenshot of that screen should fail as it is.
                return;
            }

            SceneFailedToOpen = true;
            GetTree().Paused = false;
            GetTree().ChangeSceneToFile(Main.TitleScenePath);
        }
    }
}
