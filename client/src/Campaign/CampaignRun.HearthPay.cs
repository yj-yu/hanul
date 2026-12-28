using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Watching a payday is local UI state. Never synthesize a payment from an old save.
    internal enum PayWatch { None, Trouble, Payday, Work, Fruit, News }
    internal PayWatch PayWait { get; private set; }
    internal int PayStart { get; private set; }
    internal int PayEnd { get; private set; }
    internal int PayEarned { get; private set; }
    internal int PayWorkTick { get; private set; } = -1;
    internal int PaidTick { get; private set; } = -1;
    internal int PaidAmount { get; private set; }
    private int _payBattle = -1;

    private static readonly ContentId BoatRepair = ContentId.Parse("core:activity/mend_boats");

    private static readonly ContentId TavernWork = ContentId.Parse("core:activity/tavern_chores");
    internal bool TookTavernShift { get; private set; }
    internal bool PayFromWork { get; private set; }
    internal bool CanWorkForPay(HearthJourney h, bool tavern = false) =>
        ReadingAtHome(h) && World.AwaitingHearthPay(h) && CanWatchPay()
        && Hero is { } hero && Content.TryGetActivity(tavern ? TavernWork : BoatRepair, out var work) && work is not null
        && (World.Tick % CampaignWorld.TicksPerDay) + work.Hours * CampaignWorld.TicksPerHour < CampaignWorld.TicksPerDay
        && !World.IsAsleep(hero) && World.ActivityObstacle(hero, work) is null;

    internal bool ShortAtMidnight(HearthJourney h) =>
        Hero is { } hero && World.CompanyWageBudgetOf(hero, h.Guest).Selected is { Covered: false };

    private bool CanWatchPay() => HeroMode && !Autoplay && AwaitingBattle is null && !FightingElsewhere
        && AutoResolvingBattle is null && PayWait == PayWatch.None && !HearthLedgerDue.HasValue;

    internal void WatchPay(HearthJourney h, PayWatch watch, bool tavern = false)
    {
        if (!CanWatchPay() || !ReadingAtHome(h) || World.HearthFor(HeroId) != h || Hero is not { } hero)
            return;
        int now = World.Tick;
        int end = now + CampaignWorld.TicksPerDay - now % CampaignWorld.TicksPerDay;
        switch (watch)
        {
            case PayWatch.Work:
                if (!CanWorkForPay(h, tavern) || !ShortAtMidnight(h))
                    return;
                int purse = hero.Silver;
                Time.Pause();
                DoActivity(tavern ? TavernWork : BoatRepair);
                if (!StepOnce() || !World.IsBusy(hero) || World.LifeOf(HeroId) is not { } record)
                    return;
                end = record.BusyUntil;
                PayEarned = hero.Silver - purse;
                TookTavernShift = tavern;
                break;
            case PayWatch.Trouble:
            case PayWatch.Payday:
                if (!World.AwaitingHearthPay(h))
                    return;
                if (watch == PayWatch.Trouble)
                    end = Math.Min(h.Changed + 7 * CampaignWorld.TicksPerDay, end + 6 * CampaignWorld.TicksPerDay);
                break;
            case PayWatch.Fruit:
                if (World.FruitOfferFor(HeroId) is null || World.WageFor(HeroId) is not { } wage)
                    return;
                end = wage.Tick + CampaignWorld.FruitOfferHours * CampaignWorld.TicksPerHour;
                break;
            default:
                return;
        }
        _payBattle = h.Battle;
        PayFromWork = watch == PayWatch.Payday && PayWorkTick == World.Tick;
        PaidTick = PayWorkTick = -1;
        PayStart = now;
        PayEnd = end;
        PayWait = watch;
        Time.Resume();
    }

    internal void TakeFruit(FruitOffer shown)
    {
        if (!CanWatchPay() || World.FruitOfferFor(HeroId) != shown || PendingArmyManeuver(shown.Army) is not null)
            return;
        TakeBackMarch(shown.Army);
        Time.Pause();
        _simulation.Submit(new CarryHearthFruitCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown,
        });
        if (StepOnce() && World.FruitFor(HeroId) is { Stage: FruitStage.Road } && AwaitingBattle is null)
            Time.Resume();
    }

    // News follows ordinary AI movement. A closed route, another patron or a death can change the ending.
    internal int NewsTick { get; private set; } = -1;
    internal List<int> NewsStops { get; } = new();

    internal void WaitForNews(HearthJourney h)
    {
        if (!CanWatchPay() || World.FruitFor(HeroId) is not { Stage: FruitStage.Delivered } fruit
            || World.HearthFor(HeroId) != h || fruit.Battle != h.Battle
            || World.CharacterById(h.Guest) is not { } guest)
            return;
        NewsStops.Clear();
        NewsStops.Add(guest.Region);
        if (!guest.IsAlive || guest.Post != CharacterPost.Drifter)
        {
            NewsTick = World.Tick;
            Time.Pause();
            return;
        }
        NewsTick = -1;
        _payBattle = h.Battle;
        PayStart = World.Tick;
        PayEnd = PayStart + 14 * CampaignWorld.TicksPerDay;
        PayWait = PayWatch.News;
        Time.Resume();
    }

    internal void StopFollowingNews()
    {
        if (PayWait != PayWatch.News)
            return;
        Time.Pause();
        NewsTick = World.Tick;
        PayWait = PayWatch.None;
    }

    private void CheckPayWatch()
    {
        if (!HeroMode || Autoplay)
            return;
        if (World.FruitFor(HeroId) is { } cargo && cargo.Tick == World.Tick && cargo.Stage != FruitStage.Road)
        {
            Note(cargo.Stage == FruitStage.Delivered
                ? Loc.F("{0}에게 과일이 닿았다.", PersonName(cargo.Carer))
                : cargo.Alone ? Loc.T("과일을 전하지 못했다.") : Loc.T("과일을 전하지 못했다. 운임을 돌려보냈다."));
            Time.Pause();
        }
        var wage = World.Tick % CampaignWorld.TicksPerDay == 0 ? World.WageFor(HeroId) : null;
        if (wage is { } pay && pay.Tick == World.Tick)
        {
            Note(pay.Left ? Loc.F("{0}이 길벗 자리를 떠났다.", PersonName(pay.Guest))
                : Loc.F("{0}이 품삯을 받지 못하고도 남았다.", PersonName(pay.Guest)));
            Time.Pause();
        }
        if (PayWait == PayWatch.None)
            return;
        if (PayWait == PayWatch.News && World.HearthFor(HeroId) is { } trip && trip.Battle == _payBattle
            && World.CharacterById(trip.Guest) is { } person)
        {
            if (person.Region >= 0 && person.Region != NewsStops[^1])
                NewsStops.Add(person.Region);
            if (World.Tick < PayEnd && person.IsAlive && person.Post == CharacterPost.Drifter)
                return;
            NewsTick = World.Tick;
        }
        else if (World.HearthFor(HeroId) is { } h && h.Battle == _payBattle && ReadingAtHome(h))
        {
            if (PayWait == PayWatch.Fruit && World.FruitFor(HeroId) is { Stage: FruitStage.Road } road && road.Battle == h.Battle)
            {
                PayWait = PayWatch.None;
                return;
            }
            if (World.Tick < PayEnd && (PayWait == PayWatch.Fruit || (World.AwaitingHearthPay(h)
                && (PayWait != PayWatch.Trouble || !ShortAtMidnight(h)))))
                return;
            if (PayWait == PayWatch.Work && World.Tick == PayEnd)
                PayWorkTick = World.Tick;
            if (PayWait == PayWatch.Payday && World.HearthPaidAt(HeroId, h.Guest, World.Tick) is int coins)
            {
                PaidTick = World.Tick;
                PaidAmount = coins;
            }
        }
        PayWait = PayWatch.None;
        Time.Pause();
    }
}
