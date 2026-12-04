using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The faith commands and words of a campaign run: rites, pilgrimages, holy wars, conversion and atonement.</summary>
public sealed partial class CampaignRun
{
    public void HoldRite() =>
        _simulation.Submit(new HoldRiteCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++ });

    public void Pilgrimage(ContentId site)
    {
        _simulation.Submit(new PilgrimageCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Site = site });
        if (Time.PlayerPaused)
        {
            StepOnce();
        }
    }

    public void SupportPilgrim(int person)
    {
        if (HeroId >= 0)
        {
            _simulation.Submit(new SupportPilgrimCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId),
                Sequence = _sequence++, Pilgrim = person });
        }
    }

    public void HolyWar(ContentId region) =>
        _simulation.Submit(new HolyWarCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void Atone() =>
        _simulation.Submit(new AtoneCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++ });

    public void AdoptFaith(ContentId faith) =>
        _simulation.Submit(new AdoptFaithCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Faith = faith });

    public string FaithName(int faith) => faith >= 0 && faith < World.FaithList.Count ? World.FaithList[faith].Names.Local() : "?";

    /// <summary>Faith events of other courts stay out of the chronicle, save heresies, heads of faith and holy wars on the player.</summary>
    private bool QuietFaithEvent(CampaignEvent e)
    {
        bool mine = FaithChroniclePolicy.IsOwnEvent(e.Faction, e.CharacterA, ViewFaction, HeroId);
        return e.Kind switch
        {
            CampaignEventKind.GreatRite or CampaignEventKind.PilgrimageBegun or CampaignEventKind.PilgrimageDone or CampaignEventKind.Atoned
                or CampaignEventKind.RegionConverted => !mine,
            CampaignEventKind.HolyWarCalled => !mine && !FaithChroniclePolicy.IsOwnFaction(e.Amount, ViewFaction),
            CampaignEventKind.Excommunicated or CampaignEventKind.FaithAdopted => !mine && (ViewFaction < 0 || World.FaithOfFaction(ViewFaction) != e.Value),
            CampaignEventKind.HeadOfFaith => !FaithChroniclePolicy.IsRelevantFaithHead(e.Value, ViewFaction,
                ViewFaction >= 0 ? World.FaithOfFaction(ViewFaction) : -1,
                ViewFaction < 0 && Hero is { } hero ? World.FaithOf(hero) : -1),
            _ => false,
        };
    }

    private string? DescribeFaith(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        string court = FactionName(e.Faction);
        string who = e.CharacterA >= 0 ? PersonName(e.CharacterA) : court;
        return e.Kind switch
        {
            CampaignEventKind.GreatRite => Loc.F("{0} {1} {2}의 큰 제례를 올렸다 (신앙심 +{3})", when, PeopleText.Subject(who), FaithName(e.Value), e.Amount),
            CampaignEventKind.PilgrimageBegun => Loc.F("{0} {1} 성지 {2} 순례를 떠났다", when, PeopleText.Subject(who), where),
            CampaignEventKind.PilgrimageDone => Loc.F("{0} {1} 성지 {2} 순례를 마쳤다 (신앙심 +{3})", when, PeopleText.Subject(who), where, e.Amount),
            CampaignEventKind.PilgrimSponsored => Loc.F("{0} {1}에게 {2}까지 갈 여비를 보탰다", when, PersonName(e.CharacterB), RegionName(e.Value)),
            CampaignEventKind.PilgrimReferred => Loc.F("{0} {1} 성지에 닿아 {2} 조정의 추천장을 보냈다", when, PeopleText.Subject(PersonName(e.CharacterB)), court),
            CampaignEventKind.PilgrimThanked => Loc.F("{0} {1} 성지에 닿아 여비를 보태 준 일을 기억했다", when, PeopleText.Subject(PersonName(e.CharacterB))),
            CampaignEventKind.HolyWarCalled => Loc.F("{0} ✠ {1} {2}의 이름으로 {3}에 성전을 선포했다 ({4} 상대)", when, PeopleText.Subject(court), FaithName(e.Value), where, FactionName(e.Amount)),
            CampaignEventKind.RegionConverted => Loc.F("{0} {1} {2}의 믿음으로 돌아섰다", when, PeopleText.Subject(where), FaithName(e.Value)),
            CampaignEventKind.HeresyOutbreak => Loc.F("{0} ! {1}에서 이단 {2} 일어났다 (고을 {3}곳)", when, where, PeopleText.Subject(FaithName(e.Value)), e.Amount),
            CampaignEventKind.HeadOfFaith => Loc.F("{0} {1} {2}의 수장이 되었다", when, PeopleText.Subject(who), FaithName(e.Value)),
            CampaignEventKind.Excommunicated => Loc.F("{0} ! {1} {2}에서 파문당했다", when, PeopleText.Subject(who), FaithName(e.Value)),
            CampaignEventKind.Atoned => Loc.F("{0} {1} 속죄하여 {2}의 품으로 돌아왔다", when, PeopleText.Subject(who), FaithName(e.Value)),
            CampaignEventKind.FaithAdopted => Loc.F("{0} ◆ {1} {2} 버리고 {3}에 귀의했다", when, PeopleText.Subject(who), PeopleText.Object(FaithName(e.Amount)), FaithName(e.Value)),
            _ => null,
        };
    }
}
