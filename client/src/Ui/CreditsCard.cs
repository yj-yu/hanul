using System.Collections.Generic;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The credits and licences: who made the game, the engine, fonts, sounds and pieces it is built on and the terms
/// they come under, ending with the Godot licence text itself. The engine's MIT licence and the font's OFL ask
/// that their notices travel with the game, and this card is where a player (or a store reviewer) finds them.
/// </summary>
public partial class CreditsCard : Control
{
    private const float W = 440;
    private const float H = 300;
    private ScrollContainer? _scroll;

    /// <summary>Raised when the card closes.</summary>
    public event System.Action? Closed;

    /// <summary>Credit rows: a heading, then the lines under it.</summary>
    public static IReadOnlyList<(string Heading, string[] Lines)> Rows() => new (string, string[])[]
    {
        (Loc.T("천추"), new[] { "HEAVENSPIRE", Loc.T("기획과 감독 · Youngjae"), Loc.T("개발 · Claude (Anthropic)와 함께") }),
        (Loc.T("엔진"), new[] { Loc.T("Godot Engine · MIT 라이선스"), "© 2014-present Godot Engine contributors, © 2007-2014 Juan Linietsky, Ariel Manzur", Loc.T(".NET 런타임 · MIT 라이선스 · © .NET Foundation and contributors") }),
        (Loc.T("글꼴"), new[] { Loc.T("갈무리 (Galmuri) · SIL Open Font License 1.1"), "© 2019-2025 Lee Minseo (quiple.dev)" }),
        (Loc.T("화면 조각과 효과음"), new[] { Loc.T("Kenney · Pixel UI Pack, Interface Sounds 외 · CC0 (공유 저작물)"), "www.kenney.nl" }),
        (Loc.T("그림과 음악"), new[]
        {
            Loc.T("병사 스프라이트, 대륙 지도, 전장의 땅, 화면 장식은 게임 저장소 안의 생성기로 그렸다."),
            Loc.T("초상화, 대표 그림, 음악은 생성 초안이며 출시 전에 바뀔 수 있다."),
        }),
        (Loc.T("고마운 분들"), new[] { Loc.T("체험판을 해 보고 의견을 보내 주신 모든 분") }),
    };

    public CreditsCard()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Size = new Vector2(640, 360);
        Visible = false;
        var shade = new ColorRect { Color = new Color(UiPalette.Void, 0.7f), Size = Size };
        AddChild(shade);
        Panel card = Widgets.Panel("panel_title", new Vector2((640 - W) / 2f, (360 - H) / 2f), new Vector2(W, H));
        card.MouseFilter = MouseFilterEnum.Stop;
        AddChild(card);
        card.AddChild(Widgets.Text(Loc.T("만든 사람들 · 라이선스"), TextStyle.Heading, new Vector2(14, 8), color: UiPalette.GoldHi));

        _scroll = new ScrollContainer
        {
            Position = new Vector2(14, 30),
            Size = new Vector2(W - 28, H - 68),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        card.AddChild(_scroll);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(W - 40, 0) };
        column.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(column);
        foreach ((string heading, string[] lines) in Rows())
        {
            column.AddChild(Wrapped(heading, TextStyle.Body, UiPalette.Gold));
            foreach (string line in lines)
            {
                column.AddChild(Wrapped(line, TextStyle.Small, UiPalette.Cream));
            }

            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        }

        column.AddChild(Wrapped(Loc.T("Godot 엔진 라이선스 전문"), TextStyle.Body, UiPalette.Gold));
        column.AddChild(Wrapped(Engine.GetLicenseText(), TextStyle.Muted, null));

        Button close = Widgets.Button(Loc.T("닫기") + "  Esc", new Vector2(W - 110, H - 32), new Vector2(96, 22), small: true);
        close.Pressed += Close;
        card.AddChild(close);
        card.AddChild(Widgets.Text(Loc.T("↑↓ · 휠: 넘기기"), TextStyle.Muted, new Vector2(14, H - 28)));
    }

    public void Open()
    {
        Visible = true;
        if (_scroll is not null)
        {
            _scroll.ScrollVertical = 0;
        }

        UiFx.PopIn(this);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>Keys while open: arrows and page keys scroll, Esc and Enter close. True when the key was used.</summary>
    public bool HandleKey(Key key)
    {
        if (!Visible || _scroll is null)
        {
            return false;
        }

        switch (key)
        {
            case Key.Up:
            case Key.W:
                _scroll.ScrollVertical -= 24;
                return true;
            case Key.Down:
            case Key.S:
                _scroll.ScrollVertical += 24;
                return true;
            case Key.Pageup:
                _scroll.ScrollVertical -= 200;
                return true;
            case Key.Pagedown:
                _scroll.ScrollVertical += 200;
                return true;
            case Key.Escape:
            case Key.Enter:
            case Key.KpEnter:
                Close();
                return true;
            default:
                return true;
        }
    }

    private static Label Wrapped(string text, TextStyle style, Color? color)
    {
        Label label = Widgets.Text(text, style, Vector2.Zero, color: color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(W - 44, 0);
        return label;
    }
}
