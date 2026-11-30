using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The note the title shows after a run that ended without closing: it says the war is safe in the autosave when
/// there is one, and opens the log folder for a bug report.
/// </summary>
public partial class CrashNotice : Control
{
    private const float W = 300;
    private const float H = 100;

    public CrashNotice(bool hasSave)
    {
        MouseFilter = MouseFilterEnum.Stop;
        Size = new Vector2(640, 360);
        AddChild(new ColorRect { Color = new Color(UiPalette.Void, 0.6f), Size = Size });
        Panel card = Widgets.Panel("panel_title", new Vector2((640 - W) / 2f, (360 - H) / 2f), new Vector2(W, H));
        AddChild(card);
        bool screen = CrashGuard.SceneFailedToOpen;
        string heading = screen ? Loc.T("화면을 여는 중에 오류가 났습니다") : Loc.T("지난번 게임이 갑자기 끝났습니다");
        card.AddChild(Widgets.Text(heading, TextStyle.Heading, new Vector2(14, 8), color: UiPalette.GoldHi));
        string saved = hasSave ? Loc.T("자동 저장은 남아 있으니 이어하기로 돌아갈 수 있습니다.") : Loc.T("저장한 유세가 없어 처음부터 시작합니다.");
        string body = (screen ? Loc.T("타이틀로 돌아왔습니다.") + " " : string.Empty) + saved
            + " " + Loc.T("오류 기록을 보내 주시면 고치는 데 큰 도움이 됩니다.");
        // Text after the wrap mode: a label made with its text on one line keeps that width.
        Label text = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 32), new Vector2(W - 28, 50));
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.Text = body;
        card.AddChild(text);
        Button logs = Widgets.Button(Loc.T("기록 폴더 열기"), new Vector2(14, H - 32), new Vector2(120, 22), small: true);
        logs.Pressed += () => OS.ShellOpen(CrashGuard.LogFolder);
        card.AddChild(logs);
        Button ok = Widgets.Button(Loc.T("확인") + "  Enter", new Vector2(W - 110, H - 32), new Vector2(96, 22), primary: true, small: true);
        ok.Pressed += Close;
        card.AddChild(ok);
    }

    public override void _Ready() => UiFx.PopIn(this);

    /// <summary>Enter or Esc closes; every other key is held so the menu behind does not move.</summary>
    public void HandleKey(Key key)
    {
        if (key is Key.Enter or Key.KpEnter or Key.Escape)
        {
            Close();
        }
    }

    public void Close()
    {
        CrashGuard.Acknowledge();
        QueueFree();
    }
}
