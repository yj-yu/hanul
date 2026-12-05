using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private ColorRect? _workCancelDim;
    private DoorCard? _workCancelCard;

    private void BuildWorkCancellation()
    {
        _workCancelDim = new ColorRect
        {
            Size = Size, Color = new Color(UiPalette.Void, 0.65f),
            MouseFilter = MouseFilterEnum.Stop, Visible = false, ZIndex = 2,
        };
        AddChild(_workCancelDim);
        _workCancelCard = new DoorCard
        {
            Name = "WorkCancellation", Position = new Vector2((PanelWidth - 320f) / 2, 53), SelectOnHover = false,
        };
        _workCancelDim.AddChild(_workCancelCard);
        _workCancelCard.Closed += _workCancelDim.Hide;
    }

    private int WorkCancelIndex(CampaignRun run, int region, CityProject project) =>
        ReferenceEquals(run, _run) && _region == region && _page == Page.Build
            && run.World.MayGovern(run.PlayerId, region) && run.World.CityAt(region) is { } city
            ? city.Projects.IndexOf(project) : -1;

    private void OpenWorkCancellation(CityProject project)
    {
        CampaignRun run = _run!;
        int region = _region;
        string name = (project.Kind == CityWorkKind.District
            ? run.World.DistrictList[project.Def].Names.Local() : run.World.WorkshopList[project.Def].Names.Local())
            + (project.Kind == CityWorkKind.Level ? Loc.T(" 늘리기") : string.Empty);
        string refund = CityText.ExactSilver(project.CancellationRefund);
        CloseQuickMenu();
        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
        _workCancelDim!.Show();
        _workCancelCard!.Open(Choices);

        (string, string, IReadOnlyList<DoorChoice>) Choices()
        {
            string title = Loc.T("공사 중단");
            int index = WorkCancelIndex(run, region, project);
            if (index < 0)
                return (title, Loc.T("이 공사는 더 이상 중단할 수 없습니다."), [new DoorChoice(Loc.T("닫기"), null, () => { })]);

            string stage = index == 0 ? Loc.T("진행 중") : Loc.F("대기 순번 {0}", index);
            string body = Loc.F("{0} ({1})\n돌려받는 은 {2}", name, stage, refund);
            if (project.Done > 0 || project.DaysLeft < project.Days)
                body += "\n" + Loc.T("지금까지 진행한 작업은 사라집니다.");
            return (title, body, [new DoorChoice(Loc.T("공사 유지"), null, () => { }),
                new DoorChoice(Loc.T("공사 중단 확정"), null, Confirm)]);
        }

        void Confirm()
        {
            int index = WorkCancelIndex(run, region, project);
            CityOrderResult result = index >= 0 ? run.CityCancel(region, index) : CityOrderResult.Rejected;
            ShowCityOrder(result, Loc.F("공사를 중단하고 은 {0}을 돌려받았습니다.", refund));
        }
    }
}
