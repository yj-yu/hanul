using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>
/// The first-war guide: a small card in the corner of the map that names one thing to try (pick an army, march,
/// pause, open the court, take a region, save) and ticks it off when the player has done it, so the controls are
/// learnt by playing rather than read from the help sheet. It shows once; finishing or skipping it is remembered
/// in user://settings.cfg [tutorial].
/// </summary>
public sealed partial class FirstSteps : Panel
{
    private const string SettingsPath = "user://settings.cfg";
    private const float W = 196;
    private const float H = 46;

    private readonly List<(string Text, Func<bool> Done)> _steps = new();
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

    /// <summary>True when the guide named <paramref name="key"/> was finished or skipped before.</summary>
    public static bool Seen(string key = "campaign")
    {
        var file = new ConfigFile();
        return file.Load(SettingsPath) == Error.Ok && (bool)file.GetValue("tutorial", key, false);
    }

    public void Add(string text, Func<bool> done) => _steps.Add((text, done));

    public override void _Ready()
    {
        Position = new Vector2(34, 50);
        Size = new Vector2(W, H);
        MouseFilter = MouseFilterEnum.Stop;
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
                Finish();
            }
        };
        AddChild(skip);
        Show(0);
        UiFx.SlideIn(this, new Vector2(-20, 0), 0.8, 0.4);
    }

    public override void _Process(double delta)
    {
        if (_finished || _at >= _steps.Count)
        {
            return;
        }

        if (_hold > 0)
        {
            // A ticked step stays on screen a moment so the player sees it land.
            _hold -= delta;
            if (_hold <= 0)
            {
                Show(_at + 1);
            }

            return;
        }

        if (_steps[_at].Done())
        {
            _text!.Text = "✓ " + _steps[_at].Text;
            _text.AddThemeColorOverride("font_color", UiPalette.Jade);
            GameAudio.Play("tick_001", -6f, 60);
            UiFx.Punch(this, 0.06f);
            _hold = 1.2;
        }
    }

    private void Show(int step)
    {
        _at = step;
        if (_at >= _steps.Count)
        {
            Finish();
            return;
        }

        _count!.Text = Loc.F("첫걸음 {0}/{1}", _at + 1, _steps.Count);
        _text!.Text = _steps[_at].Text;
        _text.AddThemeColorOverride("font_color", UiPalette.Cream);
    }

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        var file = new ConfigFile();
        file.Load(SettingsPath);
        file.SetValue("tutorial", Key, true);
        file.Save(SettingsPath);
        Tween fade = CreateTween();
        fade.TweenProperty(this, "modulate:a", 0f, 0.4);
        fade.TweenCallback(Callable.From(QueueFree));
    }
}
