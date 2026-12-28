using Hanul.Sim.Campaign;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool GiveArchiveMeal(ArchiveMealOffer shown, bool kitchen)
    {
        if (World.ArchiveMealFor(HeroId) != shown || !ApplySealOrder(shown.Army, new ArchiveMealCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown, Kitchen = kitchen
        })) return false;
        string patron = PersonName(shown.Patron);
        string line = kitchen
            ? Loc.F("{0}의 배급표를 맞췄다. {1}의 쌀 {2}인분을 아이들 솥에 부었다.",
                RegionName(shown.Region), patron, shown.Strength)
            : Loc.F("{0}의 배급표를 맞췄다. {1} 덕에 {2}명이 서고 앞에서 먹을 하루치가 생겼다.",
                RegionName(shown.Region), patron, shown.Strength);
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: shown.Region, namedPeople: [shown.Hero, shown.Patron, shown.Child]);
        return true;
    }

    internal bool CanWaitForArchive(int armyId, int region, int day) =>
        SealReady(armyId) && World.ArmyById(armyId) is { } army && army.Node == region
        && World.Day < day && World.ArchiveBellDay(HeroId) == day && IsWaitingAtArmyCamp(army)
        && CanReadArmySupplyLine(army) && army.Food >= World.MarchRationsNeeded(day * CampaignWorld.TicksPerDay - World.Tick);

    internal void WaitForArchive(int armyId, int region, int day)
    {
        if (!CanWaitForArchive(armyId, region, day)) return;
        var army = World.ArmyById(armyId)!;
        StartArmyCampWait(army, day * CampaignWorld.TicksPerDay, CampWaitKind.Supply, army.Food);
    }

    internal string ArchiveStores(int army, int day)
    {
        var needs = World.MarchRationsNeeded(day * CampaignWorld.TicksPerDay - World.Tick);
        var carried = World.ArmyById(army)?.Food ?? Fix64.Zero;
        return Loc.F("서고가 열리는 자정까지   군량 {0:0.##}일분 / 필요 {1:0.##}일분",
            carried.ToDouble(), needs.ToDouble());
    }
}
