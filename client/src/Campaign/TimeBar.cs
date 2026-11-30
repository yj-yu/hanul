using System;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;

namespace Hanul.Client.Campaign;

/// <summary>
/// The time bar in the top right of every campaign screen (map, town, fields, manor): the era year, the month and
/// day, the hour with the day's progress under it, five speed buttons (pause and 1 to 4) and, while time stands
/// still, why. It reads the run's world clock each frame and only asks it to change when clicked.
/// </summary>
public sealed partial class TimeBar : Control
{
    public const int BarWidth = 128;
    public const int BarHeight = 50;
    private const int ButtonWidth = 22;
    private const int ButtonHeight = 11;
    private const int ButtonY = 28;

    private StyleBox? _box;
    private Label? _year;
    private Label? _day;
    private Label? _hour;
    private Label? _status;
    private WorldClock? _clock;
    private double _progress;
    private int _hourNow;
    private int _seenStops;
    private float _flash;
    private int _hover = -1;

    /// <summary>Raised with 0 for pause or the speed 1 to 4 when a button is clicked.</summary>
    public event Action<int>? LevelPicked;

    public override void _Ready()
    {
        Size = new Vector2(BarWidth, BarHeight);
        MouseFilter = MouseFilterEnum.Stop;
        _box = UiKit.Box("panel_title", alpha: 0.97f);
        _year = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(7, 3), new Vector2(60, 11));
        _year.ClipText = true;
        AddChild(_year);
        _hour = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(BarWidth - 52, 3), new Vector2(45, 11), UiPalette.Cream, HorizontalAlignment.Right);
        AddChild(_hour);
        _day = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(7, 11), new Vector2(BarWidth - 14, 12), UiPalette.GoldHi);
        _day.ClipText = true;
        AddChild(_day);
        _status = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(7, 39), new Vector2(BarWidth - 14, 10));
        _status.ClipText = true;
        AddChild(_status);
        MouseExited += () => { _hover = -1; QueueRedraw(); };
    }

    /// <summary>Shows the clock and the date; called every frame by the campaign scene.</summary>
    public void Show(WorldClock clock, WorldDate date, double dayProgress, string era, string stopLine, bool sleeping, bool fightingElsewhere, float delta)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _progress = dayProgress;
        _hourNow = date.Hour;
        Set(_year, TimeText.YearName(date));
        Set(_day, TimeText.DayName(date));
        Set(_hour, $"{TimeText.DayPart(date.Hour)} {TimeText.HourName(date)}");

        string status = TimeText.HeldBy(clock);
        Color tone = clock.LastStop != AutoPauseKind.None ? UiPalette.Vermilion : UiPalette.Muted;
        if (status.Length == 0)
        {
            int level = clock.ActiveLevel;
            status = sleeping && level > clock.Level ? Loc.T("잠든 사이 밤이 간다")
                : fightingElsewhere ? Loc.T("먼 곳의 전투를 치르는 중")
                : clock.Lag > 0.34 ? Loc.F("{0} · 컴퓨터가 따라가는 만큼", TimeText.LevelName(level))
                : $"{TimeText.LevelName(level)} · {TimeText.DayLength(level)}";
            tone = UiPalette.CreamLo;
        }

        Set(_status, status);
        _status!.AddThemeColorOverride("font_color", tone);
        if (clock.Stops != _seenStops)
        {
            // The clock stopped by itself: the bar flashes so the eye goes to it.
            _seenStops = clock.Stops;
            _flash = 1.2f;
            GameAudio.Play("bookOpen", -12f, 100);
        }

        _flash = Math.Max(0f, _flash - delta);
        TooltipText = Tooltip(era, stopLine);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            int over = ButtonAt(motion.Position);
            if (over != _hover)
            {
                _hover = over;
                QueueRedraw();
            }

            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && ButtonAt(click.Position) is >= 0 and var button)
        {
            LevelPicked?.Invoke(button);
            GameAudio.Play("select_001", -12f, 150);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        if (_box is not null)
        {
            // The panel is drawn here rather than as a child so the buttons below paint over it.
            DrawStyleBox(_box, new Rect2(Vector2.Zero, Size));
        }

        if (_clock is null)
        {
            return;
        }

        // The day's progress: night blue to day gold, with a mark for the sun.
        var track = new Rect2(7, 25, BarWidth - 14, 1);
        DrawRect(track, new Color(UiPalette.Line, 0.9f));
        float sun = (float)(track.Size.X * _progress);
        bool day = _hourNow is >= 6 and < 19;
        DrawRect(new Rect2(track.Position, new Vector2(sun, 1)), day ? UiPalette.Gold : UiPalette.Sky);
        DrawCircle(new Vector2(track.Position.X + sun, track.Position.Y + 0.5f), 1.6f, day ? UiPalette.GoldHi : UiPalette.Cream);

        bool paused = !_clock.Running;
        for (int b = 0; b <= WorldClock.Levels; b++)
        {
            Rect2 box = ButtonRect(b);
            bool on = b == 0 ? _clock.PlayerPaused : !_clock.PlayerPaused && b == _clock.Level;
            bool hurried = b > 0 && b == _clock.ActiveLevel && b != _clock.Level && !paused;
            Color fill = on ? (b == 0 ? new Color(UiPalette.Vermilion, 0.85f) : UiPalette.Gold) : _hover == b ? UiPalette.CardHi : UiPalette.Card;
            DrawRect(box, fill);
            DrawRect(box, hurried ? UiPalette.Sky : new Color(UiPalette.Line, 0.9f), filled: false, width: 1f);
            Color glyph = on ? UiPalette.OnGold : UiPalette.Cream;
            Vector2 mid = box.GetCenter();
            if (b == 0)
            {
                DrawRect(new Rect2(mid.X - 3, mid.Y - 3, 2, 6), glyph);
                DrawRect(new Rect2(mid.X + 1, mid.Y - 3, 2, 6), glyph);
                continue;
            }

            int arrows = Math.Min(b, 3);
            float width = arrows * 4f;
            for (int a = 0; a < arrows; a++)
            {
                float x = mid.X - width / 2 + a * 4f;
                DrawColoredPolygon(new[] { new Vector2(x, mid.Y - 3), new Vector2(x + 4, mid.Y), new Vector2(x, mid.Y + 3) }, glyph);
            }

            if (b == WorldClock.Levels)
            {
                // Fast-forward: a bar after the arrows.
                DrawRect(new Rect2(mid.X + width / 2, mid.Y - 3, 1, 6), glyph);
            }
        }

        if (_flash > 0f)
        {
            float a = 0.5f + 0.5f * Mathf.Sin(_flash * 12f);
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiPalette.Vermilion, 0.8f * a * Math.Min(1f, _flash)), filled: false, width: 2f);
        }
    }

    private static Rect2 ButtonRect(int button) => new(7 + button * (ButtonWidth + 1.5f), ButtonY, ButtonWidth, ButtonHeight);

    private static int ButtonAt(Vector2 at)
    {
        for (int b = 0; b <= WorldClock.Levels; b++)
        {
            if (ButtonRect(b).Grow(1).HasPoint(at))
            {
                return b;
            }
        }

        return -1;
    }

    private string Tooltip(string era, string stopLine)
    {
        var lines = new System.Text.StringBuilder();
        if (era.Length > 0)
        {
            lines.Append(era).Append('\n');
        }

        if (stopLine.Length > 0)
        {
            lines.Append(stopLine).Append('\n');
        }

        lines.Append(Loc.T("Space 멈춤·흐름 · 1 느리게 · 2 보통 · 3 빠르게 · 4 빨리감기"));
        lines.Append('\n').Append(Loc.T("무엇에 멈출지는 설정 → 시간 흐름에서 고른다"));
        return lines.ToString();
    }

    private static void Set(Label? label, string text)
    {
        if (label is not null && label.Text != text)
        {
            label.Text = text;
        }
    }
}
