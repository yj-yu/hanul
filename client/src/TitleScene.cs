using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The front door of the game: the key art, the title and a four-line menu. Enter opens the campaign, B a skirmish
/// battle, O the settings (language) and Esc leaves. Command-line switches bypass it, so the tooling and screenshots keep their direct routes.
/// </summary>
public partial class TitleScene : Node2D
{
    private const string KeyArtPath = "res://assets/keyart/title_keyart_960.png";
    private const int Width = 640;
    private const int Height = 360;

    private string? _screenshotPath;
    private int _screenshotFrame = 4;
    private int _frames;
    private Control? _hint;
    private readonly List<Button> _buttons = new();
    private int _selected;
    private ColorRect? _fade;
    private bool _leaving;
    private double _blink;
    private Control? _settings;
    private readonly List<(string Label, string Icon, Entry Action)> _entries = new();
    private SaveSlotInfo? _latest;
    private GameMenu? _menu;
    private NewGamePanel? _newGame;
    private CanvasLayer? _layer;
    private int _openNewGame = -1;
    private CreditsCard? _credits;
    private bool _openCredits;

    private enum Entry
    {
        Continue,
        NewCampaign,
        Load,
        Skirmish,
        Settings,
        Quit,
    }

    /// <summary>Set before the scene reloads for a new language, so the settings card comes back open.</summary>
    private static bool _reopenSettings;

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--title-screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--title-screenshot=".Length..];
            }
            else if (arg == "--new-game" || arg.StartsWith("--new-game=", StringComparison.Ordinal))
            {
                // Screenshot tooling: open the new-game card, optionally stepped to a mode (--new-game=1 hero, 2 skirmish).
                _openNewGame = arg.Length > "--new-game=".Length ? int.Parse(arg["--new-game=".Length..], CultureInfo.InvariantCulture) : 0;
            }
            else if (arg == "--open-credits")
            {
                _openCredits = true;
            }
            else if (arg == "--open-settings")
            {
                _reopenSettings = true;
            }
            else if (arg.StartsWith("--screenshot-frame=", StringComparison.Ordinal))
            {
                _screenshotFrame = int.Parse(arg["--screenshot-frame=".Length..], CultureInfo.InvariantCulture);
            }
        }

        UiFx.Still = _screenshotPath is not null;
        var layer = new CanvasLayer();
        _layer = layer;
        AddChild(layer);

        ImageTexture? art = LoadPng(KeyArtPath);
        if (art is not null)
        {
            var picture = new TextureRect
            {
                Texture = art,
                Position = Vector2.Zero,
                Size = new Vector2(Width, Height),
                StretchMode = TextureRect.StretchModeEnum.Scale,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                PivotOffset = new Vector2(Width / 2f, Height / 2f),
            };
            layer.AddChild(picture);
            // A slow push-in keeps the painting alive while the menu waits.
            picture.CreateTween().TweenProperty(picture, "scale", new Vector2(1.06f, 1.06f), 45.0).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
        else
        {
            layer.AddChild(new ColorRect { Color = new Color("#1b1b24"), Size = new Vector2(Width, Height) });
        }

        // Soft gradients instead of a hard band: the bottom and the left darken so the logo and the menu read.
        layer.AddChild(Shade(new Vector2(0, Height - 190), new Vector2(Width, 190), vertical: true, 0.95f));
        layer.AddChild(Shade(Vector2.Zero, new Vector2(320, Height), vertical: false, 0.7f));
        layer.AddChild(Embers());

        var logo = new Control { Position = new Vector2(30, Height - 150), Size = new Vector2(260, 110), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(logo);
        // The logo: gold letters with a one-pixel ink outline and a deep drop shadow, scaled 3x on the pixel grid.
        // The game's name: 천추 in Korean, HEAVENSPIRE in English. Long Latin names drop to 2x so the seal still fits.
        string name = Loc.T("천추");
        float logoScale = name.Length > 4 ? 2f : 3f;
        float nameWidth = PixelFont.Title.GetStringSize(name, HorizontalAlignment.Left, -1, PixelFont.TitleSize).X * logoScale;
        var drop = Widgets.Text(name, TextStyle.Title, new Vector2(0, logoScale > 2f ? 4 : 18), color: new Color(UiPalette.Void, 0.75f));
        drop.Scale = new Vector2(logoScale, logoScale);
        drop.AddThemeConstantOverride("outline_size", 1);
        drop.AddThemeColorOverride("font_outline_color", new Color(UiPalette.Void, 0.75f));
        logo.AddChild(drop);
        var title = Widgets.Text(name, TextStyle.Title, new Vector2(0, logoScale > 2f ? 0 : 14), color: UiPalette.GoldHi);
        title.Scale = new Vector2(logoScale, logoScale);
        title.AddThemeConstantOverride("outline_size", 1);
        title.AddThemeColorOverride("font_outline_color", UiPalette.GoldLo.Darkened(0.5f));
        logo.AddChild(title);
        PanelContainer seal = Widgets.Chip("chip_red");
        seal.Position = new Vector2(Math.Min(nameWidth + 10, 236), 14);
        seal.AddChild(Widgets.Text("天下", TextStyle.Heading, Vector2.Zero, color: UiPalette.Cream));
        logo.AddChild(seal);
        // A gold rule with a knot in the middle, the ornament the panels share.
        logo.AddChild(new ColorRect { Position = new Vector2(2, 58), Size = new Vector2(190, 1), Color = UiPalette.Gold, MouseFilter = Control.MouseFilterEnum.Ignore });
        logo.AddChild(new ColorRect { Position = new Vector2(2, 59), Size = new Vector2(190, 1), Color = new Color(UiPalette.GoldLo, 0.8f), MouseFilter = Control.MouseFilterEnum.Ignore });
        logo.AddChild(new TextureRect { Texture = UiKit.Icon("seal"), Position = new Vector2(193, 54), MouseFilter = Control.MouseFilterEnum.Ignore });
        logo.AddChild(Widgets.Text(Loc.T("하늘 아래 일곱 나라, 여덟 겨레"), TextStyle.Heading, new Vector2(2, 66), color: UiPalette.Cream));
        logo.AddChild(Widgets.Text(Loc.T("한 장수의 생애가 천하를 바꾼다"), TextStyle.Muted, new Vector2(2, 82)));
        if (Demo.Active)
        {
            PanelContainer demo = Widgets.Chip("chip_gold");
            demo.Position = new Vector2(2, 100);
            demo.AddChild(Widgets.Text(Loc.F("체험판 · 국경 전쟁 {0}일", Demo.CampaignDays), TextStyle.Small, Vector2.Zero, color: UiPalette.OnGold));
            logo.AddChild(demo);
        }

        UiFx.SlideIn(logo, new Vector2(-16, 0), 0.35, 0.6);

        // With a save on disk the first entry carries on the latest war; the load list sits under the new game.
        _latest = SaveSlots.Latest();
        _entries.Clear();
        if (_latest is not null)
        {
            _entries.Add((Loc.T("이어하기"), "play", Entry.Continue));
        }

        _entries.Add((Loc.T("유세를 시작한다"), "map", Entry.NewCampaign));
        if (_latest is not null)
        {
            _entries.Add((Loc.T("불러오기"), "scroll", Entry.Load));
        }

        _entries.Add((Loc.T("소규모 전투"), "sword", Entry.Skirmish));
        _entries.Add((Loc.T("설정"), "star", Entry.Settings));
        _entries.Add((Loc.T("나가기"), "pause", Entry.Quit));
        int top = Height - 34 - _entries.Count * 28;
        for (int i = 0; i < _entries.Count; i++)
        {
            int index = i;
            Button button = Widgets.Button(_entries[i].Label, new Vector2(Width - 176, top + i * 28), new Vector2(150, 22), primary: i == 0, icon: _entries[i].Icon);
            button.Alignment = HorizontalAlignment.Left;
            button.MouseEntered += () => Select(index);
            button.Pressed += () => Activate(index);
            layer.AddChild(button);
            _buttons.Add(button);
            UiFx.SlideIn(button, new Vector2(24, 0), 0.5 + i * 0.08, 0.4);
        }

        string tagText = _latest?.Header is { } saved ? saved.Subtitle : Loc.T("국경 전쟁 · 가을");
        var tag = Widgets.Text(tagText, TextStyle.Overlay, new Vector2(Width - 236, top - 14), new Vector2(210, 12), align: HorizontalAlignment.Right);
        tag.ClipText = true;
        layer.AddChild(tag);

        HBoxContainer hints = Widgets.KeyHints(Loc.T("↑↓:고르기|Enter:시작|B:전투|O:설정|Esc:나가기"));
        hints.Position = new Vector2(30, Height - 22);
        layer.AddChild(hints);
        _hint = hints;

        var credit = Widgets.Text($"v{ProjectSettings.GetSetting("application/config/version")} · " + Loc.T("시안 · 그림과 음악은 생성 초안"), TextStyle.Overlay, new Vector2(Width - 338, 6), new Vector2(330, 12), new Color(1f, 1f, 1f, 0.6f), HorizontalAlignment.Right);
        layer.AddChild(credit);
        Select(0);

        _fade = new ColorRect { Color = Colors.Black, Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_fade);
        if (_screenshotPath is null)
        {
            Tween fadeIn = _fade.CreateTween();
            fadeIn.TweenInterval(0.15);
            fadeIn.TweenProperty(_fade, "color:a", 0f, 1.4).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }
        else
        {
            // Screenshot tooling wants the finished picture, not the fade.
            _fade.Color = new Color(0f, 0f, 0f, 0f);
        }

        GameAudio.Attach(this);
        GameAudio.PlayMusic("title_theme", -8f);
        _menu = new GameMenu
        {
            LoadFrom = slot => Campaign.CampaignScene.LoadInto(ContentDatabase.LoadDirectory(ContentPaths.Resolve()), slot, GetTree()),
            Caption = Loc.T("저장한 유세를 고른다"),
            LoadOnly = true,
        };
        AddChild(_menu);
        if (_reopenSettings)
        {
            _reopenSettings = false;
            OpenSettings(layer);
        }

        if (_openCredits)
        {
            OpenCredits();
        }

        if (_openNewGame >= 0)
        {
            _newGame = BuildNewGame();
            _newGame.Open();
            for (int i = 0; i < _openNewGame; i++)
            {
                _newGame.HandleKey(new InputEventKey { Keycode = Key.Right, Pressed = true });
            }

            if (OS.GetCmdlineUserArgs().Contains("--new-game-go"))
            {
                _newGame.HandleKey(new InputEventKey { Keycode = Key.Enter, Pressed = true });
            }
        }
    }

    /// <summary>The new-game card, built on first use (it reads the content to list boards and courts).</summary>
    private NewGamePanel BuildNewGame()
    {
        var card = new NewGamePanel(ContentDatabase.LoadDirectory(ContentPaths.Resolve()));
        card.Started += start =>
        {
            GameStart.Pending = start;
            Campaign.CampaignHandoff.Abandon();
            Campaign.CampaignHandoff.Run = null;
            Leave(start.Mode == GameStart.Kind.Skirmish ? Main.BattleScenePath : Main.CampaignScenePath);
        };
        (_layer ?? (Node)this).AddChild(card);
        if (_fade is not null && _fade.GetParent() == _layer)
        {
            // Keep the leaving fade above the card.
            _layer!.MoveChild(_fade, -1);
        }

        return card;
    }

    /// <summary>
    /// The settings card: for now the language. Picking one saves it and rebuilds the title in that language,
    /// since every screen is built from code and reads <see cref="Loc"/> as it builds.
    /// </summary>
    private void OpenSettings(Node layer)
    {
        if (_settings is not null)
        {
            return;
        }

        const float W = 240;
        const float H = 146;
        var shade = new ColorRect { Color = new Color(UiPalette.Void, 0.55f), Size = new Vector2(Width, Height) };
        Panel card = Widgets.Panel("panel_title", new Vector2((Width - W) / 2f, (Height - H) / 2f), new Vector2(W, H));
        shade.AddChild(card);
        card.AddChild(Widgets.Text(Loc.T("설정"), TextStyle.Heading, new Vector2(14, 8), color: UiPalette.GoldHi));
        card.AddChild(Widgets.Text(Loc.T("언어") + " · Language", TextStyle.Small, new Vector2(14, 32)));
        for (int i = 0; i < Loc.Languages.Count; i++)
        {
            (string code, string label) = Loc.Languages[i];
            bool current = code == Loc.Language;
            Button pick = Widgets.Button((current ? "● " : string.Empty) + label, new Vector2(14 + i * 108, 50), new Vector2(102, 22), primary: current);
            pick.Pressed += () => PickLanguage(code);
            card.AddChild(pick);
        }

        Button credits = Widgets.Button(Loc.T("만든 사람들"), new Vector2(14, 82), new Vector2(96, 22), small: true);
        credits.Pressed += () =>
        {
            CloseSettings();
            OpenCredits();
        };
        card.AddChild(credits);
        Button display = Widgets.Button(Loc.T("화면 · 소리"), new Vector2(14, H - 32), new Vector2(96, 22), small: true);
        display.Pressed += () =>
        {
            CloseSettings();
            _menu?.OpenOptions();
        };
        card.AddChild(display);
        Button close = Widgets.Button(Loc.T("닫기") + "  Esc", new Vector2(W - 110, H - 32), new Vector2(96, 22), small: true);
        close.Pressed += CloseSettings;
        card.AddChild(close);
        layer.AddChild(shade);
        // Keep the fade curtain on top so leaving still fades the whole picture.
        if (_fade is not null)
        {
            layer.MoveChild(_fade, -1);
        }

        UiFx.PopIn(card);
        _settings = shade;
    }

    private void OpenCredits()
    {
        if (_credits is null)
        {
            _credits = new CreditsCard();
            _layer?.AddChild(_credits);
            if (_fade is not null)
            {
                _layer?.MoveChild(_fade, -1);
            }
        }

        GameAudio.Play("bookOpen", -6f, 100);
        _credits.Open();
    }

    private void CloseSettings()
    {
        _settings?.QueueFree();
        _settings = null;
    }

    private void PickLanguage(string code)
    {
        GameAudio.Play("bookFlip1", -6f, 100);
        if (code == Loc.Language)
        {
            CloseSettings();
            return;
        }

        Loc.SetLanguage(code);
        _reopenSettings = true;
        GetTree().ReloadCurrentScene();
    }

    /// <summary>Fades to black with the music and then changes scene, so leaving the title is not a cut.</summary>
    private void Leave(string scenePath)
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        GameAudio.FadeOutMusic(0.5f);
        if (_fade is null)
        {
            GetTree().ChangeSceneToFile(scenePath);
            return;
        }

        Tween tween = _fade.CreateTween();
        tween.TweenProperty(_fade, "color:a", 1f, 0.55).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() => GetTree().ChangeSceneToFile(scenePath)));
    }

    public override void _Process(double delta)
    {
        if (_hint is not null)
        {
            _blink += delta;
            _hint.Modulate = new Color(1f, 1f, 1f, 0.75f + 0.25f * (float)Math.Sin(_blink * 2.0));
        }

        if (_screenshotPath is not null && ++_frames > _screenshotFrame)
        {
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved}");
            _screenshotPath = null;
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || _leaving || _menu is { IsOpen: true })
        {
            return;
        }

        if (_credits is { Visible: true } credits)
        {
            credits.HandleKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_newGame is { Visible: true } card)
        {
            card.HandleKey(key);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_settings is not null)
        {
            if (key.Keycode is Key.Escape or Key.O)
            {
                CloseSettings();
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        switch (key.Keycode)
        {
            case Key.Up:
            case Key.W:
                Select((_selected + _buttons.Count - 1) % _buttons.Count);
                GameAudio.Play("tick_001", -12f, 40);
                break;
            case Key.Down:
            case Key.S:
                Select((_selected + 1) % _buttons.Count);
                GameAudio.Play("tick_001", -12f, 40);
                break;
            case Key.Enter:
            case Key.KpEnter:
            case Key.Space:
                Activate(_selected);
                break;
            case Key.B:
                Activate(IndexOf(Entry.Skirmish));
                break;
            case Key.O:
                Activate(IndexOf(Entry.Settings));
                break;
            case Key.Escape:
                Activate(IndexOf(Entry.Quit));
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Marks a menu entry as the one Enter will open: it takes the hover look and a small lift.</summary>
    private void Select(int index)
    {
        _selected = index;
        for (int i = 0; i < _buttons.Count; i++)
        {
            Button button = _buttons[i];
            string piece = i == 0 ? "button_primary" : "button";
            button.AddThemeStyleboxOverride("normal", UiKit.Box(i == index ? piece + "_hover" : piece));
            button.AddThemeColorOverride("font_color", i == 0 ? UiPalette.OnGold : i == index ? UiPalette.GoldHi : UiPalette.Cream);
        }
    }

    private void Activate(int index)
    {
        if (_leaving)
        {
            return;
        }

        Select(index);
        if (index < _buttons.Count)
        {
            UiFx.Punch(_buttons[index], 0.08f);
        }

        switch (_entries[index].Action)
        {
            case Entry.Continue when _latest is not null:
                GameAudio.Play("bookOpen", -6f, 100);
                if (Campaign.CampaignScene.LoadInto(ContentDatabase.LoadDirectory(ContentPaths.Resolve()), _latest.Key, GetTree()) is { } problem)
                {
                    _menu?.Toast(Loc.T("불러오지 못했다") + ": " + problem, bad: true);
                }

                break;
            case Entry.NewCampaign:
                GameAudio.Play("bookOpen", -6f, 100);
                _newGame ??= BuildNewGame();
                _newGame.Open();
                break;
            case Entry.Load:
                _menu?.Open(toLoad: true);
                break;
            case Entry.Skirmish:
                GameAudio.Play("drawKnife1", -6f, 100);
                Leave(Main.BattleScenePath);
                break;
            case Entry.Settings:
                GameAudio.Play("bookOpen", -6f, 100);
                OpenSettings(_buttons[index].GetParent());
                break;
            default:
                GetTree().Quit();
                break;
        }
    }

    private int IndexOf(Entry action) => Math.Max(0, _entries.FindIndex(e => e.Action == action));

    /// <summary>A gradient from clear to the ink colour, downwards or to the right.</summary>
    private static TextureRect Shade(Vector2 position, Vector2 size, bool vertical, float strength)
    {
        var gradient = new Gradient();
        Color ink = UiPalette.Void;
        if (vertical)
        {
            gradient.SetColor(0, new Color(ink, 0f));
            gradient.SetColor(1, new Color(ink, strength));
        }
        else
        {
            gradient.SetColor(0, new Color(ink, strength));
            gradient.SetColor(1, new Color(ink, 0f));
        }

        var texture = new GradientTexture2D
        {
            Gradient = gradient,
            Width = 64,
            Height = 64,
            FillFrom = Vector2.Zero,
            FillTo = vertical ? new Vector2(0, 1) : new Vector2(1, 0),
        };
        return new TextureRect
        {
            Texture = texture,
            Position = position,
            Size = size,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    /// <summary>Lantern embers drifting up across the painting.</summary>
    private static CpuParticles2D Embers()
    {
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(UiPalette.GoldHi, 0f));
        ramp.AddPoint(0.2f, new Color(UiPalette.GoldHi, 0.9f));
        ramp.SetColor(ramp.GetPointCount() - 1, new Color(UiPalette.Vermilion, 0f));
        return new CpuParticles2D
        {
            Position = new Vector2(Width / 2f, Height + 4),
            Amount = 36,
            Lifetime = 9.0,
            Preprocess = 9.0,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(Width / 2f, 4),
            Direction = new Vector2(0.2f, -1f),
            Spread = 18f,
            Gravity = new Vector2(0, -2),
            InitialVelocityMin = 10f,
            InitialVelocityMax = 26f,
            ScaleAmountMin = 1f,
            ScaleAmountMax = 2f,
            ColorRamp = ramp,
        };
    }

    private static ImageTexture? LoadPng(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
        {
            GD.PushWarning($"Missing key art {path}");
            return null;
        }

        var image = new Image();
        Error error = image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode key art {path}: {error}");
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }
}
