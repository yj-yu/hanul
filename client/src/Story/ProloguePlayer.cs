using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The opening of a new game: painted panels of the world, the player's land and (in the hero's mode) the road,
/// each with a slow pan, a caption and its words typed out. Click or Space goes on, the buttons go back or skip.
/// </summary>
public partial class ProloguePlayer : Control
{
    private const int ViewWidth = 640;
    private const int ViewHeight = 360;
    private const float CharsPerSecond = 38f;
    private const float PanSeconds = 9f;

    private readonly List<ProloguePanel> _panels = new();
    private int _year = Hanul.Sim.Campaign.CampaignWorld.FirstStrifeYear;
    private readonly Dictionary<string, Texture2D?> _scenes = new();
    // Only a fresh traveller has a live view. Other stories and replays
    // keep the illustrated plates, including custom content packs.
    internal Func<int, (Texture2D? View, Material? Colour)>? RoadView { get; set; }
    private Func<bool>? _prepareRoad;
    private bool _roadFrameDrawn;
    internal Func<bool>? PrepareRoad
    {
        get => _prepareRoad;
        set
        {
            if (_prepareRoad != null) RenderingServer.FramePostDraw -= RoadFrameDrawn;
            _prepareRoad = value;
            _roadFrameDrawn = false;
            if (value != null) RenderingServer.FramePostDraw += RoadFrameDrawn;
        }
    }

    // Manual draws can leave Engine.GetFramesDrawn() unchanged. Give the
    // whole prologue one preparation step per completed, visible picture.
    private void RoadFrameDrawn() => _roadFrameDrawn = IsVisibleInTree();

    // Several presses can arrive together after an expensive first draw.
    // Keep this separate from road preparation, which ends before the last choice.
    private bool _awaitingPanelDraw;

    private void PanelDrawn()
    {
        if (IsVisibleInTree()) EndPanelWatch();
    }

    private void EndPanelWatch()
    {
        if (!_awaitingPanelDraw) return;
        RenderingServer.FramePostDraw -= PanelDrawn;
        _awaitingPanelDraw = false;
    }

    public override void _ExitTree()
    {
        EndPanelWatch();
        PrepareRoad = null;
    }

    internal Action<int, float>? RoadMotion { get; set; }
    internal Action? RoadClosed { get; set; }
    internal Rect2 RoadFrame { get; set; }
    private bool _onRoad;
    private int _roadShot;
    private int _index;
    private float _typed;
    private float _shown;
    private TextureRect? _picture;
    private TextureRect? _previous;
    private Label? _caption;
    private ColorRect? _captionRule;
    private Tween? _transition;
    private Label? _text;
    private Label? _count;
    private Button? _back;
    private Button? _next;
    private Button? _skip;

    /// <summary>Raised once when the last panel is passed or the prologue is skipped.</summary>
    public event Action? Finished;

    /// <summary>Whether the prologue is playing.</summary>
    public bool Playing => Visible;

    // The phone reader shows the complete page, including the same first-road
    // choices. Keep Step's frame fence so a tap cannot skip a new painting.
    internal Texture2D? PhonePicture => _picture?.Texture;
    internal string PhoneText => _text?.Text ?? "";
    internal string PhoneCaption => _caption?.Text ?? "";
    internal string PhonePage => _count?.Text ?? "";
    internal string PhoneNext => _next?.Text ?? "";
    internal bool PhoneHasBack => _back is { Disabled: false };
    internal bool PhoneLastPage => _index == _panels.Count - 1 && !FirstNight;
    internal bool PhoneCanSkip => _skip is { Visible: true };
    internal string? PhoneGate => _gateMark?.Text;
    internal string? PhoneWay => _wayMark?.Text;
    internal void PhoneTurn(int by) => Step(by);
    internal void PhoneSkip() { if (PhoneCanSkip) Finish(); }
    internal void TakeRoad(bool gate) => ChooseFirstRoad(gate ? _gateMark : _wayMark);

    /// <summary>Plays the panels from one of them (0 for the start).</summary>
    public void Play(IReadOnlyList<ProloguePanel> panels, int from = 0, int year = Hanul.Sim.Campaign.CampaignWorld.FirstStrifeYear)
    {
        _year = year;
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Count == 0)
        {
            PrepareRoad = null;
            Finished?.Invoke();
            return;
        }

        _panels.Clear();
        _selectedRoad = default;
        _panels.AddRange(panels);
        if (_picture is null)
        {
            Build();
        }

        Visible = true;
        GameAudio.Play("bookOpen", -8f, 100);
        ShowPanel(Math.Clamp(from, 0, _panels.Count - 1), instant: true);
    }

    private void Build()
    {
        Position = Vector2.Zero;
        Size = new Vector2(ViewWidth, ViewHeight);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Size = Size, Color = UiPalette.Void, MouseFilter = MouseFilterEnum.Ignore });
        _previous = NewPicture();
        AddChild(_previous);
        _picture = NewPicture();
        AddChild(_picture);

        // Keep the art visible behind the chapter, with a deeper gradient where the body text sits.
        var fade = new TextureRect
        {
            Position = new Vector2(0, 180),
            Size = new Vector2(ViewWidth, 180),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient
                {
                    Colors = [new Color(UiPalette.Void, 0f), new Color(UiPalette.Void, 0.78f), UiPalette.Void],
                    Offsets = [0f, 0.47f, 0.86f],
                },
                FillFrom = new Vector2(0, 0),
                FillTo = new Vector2(0, 1),
                Width = 4,
                Height = 64,
            },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(fade);

        _caption = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(38, 225),
            new Vector2(560, 24), UiPalette.GoldHi);
        _caption.AddThemeFontSizeOverride("font_size", 19);
        AddChild(_caption);
        _captionRule = new ColorRect
        {
            Position = new Vector2(40, 252), Size = new Vector2(54, 1),
            Color = UiPalette.GoldLo, MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_captionRule);

        _text = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(40, 262), new Vector2(560, 62), UiPalette.Cream);
        _text.AddThemeConstantOverride("line_spacing", 3);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        AddChild(_text);

        _skip = Widgets.Button(Loc.T("건너뛰기"), new Vector2(36, 318), new Vector2(76, 20), small: true);
        _skip.Pressed += Finish;
        AddChild(_skip);
        _count = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(270, 325), new Vector2(100, 12), align: HorizontalAlignment.Center);
        AddChild(_count);
        _back = Widgets.Button(Loc.T("이전"), new Vector2(446, 318), new Vector2(66, 20), small: true);
        _back.Pressed += () => Step(-1);
        AddChild(_back);
        _next = Widgets.Button(Loc.T("다음"), new Vector2(518, 318), new Vector2(86, 20), primary: true);
        _next.Pressed += () => Advance();
        AddChild(_next);
    }

    private static TextureRect NewPicture() => new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.Scale,
        TextureFilter = TextureFilterEnum.Nearest,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private Texture2D? Scene(string name)
    {
        if (_scenes.TryGetValue(name, out Texture2D? cached))
        {
            return cached;
        }

        string? keyArt = name switch
        {
            "nine_stars" => KeyArt.Stars,
            "old_towers" => KeyArt.SilentTowers,
            "heavenspire" => KeyArt.HeavenspireRaised,
            "black_moon" => KeyArt.Eclipse,
            "seven_lands" => KeyArt.Claimants,
            "strife" => KeyArt.Strife,
            "road" => KeyArt.Road,
            _ => null,
        };
        string path = $"res://assets/story/{name}.png";
        Texture2D? texture = (keyArt is not null ? KeyArt.Load(keyArt) : null) ?? KeyArt.Load(path);
        if (texture is null)
        {
            GD.PushWarning($"Missing story scene {path}");
        }

        _scenes[name] = texture;
        return texture;
    }

    private void ShowPanel(int index, bool instant)
    {
        // Let the input that changed the page paint it first. A single
        // completed frame is enough, even when the reader advances quickly.
        _roadFrameDrawn = false;
        _index = index;
        ProloguePanel panel = _panels[index];
        int shot = index == _homePanel ? 0
            : panel.Scene switch { "road" => 1, "road_inn" => 2, _ => -1 };
        if (_traveller != null && _onRoad && _roadShot == 2)
        {
            // Both pages share this camera. Complete an interrupted reveal
            // before placing the choices, without restarting the actors.
            _transition?.Kill();
            _picture!.Modulate = Colors.White;
            ClearPrevious();
        }
        else SetPicture(panel, shot, instant || (_traveller != null && shot == 2));
        _pendingBeacon = index == _beaconPanel && !StillCamera;
        _shown = 0f;
        _typed = UiFx.Still ? 9999f : 0f;
        _text!.Text = SagaText.Prologue(panel.Text.Local(), _year);
        _text.VisibleCharacters = UiFx.Still ? -1 : 0;
        string caption = panel.Caption is { } c ? SagaText.Prologue(c.Local(), _year) : string.Empty;
        if (_onRoad && index == _homePanel)
            caption = string.IsNullOrEmpty(_home) || _home == _homeland ? _homeland : $"{_home}, {_homeland}";
        _caption!.Text = caption;
        _caption.Visible = caption.Length > 0;
        _captionRule!.Visible = _caption.Visible;
        _count!.Text = _traveller == null ? $"{index + 1} / {_panels.Count}" : FirstNight ? "1 / 2" : "2 / 2";
        _back!.Disabled = index == 0;
        _back.Text = Loc.T("이전");
        _next!.Text = index == _panels.Count - 1 ? Loc.T("시작") : Loc.T("다음");
        if (FirstNight) ShowFirstNight();
        ShowFirstRoad();
        Pan(StillCamera ? 0.5f : 0f);
        if (!_awaitingPanelDraw && DisplayServer.GetName() != "headless")
        {
            _awaitingPanelDraw = true;
            RenderingServer.FramePostDraw += PanelDrawn;
        }
    }

    private bool _pendingBeacon;

    private void ClearPrevious()
    {
        _previous!.Texture = null;
        if (_hometown == null) return;
        _hometown.Hide();
        _hometown.QueueFree();
        _hometown = null;
    }

    private void SetPicture(ProloguePanel panel, int shot, bool instant)
    {
        bool wasOnRoad = _onRoad;
        var landscape = shot >= 0 ? RoadView?.Invoke(shot) : null;
        if (landscape?.View == null && (shot == 3 || (FirstNight && _hometown != null))) return;
        _roadShot = shot;
        _onRoad = landscape?.View != null;
        if (wasOnRoad && !_onRoad) RoadClosed?.Invoke();
        if (_onRoad) PrepareRoad = null;
        Texture2D? next = landscape?.View ?? Scene(panel.Scene);
        _transition?.Kill();
        _previous!.Modulate = Colors.White;
        if (!instant && !UiFx.Still && next is not null
            && (_picture!.Texture != null || (_hometown != null && !StillCamera))
            && !(wasOnRoad && _onRoad))
        {
            // Hold the last real valley frame under the reveal. Never drive
            // two moving landscapes while the field takes over.
            if (_hometown != null) _hometown.ProcessMode = ProcessModeEnum.Disabled;
            // Keep the previous plate opaque behind the incoming one, so the backdrop cannot flash through.
            if (_picture!.Modulate.A >= 0.5f || _previous!.Texture is null)
            {
                _previous!.Texture = _picture.Texture;
                _previous.Material = _picture.Material;
                _previous.TextureFilter = _picture.TextureFilter;
                _previous.Position = _picture.Position;
                _previous.Size = _picture.Size;
            }
            _picture.Modulate = new Color(1f, 1f, 1f, 0f);
            _transition = CreateTween();
            _transition.TweenProperty(_picture, "modulate:a", 1f, 0.46).SetTrans(Tween.TransitionType.Sine);
            _transition.TweenCallback(Callable.From(ClearPrevious));
        }
        else
        {
            _picture!.Modulate = Colors.White;
            ClearPrevious();
        }

        _picture.Texture = next;
        _picture.Material = _onRoad ? landscape?.Colour : null;
        if (_onRoad)
        {
            // The same viewport, pixel sampling, projection and foot position
            // that take over when the player closes the last page.
            _picture.TextureFilter = TextureFilterEnum.Linear;
            _picture.Position = RoadFrame.Position;
            _picture.Size = RoadFrame.Size;
        }
        else
        {
            _picture.TextureFilter = next?.GetWidth() > ViewWidth ? TextureFilterEnum.Linear : TextureFilterEnum.Nearest;
            float aspect = next is null ? ViewWidth / (float)ViewHeight : next.GetWidth() / (float)next.GetHeight();
            float width = Mathf.Max(ViewWidth + 40f, aspect * 330f);
            _picture.Size = new Vector2(width, width / aspect);
        }
    }

    private static bool StillCamera => UiFx.Still || GameOptions.LowGraphics || GameOptions.ReduceCameraMotion;

    /// <summary>Lays the picture a little larger than the screen and slides it across over the panel's time.</summary>
    private void Pan(float t)
    {
        if (_onRoad || _picture?.Texture == null) return;
        float slack = _picture!.Size.X - ViewWidth;
        // Even panels drift right to left, odd ones left to right, so a run of them reads as one long scroll.
        float x = _index % 2 == 0 ? -slack * t : -slack * (1f - t);
        _picture.Position = new Vector2(Mathf.Round(x), Mathf.Round(-8f - 6f * t));
    }

    public override void _Process(double delta)
    {
        if (!Visible || _panels.Count == 0)
        {
            return;
        }

        _shown += (float)delta;
        if (_roadFrameDrawn && PrepareRoad is { } prepare)
        {
            _roadFrameDrawn = false;
            try
            {
                if (prepare()) PrepareRoad = null;
            }
            catch
            {
                PrepareRoad = null;
                throw;
            }
        }
        // Preserve the painted ridges for the first sentence. The last
        // question can already be looking down at the settlement. Never
        // retype a line, claim an extra click or wait for the landscape.
        if (_pendingBeacon && _shown >= Math.Max(1.6f, _text!.GetTotalCharacterCount() * .75f / CharsPerSecond))
        {
            _pendingBeacon = false;
            if (!StillCamera) SetPicture(_panels[_index], 3, instant: false);
        }
        if (_onRoad) RoadMotion?.Invoke(_roadShot, (float)delta);
        else if (!StillCamera) Pan(Math.Min(1f, _shown / PanSeconds));
        if (_text!.VisibleCharacters >= 0)
        {
            _typed += (float)delta * CharsPerSecond;
            int total = _text.GetTotalCharacterCount();
            _text.VisibleCharacters = (int)_typed >= total ? -1 : (int)_typed;
        }
    }

    /// <summary>Finishes the typing first, then goes on to the next panel.</summary>
    private void Advance()
    {
        if (_text!.VisibleCharacters >= 0)
        {
            // Give a completed line the same priority as a page turn.
            _roadFrameDrawn = false;
            _text.VisibleCharacters = -1;
            return;
        }

        Step(1);
    }

    private void Step(int by)
    {
        // Finishing the sentence and an explicit Skip still work immediately.
        if (_awaitingPanelDraw) return;
        int next = _index + by;
        if (_traveller != null)
        {
            if (by < 0)
            {
                if (FirstNight) _traveller = null;
                next = 0;
            }
            else if (FirstNight) next = _panels.Count - 1;
        }
        if (next < 0)
        {
            return;
        }

        if (next >= _panels.Count)
        {
            Finish();
            return;
        }

        GameAudio.Play("bookFlip1", -10f, 100);
        ShowPanel(next, instant: false);
    }

    private void Finish()
    {
        if (!Visible)
        {
            return;
        }

        EndPanelWatch();
        _transition?.Kill();
        _transition = null;
        ClearPrevious();
        _picture!.Texture = null;
        _pendingBeacon = false;
        _scenes.Clear();
        HideFirstRoad();
        _traveller = null;
        _firstField = null;
        _homePanel = _beaconPanel = -1;
        PrepareRoad = null;
        RoadClosed?.Invoke();
        _onRoad = false;
        RoadView = null;
        RoadClosed = null;
        RoadMotion = null;
        _previous!.Material = _picture.Material = null;
        Visible = false;
        GameAudio.Play("bookClose", -8f, 100);
        Finished?.Invoke();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && _roadMarks is { Visible: true })
        {
            AimFirstRoad(motion.Position);
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            // A click on the previous picture cannot pick an unseen destination.
            if (_awaitingPanelDraw || !ChooseFirstRoad(FirstRoadAt(click.Position),
                GetGlobalTransformWithCanvas() * click.Position)) Advance();
            AcceptEvent();
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            Step(-1);
            AcceptEvent();
        }
    }

    /// <summary>Keys while it plays; every key is the prologue's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (key is { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false,
            ShiftPressed: false, MetaPressed: false, Keycode: Key.E or Key.B }
            && ChooseFirstRoad(key.Keycode == Key.E ? _gateMark : _wayMark)) return true;

        switch (key.Keycode)
        {
            case Key.Space or Key.Enter or Key.KpEnter or Key.Right or Key.D:
                Advance();
                break;
            case Key.Left or Key.A or Key.Backspace:
                Step(-1);
                break;
            case Key.Escape:
                Finish();
                break;
        }

        return true;
    }
}
