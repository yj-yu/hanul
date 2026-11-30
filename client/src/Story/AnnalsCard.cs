using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// 천추사, the annals card: every age the player finished, newest first, with its ending, its courts and their fates, its
/// people of renown and the relics they bore, and its bloodiest fields; and the switch that carries the annals into new
/// worlds, where they become ruins, barrows and haunted fields.
/// </summary>
public partial class AnnalsCard : Control
{
    private const float W = 500;
    private const float H = 320;
    private readonly ContentDatabase _content;
    private ScrollContainer? _scroll;
    private VBoxContainer? _column;
    private Button? _carry;

    /// <summary>Raised when the card closes.</summary>
    public event System.Action? Closed;

    public AnnalsCard(ContentDatabase content)
    {
        _content = content;
        MouseFilter = MouseFilterEnum.Stop;
        Size = new Vector2(640, 360);
        Visible = false;
        AddChild(new ColorRect { Color = new Color(UiPalette.Void, 0.7f), Size = Size });
        Panel card = Widgets.Panel("panel_title", new Vector2((640 - W) / 2f, (360 - H) / 2f), new Vector2(W, H));
        card.MouseFilter = MouseFilterEnum.Stop;
        AddChild(card);
        card.AddChild(Widgets.Text(Loc.T("천추사 · 지난 시대의 기록"), TextStyle.Heading, new Vector2(14, 8), color: UiPalette.GoldHi));
        _scroll = new ScrollContainer
        {
            Position = new Vector2(14, 32),
            Size = new Vector2(W - 28, H - 72),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        card.AddChild(_scroll);
        _column = new VBoxContainer { CustomMinimumSize = new Vector2(W - 40, 0) };
        _column.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(_column);

        _carry = Widgets.Button(string.Empty, new Vector2(14, H - 34), new Vector2(250, 22), small: true);
        _carry.Pressed += () =>
        {
            AgeBook.CarryIntoNewWorlds = !AgeBook.CarryIntoNewWorlds;
            RefreshCarry();
        };
        card.AddChild(_carry);
        Button close = Widgets.Button(Loc.T("닫기") + "  Esc", new Vector2(W - 110, H - 34), new Vector2(96, 22), small: true);
        close.Pressed += Close;
        card.AddChild(close);
    }

    public void Open()
    {
        Fill();
        RefreshCarry();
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

    /// <summary>Keys while open: arrows and page keys scroll, C flips carrying the annals, Esc and Enter close.</summary>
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
            case Key.C:
                _carry?.EmitSignal(BaseButton.SignalName.Pressed);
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

    private void Fill()
    {
        if (_column is null)
        {
            return;
        }

        foreach (Node child in _column.GetChildren())
        {
            child.QueueFree();
        }

        WorldLegacy annals = AgeBook.Annals;
        if (annals.Ages.Count == 0)
        {
            _column.AddChild(Wrapped(Loc.T("아직 기록된 시대가 없다. 한 판을 끝내면 그 시대의 나라와 영웅, 유물과 싸움터가 여기 남고, 다음 세계에 폐허와 무덤과 원혼의 들판으로 이어진다."), TextStyle.Body, UiPalette.Cream));
            return;
        }

        _column.AddChild(Wrapped(Loc.T("끝낸 판마다 한 시대가 된다. 새 세계는 가장 최근의 시대들을 땅에 품는다: 무너진 도읍은 폐허로, 영웅의 마지막 자리는 그가 들던 보물을 품은 무덤으로, 피가 가장 많이 흐른 들판은 원혼의 들판으로."), TextStyle.Muted, null));
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        for (int a = annals.Ages.Count - 1; a >= 0; a--)
        {
            foreach ((string text, bool heading) in AgeText.Lines(_content, annals.Ages[a]))
            {
                _column.AddChild(Wrapped(text, heading ? TextStyle.Body : TextStyle.Small, heading ? UiPalette.Gold : UiPalette.Cream));
            }

            _column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        }
    }

    private void RefreshCarry()
    {
        if (_carry is not null)
        {
            _carry.Text = AgeBook.CarryIntoNewWorlds ? Loc.T("C · 새 세계에 이어 간다 · 켬") : Loc.T("C · 새 세계에 이어 간다 · 끔");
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
