using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (int Way, int Current, int Rate)? _gateDraft;
    private (int Hour, int Way, int Rate, int Court, bool Blocks)? _gateForecast;

    private void CollectRoads(CampaignWorld world, City city)
    {
        foreach (int index in world.WaysOf(city.Region))
        {
            if (index < 0 || !world.Gateable(world.Ways[index]))
            {
                continue;
            }

            Way way = world.Ways[index];
            int other = way.A == city.Region ? way.B : way.A;
            int tariff = world.CargoTollPermille(way);
            bool closed = world.TradeWarClosureBetween(way.A, way.B) != WartimeTradeClosure.None;
            string destination = _run!.RegionName(other);
            Row(index, closed ? UiPalette.Vermilion : tariff > 0 ? UiPalette.Gold : UiPalette.Cream,
                closed ? Loc.F("{0} (교역 중단)", destination) : destination,
                tariff > 0 ? _run.FactionName(way.TollBy) : Loc.T("관문 없음"),
                (tariff > 0 ? way.Toll : 0).ToString(), CargoRate(tariff), way.TollTaken.ToString("N0"));
        }
    }

    private static string CargoRate(int permille) => $"{permille / 10.0:0.#}%";

    private bool CanSetGate(CampaignWorld world, int way, int rate) =>
        _run is { OrderFaction: >= 0 } run && world.TollObstacle(run.OrderFaction, way, rate) is null;

    private static int CurrentGateRate(CampaignWorld world, Way way) => world.HasActiveToll(way) ? way.Toll : 0;

    private int GateDraftRate(int index, int current) =>
        _gateDraft is { } draft && draft.Way == index && draft.Current == current ? draft.Rate : current;

    private string RoadActions(CampaignWorld world, int index)
    {
        if (index < 0 || !CanSetGate(world, index, 0))
        {
            return string.Empty;
        }

        int current = CurrentGateRate(world, world.Ways[index]);
        int rate = GateDraftRate(index, current);
        string lower = rate > 0 ? Loc.T("Left 관문세 낮추기") : string.Empty;
        string raise = rate < CampaignWorld.MaxToll ? Loc.T("Right 관문세 높이기") : string.Empty;
        string actions = lower.Length > 0 && raise.Length > 0 ? lower + PanelChrome.ActionSeparator + raise : lower + raise;
        if (rate != current)
        {
            string apply = rate == 0 ? Loc.T("Enter 관문 철거") : current == 0 ? Loc.T("Enter 관문 설치") : Loc.T("Enter 관문세 변경");
            actions += PanelChrome.ActionSeparator + apply + PanelChrome.ActionSeparator + Loc.T("X 관문세 변경 취소");
        }
        return actions;
    }

    private string RoadDetail(CampaignWorld world, int index, bool governs)
    {
        if (index < 0)
        {
            return _filter!.Text.Length == 0 ? Loc.T("이 고을에는 관문을 둘 만한 길이 없다.") : Loc.T("검색에 맞는 길이 없습니다.");
        }

        Way way = world.Ways[index];
        string status = world.TradeWarClosureBetween(way.A, way.B) switch
        {
            WartimeTradeClosure.GuardedGates => Loc.T("적군이 고을에 접근해 화물 통행이 중단됐다."),
            WartimeTradeClosure.HostileCourts => Loc.T("두 조정이 전쟁 중이라 상단이 이 길을 쓰지 못한다."),
            _ => string.Empty,
        };
        string rules = Loc.T("외국 상단이 육로에서 화물을 팔 때 물리는 세율이다. 같은 조정의 화물과 해상 교역은 면세다.");
        if (status.Length > 0)
        {
            rules = status + "\n" + rules;
        }
        if (_run!.OrderFaction < 0)
        {
            return rules + "\n" + Loc.T("관문세는 세력의 군주만 바꿀 수 있다.");
        }

        if (!CanSetGate(world, index, 0))
        {
            return rules + "\n" + (world.CargoTollPermille(way) > 0
                ? Loc.T("다른 조정이 이 관문을 맡고 있다.") : Loc.T("우리 조정이 이 길의 어느 쪽도 관할하지 않는다."));
        }

        int current = CurrentGateRate(world, way);
        int rate = governs ? GateDraftRate(index, current) : current;
        if (rate != current)
        {
            int other = way.A == _region ? way.B : way.A;
            rules = Loc.F("{0} 방면 외국 화물세 {1} → {2}", _run.RegionName(other),
                CargoRate(current * CampaignWorld.CargoTollPerRate), CargoRate(rate * CampaignWorld.CargoTollPerRate)) + "\n" + rules;
        }
        int hour = world.Tick / CampaignWorld.TicksPerHour;
        int court = _run.OrderFaction;
        if (_gateForecast is not { } cached || cached.Hour != hour || cached.Way != index || cached.Rate != rate || cached.Court != court)
        {
            _gateForecast = (hour, index, rate, court, world.TollBlocksFoodSupply(court, way, rate));
        }

        return rules + (_gateForecast.Value.Blocks
            ? "\n" + Loc.T("이 세율에서는 이 길로 들어오는 곡물 거래가 막힐 수 있다.") : string.Empty);
    }

    private bool RoadsKey(InputEventKey key, CampaignWorld world)
    {
        if (key.Keycode is not (Key.Left or Key.Right or Key.Enter or Key.KpEnter or Key.X) || !Picked(out int index))
        {
            return false;
        }

        Way way = world.Ways[index];
        int current = CurrentGateRate(world, way);
        int rate = GateDraftRate(index, current);
        if (!CanSetGate(world, index, 0))
        {
            return true;
        }

        if (key.Keycode is Key.Left or Key.Right)
        {
            rate = Math.Clamp(rate + (key.Keycode == Key.Left ? -1 : 1), 0, CampaignWorld.MaxToll);
            _gateDraft = rate == current ? null : (index, current, rate);
        }
        else if (key.Keycode == Key.X)
        {
            _gateDraft = null;
        }
        else if (rate != current)
        {
            CityOrderResult result = _run!.SetRoadToll(index, rate);
            if (result != CityOrderResult.BattlePending)
            {
                _gateDraft = null;
                _gateForecast = null;
            }
            ShowCityOrder(result, rate == 0 ? Loc.T("관문을 거뒀다.") : Loc.F("관문세를 {0}단으로 정했다.", rate), "bookFlip1");
            return true;
        }

        Refresh();
        return true;
    }
}
