using System;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The hero's doings on the wild ways between towns: stopping on the road, hunting, gathering and selling the catch, and the chronicle's words for them.</summary>
public sealed partial class CampaignRun
{
    /// <summary>Raised for every event the world reports, as it is reported (the fields listen for the hero's).</summary>
    public event Action<CampaignEvent>? EventSeen;

    /// <summary>The hero stops on the road (or walks on again with <paramref name="halt"/> false).</summary>
    public void HaltOnWay(bool halt)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HaltOnWayCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Halt = halt });
        }
    }

    /// <summary>The hero hunts beast <paramref name="beast"/> of the way, or with <paramref name="spare"/> tries to let a spirit go.</summary>
    public void HuntWild(int way, int beast, bool spare)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HuntWildCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Way = way, Beast = beast, Spare = spare });
        }
    }

    /// <summary>The hero gathers on the way (-1: picks over a battle's leavings).</summary>
    public void GatherWild(int way, int gather)
    {
        if (HeroMode)
        {
            _simulation.Submit(new GatherWildCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Way = way, Gather = gather });
        }
    }

    /// <summary>The hero sells the satchel's catch at the town's market.</summary>
    public void SellCatch()
    {
        if (HeroMode)
        {
            _simulation.Submit(new SellCatchCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The name of a way: the two towns it joins (from <paramref name="from"/> when given) and its kind.</summary>
    public string WayName(int way, int from = -1)
    {
        if (way < 0 || way >= World.Ways.Count)
        {
            return string.Empty;
        }

        Way w = World.Ways[way];
        int a = from == w.B ? w.B : w.A;
        return Loc.F("{0}→{1} {2}", RegionName(a), RegionName(w.Other(a)), World.WildOf(w).Names.Local());
    }

    private string? DescribeWilds(CampaignEvent e, string when)
    {
        if (e.Kind == CampaignEventKind.CatchSold)
        {
            return Loc.F("{0} {1}의 장터에 잡은 것 {2}개를 팔아 은 {3}을 받았다", when, RegionName(e.Region), e.Value, e.Amount);
        }

        if (e.Kind is < CampaignEventKind.WildDanger or > CampaignEventKind.WildSpiritFled || e.Value < 0 || e.Value >= World.Ways.Count)
        {
            return null;
        }

        WildDef kind = World.WildOf(World.Ways[e.Value]);
        string way = WayName(e.Value, e.Region);
        string Beast() => e.Amount >= 0 && e.Amount < kind.Creatures.Count ? kind.Creatures[e.Amount].Names.Local() : string.Empty;
        string Hazard() => e.Amount >= 0 && e.Amount < kind.Hazards.Count ? kind.Hazards[e.Amount].Names.Local() : string.Empty;
        return e.Kind switch
        {
            CampaignEventKind.WildDanger => Loc.F("{0} {1}에서 {2}: {3}", when, way, Hazard(), e.Amount >= 0 && e.Amount < kind.Hazards.Count ? kind.Hazards[e.Amount].Text.Local() : string.Empty),
            CampaignEventKind.WildDangerWarded => Loc.F("{0} {1}에서 {2} 슬기롭게 피했다", when, way, PeopleText.Object(Hazard())),
            CampaignEventKind.WildHunted => Loc.F("{0} {1}에서 {2} 잡았다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildHuntFailed => Loc.F("{0} {1}에서 {2} 놓쳤다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildGathered => e.Amount < 0
                ? Loc.F("{0} {1}의 싸움터를 뒤져 쓸 만한 병장기를 챙겼다", when, way)
                : Loc.F("{0} {1}에서 {2}", when, way, e.Amount < kind.Gathers.Count ? kind.Gathers[e.Amount].Names.Local() : string.Empty),
            CampaignEventKind.WildSpiritSpared => Loc.F("{0} {1}에서 영물 {2} 살려 보냈다. 영물의 기운이 곁을 지킨다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildSpiritFled => Loc.F("{0} {1}의 영물 {2} 자취를 감췄다", when, way, PeopleText.Subject(Beast())),
            _ => null,
        };
    }
}
