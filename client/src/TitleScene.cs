using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Hanul.Client.Story;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The front door of the game: the key art, the title and the main menu. Enter opens the campaign, B a skirmish
/// battle, O the settings (language) and Esc leaves. Command-line switches bypass it, so the tooling and screenshots keep their direct routes.
/// </summary>
public partial class TitleScene : Node2D
{
    private const string ArtRoot = "res://assets/keyart/";
    private static readonly string[] OpeningArt = [KeyArt.Stars, KeyArt.Eclipse, KeyArt.Road];
    private const int Width = 640;
    private const int Height = 360;

    private string? _screenshotPath;
    private int _screenshotFrame = 4;
    private bool _forceIntro;
    private int _frames;
    private Control? _hint;
    private readonly List<Button> _buttons = new();
    private int _selected;
    private ColorRect? _fade;
    private bool _leaving;
    private readonly OpeningWalkCode.QuietWindow _idleCode = new();
    private double _blink;
    private Control? _settings;
    private Control? _logo;
    private Control? _intro;
    private Tween? _introTween;
    private ShaderMaterial? _glint;
    private double _glintClock;
    private readonly List<Control> _menuItems = new();

    /// <summary>The prologue plays once per launch; coming back from a battle or a language change skips it.</summary>
    private static bool _introPlayed;

    private readonly List<(string Label, string Icon, Entry Action)> _entries = new();
    private SaveSlotInfo? _latest;
    private GameMenu? _menu;
    private NewGamePanel? _newGame;
    private JourneyVista? _dawn;
    private CanvasLayer? _layer;
    private int _openNewGame = -1;
    private CreditsCard? _credits;
    private Story.AnnalsCard? _annals;
    private bool _openAnnals;
    private AchievementsCard? _achievements;
    private bool _openAchievements;
    private bool _openCredits;
    private Story.CodexPanel? _codex;
    private string? _openCodex;
    private bool _openWorldSetting;
    private CrashNotice? _crashNotice;
    private bool _forceCrashNotice;

    internal enum Entry
    {
        Continue,
        NewCampaign,
        Maenaru,
        Letters,
        Load,
        Skirmish,
        GreatBattle,
        Annals,
        World,
        Settings,
        Quit,
        Touch,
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
            else if (arg == "--play-intro")
            {
                // Screenshot tooling: play the prologue even in a screenshot run.
                _forceIntro = true;
            }
            else if (arg.StartsWith("--open-codex", StringComparison.Ordinal))
            {
                // Screenshot tooling: open the world section, optionally on a shelf (--open-codex=legend).
                _openCodex = arg.Length > "--open-codex=".Length ? arg["--open-codex=".Length..] : string.Empty;
            }
            else if (arg == "--world-setting")
            {
                _openWorldSetting = true;
            }
            else if (arg == "--open-credits")
            {
                _openCredits = true;
            }
            else if (arg == "--open-annals")
            {
                _openAnnals = true;
            }
            else if (arg == "--crash-notice")
            {
                _forceCrashNotice = true;
            }
            else if (arg == "--open-achievements")
            {
                _openAchievements = true;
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

        ContentPaths.PrepareSelection();
        UiFx.Still = _screenshotPath is not null && !_forceIntro;
        var layer = new CanvasLayer();
        _layer = layer;
        AddChild(layer);

        // The campaign tells the story once the player has chosen a life.
        // Keep the illustrated title sequence available on request and in 2D.
        bool showIntro = !TouchDeck.Portrait && (_forceIntro || (_screenshotPath is null && !TownSpatialView.ExplorationEnabled))
            && !_introPlayed && !_reopenSettings;
        if (TownSpatialView.ExplorationEnabled && !TouchDeck.Portrait)
        {
            _dawn = JourneyVista.Attach(layer, setup: false);
            _dawn.Visit(null);
        }
        else if (!TouchDeck.Portrait && (KeyArt.Load(KeyArt.Title) ?? KeyArt.Load(ArtRoot + "title_keyart_960.png")) is { } art)
        {
            layer.AddChild(new TextureRect
            {
                Texture = art, Size = new Vector2(Width, Height),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        // Soft gradients instead of a hard band: the bottom and the left darken so the logo and the menu read.
        layer.AddChild(Shade(new Vector2(0, Height - 102), new Vector2(Width, 102), vertical: true, 0.86f));
        layer.AddChild(Shade(Vector2.Zero, new Vector2(302, Height), vertical: false, 0.78f));
        layer.AddChild(Shade(new Vector2(380, 0), new Vector2(260, Height), vertical: false, 0.88f, reverse: true));
        if (!UiFx.Still && !GameOptions.LowGraphics)
        {
            layer.AddChild(Embers());
        }

        Control logo = BuildLogo();
        layer.AddChild(logo);
        _logo = logo;

        // With a save on disk the first entry carries on the latest war; the load list sits under the new game.
        SaveSlots.LetterSession = false;
        SaveSlots.MoonSession = false;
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

        _entries.Add((Loc.T("매나루의 군령장"), "seal", Entry.Maenaru));
        if (SaveSlots.HasTestimonyStories)
            _entries.Add((Loc.T("다섯 자리"), "scroll", Entry.Letters));
        else if (SaveSlots.HasWatchStories)
            _entries.Add((Loc.T("두 집의 당번"), "scroll", Entry.Letters));
        else if (SaveSlots.HasLetterStories)
            _entries.Add((Loc.T("나루를 건넌 안부"), "scroll", Entry.Letters));
        _entries.Add((Loc.T("소규모 전투"), "sword", Entry.Skirmish));
        _entries.Add((Loc.T("대군 전투"), "men", Entry.GreatBattle));
        if (Story.AgeBook.Annals.Ages.Count > 0)
        {
            _entries.Add((Loc.T("천추사"), "crown", Entry.Annals));
        }

        _entries.Add((Loc.T("세계관"), "book", Entry.World));
        _entries.Add((Loc.T("설정"), "star", Entry.Settings));
        if (TouchDeck.Enabled)
            _entries.Add((Loc.T("터치 조작"), "book", Entry.Touch));
        else
            _entries.Add((Loc.T("나가기"), "pause", Entry.Quit));
        if (JourneyArt.Waybook.Value is { } sheet) _menuPaint = new MenuPaint(sheet);
        int entrySpacing = _entries.Count > 10 ? 27 : _entries.Count > 9 ? 30 : 33;
        int top = Height - 61 - (_entries.Count - 1) * entrySpacing;
        for (int i = 0; i < _entries.Count; i++)
        {
            int index = i;
            Button button = Widgets.Button(_entries[i].Label, new Vector2(Width - 176, top + i * entrySpacing), new Vector2(150, 22), primary: i == 0, icon: _entries[i].Icon);
            _menuPaint?.Dress(button, _entries[i].Action == Entry.Touch ? Entry.World : _entries[i].Action);
            if (_entries[i].Action == Entry.Letters)
                button.Name = "LetterStories";
            button.Alignment = HorizontalAlignment.Left;
            button.MouseEntered += () => Select(index);
            button.Pressed += () => Activate(index);
            layer.AddChild(button);
            _buttons.Add(button);
            _menuItems.Add(button);
        }

        string tagText = _latest?.Header is { } saved ? saved.Subtitle : Demo.Active ? Loc.T("국경 전쟁, 가을") : Loc.T("다섯 대륙, 봄");
        var tag = Widgets.Text(tagText, TextStyle.Overlay, new Vector2(Width - 236, top - 14), new Vector2(210, 12), align: HorizontalAlignment.Right);
        tag.ClipText = true;
        layer.AddChild(tag);
        _menuItems.Add(tag);

        HBoxContainer hints = Widgets.KeyHints(TouchDeck.Enabled
            ? Loc.T("터치:선택|•••:조작판|☰:단축키")
            : Loc.T("↑↓:고르기|Enter:시작|B:전투|O:설정|Esc:나가기"));
        hints.Position = new Vector2(30, Height - 22);
        layer.AddChild(hints);
        _hint = hints;
        _menuItems.Add(hints);

        var credit = Widgets.Text($"v{ProjectSettings.GetSetting("application/config/version")}", TextStyle.Overlay, new Vector2(Width - 338, 6), new Vector2(330, 12), new Color(1f, 1f, 1f, 0.6f), HorizontalAlignment.Right);
        layer.AddChild(credit);
        Select(0);

        _fade = new ColorRect { Color = Colors.Black, Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_fade);
        if (_screenshotPath is null && !showIntro && !TownSpatialView.ExplorationEnabled)
        {
            Tween fadeIn = _fade.CreateTween();
            fadeIn.TweenInterval(0.15);
            fadeIn.TweenProperty(_fade, "color:a", 0f, 1.4).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }
        else
        {
            // Keep the first vista visible while the menu takes focus.
            _fade.Color = new Color(0f, 0f, 0f, 0f);
        }

        // A one-shot PNG under the dummy driver exits before an Ogg playback can drain.
        if (_screenshotPath is null || AudioServer.GetDriverName() != "Dummy")
        {
            GameAudio.Attach(this);
            GameAudio.PlayMusic("title_theme", -8f);
        }
        if (showIntro)
        {
            _introPlayed = true;
            PlayIntro(layer);
        }
        else
        {
            Reveal(quick: true);
        }
        _menu = new GameMenu
        {
            LoadFrom = slot => Campaign.CampaignScene.LoadInto(ContentPaths.Selection, slot, GetTree()),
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

        if (_openAnnals)
        {
            OpenAnnals();
        }

        if (CrashGuard.PreviousRunEnded || CrashGuard.SceneFailedToOpen || _forceCrashNotice)
        {
            _crashNotice = new CrashNotice(_latest is not null);
            _crashNotice.TreeExited += () => _crashNotice = null;
            layer.AddChild(_crashNotice);
            if (_fade is not null)
            {
                layer.MoveChild(_fade, -1);
            }
        }

        if (_openAchievements)
        {
            OpenAchievements();
        }

        if (_openCodex is { } shelf)
        {
            OpenCodex();
            if (shelf.Length > 0)
            {
                _codex!.ShowCategory(shelf);
            }
        }

        if (_openNewGame >= 0)
        {
            _newGame = BuildNewGame();
            _newGame.Open();
            for (int i = 0; i < _openNewGame; i++)
            {
                _newGame.HandleKey(new InputEventKey { Keycode = Key.Right, Pressed = true });
            }

            if (_openWorldSetting)
            {
                _newGame.OpenWorld();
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
        var card = new NewGamePanel(ContentPaths.Selection);
        card.Started += start =>
        {
            Campaign.CampaignHandoff.Abandon();
            Campaign.CampaignHandoff.Run = null;
            Campaign.CampaignHandoff.ClearHeroChoice();
            if (start.Mode == GameStart.Kind.Hero || start.DraftOfficer)
            {
                // An opening general and an independent adventurer use the same face and stat editor.
                if (start.DraftOfficer) Campaign.CampaignHandoff.DraftCourt = start.CourtIndex;
                Campaign.CampaignHandoff.Scenario = start.Scenario;
                Campaign.CampaignHandoff.Seed = start.Seed;
                Campaign.CampaignHandoff.HeroCulture = start.Culture is null ? null : ContentId.Parse(start.Culture);
                Campaign.CampaignHandoff.HeroOrigin = start.HeroOrigin;
                Leave(Main.HeroSetupScenePath);
                return;
            }

            GameStart.Pending = start;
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
        card.AddChild(Widgets.Text(Loc.T("언어") + ", Language", TextStyle.Small, new Vector2(14, 32)));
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
        Button deeds = Widgets.Button(Loc.T("업적 일람"), new Vector2(116, 82), new Vector2(96, 22), small: true);
        deeds.Pressed += () =>
        {
            CloseSettings();
            OpenAchievements();
        };
        card.AddChild(deeds);
        Button display = Widgets.Button(Loc.T("화면, 소리"), new Vector2(14, H - 32), new Vector2(96, 22), small: true);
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

    internal void OpenCredits()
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

    /// <summary>천추사: the annals of the ages the player finished.</summary>
    private void OpenAnnals()
    {
        if (_annals is null)
        {
            _annals = new Story.AnnalsCard(ContentPaths.Selection);
            _layer?.AddChild(_annals);
            if (_fade is not null)
            {
                _layer?.MoveChild(_fade, -1);
            }
        }

        GameAudio.Play("bookOpen", -6f, 100);
        _annals.Open();
    }

    /// <summary>The world section: the codex on its own, with every entry the player has found in any game.</summary>
    private void OpenCodex()
    {
        if (_codex is null)
        {
            _codex = new Story.CodexPanel();
            (_layer ?? (Node)this).AddChild(_codex);
        }

        _codex.Browse(ContentPaths.Selection);
    }

    internal void OpenAchievements()
    {
        // Built fresh each time so it shows the tally as it stands now.
        _achievements?.QueueFree();
        _achievements = new AchievementsCard(ContentPaths.Selection);
        _layer?.AddChild(_achievements);
        if (_fade is not null)
        {
            _layer?.MoveChild(_fade, -1);
        }

        GameAudio.Play("bookOpen", -6f, 100);
        _achievements.Open();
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
        _idleCode.Stop();
        GameAudio.FadeOutMusic(0.5f);
        if (scenePath == Main.HeroSetupScenePath && _newGame?.HomeView is { } home)
        {
            Callable.From(() => home.CarryTo(scenePath)).CallDeferred();
            return;
        }
        if (_fade is null)
        {
            GetTree().ChangeSceneToFile(scenePath);
            return;
        }

        Tween tween = _fade.CreateTween();
        tween.TweenProperty(_fade, "color:a", 1f, 0.55).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() => GetTree().ChangeSceneToFile(scenePath)));
    }

    public override void _ExitTree() => _idleCode.Stop();

    public override void _Process(double delta)
    {
        if (_idleCode.Pending)
            _idleCode.Update(delta, ContentPaths.SelectionReady && !_leaving && _screenshotPath == null
                && _menu is not { IsOpen: true } && _newGame is not { Visible: true } && !Input.IsAnythingPressed());

        // A hero's origin covers the title. No hidden 3D pass behind it.
        if (_dawn != null) _dawn.Visible = _newGame?.HomeView == null;
        if (_glint is not null && _intro is null)
        {
            // A light sweeps across the name every few seconds.
            _glintClock += delta;
            double phase = _glintClock % 6.0;
            _glint.SetShaderParameter("sweep", phase < 1.4 ? (float)(-0.2 + phase / 1.4 * 0.9) : -1f);
        }

        if (_hint is not null)
        {
            _blink += delta;
            _hint.Modulate = new Color(1f, 1f, 1f, 0.75f + 0.25f * (float)Math.Sin(_blink * 2.0));
        }

        if (_screenshotPath is not null && ++_frames > _screenshotFrame)
        {
            using ViewportTexture viewport = GetViewport().GetTexture();
            using Image frame = viewport.GetImage();
            Error saved = frame.SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved}");
            _screenshotPath = null;
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_intro is not null && @event is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true })
        {
            SkipIntro();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key || _leaving || _menu is { IsOpen: true })
        {
            return;
        }

        if (_crashNotice is not null)
        {
            _crashNotice.HandleKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_letterPicker != null)
        {
            PickLetterKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_achievements is { Visible: true } deedsCard)
        {
            deedsCard.HandleKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_annals is { Visible: true } annals)
        {
            annals.HandleKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_credits is { Visible: true } credits)
        {
            credits.HandleKey(key.Keycode);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_codex is { Visible: true } codex)
        {
            codex.HandleKey(key);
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
                if (!TouchDeck.Enabled) Activate(IndexOf(Entry.Quit));
                else if (!OS.HasFeature("ios")) GetTree().Quit();
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// The logo block: the name large in Song Myung gold with a soft shadow and a light sweep, the other-language
    /// name letter-spaced beneath, a gold rule and the two taglines.
    /// </summary>
    private Control BuildLogo()
    {
        var logo = new Control { Position = new Vector2(34, 118), Size = new Vector2(300, 170), MouseFilter = Control.MouseFilterEnum.Ignore };
        string name = Loc.T("천추");
        int size = 56;
        float width = PixelFont.Title.GetStringSize(name, HorizontalAlignment.Left, -1, size).X;
        if (width > 165)
        {
            size = (int)(size * 165 / width);
        }

        Label shadow = Widgets.Text(name, TextStyle.Title, new Vector2(0, 3), color: new Color(UiPalette.Void, 0.7f));
        shadow.AddThemeFontSizeOverride("font_size", size);
        shadow.AddThemeConstantOverride("outline_size", 6);
        shadow.AddThemeColorOverride("font_outline_color", new Color(UiPalette.Void, 0.35f));
        logo.AddChild(shadow);
        Label title = Widgets.Text(name, TextStyle.Title, Vector2.Zero, color: UiPalette.GoldHi);
        title.AddThemeFontSizeOverride("font_size", size);
        title.AddThemeConstantOverride("outline_size", 2);
        title.AddThemeColorOverride("font_outline_color", UiPalette.GoldLo.Darkened(0.55f));
        _glint = new ShaderMaterial { Shader = new Shader { Code = GlintShader } };
        _glint.SetShaderParameter("sweep", -1f);
        title.Material = _glint;
        logo.AddChild(title);

        // The name in the other script, spaced out like an engraving.
        using var spaced = new FontVariation { BaseFont = PixelFont.Title, SpacingGlyph = 3 };
        Label other = Widgets.Text(Loc.IsEnglish ? "천추" : "HEAVENSPIRE", TextStyle.Title, new Vector2(3, size + 10), color: UiPalette.Gold);
        other.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        other.AddThemeFontOverride("font", spaced);
        other.AddThemeFontSizeOverride("font_size", 11);
        other.AddThemeConstantOverride("outline_size", 1);
        logo.AddChild(other);

        float ruleY = size + 30;
        var rule = new Control { Position = new Vector2(2, ruleY), Size = new Vector2(151, 3), MouseFilter = Control.MouseFilterEnum.Ignore, Name = "Rule" };
        rule.AddChild(new ColorRect { Size = new Vector2(151, 1), Color = UiPalette.Gold, MouseFilter = Control.MouseFilterEnum.Ignore });
        rule.AddChild(new ColorRect { Position = new Vector2(0, 1), Size = new Vector2(151, 1), Color = new Color(UiPalette.GoldLo, 0.7f), MouseFilter = Control.MouseFilterEnum.Ignore });
        rule.AddChild(new TextureRect { Texture = UiKit.Icon("seal"), Position = new Vector2(152, -4), MouseFilter = Control.MouseFilterEnum.Ignore });
        logo.AddChild(rule);
        if (Demo.Active)
        {
            PanelContainer demo = Widgets.Chip("chip_gold");
            demo.Position = new Vector2(2, ruleY + 13);
            demo.AddChild(Widgets.Text(Loc.F("체험판, 국경 전쟁 {0}일", Demo.CampaignDays), TextStyle.Small, Vector2.Zero, color: UiPalette.OnGold));
            logo.AddChild(demo);
        }

        return logo;
    }

    private void PlayIntro(CanvasLayer layer)
    {
        foreach (Control item in _menuItems)
        {
            item.Hide();
        }
        _logo?.Hide();

        var curtain = new ColorRect { Color = UiPalette.Void, Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Ignore };
        var artStack = new Control { Size = curtain.Size, ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(curtain);
        curtain.AddChild(artStack);
        curtain.AddChild(Shade(new Vector2(0, 224), new Vector2(Width, 136), vertical: true, 0.92f));
        curtain.AddChild(new ColorRect
        {
            Position = new Vector2(0, Height - 37), Size = new Vector2(Width, 37),
            Color = new Color(UiPalette.Void, 0.65f), MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        Button skip = Widgets.Button(Loc.T("건너뛰기"), new Vector2(Width - 100, Height - 31), new Vector2(84, 23), small: true, padding: 2);
        skip.Name = "SkipPrologue";
        skip.TooltipText = "Esc";
        skip.Pressed += SkipIntro;
        curtain.AddChild(skip);

        string[] lines =
        [
            Loc.T("하늘이 아홉 별을 떨어뜨리자, 땅 밑으로 맥이 흐르기 시작했다."),
            Loc.T("삼백 년 동안 맥을 묶어 온 천추가 검은 달이 뜬 밤 일곱 조각으로 깨졌다."),
            Loc.T("난세 24년. 조각을 쥔 자가 하늘을 묶는다."),
        ];
        Tween tween = curtain.CreateTween().SetParallel();
        Control? previous = null;
        double start = 0.20;
        const double Cut = 0.74;
        bool moveCamera = !UiFx.Still && !GameOptions.LowGraphics && !GameOptions.ReduceCameraMotion;
        Vector2[] cameraStops = [new(-10, 2), new(0, -7), new(-12, -4)];
        for (int i = 0; i < lines.Length; i++)
        {
            Texture2D? texture = KeyArt.Load(OpeningArt[i])
                ?? KeyArt.Load($"res://assets/story/prologue_{i + 1}_960.png");
            Control panel = texture is null
                ? new ColorRect { Color = UiPalette.Void }
                : new TextureRect
                {
                    Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
            panel.Size = curtain.Size;
            panel.PivotOffset = curtain.Size * 0.5f;
            panel.MouseFilter = Control.MouseFilterEnum.Ignore;
            panel.Modulate = Colors.Transparent;
            artStack.AddChild(panel);

            Label caption = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(82, 264),
                new Vector2(Width - 164, 49), UiPalette.Cream, HorizontalAlignment.Center);
            caption.AddThemeFontSizeOverride("font_size", 16);
            caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            caption.VerticalAlignment = VerticalAlignment.Center;
            caption.Text = lines[i];
            caption.MouseFilter = Control.MouseFilterEnum.Ignore;
            caption.Modulate = Colors.Transparent;
            curtain.AddChild(caption);

            // Keep the preceding shot opaque until the incoming plate covers it.
            double duration = Math.Clamp(lines[i].Length / (Loc.IsEnglish ? 22.0 : 13.0) + 0.85, 3.2, 5.4);
            tween.TweenProperty(panel, "modulate", Colors.White, Cut).SetDelay(start).SetTrans(Tween.TransitionType.Sine);
            if (moveCamera)
            {
                panel.Scale = Vector2.One * 1.025f;
                tween.TweenProperty(panel, "scale", Vector2.One * 1.065f, duration).SetDelay(start)
                    .SetTrans(Tween.TransitionType.Sine);
                tween.TweenProperty(panel, "position", cameraStops[i], duration).SetDelay(start)
                    .SetTrans(Tween.TransitionType.Sine);
            }
            tween.TweenProperty(caption, "modulate", Colors.White, 0.30).SetDelay(start + 0.34);
            tween.TweenProperty(caption, "modulate", Colors.Transparent, 0.28).From(Colors.White).SetDelay(start + duration - 0.32);
            if (previous is { } old)
            {
                tween.TweenCallback(Callable.From(old.Hide)).SetDelay(start + Cut);
            }
            previous = panel;
            start += duration;
        }

        curtain.MoveChild(skip, -1);
        tween.TweenCallback(Callable.From(() => Reveal(quick: false))).SetDelay(start);
        tween.Chain().TweenProperty(curtain, "modulate:a", 0f, 0.65).SetTrans(Tween.TransitionType.Sine);
        tween.Chain().TweenCallback(Callable.From(EndIntro));
        _intro = curtain;
        _introTween = tween;
        if (_fade is not null)
        {
            layer.MoveChild(_fade, -1);
        }
    }

    private void SkipIntro()
    {
        _introTween?.Kill();
        EndIntro();
        if (_logo is { Visible: false })
        {
            Reveal(quick: true);
        }
    }

    private void EndIntro()
    {
        _intro?.QueueFree();
        _intro = null;
        _introTween = null;
    }

    /// <summary>Brings the logo and the menu in: the name settles from a little larger, the rule draws out, the buttons slide.</summary>
    private void Reveal(bool quick)
    {
        if (GameOptions.ReduceCameraMotion || (quick && TownSpatialView.ExplorationEnabled))
        {
            if (_logo != null)
            {
                _logo.Show();
                _logo.Modulate = Colors.White;
            }
            foreach (Control item in _menuItems)
            {
                item.Show();
                item.Modulate = Colors.White;
            }
            return;
        }
        if (_logo is not null)
        {
            _logo.Show();
            if (UiFx.Still || quick)
            {
                _logo.Modulate = Colors.White;
                UiFx.SlideIn(_logo, new Vector2(-16, 0), 0.2, 0.6);
            }
            else
            {
                _logo.Modulate = new Color(1f, 1f, 1f, 0f);
                _logo.PivotOffset = new Vector2(60, 40);
                _logo.Scale = new Vector2(1.08f, 1.08f);
                Tween tween = _logo.CreateTween().SetParallel();
                tween.TweenProperty(_logo, "modulate:a", 1f, 1.0).SetTrans(Tween.TransitionType.Sine);
                tween.TweenProperty(_logo, "scale", Vector2.One, 1.6).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                if (_logo.GetNodeOrNull<Control>("Rule") is { } rule)
                {
                    rule.Scale = new Vector2(0f, 1f);
                    tween.TweenProperty(rule, "scale:x", 1f, 0.9).SetDelay(0.5).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                }

                GameAudio.Play("bong_001", -12f, 200);
                _glintClock = 4.6;
            }
        }

        for (int i = 0; i < _menuItems.Count; i++)
        {
            Control item = _menuItems[i];
            item.Show();
            item.Modulate = Colors.White;
            UiFx.SlideIn(item, new Vector2(11, 0), (quick ? 0.04 : 0.25) + i * 0.04, 0.28);
        }
    }

    private const string GlintShader = @"shader_type canvas_item;
uniform float sweep = -1.0;
void fragment() {
    vec4 c = texture(TEXTURE, UV) * COLOR;
    float d = abs((SCREEN_UV.x + SCREEN_UV.y * 0.35) - sweep);
    c.rgb += vec3(1.0, 0.95, 0.8) * smoothstep(0.05, 0.0, d) * 0.55 * c.a;
    COLOR = c;
}";

    /// <summary>Marks a menu entry as the one Enter will open: it takes the hover look and a small lift.</summary>
    private void Select(int index)
    {
        _selected = index;
        for (int i = 0; i < _buttons.Count; i++)
        {
            Button button = _buttons[i];
            if (_menuPaint is not null)
            {
                _menuPaint.Highlight(button, i == index);
                continue;
            }
            string piece = i == 0 ? "button_primary" : "button";
            using StyleBox normal = UiKit.Box(i == index ? piece + "_hover" : piece);
            button.AddThemeStyleboxOverride("normal", normal);
            button.AddThemeColorOverride("font_color", i == 0 ? UiPalette.OnGold : i == index ? UiPalette.GoldHi : UiPalette.Cream);
        }
    }

    internal GameMenu? PhoneMenu => _menu;
    internal SaveSlotInfo? PhoneSave => _latest;
    internal NewGamePanel? PhoneSetup => _newGame is { Visible: true } ? _newGame : null;
    internal bool PhoneNotice => _crashNotice != null;
    internal bool PhoneDetails => _letterPicker != null || _annals is { Visible: true }
        || _credits is { Visible: true } || _achievements is { Visible: true } || _codex is { Visible: true }
        || _newGame is { PhoneWorld: true };

    internal Campaign.PhoneBook? ReadPhonePage(bool inspect)
    {
        if (_codex is { Visible:true }) return _codex.PhonePage(inspect);
        if (_annals is { Visible:true }) return _annals.PhonePage();
        if (_achievements is { Visible:true } || _credits is { Visible:true })
        {
            bool credits = _credits is { Visible:true };
            var b = new Campaign.PhoneBook(credits ? "credits" : "deeds", credits
                ? (Loc.T("만든 사람들")) : (Loc.C("phone", "업적")));
            b.Contents(credits ? _credits : _achievements);
            return b;
        }
        if (_letterPicker != null)
        {
            var b = new Campaign.PhoneBook("letters", Loc.T("이야기"));
            b.Contents(_letterPicker);
            return b;
        }
        return _newGame?.PhoneSetting;
    }

    internal void PreparePhone()
    {
        if (_layer != null) _layer.Visible = false;
    }

    internal void ShowPhoneDetails(bool visible)
    {
        if (_layer != null) _layer.Visible = visible;
    }

    internal string? PhoneEntry(Entry entry) => _entries.Find(e => e.Action == entry).Label;

    internal void ChoosePhone(Entry entry)
    {
        int index = _entries.FindIndex(e => e.Action == entry);
        if (index >= 0) Activate(index);
    }

    internal void ClosePhonePage()
    {
        if (PhoneDetails) _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.Escape });
    }

    internal void ClosePhoneSetup() => _newGame?.Close();

    private void Activate(int index)
    {
        if (_leaving)
        {
            return;
        }

        _idleCode.Stop();
        Select(index);
        if (index < _buttons.Count)
        {
            UiFx.Punch(_buttons[index], 0.08f);
        }

        switch (_entries[index].Action)
        {
            case Entry.Continue when _latest is not null:
                GameAudio.Play("bookOpen", -6f, 100);
                if (Campaign.CampaignScene.LoadInto(ContentPaths.Selection, _latest.Key, GetTree()) is { } problem)
                {
                    _menu?.Toast(Loc.T("불러오지 못했다") + ": " + problem, bad: true);
                }

                break;
            case Entry.NewCampaign:
                GameAudio.Play("bookOpen", -6f, 100);
                _newGame ??= BuildNewGame();
                if (TouchDeck.Portrait) _newGame.PhoneSetMode(GameStart.Kind.Court);
                _newGame.Open();
                break;
            case Entry.Load:
                _menu?.Open(toLoad: true);
                break;
            case Entry.Letters:
                OpenLetterPicker();
                break;
            case Entry.Maenaru:
                GameAudio.Play("bookOpen", -6f, 100);
                Campaign.CampaignHandoff.Abandon();
                Campaign.CampaignHandoff.Run = null;
                Campaign.CampaignHandoff.ClearHeroChoice();
                GameStart.Pending = new GameStart(GameStart.Kind.Hero, "border", null, "core:culture/cheonwon", 7) { Maenaru = true };
                Leave(Main.CampaignScenePath);
                break;
            case Entry.Skirmish:
                GameAudio.Play("drawKnife1", -6f, 100);
                _newGame ??= BuildNewGame();
                _newGame.OpenSkirmish();
                break;
            case Entry.GreatBattle:
                // Two hosts of some three thousand men each, two cultures drawn from the clock: the large war on any machine.
                GameAudio.Play("drawKnife1", -6f, 100);
                GameStart.Pending = GreatBattleStart();
                Leave(Main.BattleScenePath);
                break;
            case Entry.Annals:
                OpenAnnals();
                break;
            case Entry.World:
                OpenCodex();
                break;
            case Entry.Touch:
                GetTree().Root.GetNodeOrNull<TouchDeck>("PhoneControls/TouchDeck")?.OpenGuide();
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

    /// <summary>A great battle between two of the old seven cultures, picked from the clock.</summary>
    private static GameStart GreatBattleStart()
    {
        string[] cultures = { "hanmoe", "cheonwon", "amanagi", "karamsar", "eldmark", "jargai", "mahadipa" };
        ulong seed = (ulong)Time.GetTicksMsec() ^ (ulong)DateTime.Now.Ticks;
        int left = (int)(seed % (ulong)cultures.Length);
        int right = (left + 1 + (int)(seed / 7 % (ulong)(cultures.Length - 1))) % cultures.Length;
        return new GameStart(GameStart.Kind.Skirmish, string.Empty, "core:culture/" + cultures[left], "core:culture/" + cultures[right], seed) { Grand = true };
    }

    private int IndexOf(Entry action) => Math.Max(0, _entries.FindIndex(e => e.Action == action));

    /// <summary>A gradient from clear to the ink colour, downwards or to the right.</summary>
    internal static TextureRect Shade(Vector2 position, Vector2 size, bool vertical, float strength, bool reverse = false)
    {
        var gradient = new Gradient();
        Color ink = UiPalette.Void;
        if (vertical)
        {
            gradient.SetColor(0, new Color(ink, reverse ? strength : 0f));
            gradient.SetColor(1, new Color(ink, reverse ? 0f : strength));
        }
        else
        {
            gradient.SetColor(0, new Color(ink, reverse ? 0f : strength));
            gradient.SetColor(1, new Color(ink, reverse ? strength : 0f));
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

}
