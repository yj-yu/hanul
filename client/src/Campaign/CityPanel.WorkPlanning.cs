using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (int Workshop, string Filter)? _workDistrictLink;

    private static bool WorkshopListed(CampaignWorld world, City city, int workshop) =>
        world.WorkshopFits(city, workshop) && world.WorkshopList[workshop].Tier <= city.Tier + 1;

    private static (int Row, string Status, string Detail) WorkshopDistrictNeed(CampaignWorld world, City city, int workshop)
    {
        int district = world.DistrictIndexOf(world.WorkshopList[workshop].District);
        if (district < 0)
            return (-1, CityText.Obstacle(CityObstacle.Place), CityText.Obstacle(CityObstacle.Place));

        string name = world.DistrictList[district].Names.Local();
        int pending = city.Projects.FindIndex(project => project.Kind == CityWorkKind.District && project.Def == district);
        if (pending >= 0)
            return (RowProject * Stride + pending, Loc.T("구역 공사 중"), Loc.F("필요한 {0} 구역이 공사 목록에 있습니다.", name));
        if (!world.DistrictFits(city.Region, district))
            return (-1, CityText.Obstacle(CityObstacle.Place), Loc.F("이 고을에는 {0} 구역을 지을 수 없습니다.", name));

        int row = RowDistrict * Stride + district;
        return city.Districts.Any(existing => existing.Def == district)
            ? (row, Loc.T("공방 자리 없음"), Loc.F("{0} 구역에 빈 공방 자리가 없습니다. 같은 구역을 늘리면 자리가 생깁니다.", name))
            : (row, Loc.T("필요한 구역 없음"), Loc.F("먼저 {0} 구역을 지어야 합니다.", name));
    }

    private static string WorkRequirement(CampaignWorld world, City city, CityWorkKind work, int definition, int target, string obstacle)
    {
        switch (obstacle)
        {
            case CityObstacle.Queue:
                return Loc.F("공사 목록이 {0}건으로 찼습니다. 자리가 나면 새 공사를 시작할 수 있습니다.", CampaignWorld.MaxCityProjects);
            case CityObstacle.Silver:
            {
                int building = work == CityWorkKind.Level ? city.Workshops[target].Def : definition;
                int level = work == CityWorkKind.Level ? world.NextLevel(city, target) : 1;
                long cost = world.WorkCost(city, work, building, level) * 100L;
                return Loc.F("고을 곳간에 은 {0}이 더 필요합니다.", CityText.ExactSilver(cost - (decimal)city.Coffer));
            }
            case CityObstacle.Place when work == CityWorkKind.Workshop && target < 0:
                return WorkshopDistrictNeed(world, city, definition).Detail;
            case CityObstacle.Tier:
            {
                int tier = work == CityWorkKind.District ? world.DistrictList[definition].Tier : world.WorkshopList[definition].Tier;
                return Loc.F("{0}부터 지을 수 있습니다. 필요한 인구는 {1}명입니다.", CityText.TierName(world, tier), world.TierPopulation(tier).ToString("N0"));
            }
            case CityObstacle.Slots when work == CityWorkKind.District:
                return Loc.F("구역 자리가 모두 찼습니다. 이미 지은 구역과 공사 중인 구역을 합해 {0}/{1}입니다.",
                    world.DistrictCount(city), world.TierDistricts(city.Tier));
            case CityObstacle.MaxLevel:
                return Loc.F("완료된 공사와 대기 중인 공사를 합치면 최대 {0}단계입니다.", world.WorkshopList[city.Workshops[target].Def].MaxLevel);
            default:
                return CityText.Obstacle(obstacle);
        }
    }

    private static string WorkPlan(CampaignWorld world, City city, int row)
    {
        if (row / Stride == RowProject)
            return string.Empty;

        var (work, def, target) = Work(world, city, row / Stride, row % Stride);
        int building = work == CityWorkKind.Level ? city.Workshops[target].Def : def;
        int level = work == CityWorkKind.Level ? world.NextLevel(city, target) : 1;
        string? obstacle = world.WorkObstacle(city, work, def, target);
        if (obstacle == CityObstacle.MaxLevel)
            return WorkRequirement(world, city, work, def, target, obstacle) + "\n";

        string price = Loc.F("착수 비용 은 {0}, 기본 공사 기간 {1}일", world.WorkCost(city, work, building, level), world.WorkDays(work, building, level));
        return obstacle is null ? price + "\n" : WorkRequirement(world, city, work, def, target, obstacle) + "\n" + price + "\n";
    }

    private int RequiredDistrictRow(CampaignWorld world, City city, int row)
    {
        if (row < 0 || row / Stride != RowWorkshopDef)
            return -1;

        var (work, def, target) = Work(world, city, RowWorkshopDef, row % Stride);
        return target < 0 && world.WorkObstacle(city, work, def, target) == CityObstacle.Place
            ? WorkshopDistrictNeed(world, city, def).Row : -1;
    }

    private string WorkPlanningActions(CampaignWorld world, City city, int row)
    {
        string actions = RequiredDistrictRow(world, city, row) >= 0 ? Loc.T("G 필요한 구역 보기") + PanelChrome.ActionSeparator : string.Empty;
        return _workDistrictLink is { } link && WorkshopListed(world, city, link.Workshop)
            ? actions + Loc.T("Shift+G 공방으로 돌아가기") + PanelChrome.ActionSeparator : actions;
    }

    private void NavigateWorkPlanning(CampaignWorld world, City city, bool back)
    {
        if (back)
        {
            if (_workDistrictLink is { } link && WorkshopListed(world, city, link.Workshop))
            {
                _workDistrictLink = null;
                FocusWorkRow(RowWorkshopDef * Stride + link.Workshop, link.Filter);
            }
            return;
        }

        if (!Picked(out int row))
            return;

        int destination = RequiredDistrictRow(world, city, row);
        if (destination >= 0)
        {
            _workDistrictLink = (row % Stride, _filter!.Text);
            FocusWorkRow(destination, string.Empty);
        }
    }

    private void FocusWorkRow(int row, string filter)
    {
        CloseQuickMenu();
        _filter!.ReleaseFocus();
        _filter.Text = filter;
        Refresh();
        _selected = _rows.IndexOf(row);
        if (_selected < 0 && filter.Length > 0)
        {
            _filter.Text = string.Empty;
            Refresh();
            _selected = _rows.IndexOf(row);
        }
        Refresh();
    }
}
