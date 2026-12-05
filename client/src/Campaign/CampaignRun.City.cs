using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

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

    public void CityBuild(int region, CityWorkKind kind, ContentId? def, int target) =>
        _simulation.Submit(new CityBuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Kind = kind, Def = def, Target = target });

    public void CityCancel(int region, int index) =>
        _simulation.Submit(new CityCancelCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Index = index });

    public void CityAppoint(int region, ContentId office, int person, bool hireClerk) =>
        _simulation.Submit(new CityAppointCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Office = office, Person = person, HireClerk = hireClerk });

    public void CityPolicy(int region, ContentId policy, bool on) =>
        _simulation.Submit(new CityPolicyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Policy = policy, On = on });

    public void CityTax(int region, ContentId tax, int level) =>
        _simulation.Submit(new CityTaxCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Tax = tax, Level = level });

    public void SetRoadToll(int way, int rate) =>
        _simulation.Submit(new SetTollCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Way = way, Rate = rate });

    public void CityRun(int region, int? remit, bool? steward) =>
        _simulation.Submit(new CityRunCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Remit = remit, Steward = steward });

    public void CityHouse(int region, int house, HouseAction action) =>
        _simulation.Submit(new CityHouseCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, House = house, Action = action });

    public void CityFund(int region, int silver) =>
        _simulation.Submit(new CityFundCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Silver = silver });

    public void CityGuild(int region, ContentId guild, GuildAction action) =>
        _simulation.Submit(new CityGuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Guild = guild, Action = action });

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
