using Godot;
using System.Collections.Concurrent;
using System.Globalization;

namespace Hanul.Client;

public partial class TouchDeck
{
    private readonly ConcurrentQueue<string> _streamInput = new();
    private int _streamHeight = 720;
    private volatile bool _remoteEnded;
    private bool _firstPlate;

    // Avoid replacing the browser's loading screen with the engine splash.
    private void FirstPlate()
    {
        if (!PhoneStream || _firstPlate) return;
        _firstPlate = true;
        RenderingServer.FramePostDraw += ReadyToStream;
    }

    private void ReadyToStream()
    {
        RenderingServer.FramePostDraw -= ReadyToStream;
        GD.Print("Phone frame ready");
    }

    // Only the private, desktop phone host passes --phone-stream. Its child has a
    // dedicated stdin pipe. There is no game socket, network listener or shell.
    private void ConnectStream()
    {
#if !GODOT_ANDROID && !GODOT_IOS
        var thread = new Thread(() =>
        {
            using var source = new StreamReader(Console.OpenStandardInput());
            try
            {
                while (!_remoteEnded && source.ReadLine() is { } line)
                {
                    // Taps made while the world loads belong to the loading
                    // page. Never replay them over the next scene's buttons.
                    if (_busy && line.Length > 1 && line[1] == ' ') continue;
                    if (_streamInput.Count >= 512) { _streamInput.Clear(); _streamInput.Enqueue("reset"); }
                    else if (line.Length <= 72) _streamInput.Enqueue(line);
                }
            }
            catch (IOException) { }
            _streamInput.Enqueue("reset");
        }) { IsBackground = true, Name = "Hanul Touch" };
        thread.Start();
#endif
    }

    private void ReadStream()
    {
        for (int i = 0; i < 128 && _streamInput.TryDequeue(out string? line); i++)
        {
            if (line.StartsWith("name ", StringComparison.Ordinal) && _editor is { } edit)
            {
                string value = line[5..].Trim();
                if (value.Length <= (edit.Field < 2 ? 16 : 48)) AcceptText(value);
                else CloseName();
                continue;
            }
            if (line == "cancel-name") { CloseName(); continue; }
            if (line == "reset") { ResetInput(); continue; }
            if (line == "back") { if (IsInstanceValid(_scene)) PhoneBack(); continue; }
            string[] t = line.Split(' ');
            if (t.Length == 2 && t[0] == "size" && int.TryParse(t[1], out int height))
            {
                height = Mathf.Clamp(height, 556, 800);
                if (_streamHeight != height) { _streamHeight = height; SizePortrait(); }
            }
            if (t.Length != 4 || t[0].Length != 1 || !int.TryParse(t[1], out int id) || id is < 0 or > 15 ||
                !float.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(t[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
                !float.IsFinite(x) || !float.IsFinite(y)) continue;
            TouchPoint(id,t[0][0],new(Mathf.Clamp(x,0,360),Mathf.Clamp(y,0,_streamHeight)));
        }
    }
}
