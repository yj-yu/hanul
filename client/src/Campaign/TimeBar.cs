using System;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;

namespace Hanul.Client.Campaign;

/// <summary>
/// The time bar in the top right of every campaign screen (map, town, fields, manor): the era year, the month and
/// day, the hour with the day's progress under it, five speed buttons (pause and 1 to 4) and, while time stands
/// still, why. It reflects the run's world clock and only asks it to change when clicked.
/// </summary>
public sealed partial class TimeBar : Control
{
    public const int BarWidth = 128;
    public const int BarHeight = 56;
    private const int Edge = 7;
    private const int ButtonWidth = (BarWidth - 2 * Edge) / (WorldClock.Levels + 1);
    private const int ButtonInset = (BarWidth - ButtonWidth * (WorldClock.Levels + 1)) / 2;
    private const int ButtonHeight = 13;
    private const int ButtonY = 30;

    private StyleBox? _box;
    private StyleBox? _speedTray;
    private StyleBox? _buttonHoverBox;
    private StyleBox? _buttonActiveBox;
    private StyleBox? _buttonPacedBox;
    private GradientTexture1D? _daylightTrack;
    private Label? _year;
    private Label? _dayPart;
    private Label? _day;
    private Label? _hour;
    private long _shownMinute = -1;
    private Label? _status;
    private WorldClock? _clock;
    private double _progress;
    private double? _appointment;
    private int _seenStops;
    private float _flash;
    private int _hover = -1;
    private int _shownHover = -1;
    private Color? _statusTone;

    internal Rect2 CaptionBoundsIn(CanvasItem surface)
    {
        if (!IsVisibleInTree())
        {
            return default;
        }

        Transform2D local = surface.GetGlobalTransformWithCanvas().AffineInverse() * GetGlobalTransformWithCanvas();
        Vector2 start = local * Vector2.Zero;
        Rect2 bounds = new(start, local * Size - start);
        if (_stopCard is { Visible: true } card)
        {
            Vector2 corner = local * card.Position;
            bounds = bounds.Abs().Merge(new Rect2(corner, local * (card.Position + card.Size) - corner).Abs());
        }
        return bounds.Abs().Grow(3f);
    }

    internal bool NeedsRefresh => _flash > 0f || _hover != _shownHover;

    /// <summary>Raised with 0 for pause or the speed 1 to 4 when a button is clicked.</summary>
    public event Action<int>? LevelPicked;

    public override void _Ready()
    {
        Size = new Vector2(BarWidth, BarHeight);
        MouseFilter = MouseFilterEnum.Stop;
        _box = UiKit.Box("campaign_plate");
        _speedTray = UiTheme.Flat(UiTheme.Sunk, UiTheme.Hairline, UiTheme.RadiusSmall + 1);
        _buttonHoverBox = UiTheme.Flat(UiTheme.TintHover, Colors.Transparent, UiTheme.RadiusSmall, borderWidth: 0);
        _buttonActiveBox = UiTheme.Flat(UiTheme.AccentSoft, UiTheme.JourneyBrass, UiTheme.RadiusSmall);
        _buttonPacedBox = UiTheme.Flat(UiTheme.Surface, UiPalette.Sky, UiTheme.RadiusSmall);
        _daylightTrack = MakeDaylightTrack();
        const int hourWidth = 29;
        const int dayPartWidth = 35;
        _year = AddLine(TextStyle.Small, new Rect2(Edge, 2, BarWidth - 2 * Edge - dayPartWidth - UiTheme.Space2, 10),
            UiTheme.JourneySecondary);
        _dayPart = AddLine(TextStyle.Small, new Rect2(BarWidth - Edge - dayPartWidth, 2, dayPartWidth, 10), UiTheme.JourneySecondary,
            HorizontalAlignment.Right);
        _hour = AddLine(TextStyle.Body, new Rect2(BarWidth - Edge - hourWidth, 13, hourWidth, 15), UiPalette.Cream, HorizontalAlignment.Right);
        _hour.AddThemeFontOverride("font", PixelFont.Bold);
        _day = AddLine(TextStyle.Heading, new Rect2(Edge, 13, BarWidth - 2 * Edge - hourWidth - UiTheme.Space1, 15), UiPalette.GoldHi,
            fontSize: UiTheme.CampaignHeadingSize);
        _status = AddLine(TextStyle.Small, new Rect2(Edge, 44, BarWidth - 2 * Edge, 11), UiTheme.JourneySecondary,
            fontSize: UiTheme.JourneyDetailSize);
        BuildStopCard();
        MouseExited += () => { _hover = -1; QueueRedraw(); };

        Label AddLine(TextStyle style, Rect2 rect, Color color, HorizontalAlignment align = HorizontalAlignment.Left, int fontSize = 0)
        {
            Label label = Widgets.Text(string.Empty, style, rect.Position, color: color, align: align);
            if (fontSize > 0)
            {
                label.AddThemeFontSizeOverride("font_size", fontSize);
            }
            label.VerticalAlignment = VerticalAlignment.Center;
            label.ClipText = true;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.TextureFilter = TextureFilterEnum.Linear;
            label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
            AddChild(label);
            label.Size = rect.Size;
            return label;
        }
    }

    /// <summary>Shows a changed clock or date, or advances an active notification pulse.</summary>
    public void Show(WorldClock clock, WorldDate date, double dayProgress, string era, string stopLine, string localWait, bool sleeping,
        bool fightingElsewhere, bool storyShowing, float delta, double? appointment = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _progress = dayProgress;
        _appointment = appointment;
        Set(_year, TimeText.YearName(date));
        Set(_dayPart, TimeText.DayPart(date.Hour));
        string day = TimeText.DayName(date);
        if (_day!.Text != day)
        {
            _day.Text = day;
            int size = UiTheme.CampaignHeadingSize;
            while (size > UiTheme.JourneyDetailSize && PixelFont.Title.GetStringSize(day, fontSize: size).X > _day.Size.X)
            {
                size--;
            }

            _day.AddThemeFontSizeOverride("font_size", size);
        }
        // While rushing, keep the last legible minute until the next ten-minute
        // mark. Rounding it down on a change of speed would turn the clock back.
        long minute = (date.Day * 24L + date.Hour) * 60 + date.Minute;
        bool precise = !clock.Running || clock.TownWalk && clock.ActiveLevel == 1;
        if (minute != _shownMinute && (precise || minute < _shownMinute || _shownMinute < 0
            || minute / 10 != _shownMinute / 10))
        {
            Set(_hour, TimeText.HourName(date));
            _shownMinute = minute;
        }

        string status = TimeText.HeldBy(clock);
        Color tone = UiPalette.GoldHi;
        if (status.Length == 0)
        {
            int level = clock.ActiveLevel;
            status = sleeping && level > clock.Level ? Loc.T("잠든 사이 밤이 간다")
                : fightingElsewhere ? Loc.T("먼 곳의 전투를 치르는 중")
                : appointment.HasValue ? localWait
                : clock.Lag > 0.34 ? Loc.T("기기가 시간을 따라가는 중")
                : localWait.Length > 0 ? localWait
                : TimeText.LevelName(level);
            tone = UiPalette.CreamLo;
        }

        Set(_status, status);
        if (_statusTone != tone)
        {
            _status!.AddThemeColorOverride("font_color", tone);
            _statusTone = tone;
        }
        if (clock.Stops != _seenStops)
        {
            // The clock stopped by itself: the bar flashes so the eye goes to it.
            _seenStops = clock.Stops;
            _flash = 1.2f;
            GameAudio.Play("bookOpen", -12f, 100);
        }

        _flash = Math.Max(0f, _flash - delta);
        MouseFilter = storyShowing ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        TooltipText = storyShowing ? string.Empty : Tooltip(clock, era, status, stopLine, date);
        _shownHover = _hover;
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

        var track = new Rect2(Edge, 28, BarWidth - 2 * Edge, 1);
        DrawTextureRect(_daylightTrack!, track, tile: false);
        var now = new Vector2(track.Position.X + (float)(track.Size.X * _progress), track.Position.Y + 0.5f);
        if (_appointment is { } stop)
        {
            // The existing day track measures civil time. Keep both the
            // target and the moving sun legible even with motion reduced.
            float end = track.Position.X + (float)(track.Size.X * stop);
            DrawRect(new Rect2(now.X, track.Position.Y, Mathf.Max(0, end - now.X), 1), UiPalette.GoldHi);
            DrawRect(new Rect2(end - 1, track.Position.Y - 1.5f, 2, 4), UiPalette.GoldHi);
        }
        DrawCircle(now, 1.6f, UiPalette.Cream, antialiased: true);

        DrawStyleBox(_speedTray!, new Rect2(Edge, ButtonY, BarWidth - 2 * Edge, ButtonHeight));
        bool paused = !_clock.Running;
        for (int b = 0; b <= WorldClock.Levels; b++)
        {
            Rect2 box = ButtonRect(b);
            bool on = b == 0 ? paused : !paused && b == _clock.ActiveLevel;
            bool paced = b > 0 && b == _clock.Level && b != _clock.ActiveLevel && !paused;
            StyleBox? style = on ? _buttonActiveBox : paced ? _buttonPacedBox : _hover == b ? _buttonHoverBox : null;
            if (style is not null)
            {
                DrawStyleBox(style, box.Grow(-1f));
            }
            Color glyph = on ? UiPalette.GoldHi : UiPalette.Cream;
            Vector2 mid = box.GetCenter();
            if (b == 0)
            {
                if (_clock.PlayerPaused)
                {
                    DrawColoredPolygon(new[] { mid + new Vector2(-2, -3), mid + new Vector2(3, 0), mid + new Vector2(-2, 3) }, glyph);
                }
                else
                {
                    DrawRect(new Rect2(mid.X - 3, mid.Y - 3, 2, 6), glyph);
                    DrawRect(new Rect2(mid.X + 1, mid.Y - 3, 2, 6), glyph);
                }
                continue;
            }

            string number = b.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int fontSize = PixelFont.SmallSize;
            float width = PixelFont.Bold.GetStringSize(number, HorizontalAlignment.Left, -1, fontSize).X;
            float baseline = mid.Y + (PixelFont.Bold.GetAscent(fontSize) - PixelFont.Bold.GetDescent(fontSize)) / 2f;
            DrawString(PixelFont.Bold, new Vector2(MathF.Round(mid.X - width / 2f), MathF.Round(baseline)),
                number, fontSize: fontSize, modulate: glyph);
        }

        if (_flash > 0f)
        {
            float a = 0.5f + 0.5f * Mathf.Sin(_flash * 12f);
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiPalette.GoldHi, 0.8f * a * Math.Min(1f, _flash)), filled: false, width: 2f);
        }
    }

    private static GradientTexture1D MakeDaylightTrack()
    {
        // Sample the terrain's lighting curve into an ink-blue to brass timeline.
        const int hours = 24;
        var stops = new float[hours + 1];
        var colors = new Color[stops.Length];
        for (int hour = 0; hour <= hours; hour++)
        {
            stops[hour] = hour / (float)hours;
            Color light = Daylight.Tint(hour);
            colors[hour] = new Color(0.06f + 0.70f * light.R, 0.12f + 0.50f * light.G, 0.34f + 0.13f * light.B);
        }
        return new GradientTexture1D { Gradient = new Gradient { Offsets = stops, Colors = colors }, Width = 128 };
    }

    private static Rect2 ButtonRect(int button) => new(ButtonInset + button * ButtonWidth, ButtonY, ButtonWidth, ButtonHeight);

    private static int ButtonAt(Vector2 at)
    {
        for (int b = 0; b <= WorldClock.Levels; b++)
        {
            if (ButtonRect(b).HasPoint(at))
            {
                return b;
            }
        }

        return -1;
    }

    public override Control? _MakeCustomTooltip(string forText)
    {
        if (string.IsNullOrEmpty(forText))
        {
            return null;
        }

        string[] lines = forText.Split('\n');
        float width = 0f;
        for (int i = 0; i < lines.Length; i++)
        {
            Font font = i == 0 ? PixelFont.Bold : PixelFont.Small;
            width = Mathf.Max(width, font.GetStringSize(lines[i], fontSize: PixelFont.SmallSize).X);
        }
        width = Mathf.Clamp(Mathf.Ceil(width) + 2f, 76f, 144f);
        var contents = new VBoxContainer { CustomMinimumSize = new Vector2(width, 0f), MouseFilter = MouseFilterEnum.Ignore };
        contents.AddThemeConstantOverride("separation", 2);
        for (int i = 0; i < lines.Length; i++)
        {
            var label = Widgets.Text(lines[i], TextStyle.Small, Vector2.Zero, color: i == 0 ? UiPalette.GoldHi : UiPalette.Cream);
            if (i == 0)
            {
                label.AddThemeFontOverride("font", PixelFont.Bold);
            }
            label.CustomMinimumSize = new Vector2(width, 0f);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
            contents.AddChild(label);
        }
        return contents;
    }

    private string Tooltip(WorldClock clock, string era, string status, string stopLine, WorldDate date)
    {
        var lines = new System.Text.StringBuilder();
        if (_hover == 0)
        {
            lines.Append(clock.PlayerPaused ? Loc.T("시간 다시 흐르기") : Loc.T("시간 멈추기")).Append("  [Space]").Append('\n');
        }
        else if (_hover > 0)
        {
            lines.Append(TimeText.LevelName(_hover)).Append("  [").Append(_hover).Append("]\n")
                .Append(TimeText.DayLength(_hover, clock)).Append('\n');
        }
        if (era.Length > 0)
        {
            lines.Append(era).Append('\n');
        }

        lines.Append(TimeText.DayName(date)).Append('\n');
        lines.Append(_dayPart!.Text).Append(' ').Append(_hour!.Text).Append('\n');
        if (stopLine.Length > 0)
        {
            lines.Append(stopLine).Append('\n');
        }

        lines.Append(status);
        if (_hover < 0)
        {
            lines.Append('\n').Append(Loc.T("Space로 멈추거나 다시 흐르게 하고 1~4로 속도를 고른다"));
        }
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
