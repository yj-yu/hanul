using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private (int Way, int Rate)? _gateDraft;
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

    private string RoadDetail(CampaignWorld world, int index)
    {
        if (index < 0)
        {
            return Loc.T("이 고을에는 관문을 둘 만한 길이 없다.");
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

        if (!CanSetGate(world, index, way.Toll))
        {
            return rules + "\n" + (world.CargoTollPermille(way) > 0
                ? Loc.T("다른 조정이 이 관문을 맡고 있다.") : Loc.T("우리 조정이 이 길의 어느 쪽도 관할하지 않는다."));
        }

        int current = world.HasActiveToll(way) ? way.Toll : 0;
        int rate = _gateDraft is { } draft && draft.Way == index ? draft.Rate : current;
        string quote = rate == current ? string.Empty
            : "\n" + Loc.F("시행안, {0}단, 외국 화물세 {1}", rate, CargoRate(rate * CampaignWorld.CargoTollPerRate));
        int hour = world.Tick / CampaignWorld.TicksPerHour;
        int court = _run.OrderFaction;
        if (_gateForecast is not { } cached || cached.Hour != hour || cached.Way != index || cached.Rate != rate || cached.Court != court)
        {
            _gateForecast = (hour, index, rate, court, world.TollBlocksFoodSupply(court, way, rate));
        }

        return rules + quote + (_gateForecast.Value.Blocks
            ? "\n" + Loc.T("이 세율에서는 이 길로 들어오는 곡물 거래가 막힐 수 있다.") : string.Empty);
    }

    private bool RoadsKey(InputEventKey key, CampaignWorld world)
    {
        if (key.Keycode is not (Key.Left or Key.Right or Key.Enter or Key.KpEnter) || !Picked(out int index))
        {
            return false;
        }

        Way way = world.Ways[index];
        int current = world.HasActiveToll(way) ? way.Toll : 0;
        int rate = _gateDraft is { } draft && draft.Way == index ? draft.Rate : current;
        if (!CanSetGate(world, index, rate))
        {
            return true;
        }

        if (key.Keycode is Key.Left or Key.Right)
        {
            rate = Math.Clamp(rate + (key.Keycode == Key.Left ? -1 : 1), 0, CampaignWorld.MaxToll);
            _gateDraft = (index, rate);
        }
        else if (rate != current)
        {
            _run!.SetRoadToll(index, rate);
            _run.StepOnce();
            _gateDraft = null;
            _gateForecast = null;
            if (way.Toll == rate)
            {
                Notice(rate == 0 ? Loc.T("관문을 거뒀다.") : Loc.F("관문세를 {0}단으로 정했다.", rate));
                GameAudio.Play("bookFlip1", -8f, 100);
            }
        }

        Refresh();
        return true;
    }
}
