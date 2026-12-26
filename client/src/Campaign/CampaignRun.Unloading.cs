using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal const int UnloadingTime = 4 * CampaignWorld.TicksPerHour;

    // Only the presentation is transient. Pay, the shift, and the identity
    // of both workers already come from the saved activity and memories.
    private readonly HashSet<MarketDelivery> _unloaded = new();
    internal bool FinishedUnloading(MarketDelivery load) => _unloaded.Contains(load);

    internal void SetDownSack(MarketDelivery load)
    {
        _unloaded.RemoveWhere(last => World.Tick - last.Until >= CampaignWorld.TicksPerDay);
        _unloaded.Add(load);
    }

    private (int Tick, int Hero, int Region, MarketDelivery? Load)? _gateDelivery;
    internal int IncomingPorter(int region)
    {
        if (!HeroMode || Hero is not { IsAlive: true, Army: < 0, TravelTo: < 0 } hero) return -1;
        if (_gateDelivery is not { } stamp || stamp.Tick != World.Tick || stamp.Hero != hero.Id || stamp.Region != region)
        {
            var recent = World.RecentMarketDelivery(hero, region);
            if (recent is not { Working: false } load || CargoInHall(load) || World.MarketSackOpened(load)
                || World.CharacterById(load.Partner) is not { } person || !CanFinishDelivery(person, region, personal: true))
                recent = null;
            _gateDelivery = (World.Tick, hero.Id, region, recent);
        }
        // The handoff can finish with the simulation clock paused.
        return _gateDelivery.Value.Load is { } pending && !FinishedUnloading(pending) ? pending.Partner : -1;
    }

    internal bool CanFinishDelivery(Character person, int region, bool personal)
    {
        if (Hero is not { } hero || !person.IsAlive || person.Army >= 0 || person.HeldBy >= 0
            || StationaryTownOf(person) != region || World.IsBusy(person) || World.IsAsleep(person)
            || World.IsOfficer(person) || World.MissionOf(person.Id) != null || DayPay(person.Id) is { Left: true }
            || personal && person.RelationWith(hero.Id) < 0) return false;
        return person.Follows < 0 ? World.MayTravel(person)
            : personal && person.Post == CharacterPost.Companion && person.Follows == hero.Id
                && person.Faction < 0 && World.MissionOf(hero.Id) == null;
    }

    internal static Color SackBand(int id) => (id % 3) switch
    {
        0 => new("#207cb0"), 1 => new("#148881"), _ => new("#d63846"),
    };
}

public partial class FieldView
{
    private bool HasLastSack(Character person) => _run is { } run && person.Follows == run.HeroId
        && run.IncomingPorter(_region) == person.Id;
}
