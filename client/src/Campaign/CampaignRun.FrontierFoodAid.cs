using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal string DonateFrontierFood(FrontierFoodAidQuote offer, int quantity)
    {
        if (Hero is not { } hero || quantity <= 0 || quantity > offer.Units
            || World.FrontierFoodAidOf(hero, offer.Region, offer.Commodity) != offer)
        {
            return Loc.T("식량을 보태는 조건이 바뀌었다.");
        }

        _simulation.Submit(new DonateFrontierFoodCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Quantity = quantity,
        });
        if (Time.Running || !TryMarketReceipt(CampaignEventKind.MarketFoodDonated, offer.Region, hero.Id, offer.Commodity, quantity, out CampaignEvent? receipt))
        {
            return Loc.T("장터에 식량을 보태기로 했다.");
        }

        return receipt is { } gift ? MarketFoodDonatedLine(gift) : Loc.T("식량을 보태는 조건이 바뀌었다.");
    }

    internal string BuyMarketFood(MarketFoodPurchase offer, int quantity)
    {
        if (Hero is not { } hero || quantity <= 0 || quantity > offer.Units
            || World.MarketFoodPurchaseOf(hero, offer.Region, offer.Commodity) != offer)
        {
            return Loc.T("장터의 거래 조건이 바뀌었다.");
        }

        _simulation.Submit(new BuyMarketFoodCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Quantity = quantity,
        });
        if (Time.Running || !TryMarketReceipt(CampaignEventKind.MarketFoodBought, offer.Region, hero.Id, offer.Commodity, quantity, out CampaignEvent? receipt))
        {
            return Loc.T("장터에 구입을 요청했다.");
        }

        return receipt is { } sale ? MarketFoodBoughtLine(sale) : Loc.T("장터의 거래 조건이 바뀌었다.");
    }

    private bool TryMarketReceipt(CampaignEventKind kind, int region, int hero, int commodity, int quantity, out CampaignEvent? receipt)
    {
        CampaignEvent? found = null;
        void Observe(CampaignEvent e)
        {
            if (e.Kind == kind && e.Region == region && e.CharacterA == hero && e.Value == commodity && e.Amount == quantity)
            {
                found = e;
            }
        }

        EventSeen += Observe;
        try
        {
            return StepOnce();
        }
        finally
        {
            EventSeen -= Observe;
            receipt = found;
        }
    }

    private string MarketFoodDonatedLine(CampaignEvent gift) =>
        Loc.F("장터에 {0} {1}개를 보탰다, 식량 재고 {2}%", World.CommodityList[gift.Value].Names.Local(), gift.Amount, gift.People);

    private string MarketFoodBoughtLine(CampaignEvent sale) =>
        Loc.F("{0} {1}개를 망태에 넣었다, 은 {2}", World.CommodityList[sale.Value].Names.Local(), sale.Amount, sale.People);
}
