using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void DonateFrontierFood(FrontierFoodAidQuote offer, int quantity)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DonateFrontierFoodCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Quantity = quantity });
        }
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
        if (Time.Running)
        {
            return Loc.T("장터에 구입을 요청했다.");
        }

        CampaignEvent? receipt = null;
        void Observe(CampaignEvent e)
        {
            if (e.Kind == CampaignEventKind.MarketFoodBought && e.Region == offer.Region && e.CharacterA == hero.Id
                && e.Value == offer.Commodity && e.Amount == quantity)
            {
                receipt = e;
            }
        }

        EventSeen += Observe;
        try
        {
            if (!StepOnce())
            {
                return Loc.T("장터에 구입을 요청했다.");
            }
        }
        finally
        {
            EventSeen -= Observe;
        }

        return receipt is { } sale ? MarketFoodBoughtLine(sale) : Loc.T("장터의 거래 조건이 바뀌었다.");
    }

    private string MarketFoodBoughtLine(CampaignEvent sale) =>
        Loc.F("{0} {1}개를 망태에 넣었다 · 은 {2}", World.CommodityList[sale.Value].Names.Local(), sale.Amount, sale.People);
}
