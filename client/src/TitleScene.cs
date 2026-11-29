using System;
using System.Globalization;
using Godot;

namespace Hanul.Client;

/// <summary>
/// The front door of the game: the key art, the title and a three-line menu. Enter opens the campaign, B a skirmish
/// battle and Esc leaves. Command-line switches bypass it, so the tooling and screenshots keep their direct routes.
/// </summary>
public partial class TitleScene : Node2D
{
    private const string KeyArtPath = "res://assets/keyart/title_keyart_960.png";
    private const int Width = 640;
    private const int Height = 360;

    private string? _screenshotPath;
    private int _screenshotFrame = 4;
    private int _frames;
    private Label? _hint;
    private ColorRect? _fade;
    private bool _leaving;
    private double _blink;

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--title-screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--title-screenshot=".Length..];
            }
            else if (arg.StartsWith("--screenshot-frame=", StringComparison.Ordinal))
            {
                _screenshotFrame = int.Parse(arg["--screenshot-frame=".Length..], CultureInfo.InvariantCulture);
            }
        }

        var layer = new CanvasLayer();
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

        // A dark band so the title and the menu read over the painting.
        layer.AddChild(new ColorRect { Color = new Color(0.05f, 0.04f, 0.07f, 0.72f), Position = new Vector2(0, Height - 118), Size = new Vector2(Width, 118) });

        var title = new Label { Text = "한울", Position = new Vector2(24, Height - 112), Scale = new Vector2(3, 3) };
        PixelFont.Apply(title);
        title.AddThemeColorOverride("font_color", UiSkin.Cream);
        layer.AddChild(title);

        var subtitle = new Label { Text = "하늘 아래 일곱 나라, 여덟 겨레 — 한 장수의 생애", Position = new Vector2(26, Height - 70) };
        PixelFont.Apply(subtitle, small: true);
        subtitle.AddThemeColorOverride("font_color", new Color("#d8c9a3"));
        layer.AddChild(subtitle);

        var menu = new Label
        {
            Text = "Enter  유세를 시작한다 (국경 전쟁)\nB  소규모 전투\nEsc  나가기",
            Position = new Vector2(Width - 250, Height - 104),
        };
        PixelFont.Apply(menu);
        menu.AddThemeColorOverride("font_color", UiSkin.Cream);
        layer.AddChild(menu);

        _hint = new Label { Text = "C 궁정 · M 병합 · R 약탈 · 전투에서는 직접 장수가 되어 싸운다", Position = new Vector2(26, Height - 30) };
        PixelFont.Apply(_hint, small: true);
        _hint.AddThemeColorOverride("font_color", new Color("#9a8c6a"));
        layer.AddChild(_hint);

        var credit = new Label { Text = "시안 · 그림과 음악은 생성 초안", Position = new Vector2(Width - 180, 6), Size = new Vector2(170, 12), HorizontalAlignment = HorizontalAlignment.Right };
        PixelFont.Apply(credit, small: true);
        credit.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f, 0.55f));
        layer.AddChild(credit);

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
            _hint.Modulate = new Color(1f, 1f, 1f, 0.65f + 0.35f * (float)Math.Sin(_blink * 2.0));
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
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || _leaving)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Enter:
            case Key.KpEnter:
            case Key.Space:
                GameAudio.Play("bookOpen", -6f, 100);
                Leave(Main.CampaignScenePath);
                break;
            case Key.B:
                GameAudio.Play("drawKnife1", -6f, 100);
                Leave(Main.BattleScenePath);
                break;
            case Key.Escape:
                GetTree().Quit();
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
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
