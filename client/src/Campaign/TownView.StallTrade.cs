using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly record struct StallQuote(string Text, MarketFoodPurchase? Buy = null,
        FrontierFoodAidQuote? Give = null, bool Pack = false, MarketSackMeal? Sack = null)
    {
        public bool Available => Pack || Buy.HasValue || Give.HasValue;
    }

    // Use the same stock, demand and blockade thresholds that govern migration.
    // Re-entering the square or reloading a save restores the same display.
    private (int Filled, bool Shortage) StallFoodState()
    {
        if (_run is null) return default;
        MarketFoodStatus food = _run.World.MarketFoodAt(_region);
        int filled = food switch
        {
            { Stock: <= 0 } => 0,
            { InCrisis: true } => 1,
            { Coverage: < 50 } => 2,
            { HasRoomToFeedReturnees: false } => 3,
            { Coverage: < 90 } => 4,
            { Coverage: < 100 } => 5,
            _ => 6,
        };
        return (filled, food.Demand > 0 && !food.HasRoomToFeedReturnees);
    }

    private (CampaignWorld World, int Hero, int Region, int Tick, bool English, bool ForRoad, bool Shelved)? _stallQuoted;
    private (CampaignWorld World, int Tick)? _stallOrdered;
    private StallQuote _stallQuote;
    private (StallQuote Quote, bool Indoor) _parcelOrder;
    private bool StallCanTrade => _stallQuoted.HasValue && _stallQuote.Available;

    private string StallOfferText()
    {
        if (_run is not { Hero: { } hero } run)
        {
            _stallQuoted = null;
            return string.Empty;
        }
        var key = (run.World, hero.Id, _region, run.World.Tick, Loc.IsEnglish, _marketReturn != null, SackOnShelf);
        if (_stallQuoted != key)
        {
            _stallQuoted = key;
            _stallQuote = QuoteStall(run.World, hero);
        }
        return _stallQuote.Text;
    }

    private StallQuote QuoteStall(CampaignWorld world, Character hero)
    {
        bool en = Loc.IsEnglish;
        StallQuote closed = new(en ? "Stall closed" : "장사 마감");
        if (world.CityAt(_region) is not { } city || world.LocationOf(hero) != _region) return closed;
        if (_stallOrdered == (world, world.Tick)) return new(en ? "Order pending" : "거래 접수 중");

        // Keep an actual donation ahead of a sale, even when a different food
        // has a surplus. Never quietly sell a ration in place of a blocked sale.
        MarketFoodPurchase? buy = null;
        bool surplus = false;
        var consignment = StallCargo;
        int offered = consignment is { MarketSold: false } pack ? pack.MarketGood : -1;
        for (int i = 0; i < world.CommodityList.Count; i++)
        {
            var good = world.CommodityList[i];
            if (good.Kind is not (CommodityKind.Staple or CommodityKind.Food)) continue;
            if (_marketReturn == null && world.FrontierFoodAidOf(hero, _region, i) is { } aid)
            {
                string name = good.Names.Local();
                return new(en ? $"Donate 1 × {name} · {aid.Carried} held" : $"{name} 1개 보태기 · 소지 {aid.Carried}개", Give: aid);
            }
            if (city.Stock[i] - city.Desired[i] < 1000) continue;
            surplus = true;
            if (!buy.HasValue || i == offered)
                buy = world.MarketFoodPurchaseOf(hero, _region, i) ?? buy;
        }
        if (_marketReturn == null && buy is { } offer)
        {
            string name = world.CommodityList[offer.Commodity].Names.Local();
            if (offer.Commodity == offered && consignment is { } arrival)
            {
                string buyer = _run!.PersonName(arrival.MarketBuyer);
                return new(en ? $"Buy {name} · {offer.Cost(1)} silver ({buyer})"
                    : $"{buyer}의 {name} 사기 · 은 {offer.Cost(1)}", Buy: offer);
            }
            return new(en ? $"Buy 1 × {name} · {offer.Cost(1)} silver" : $"{name} 1개 사기 · 은 {offer.Cost(1)}", Buy: offer);
        }
        if (world.MarketFoodAt(_region).InCrisis)
            return new(en ? "Food shortage · sales suspended" : "먹을 것이 모자라 판매 중단");
        int owner = world.Regions[_region].Owner;
        int service = world.ServiceOf(hero);
        if (owner < 0 || city.Peril >= 2 || hero.Follows >= 0 || service >= 0 && world.AtWar(service, owner)) return closed;
        if (world.DailyObstacle(hero) is { } reason) return new(LifeText.Obstacle(reason));
        if (_marketReturn == null && surplus)
            return (world.WayfarerOf(hero.Id)?.Carried ?? 0) >= Wayfarer.SatchelSize
                ? new(en ? "Satchel full" : "망태가 가득 찼다") : new(LifeText.Obstacle("silver"));
        if (world.PackObstacle(hero) is { } blocked)
            return blocked == "full" ? new(en ? "Rations full" : "길양식을 다 채웠다") : new(LifeText.Obstacle(blocked));
        // When sent back from a milestone, offer the same delivered grain as
        // the hall, but only once the porter has actually reached the shelf.
        if (_marketReturn != null && _personalLoad && SackOnShelf
            && world.QuoteSackMeal(hero, _region) is { } sack && sack.Load == _delivery)
        {
            string grain = world.CommodityList[sack.Commodity].Names.Local();
            return new(SackLabel(grain), Pack: true, Sack: sack);
        }
        int count = world.DailyOf(hero.Id)?.Rations ?? 0;
        return new(en ? $"Buy a ration · {CampaignWorld.MealPrice} silver · {count}/{CampaignWorld.MaxRations}"
            : $"길양식 한 끼 사기 · 은 {CampaignWorld.MealPrice} · {count}/{CampaignWorld.MaxRations}", Pack: true);
    }

    private static string SackLabel(string grain) => Loc.IsEnglish
        ? $"Pack from the {grain} sack · {CampaignWorld.MealPrice} silver"
        : $"{grain}자루 풀어 한 끼 · 은 {CampaignWorld.MealPrice}";

    // The first key always refers to the same goods and price for the life of
    // this conversation. The last purchase must not turn it into a donation.
    internal Func<(DoorChoice Goods, DoorChoice Ration)> OpenMarketCounter()
    {
        CampaignRun run = _run!;
        Character hero = run.Hero!;
        int region = _region;
        var opening = QuoteStall(run.World, hero);
        var initialSack = QuoteRation(run.World, hero).Sack;
        return () =>
        {
            bool en = Loc.IsEnglish;
            var goods = QuoteStall(run.World, hero);
            var ration = QuoteRation(run.World, hero);
            var item = goods.Buy?.Commodity ?? goods.Give?.Commodity;
            string label = en ? "Market surplus" : "장터 여유분";
            string? blocked = null, hint = null;
            if (item is not { } commodity)
                blocked = goods.Pack ? (en ? "No surplus today" : "남는 식량이 없다") : goods.Text;
            else if (goods.Buy?.Commodity != opening.Buy?.Commodity || goods.Give?.Commodity != opening.Give?.Commodity
                || goods.Buy?.Cost(1) != opening.Buy?.Cost(1))
                blocked = en ? "Offer changed. Ask again." : "거래 조건이 바뀌었다. 다시 말을 걸자.";
            else
            {
                label = goods.Text;
                int held = run.World.WayfarerOf(hero.Id)?.Satchel[commodity] ?? 0;
                string stock = CityText.Units(goods.Buy?.Stock ?? goods.Give!.Value.Stock);
                string name = run.World.CommodityList[commodity].Names.Local();
                hint = en ? $"{name} · {held} in bag · {stock} in town"
                    : $"{name} · 소지 {held}개 · 장터 {stock}개";
            }
            string rationLabel = en ? $"Pack a meal · {CampaignWorld.MealPrice} silver" : $"한 끼 싸기 · 은 {CampaignWorld.MealPrice}";
            if (ration.Sack is { } sack)
            {
                string grain = run.World.CommodityList[sack.Commodity].Names.Local();
                rationLabel = SackLabel(grain);
            }
            string? rationBlock = ration.Pack ? null : ration.Text;
            if (initialSack is { } packed && run.World.MarketSackOpened(packed.Load))
            {
                rationLabel = en ? "Meal packed" : "한 끼 포장 완료";
                string partner = run.PersonName(packed.Load.Partner);
                rationBlock = en ? $"From the sack you unloaded with {partner}." : $"{PeopleText.With(partner)} 함께 내린 짐에서 한 끼를 쌌다.";
            }
            else if (initialSack != ration.Sack)
                rationBlock = en ? "Offer changed. Ask again." : "거래 조건이 바뀌었다. 다시 말을 걸자.";
            return (new DoorChoice(label, blocked, () => Take(goods), hint, KeepOpen: true),
                new DoorChoice(rationLabel, rationBlock, () => Take(ration), KeepOpen: true));
        };

        void Take(StallQuote shown)
        {
            if (_run != run || _region != region || run.Hero != hero || run.Autoplay
                || run.AwaitingBattle != null || run.AutoResolvingBattle != null
                || _inside?.Venue != "market" || !NearKeeper || !shown.Available
                || shown != (shown.Pack ? QuoteRation(run.World, hero) : QuoteStall(run.World, hero)))
            {
                Card.Notice(Loc.T("장터의 거래 조건이 바뀌었다."));
                return;
            }
            string result = SubmitStallOrder(run, shown, indoor: true);
            if (_settledTrade == null) Card.Notice(result);
        }
    }

    private StallQuote QuoteRation(CampaignWorld world, Character hero)
    {
        if (_stallOrdered == (world, world.Tick)) return new(Loc.IsEnglish ? "Order pending" : "거래 접수 중");
        if (world.LocationOf(hero) != _region) return new(LifeText.Obstacle("place"));
        if (world.PackObstacle(hero) is { } why)
            return why == "full" ? new(Loc.IsEnglish ? "Rations full" : "길양식을 다 채웠다") : new(LifeText.Obstacle(why));
        if (_personalLoad && StoredSack.HasValue && world.QuoteSackMeal(hero, _region) is { } sack && sack.Load == _delivery)
            return new(string.Empty, Pack: true, Sack: sack);
        return new(string.Empty, Pack: true);
    }

    private string TakeStallOffer()
    {
        string changed = Loc.T("장터의 거래 조건이 바뀌었다.");
        var shown = _stallQuoted;
        _stallQuoted = null;
        if (_run is not { Hero: { } hero, Autoplay: false, AwaitingBattle: null } run || shown is not { } quote
            || quote.World != run.World || quote.Hero != hero.Id || quote.Region != _region
            || _stallQuote != QuoteStall(run.World, hero)) return changed;
        if (!_stallQuote.Available) return _stallQuote.Text;
        return SubmitStallOrder(run, _stallQuote, indoor: false);
    }

    private string SubmitStallOrder(CampaignRun run, StallQuote quote, bool indoor)
    {
        string changed = Loc.T("장터의 거래 조건이 바뀌었다.");
        _settledTrade = null;
        if (quote.Buy is { } buy && !run.OrderMarketFood(buy, 1)) return changed;
        // Remember the submitted offer separately. The display can refresh
        // before the campaign emits a receipt on a running clock.
        _parcelOrder = (quote, indoor);
        _stallOrdered = (run.World, run.World.Tick);
        if (quote.Give is { } gift)
        {
            string result = run.DonateFrontierFood(gift, 1);
            return _settledTrade ?? result;
        }
        if (quote.Sack is { } sack) run.PackMarketSack(sack);
        else if (quote.Pack) run.Pack(1);
        if (run.Time.Running || !run.StepOnce(wait: false)) return Loc.T("장터에 구입을 요청했다.");
        return _settledTrade ?? changed;
    }

    private string? _settledTrade;
    private float _parcelTime;
    private bool _givingParcel;

    // CampaignRun drains World.Events during StepOnce. Listen to the same
    // accepted transaction that goes into the journal, including on a running clock.
    private void ObserveStallExchange(CampaignRun run, CampaignEvent item)
    {
        if (_stallOrdered != (run.World, item.Tick) || item.CharacterA != run.HeroId
            || item.Region != _region || item.Amount != 1) return;
        var (order, indoor) = _parcelOrder;
        if (indoor ? _inside?.Venue != "market" || !NearKeeper : !AtFoodStall) return;
        string? text = item.Kind switch
        {
            CampaignEventKind.Packed when item.Value == -1 && order.Pack =>
                Loc.F("길양식 {0}끼에 은 {1}", 1, CampaignWorld.MealPrice),
            CampaignEventKind.MarketFoodBought when item.Value == order.Buy?.Commodity =>
                run.MarketFoodBoughtLine(item),
            CampaignEventKind.MarketFoodDonated when item.Value == order.Give?.Commodity =>
                Loc.F("장터에 {0} {1}개를 보탰다, 식량 재고 {2}%", run.World.CommodityList[item.Value].Names.Local(), 1, item.People),
            _ => null,
        };
        if (text == null) return;
        _parcelOrder = default;
        _settledTrade = text;
        bool giving = item.Kind == CampaignEventKind.MarketFoodDonated;
        GameAudio.Play(giving ? "cloth2" : "handleCoins1", -9f, 100);
        if (indoor)
        {
            bool en = Loc.IsEnglish;
            string reply = giving ? en ? "We'll share it. Thank you." : "고맙소. 나눠 먹겠소."
                : order.Sack.HasValue ? en ? "Fresh from your delivery." : "방금 들여온 곡식으로 쌌소."
                : order.Pack ? en ? "One meal for the road." : "길에서 드시게 싸 뒀소."
                : en ? "It's in your satchel." : "망태에 담아 드렸소.";
            Card.Notice(string.Empty);
            KeeperTrade(giving, reply);
            return;
        }
        _stallReceipt = text;
        _receiptLeft = 1.4f;
        _givingParcel = giving;
        _parcelTime = Ui.UiFx.Still ? 0 : 0.72f;
    }
}
