using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal GuestGrainOffer? GrainAtGate()
    {
        if (!HeroMode || !CanActAtTea || _campWait != null || Hero is not { Army: >= 0 } hero
            || World.ArmyById(hero.Army) is not { } army || !Commands(army)
            || PendingArmyManeuver(army.Id) != null) return null;
        return World.GuestGrainFor(hero.Id);
    }

    internal bool BuyGuestGrain(GuestGrainOffer shown, bool sponsor)
    {
        if (GrainAtGate() != shown || (sponsor && !shown.CanSponsor)
            || _simulation.Commands.Snapshot().Any(c => c.PlayerId == HeroPlayer && c is GuestGrainCommand))
            return false;

        Time.Pause();
        var order = new GuestGrainCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown, Sponsor = sponsor,
        };
        _simulation.Submit(order);
        if (!StepOnce() || !World.CityOrderApplied(order)) return false;
        string line = sponsor
            ? Loc.F("{0} 성문에서 아이들의 한 달 쌀값을 냈다. 태수 {1}도 인장을 꺼냈다. 군량 {2}섬을 받아 왔다.",
                RegionName(shown.Region), PersonName(shown.Governor), shown.Bags(true))
            : Loc.F("{0} 태수 {1}에게서 군량 {2}섬을 샀다. 오늘 밤 보초 몫까지 헤아려 두었다.",
                RegionName(shown.Region), PersonName(shown.Governor), shown.Bags(false));
        Chronicle.Add(order.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            key: $"guestgrain:{shown.Army}:{order.Tick}", region: shown.Region, namedPeople: [shown.Commander, shown.Governor]);
        return true;
    }

    internal bool WaitForGrainMidnight(GuestGrainOffer paid)
    {
        if (!CanActAtTea || paid.Commander != HeroId || World.Day != paid.Day || _campWait != null
            || World.ArmyById(paid.Army) is not { } army || army.General != HeroId || army.Node != paid.Region
            || !CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army)) return false;
        StartArmyCampWait(army, (paid.Day + 1) * CampaignWorld.TicksPerDay, CampWaitKind.Supply, army.Food);
        return true;
    }
}
