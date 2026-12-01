using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The manor commands and words of a campaign run: founding, building, staffing, arming, raising and trading.</summary>
public sealed partial class CampaignRun
{
    public void FoundManor(int region) =>
        _simulation.Submit(new FoundManorCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void PlaceEstate(Manor manor, int estate, int x, int y) =>
        _simulation.Submit(new PlaceEstateCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Estate = World.EstateList[estate].Id, X = x, Y = y });

    public void Demolish(Manor manor, int building) =>
        _simulation.Submit(new DemolishEstateCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Building = building });

    public void AssignCommoner(Manor manor, int commoner, CommonerJob job, int building = -1) =>
        _simulation.Submit(new AssignCommonerCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Commoner = commoner, Job = job, Building = building });

    public void Muster(Manor manor) =>
        _simulation.Submit(new MusterCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id });

    public void PromoteCommoner(Manor manor, int commoner) =>
        _simulation.Submit(new PromoteCommonerCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Commoner = commoner });

    public void ManorPolicy(Manor manor, Ration? ration = null, Levy? levy = null, bool? steward = null) =>
        _simulation.Submit(new ManorPolicyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Ration = ration, Levy = levy, Steward = steward });

    public void TradeWare(Manor manor, int ware, int amount) =>
        _simulation.Submit(new TradeWareCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Ware = World.WareList[ware].Id, Amount = amount });

    public void DispatchManorConsignment(Manor manor, int ware, int destination, int quantity, int minimumUnitPrice) =>
        _simulation.Submit(new DispatchManorConsignmentCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id, Ware = World.WareList[ware].Id,
            Destination = destination, Quantity = quantity, MinimumUnitPrice = minimumUnitPrice,
        });

    public void CollectManorConsignment(Manor manor) =>
        _simulation.Submit(new CollectManorConsignmentCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Manor = manor.Id,
        });

    /// <summary>The manor P opens: the hero's own; for a court the one on the region under the cursor, else its seat's.</summary>
    public Manor? ManorToShow(int hoverRegion)
    {
        if (HeroMode)
        {
            Character? hero = Hero;
            if (hero is null)
            {
                return null;
            }

            Manor? here = World.ManorAt(World.LocationOf(hero));
            if (here is not null && here.Lord == hero.Id)
            {
                return here;
            }

            foreach (Manor manor in World.ManorsOf(hero.Id))
            {
                return manor;
            }

            return here;
        }

        if (World.ManorAt(hoverRegion) is Manor hovered)
        {
            return hovered;
        }

        if (ViewFaction >= 0 && World.ManorAt(World.CapitalOf(ViewFaction)) is Manor seat)
        {
            return seat;
        }

        foreach (Manor manor in World.Manors)
        {
            if (World.MayManage(PlayerId, manor) || World.Regions[manor.Region].Owner == ViewFaction)
            {
                return manor;
            }
        }

        return World.Manors.Count > 0 ? World.Manors[0] : null;
    }

    /// <summary>Where Shift+P would found a manor: the hero's own spot, or the region under the cursor for a court.</summary>
    public int FoundingRegion(int hoverRegion) => HeroMode ? (Hero is { } hero ? World.LocationOf(hero) : -1) : hoverRegion;

    /// <summary>Manor events of other lords stay out of the chronicle, and the daily comings and goings of people always do.</summary>
    private bool QuietManorEvent(CampaignEvent e)
    {
        switch (e.Kind)
        {
            case CampaignEventKind.CommonerArrived or CampaignEventKind.CommonerLeft or CampaignEventKind.CommonerDied:
                return true;
            case CampaignEventKind.EstateBuilt:
                return !MineManor(e.Amount);
            case CampaignEventKind.ManorFounded or CampaignEventKind.CommonerPromoted or CampaignEventKind.ManorMustered or CampaignEventKind.ManorInherited:
                return !MineManor(e.Value);
            case CampaignEventKind.ManorSacked:
                return !MineManor(e.Value) && e.Faction != ViewFaction;
            default:
                return false;
        }
    }

    private bool MineManor(int manorId) => World.ManorById(manorId) is Manor manor && World.MayManage(PlayerId, manor);

    private string? DescribeManor(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.ManorFounded => Loc.F("{0} {1}에 {2}의 장원이 섰다", when, where, PersonName(e.CharacterA)),
            CampaignEventKind.EstateBuilt => Loc.F("{0} {1} 장원에 {2} 들어섰다", when, where, PeopleText.Subject(World.EstateList[e.Value].Names.Local())),
            CampaignEventKind.CommonerPromoted => Loc.F("{0} {1} 장원의 백성 {2} 관직에 올라 새 가문을 열었다", when, where, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.ManorMustered => Loc.F("{0} {1} 장원의 장정 {2}명이 군에 들어갔다", when, where, e.Amount),
            CampaignEventKind.ManorSacked => Loc.F("{0} {1} 장원이 약탈당했다 · 곳간이 털리고 백성이 흩어졌다", when, where),
            CampaignEventKind.ManorInherited => Loc.F("{0} {1} {2}의 {3} 장원을 물려받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), where),
            CampaignEventKind.CommonerArrived => Loc.F("{0} {1} 장원에 새 백성이 들어왔다", when, where),
            CampaignEventKind.CommonerLeft => Loc.F("{0} {1} 장원의 백성이 떠났다", when, where),
            CampaignEventKind.CommonerDied => Loc.F("{0} {1} 장원의 백성이 숨졌다", when, where),
            _ => null,
        };
    }
}
