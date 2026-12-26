using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool MeetKeeper(KeeperGateOffer shown, int reply)
    {
        if (World.KeeperGateFor(HeroId) != shown || !ApplySealOrder(shown.Army, new OpenKeeperGateCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown, Reply = reply
        })) return false;
        string text = shown.Kitchen
            ? Loc.F("아이들이 두드리던 가락을 따라 했다. {0}의 문이 열렸다.", PersonName(shown.Host))
            : Loc.F("병사들이 보초를 바꿀 때처럼 맞은편 고리를 울렸다. {0}의 문이 열렸다.", PersonName(shown.Host));
        Chronicle.Add(World.Tick, text, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            region: shown.Region, namedPeople: [shown.Hero, shown.Host]);
        return true;
    }
}
