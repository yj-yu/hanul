using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool ShareSideHearth(SideHearthOffer q, bool shared)
    {
        if (World.SideHearthFor(HeroId) != q || !ApplySealOrder(q.Army, new CookSideHearthCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = q, Shared = shared
        })) return false;
        string line = shared
            ? Loc.F("{0}의 옆문에서 {1}인분을 아이들 몫으로 남겼다. {2}의 요람에 쌀도깨비가 깃들었다.",
                RegionName(q.Region), q.Strength, PersonName(q.Child))
            : Loc.F("{0}의 옆문에서 은 {1}냥을 내고 병사 {2}명의 이틀 치를 쌌다.",
                RegionName(q.Region), q.Silver, q.Strength);
        if (shared && q.WillRide)
            line += " " + Loc.F("{0}에서 {1} 출발.", RegionName(q.From), PersonName(q.Parent));
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: q.Region, namedPeople: shared ? [q.Hero, q.Host, q.Parent, q.Child] : [q.Hero, q.Host]);
        return true;
    }

    internal bool WaitForEmber(HearthEmber e)
    {
        if (e.Stage != EmberStage.Riding || World.EmberFor(HeroId) != e || e.Due <= World.Tick ||
            !SealReady(e.Army) || World.ArmyById(e.Army) is not { } army || army.Node != e.Region ||
            !CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army) ||
            army.Food < World.MarchRationsNeeded(e.Due - World.Tick)) return false;
        StartArmyCampWait(army, e.Due, CampWaitKind.Supply, army.Food);
        return true;
    }
}
