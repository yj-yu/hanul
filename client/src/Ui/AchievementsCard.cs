using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>
/// The achievements list: every deed the player can be remembered for, how far each has come, the silver the
/// unlocked ones add to a new hero's purse, and the hidden ones kept as question marks until they are earned.
/// </summary>
public partial class AchievementsCard : Control
{
    private const float W = 440;
    private const float H = 300;
    private readonly ScrollContainer _scroll;

    /// <summary>Raised when the card closes.</summary>
    public event System.Action? Closed;

    public AchievementsCard(ContentDatabase content)
    {
        MouseFilter = MouseFilterEnum.Stop;
        Size = new Vector2(640, 360);
        Visible = false;
        AddChild(new ColorRect { Color = new Color(UiPalette.Void, 0.7f), Size = Size });
        Panel card = Widgets.Panel("panel_title", new Vector2((640 - W) / 2f, (360 - H) / 2f), new Vector2(W, H));
        card.MouseFilter = MouseFilterEnum.Stop;
        AddChild(card);
        AchievementLedger ledger = Achievements.Ledger(content);
        card.AddChild(Widgets.Text(Loc.F("업적 {0}/{1}", ledger.UnlockedCount, ledger.All.Count), TextStyle.Heading, new Vector2(14, 8), color: UiPalette.GoldHi));
        card.AddChild(Widgets.Text(Loc.F("새 영웅의 전대에 은 {0} 더함", ledger.SilverBonus), TextStyle.Small, new Vector2(W - 200, 12), new Vector2(186, 16), UiPalette.Cream, HorizontalAlignment.Right));

        _scroll = new ScrollContainer
        {
            Position = new Vector2(14, 32),
            Size = new Vector2(W - 28, H - 70),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        card.AddChild(_scroll);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(W - 40, 0) };
        column.AddThemeConstantOverride("separation", 1);
        _scroll.AddChild(column);
        for (int i = 0; i < ledger.All.Count; i++)
        {
            AchievementDef def = ledger.All[i];
            bool done = ledger.IsUnlocked(i);
            bool secret = def.Hidden && !done;
            string head = (done ? "★ " : "☆ ") + (secret ? "???" : def.Names.Local());
            if (!done && def.Count > 1)
            {
                head += $"  {ledger.Progress(i)}/{def.Count}";
            }

            if (def.Silver > 0)
            {
                head += "  " + Loc.F("(은 +{0})", def.Silver);
            }

            column.AddChild(Wrapped(head, TextStyle.Body, done ? UiPalette.Gold : UiPalette.Cream));
            column.AddChild(Wrapped(secret ? Loc.T("숨겨진 업적") : def.Description?.Local() ?? string.Empty, TextStyle.Muted, null));
        }

        Button close = Widgets.Button(Loc.T("닫기") + "  Esc", new Vector2(W - 110, H - 32), new Vector2(96, 22), small: true);
        close.Pressed += Close;
        card.AddChild(close);
        card.AddChild(Widgets.Text(Loc.T("↑↓ · 휠: 넘기기"), TextStyle.Muted, new Vector2(14, H - 28)));
    }

    public void Open()
    {
        Visible = true;
        _scroll.ScrollVertical = 0;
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
        if (!Visible)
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
