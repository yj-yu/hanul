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
    private int _index;
    private float _typed;
    private float _shown;
    private TextureRect? _picture;
    private TextureRect? _previous;
    private Label? _caption;
    private PanelContainer? _captionChip;
    private Label? _text;
    private Label? _count;
    private Button? _back;
    private Button? _next;

    /// <summary>Raised once when the last panel is passed or the prologue is skipped.</summary>
    public event Action? Finished;

    /// <summary>Whether the prologue is playing.</summary>
    public bool Playing => Visible;

    /// <summary>Plays the panels from one of them (0 for the start).</summary>
    public void Play(IReadOnlyList<ProloguePanel> panels, int from = 0, int year = Hanul.Sim.Campaign.CampaignWorld.FirstStrifeYear)
    {
        _year = year;
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Count == 0)
        {
            Finished?.Invoke();
            return;
        }

        _panels.Clear();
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

        // A soft fade from the picture into the words below it.
        var fade = new TextureRect
        {
            Position = new Vector2(0, 214),
            Size = new Vector2(ViewWidth, 146),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = new[] { new Color(UiPalette.Void, 0f), new Color(UiPalette.Void, 0.92f) }, Offsets = new[] { 0f, 0.55f } },
                FillFrom = new Vector2(0, 0),
                FillTo = new Vector2(0, 1),
                Width = 4,
                Height = 64,
            },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(fade);

        _captionChip = Widgets.Chip("chip_gold");
        _captionChip.Position = new Vector2(36, 240);
        _caption = new Label { MouseFilter = MouseFilterEnum.Ignore };
        Widgets.Style(_caption, TextStyle.Body, UiPalette.OnGold);
        _caption.RemoveThemeColorOverride("font_shadow_color");
        _captionChip.AddChild(_caption);
        AddChild(_captionChip);

        _text = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(40, 266), new Vector2(560, 58), UiPalette.Cream);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        AddChild(_text);

        Button skip = Widgets.Button(Loc.T("건너뛰기"), new Vector2(36, 330), new Vector2(76, 20), small: true);
        skip.Pressed += Finish;
        AddChild(skip);
        _count = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(270, 334), new Vector2(100, 12), align: HorizontalAlignment.Center);
        AddChild(_count);
        _back = Widgets.Button(Loc.T("이전"), new Vector2(446, 330), new Vector2(66, 20), small: true);
        _back.Pressed += () => Step(-1);
        AddChild(_back);
        _next = Widgets.Button(Loc.T("다음"), new Vector2(518, 330), new Vector2(86, 20), primary: true);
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

        ImageTexture? texture = null;
        string path = $"res://assets/story/{name}.png";
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        var image = new Image();
        if (bytes.Length > 0 && image.LoadPngFromBuffer(bytes) == Error.Ok)
        {
            texture = ImageTexture.CreateFromImage(image);
        }
        else
        {
            GD.PushWarning($"Missing story scene {path}");
        }

        _scenes[name] = texture;
        return texture;
    }

    private void ShowPanel(int index, bool instant)
    {
        _index = index;
        ProloguePanel panel = _panels[index];
        if (!instant && !UiFx.Still && _picture!.Texture is not null)
        {
            // The old picture stays behind and fades while the new one comes up.
            _previous!.Texture = _picture.Texture;
            _previous.Position = _picture.Position;
            _previous.Size = _picture.Size;
            _previous.Modulate = Colors.White;
            CreateTween().TweenProperty(_previous, "modulate:a", 0f, 0.6);
            _picture.Modulate = new Color(1f, 1f, 1f, 0f);
            CreateTween().TweenProperty(_picture, "modulate:a", 1f, 0.6);
        }
        else
        {
            _picture!.Modulate = Colors.White;
            _previous!.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        _picture.Texture = Scene(panel.Scene);
        _shown = 0f;
        _typed = UiFx.Still ? 9999f : 0f;
        _text!.Text = SagaText.Prologue(panel.Text.Local(), _year);
        _text.VisibleCharacters = UiFx.Still ? -1 : 0;
        string caption = panel.Caption is { } c ? SagaText.Prologue(c.Local(), _year) : string.Empty;
        _caption!.Text = caption;
        _captionChip!.Visible = caption.Length > 0;
        _captionChip.Size = Vector2.Zero;
        _count!.Text = $"{index + 1} / {_panels.Count}";
        _back!.Disabled = index == 0;
        _next!.Text = index == _panels.Count - 1 ? Loc.T("시작") : Loc.T("다음");
        Pan(0f);
    }

    /// <summary>Lays the picture a little larger than the screen and slides it across over the panel's time.</summary>
    private void Pan(float t)
    {
        const float zoom = 2.2f;
        var size = new Vector2(320 * zoom, 150 * zoom);
        float slack = size.X - ViewWidth;
        // Even panels drift right to left, odd ones left to right, so a run of them reads as one long scroll.
        float x = _index % 2 == 0 ? -slack * t : -slack * (1f - t);
        _picture!.Size = size;
        _picture.Position = new Vector2(Mathf.Round(x), Mathf.Round(-8f - 6f * t));
    }

    public override void _Process(double delta)
    {
        if (!Visible || _panels.Count == 0)
        {
            return;
        }

        _shown += (float)delta;
        Pan(UiFx.Still ? 0.5f : Math.Min(1f, _shown / PanSeconds));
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
            _text.VisibleCharacters = -1;
            return;
        }

        Step(1);
    }

    private void Step(int by)
    {
        int next = _index + by;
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

        Visible = false;
        GameAudio.Play("bookClose", -8f, 100);
        Finished?.Invoke();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Advance();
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
