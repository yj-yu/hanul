using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Hero, int Region, int Commodity, int Passer)? _marketWait;
    private (int Region, int Commodity, int Units)? _marketReceipt;
    private bool _marketDeliveryNoticePending;

    internal (int Commodity, int Passer)? ActiveMarketDelivery =>
        _marketWait is { } wait ? (wait.Commodity, wait.Passer) : null;

    internal (int Region, int Commodity, int Units)? TakeMarketDeliveryNotice()
    {
        if (!_marketDeliveryNoticePending)
            return null;

        _marketDeliveryNoticePending = false;
        return _marketReceipt;
    }

    internal (int Commodity, int Passer)? MarketDeliveryWaitAt(int region) =>
        _marketWait is { } wait && wait.Region == region ? (wait.Commodity, wait.Passer) : null;

    internal (int Commodity, int Units)? MarketDeliveryReceiptAt(int region) =>
        _marketReceipt is { } receipt && receipt.Region == region ? (receipt.Commodity, receipt.Units) : null;

    internal int? TrackedMarketDelivery(int region, int commodity) => _marketWait is { } wait &&
        wait.Region == region && wait.Commodity == commodity ? wait.Passer : null;

    internal int? MarketDeliveryReceipt(int region, int commodity) => _marketReceipt is { } receipt &&
        receipt.Region == region && receipt.Commodity == commodity ? receipt.Units : null;

    internal bool CanWaitAtSettlement(int region) => Hero is { IsAlive: true, TravelTo: < 0 } hero
        && !World.IsJailed(hero) && World.LocationOf(hero) == region && AwaitingBattle is null;

    internal void WaitForMarketDelivery(int region, int commodity, int passer)
    {
        if (_marketWait is not null || !CanWaitAtSettlement(region) || World.PasserById(passer) is not { } cargo ||
            cargo.To != region || cargo.Goods != commodity || cargo.Units <= 0 || cargo.Start > World.Tick)
        {
            return;
        }

        _marketReceipt = null;
        _marketDeliveryNoticePending = false;
        _marketWait = (HeroId, region, commodity, passer);
        Time.Resume();
    }

    internal void CancelMarketDeliveryWait(int region)
    {
        if (_marketWait is { } wait && wait.Region == region)
        {
            _marketWait = null;
            Time.Pause();
        }
        if (_marketReceipt is { } receipt && receipt.Region == region)
        {
            _marketReceipt = null;
            _marketDeliveryNoticePending = false;
        }
    }

    internal string MarketDeliveryReceiptLine(int commodity, int posted)
    {
        string goods = World.CommodityList[commodity].Names.Local();
        return posted switch
        {
            > 0 => Loc.F("입고 완료, {0} {1}짐", goods, posted),
            < 0 => Loc.F("도적 습격으로 입고되지 않았다, {0} {1}짐", goods, -posted),
            _ => Loc.F("{0} 입고가 취소됐습니다.", goods),
        };
    }

    private void CheckMarketDeliveryWait()
    {
        if (_marketWait is not { } wait)
        {
            return;
        }
        if (HeroId != wait.Hero || !CanWaitAtSettlement(wait.Region))
        {
            _marketWait = null;
            return;
        }

        CampaignEvent? posted = World.Events.FirstOrDefault(e => e.Kind == CampaignEventKind.MarketCargoPosted
            && e.Region == wait.Region && e.Value == wait.Passer);
        if (posted is null && World.PasserById(wait.Passer) is { Units: > 0 } cargo
            && cargo.To == wait.Region && cargo.Goods == wait.Commodity)
        {
            return;
        }
        _marketWait = null;
        _marketReceipt = (wait.Region, wait.Commodity, posted?.Amount ?? 0);
        _marketDeliveryNoticePending = true;
        Time.Pause();
    }
}
