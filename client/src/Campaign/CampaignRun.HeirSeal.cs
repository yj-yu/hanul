using Hanul.Sim.Campaign;
using Hanul.Sim.Core;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool SealReady(int army) => CanActAtTea && HeroMode && Hero?.Army == army && _campWait == null
        && PendingArmyManeuver(army) == null && World.ArmyById(army) is { } company && Commands(company);

    private bool ApplySealOrder(int army, SimCommand order)
    {
        if (!SealReady(army) || _simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer
            && c is CarryHeirSealCommand or ReceiveHeirRiceCommand or ArchiveMealCommand or OpenKeeperGateCommand or CookSideHearthCommand or SendSwallowCommand)) return false;
        Time.Pause();
        _simulation.Submit(order);
        return StepOnce() && World.CityOrderApplied(order);
    }

    internal bool CarryPrint(HeirSealOffer shown)
    {
        if (World.HeirSealFor(HeroId) != shown || !ApplySealOrder(shown.Army, new CarryHeirSealCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown,
        })) return false;
        string line = Loc.F("{0}의 손도장을 품었다. {1}의 부탁으로 {2}의 {3}에게 전하러 간다.",
            PersonName(shown.Child), PersonName(shown.From), RegionName(shown.Destination), PersonName(shown.To));
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: shown.Destination, namedPeople: [shown.From, shown.Child, shown.To]);
        return true;
    }

    internal bool GivePrint(HeirRiceOffer shown, bool letterOnly)
    {
        var o = shown.Seal.Offer;
        if (World.HeirRiceFor(HeroId) != shown || !ApplySealOrder(o.Army, new ReceiveHeirRiceCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown, LetterOnly = letterOnly,
        })) return false;
        string line = letterOnly
            ? Loc.F("{0}에게 {1}의 손도장을 전했다. 쌀은 그대로 장터에 두었다.", PersonName(o.To), PersonName(o.Child))
            : Loc.F("{0}에게 {1}의 손도장을 전했다. {2} 장터에서 남는 쌀 {3}섬을 샀다.",
                PersonName(o.To), PersonName(o.Child), RegionName(o.Destination), shown.Bags);
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: o.Destination, namedPeople: [o.To, o.Child, o.From]);
        return true;
    }
}
