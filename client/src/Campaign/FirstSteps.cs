using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>
/// The first-war guide: a small card in the corner of the map that names one thing to try (pick an army, march,
/// pause, open the court, take a region, save) and ticks it off when the player has done it, so the controls are
/// learnt by playing rather than read from the help sheet. Learned steps and completion are remembered separately
/// for the court and hero guides.
/// </summary>
public sealed partial class FirstSteps : Panel
{
    private const string SettingsPath = "user://settings.cfg";
    private const string CompletionSection = "tutorial";
    private const string ProgressSection = "tutorial_progress";
    private const float W = 196;
    private const float H = 46;

    private readonly List<(string Id, string Text, Func<bool> Done)> _steps = new();
    private readonly HashSet<string> _learned = new(StringComparer.Ordinal);
    private int _at;
    private Label? _count;
    private Label? _text;
    private double _hold;
    private bool _finished;

    internal bool Complete => _finished;
    internal string CurrentStep => _count?.Text ?? string.Empty;
    internal string CurrentInstruction => _text?.Text ?? string.Empty;

    /// <summary>Which guide this is ("campaign" for a ruler's war, "hero" for the hero's road); each is remembered apart.</summary>
    public string Key { get; init; } = "campaign";
    internal bool Replay { get; init; }

    /// <summary>True when the guide named <paramref name="key"/> was finished or skipped before.</summary>
    public static bool Seen(string key = "campaign")
    {
        using var file = new ConfigFile();
        return file.Load(SettingsPath) == Error.Ok && (bool)file.GetValue(CompletionSection, key, false);
    }

    internal void Add(string id, string text, Func<bool> done) => _steps.Add((id, text, done));

    internal static readonly Vector2 MapDock = new(352, 292);

    public override void _Ready()
    {
        Position = Key == "hero" ? MapDock : new Vector2(34, 50);
        Size = new Vector2(W, H);
        MouseFilter = MouseFilterEnum.Ignore;
        RestoreProgress();
        Widgets.Skin(this, "panel", 0.94f);
        _count = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 4), new Vector2(W - 40, 12), UiPalette.Gold);
        AddChild(_count);
        _text = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 17), new Vector2(W - 16, 26));
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_text);
        // A bare glyph rather than a kit button: the kit's lip would be taller than the card's first line.
        Label skip = Widgets.Text("✕", TextStyle.Small, new Vector2(W - 16, 3), new Vector2(12, 12), UiPalette.Muted, HorizontalAlignment.Center);
        skip.MouseFilter = MouseFilterEnum.Stop;
        skip.MouseDefaultCursorShape = CursorShape.PointingHand;
        skip.TooltipText = Loc.T("안내 건너뛰기");
        skip.MouseEntered += () => skip.AddThemeColorOverride("font_color", UiPalette.GoldHi);
        skip.MouseExited += () => skip.AddThemeColorOverride("font_color", UiPalette.Muted);
        skip.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                SaveProgress(complete: true);
                Finish();
            }
        };
        AddChild(skip);
        ShowNext();
        if (!_finished)
            UiFx.SlideIn(this, new Vector2(-20, 0), 0.8, 0.4);
    }

    public override void _Process(double delta)
    {
        if (_finished)
            return;

        if (_hold > 0)
        {
            // Give the current check mark time to settle before showing the next unlearned step.
            _hold -= delta;
            if (_hold <= 0)
                ShowNext();
        }

        RecordProgress();
    }

    internal void RecordProgress()
    {
        if (_finished)
            return;

        bool changed = false;
        foreach (var (id, _, done) in _steps)
        {
            if (!_learned.Contains(id) && done())
                changed |= _learned.Add(id);
        }

        if (!changed)
            return;

        SaveProgress(complete: _learned.Count == _steps.Count);
        if (_hold <= 0 && _learned.Contains(_steps[_at].Id))
        {
            _text!.Text = "✓ " + _steps[_at].Text;
            _text.AddThemeColorOverride("font_color", UiPalette.Jade);
            GameAudio.Play("tick_001", -6f, 60);
            UiFx.Punch(this, 0.06f);
            _hold = 1.2;
        }
    }

    private void ShowNext()
    {
        _at = _steps.FindIndex(step => !_learned.Contains(step.Id));
        if (_at < 0)
        {
            Finish();
            return;
        }

        _count!.Text = Loc.F("첫걸음 {0}/{1}", _at + 1, _steps.Count);
        _text!.Text = _steps[_at].Text;
        _text.AddThemeColorOverride("font_color", UiPalette.Cream);
    }

    private void RestoreProgress()
    {
        if (Replay)
            return;

        using var file = new ConfigFile();
        if (file.Load(SettingsPath) != Error.Ok)
            return;

        Variant value = file.GetValue(ProgressSection, Key, Array.Empty<string>());
        if (value.VariantType == Variant.Type.PackedStringArray)
        {
            string[] saved = value.AsStringArray();
            foreach (var step in _steps)
            {
                if (Array.IndexOf(saved, step.Id) >= 0)
                    _learned.Add(step.Id);
            }
        }
    }

    private void SaveProgress(bool complete)
    {
        if (Replay)
            return;

        using var file = new ConfigFile();
        file.Load(SettingsPath);
        file.SetValue(ProgressSection, Key, _steps.Where(step => _learned.Contains(step.Id)).Select(step => step.Id).ToArray());
        if (complete)
            file.SetValue(CompletionSection, Key, true);
        file.Save(SettingsPath);
    }

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;

        Tween fade = CreateTween();
        fade.TweenProperty(this, "modulate:a", 0f, 0.4);
        fade.TweenCallback(Callable.From(QueueFree));
    }
}
