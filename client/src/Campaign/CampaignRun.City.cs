using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client.Campaign;

internal enum CityOrderResult { Applied, Rejected, BattlePending }

/// <summary>The town commands of a campaign run (고을 살림): works, offices, policies, taxes, the court's share, funds and guilds.</summary>
public sealed partial class CampaignRun
{
    private readonly Dictionary<int, CampaignEvent> _latestCityOpening = new();

    internal CampaignEvent? RecentCityOpening(int region)
    {
        return _latestCityOpening.TryGetValue(region, out CampaignEvent? opening)
            && opening.Tick <= World.Tick
            && World.Tick - opening.Tick < CampaignWorld.TicksPerDay ? opening : null;
    }

    internal CityOrderResult CityBuild(int region, CityWorkKind kind, ContentId? def, int target) =>
        ApplyCityOrder(new CityBuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Kind = kind, Def = def, Target = target });

    internal CityOrderResult CityCancel(int region, int index) =>
        ApplyCityOrder(new CityCancelCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Index = index });

    internal CityOrderResult CityAppoint(int region, ContentId office, int person, bool hireClerk) =>
        ApplyCityOrder(new CityAppointCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Office = office, Person = person, HireClerk = hireClerk });

    internal CityOrderResult CityPolicy(int region, ContentId policy, bool on) =>
        ApplyCityOrder(new CityPolicyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Policy = policy, On = on });

    internal CityOrderResult CityTax(int region, ContentId tax, int level) =>
        ApplyCityOrder(new CityTaxCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Tax = tax, Level = level });

    internal CityOrderResult SetRoadToll(int way, int rate) =>
        ApplyCityOrder(new SetTollCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Way = way, Rate = rate });

    internal CityOrderResult CityRun(int region, int? remit, bool? steward) =>
        ApplyCityOrder(new CityRunCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Remit = remit, Steward = steward });

    internal CityOrderResult CityHouse(int region, int house, HouseAction action) =>
        ApplyCityOrder(new CityHouseCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, House = house, Action = action });

    internal CityOrderResult CityFund(int region, int silver) =>
        ApplyCityOrder(new CityFundCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Silver = silver });

    internal CityOrderResult CityGuild(int region, ContentId guild, GuildAction action) =>
        ApplyCityOrder(new CityGuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Guild = guild, Action = action });

    private CityOrderResult ApplyCityOrder(SimCommand command)
    {
        _simulation.Submit(command);
        if (!AdvanceClockTick())
        {
            _simulation.Commands.Remove(command);
            return CityOrderResult.BattlePending;
        }
        WatchCalendar(command.Tick, World.Tick);
        return World.CityOrderApplied(command) ? CityOrderResult.Applied : CityOrderResult.Rejected;
    }

    /// <summary>The town I opens: for a hero the town they govern, else where they stand; for a court the town under the cursor, else its seat.</summary>
    public int CityRegion(int hover)
    {
        if (HeroMode)
        {
            if (Hero is not { } hero)
            {
                return -1;
            }

            if (hero.Governs >= 0 && World.CityAt(hero.Governs) is not null)
            {
                return hero.Governs;
            }

            int at = World.LocationOf(hero);
            return World.CityAt(at) is not null ? at : -1;
        }

        if (World.CityAt(hover) is not null)
        {
            return hover;
        }

        int seat = ViewFaction >= 0 ? World.CapitalOf(ViewFaction) : -1;
        return World.CityAt(seat) is not null ? seat : -1;
    }
}
