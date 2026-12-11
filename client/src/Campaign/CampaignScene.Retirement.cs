using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Control? _retirementDialog;

    private void OpenRetirementReview(RetirementQuote quote)
    {
        if (_retirementDialog is not null || _run is not { Hero: { } hero } run || hero.Id != quote.Elder)
        {
            return;
        }

        const int width = 370;
        const int height = 202;
        var layer = new CanvasLayer { Layer = 20 };
        var dialog = new Control { Name = "RetirementReview", Size = new Vector2(640, 360), MouseFilter = Control.MouseFilterEnum.Stop };
        _retirementDialog = dialog;
        AddChild(layer);
        layer.AddChild(dialog);
        dialog.AddChild(new ColorRect
        {
            Size = dialog.Size, Color = new Color(UiPalette.Void, 0.68f), MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        Panel panel = Widgets.Panel("panel_title", new Vector2((640 - width) / 2, (360 - height) / 2), new Vector2(width, height));
        dialog.AddChild(panel);
        panel.AddChild(Widgets.Text(Loc.T("이야기 인계"), TextStyle.Heading, new Vector2(12, 8),
            new Vector2(width - 48, 20), UiPalette.GoldHi));
        panel.AddChild(PanelChrome.CloseButton(width, "Esc", CloseRetirementReview));
        var summary = Widgets.Text(RetirementSummary(run, quote), TextStyle.Body, new Vector2(12, 38),
            new Vector2(width - 24, 121), UiPalette.Cream);
        summary.Name = "RetirementSummary";
        summary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        summary.AddThemeConstantOverride("line_spacing", 4);
        panel.AddChild(summary);
        Button cancel = Widgets.Button(Loc.T("돌아가기"), new Vector2(12, height - 42), new Vector2(76, 28), small: true);
        cancel.Name = "RetirementCancel";
        cancel.FocusMode = Control.FocusModeEnum.All;
        cancel.Pressed += CloseRetirementReview;
        panel.AddChild(cancel);
        Button confirm = Widgets.Button(Loc.T("이 인물로 이어가기"), Vector2.Zero,
            Vector2.Zero, primary: true, small: true);
        confirm.Name = "RetirementConfirm";
        confirm.FocusMode = Control.FocusModeEnum.All;
        confirm.GrowHorizontal = Control.GrowDirection.Begin;
        confirm.GrowVertical = Control.GrowDirection.Begin;
        panel.AddChild(confirm);
        confirm.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        confirm.OffsetLeft = -174;
        confirm.OffsetRight = -12;
        confirm.OffsetTop = -42;
        confirm.OffsetBottom = -12;
        confirm.Pressed += () =>
        {
            if (!ReferenceEquals(_run, run) || run.Hero is not { } currentHero
                || run.World.QuoteRetirement(currentHero, quote.TransfersRelief) is not { } current)
            {
                summary.Text = Loc.T("지금은 이야기를 넘길 수 없다.");
                confirm.Disabled = true;
                return;
            }

            if (current != quote)
            {
                quote = current;
                summary.Text = RetirementSummary(run, current) + "\n\n" + Loc.T("인계 내용이 바뀌었다. 다시 확인해 주세요.");
                cancel.GrabFocus();
                return;
            }

            CloseRetirementReview();
            run.Retire(current);
            if (!run.Time.Running)
            {
                run.StepOnce(wait: false);
            }
            GameAudio.UiConfirm();
        };
        run.Time.HoldWhile(ClockHold.Menu, true);
        cancel.GrabFocus();
    }

    private void CloseRetirementReview()
    {
        if (_retirementDialog is not { } dialog)
        {
            return;
        }

        _retirementDialog = null;
        dialog.Hide();
        dialog.GetParent().QueueFree();
        _run?.Time.HoldWhile(ClockHold.Menu, _menu is { IsOpen: true });
    }

    private static string RetirementSummary(CampaignRun run, RetirementQuote quote)
    {
        string mission = quote.TransfersRelief
            ? Loc.F("{0} 구호 임무도 넘긴다. 기한은 {1}까지다.", run.RegionName(quote.Destination), run.DayText(quote.DueDay))
            : quote.Mission >= 0 ? Loc.T("지금 맡은 임무는 은퇴하는 인물에게 남는다.") : string.Empty;
        return string.Join("\n", Loc.F("{0}의 이야기를 이어간다.", run.PersonName(quote.Successor)),
            Loc.F("넘기는 물자  은 {0}, 길양식 {1}끼", quote.Silver, quote.Rations),
            Loc.F("따라가는 길벗 {0}명, 남는 길벗 {1}명", quote.FollowingCompanions, quote.StayingCompanions),
            run.Explorer is not null ? Loc.T("여행 지도와 쉼터 기록도 넘긴다.") : string.Empty, mission).TrimEnd();
    }
}
