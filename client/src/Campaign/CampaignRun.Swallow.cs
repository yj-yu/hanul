using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool SendPaperSwallow(SwallowOffer q, bool tower)
    {
        if (World.SwallowFor(HeroId) != q || !ApplySealOrder(q.Army, new SendSwallowCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = q, Tower = tower
        }) || World.SwallowSentBy(HeroId) is not { } s) return false;
        var line = tower
            ? Loc.F("{0}의 누각으로 종이제비를 보냈다. {2} 떠나고, {3} 의를 맺었던 {4} {1} 곁에 남았다.",
                RegionName(q.To), PersonName(q.Child), PeopleText.Subject(PersonName(q.Parent)), PeopleText.With(PersonName(q.Lost)), PeopleText.Subject(PersonName(q.Carer)))
            : Loc.F("{0}의 초가로 종이제비를 보냈다. {1} 곁에 {2} 남고 {4} {3} 보러 떠났다.",
                RegionName(q.To), PersonName(q.Child), PeopleText.Subject(PersonName(q.Parent)), PeopleText.Object(PersonName(q.Little)), PeopleText.Subject(PersonName(q.Carer)));
        Chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: q.From, namedPeople: [q.Child, s.AtCot, s.Rider, s.Receiver]);
        return true;
    }

    internal bool WaitForSwallow(SwallowFlight s)
    {
        int id = s.Offer.Army;
        if (s.Stage != SwallowStage.Riding || World.SwallowSentBy(HeroId) != s || s.Due <= World.Tick
            || !SealReady(id) || World.ArmyById(id) is not { } army || army.Node != s.Offer.From
            || !CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army)
            || army.Food < World.MarchRationsNeeded(s.Due - World.Tick)) return false;
        StartArmyCampWait(army, s.Due, CampWaitKind.Supply, army.Food);
        return true;
    }
}
