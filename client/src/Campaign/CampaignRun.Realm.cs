using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The realm commands and words of a campaign run: works, doctrines, edicts, taxes, affairs and victory.</summary>
public sealed partial class CampaignRun
{
    public void Build(int region, ContentId building) =>
        _simulation.Submit(new BuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Building = building });

    public void CancelBuild(int region) =>
        _simulation.Submit(new CancelBuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void HurryBuild(int region) =>
        _simulation.Submit(new HurryBuildCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void Relief(int region) =>
        _simulation.Submit(new ReliefCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void SetFocus(int region, ContentId? focus) =>
        _simulation.Submit(new SetFocusCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Focus = focus });

    public void Research(ContentId doctrine) =>
        _simulation.Submit(new ResearchCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Doctrine = doctrine });

    public void Edict(ContentId edict, bool enact) =>
        _simulation.Submit(new EdictCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Edict = edict, Enact = enact });

    public void RaiseArmy(int region) =>
        _simulation.Submit(new RaiseArmyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void Tax(TaxLevel level) =>
        _simulation.Submit(new TaxCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Level = level });

    /// <summary>Current authority and ownership for a displayed realm affair, without changing the simulation.</summary>
    public NextUpRealmAffair? RecommendedAffair(PendingAffair? pending)
    {
        int f = ViewFaction;
        bool rules = !LineEnded && RulesCourt && f >= 0 && f < World.Factions.Count
            && (!HeroMode || World.RulerOf(f)?.Id == HeroId);
        int owner = pending is not null && pending.Region >= 0 && pending.Region < World.RegionCount
            ? World.Regions[pending.Region].Owner : -1;
        bool known = pending is not null && pending.Affair >= 0 && pending.Affair < World.AffairList.Count;
        return NextUpRealmAffair.Resolve(pending, HeroId, PlayerId, f, rules, World.Day, owner, known);
    }

    public void AnswerAffair(int affairId, int option) =>
        _simulation.Submit(new AnswerAffairCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, AffairId = affairId, Option = option });

    public void AppointMinister(ContentId seat, int characterId) =>
        _simulation.Submit(new AppointMinisterCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Seat = seat, CharacterId = characterId });

    public void SetDuty(ContentId seat, string duty) =>
        _simulation.Submit(new SetDutyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Seat = seat, Duty = duty });

    public void Reform(ContentId? law) =>
        _simulation.Submit(new ReformCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Law = law });

    public static string VictoryName(VictoryKind kind) => kind switch
    {
        VictoryKind.Conquest => Loc.T("정복 승리"),
        VictoryKind.Prosperity => Loc.T("번영 승리"),
        VictoryKind.Heavenspire => Loc.T("천추 승리"),
        _ => string.Empty,
    };

    public static string TaxName(TaxLevel tax) => tax switch
    {
        TaxLevel.Low => Loc.T("가벼운 세"),
        TaxLevel.High => Loc.T("무거운 세"),
        _ => Loc.T("보통 세"),
    };

    /// <summary>The player's realm in a few words for the top bar: the day's balance, average order and affairs waiting.</summary>
    public string RealmChip()
    {
        int f = ViewFaction;
        if (HeroMode || f < 0 || f >= World.Factions.Count || World.RegionsHeld(f) == 0)
        {
            return string.Empty;
        }

        int waiting = 0;
        foreach (PendingAffair affair in World.PendingAffairs)
        {
            waiting += affair.Faction == f ? 1 : 0;
        }

        // The numbers sit on the painted purse chip; this one only calls to the realm screen.
        return waiting > 0 ? Loc.F("나랏일 {0} (N)", waiting) : Loc.T("내정 (N)");
    }

    /// <summary>Realm events of other courts stay out of the chronicle; the player's own and the great ones stay in.</summary>
    private bool QuietRealmEvent(CampaignEvent e)
    {
        bool mine = e.Faction == ViewFaction;
        return e.Kind switch
        {
            CampaignEventKind.BuildingStarted or CampaignEventKind.BuildingHurried or CampaignEventKind.ReliefGiven or CampaignEventKind.FocusSet or CampaignEventKind.TaxChanged or CampaignEventKind.AffairRaised or CampaignEventKind.EdictEnacted
                or CampaignEventKind.EdictRevoked or CampaignEventKind.EdictLapsed or CampaignEventKind.RegionDeveloped => !mine,
            CampaignEventKind.BuildingCompleted => !mine && !World.BuildingList[e.Value].Wonder,
            CampaignEventKind.DoctrineLearned => !mine && !World.DoctrineList[e.Value].Apex,
            CampaignEventKind.AffairAnswered or CampaignEventKind.WagesUnpaid or CampaignEventKind.ArmyRaised or CampaignEventKind.WondersHired => !mine,
            CampaignEventKind.MinisterAppointed or CampaignEventKind.MinisterDismissed or CampaignEventKind.ReformBegun or CampaignEventKind.ReformAbandoned
                or CampaignEventKind.BlocUnrest => !mine,
            CampaignEventKind.LawEnacted => !mine,
            _ => false,
        };
    }

    private string? DescribeRealm(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        string court = FactionName(e.Faction);
        return e.Kind switch
        {
            CampaignEventKind.CityShock when (uint)e.Value < World.ShockList.Count =>
                Loc.F("{0} {1} 장터 소식    {2} ({3}일)", when, where, World.ShockList[e.Value].Names.Local(), World.ShockList[e.Value].Days),
            CampaignEventKind.BuildingStarted => Loc.F("{0} {1}에서 {2} 공사를 시작했다 (은 {3})", when, where, PeopleText.Subject(World.BuildingList[e.Value].Names.Local()), e.Amount),
            CampaignEventKind.BuildingCompleted => World.BuildingList[e.Value].Wonder
                ? Loc.F("{0} ★ {1} {2}에 대업 {3} 완성했다", when, PeopleText.Subject(court), where, PeopleText.Object(World.BuildingList[e.Value].Names.Local()))
                : Loc.F("{0} {1}에 {2} 들어섰다", when, where, PeopleText.Subject(World.BuildingList[e.Value].Names.Local())),
            CampaignEventKind.BuildingHurried => Loc.F("{0} 은 {1}을 들여 {2}의 {3} 서둘러 마치게 했다", when, e.Amount, where, PeopleText.Object(World.BuildingList[e.Value].Names.Local())),
            CampaignEventKind.ReliefGiven => e.Value > 0
                ? Loc.F("{0} {1} 은 {2}을 들여 {3}에 곳간을 풀었다 (장터에서 곡식과 약재 은 {4}어치를 샀다)", when, PeopleText.Subject(court), e.Amount, where, e.Value)
                : Loc.F("{0} {1} 은 {2}을 들여 {3}에 곳간을 풀었다", when, PeopleText.Subject(court), e.Amount, where),
            CampaignEventKind.FocusSet => e.Value >= 0 ? Loc.F("{0} {1}의 방침을 {2} 정했다", when, where, PeopleText.Object(World.FocusList[e.Value].Names.Local())) : Loc.F("{0} {1}의 방침을 거두었다", when, where),
            CampaignEventKind.RegionDeveloped => Loc.F("{0} {1}의 개발도가 {2}에 이르렀다", when, where, e.Value),
            CampaignEventKind.DoctrineLearned => Loc.F("{0} {1} 교리 {2} 세웠다", when, PeopleText.Subject(court), PeopleText.Object(World.DoctrineList[e.Value].Names.Local())),
            CampaignEventKind.EdictEnacted => Loc.F("{0} {1} {2} 반포했다", when, PeopleText.Subject(court), PeopleText.Object(World.EdictList[e.Value].Names.Local())),
            CampaignEventKind.EdictRevoked => Loc.F("{0} {1} {2} 거두었다", when, PeopleText.Subject(court), PeopleText.Object(World.EdictList[e.Value].Names.Local())),
            CampaignEventKind.EdictLapsed => Loc.F("{0} 곳간이 비어 {1} 멈췄다", when, PeopleText.Subject(World.EdictList[e.Value].Names.Local())),
            CampaignEventKind.TaxChanged => Loc.F("{0} {1} {2} 정했다", when, PeopleText.Subject(court), PeopleText.Object(TaxName((TaxLevel)e.Value))),
            CampaignEventKind.AffairRaised => Loc.F("{0} 나랏일: {1}의 「{2}」 (N 으로 답하기)", when, where, World.AffairList[e.Value].Names.Local()),
            CampaignEventKind.AffairAnswered => Loc.F("{0} 「{1}」에 답했다: {2}{3}", when, World.AffairList[e.Value].Names.Local(), World.AffairList[e.Value].Options[e.Amount % 100].Names.Local(), (e.Amount >= 100 ? Loc.T(", 뜻대로 되지 않았다") : string.Empty)),
            CampaignEventKind.RebelsRose => Loc.F("{0} {1}에서 {2} 거스르는 반란이 일어났다 ({3}명)", when, where, PeopleText.Object(court), e.Amount),
            CampaignEventKind.RegionDefected => Loc.F("{0} {1} {2} 버리고 {3}에 돌아섰다", when, PeopleText.Subject(where), PeopleText.Object(FactionName(e.Value)), court),
            CampaignEventKind.WondersHired => e.Value == 1
                ? Loc.F("{0} {1} 군대에 괴수가 합류했다 (은 {2})", when, PeopleText.Subject(court), e.Amount)
                : Loc.F("{0} {1} 군대에 술사들이 합류했다 (은 {2})", when, PeopleText.Subject(court), e.Amount),
            CampaignEventKind.ArmyRaised => Loc.F("{0} {1} {2}에서 새 군대를 일으켰다 ({3}명)", when, PeopleText.Subject(court), where, e.Amount),
            CampaignEventKind.WagesUnpaid => Loc.F("{0} {1} 병사의 녹을 다 치르지 못했다 (은 {2} 모자람), 사기가 꺾이고 병사가 떠난다", when, PeopleText.Subject(court), e.Amount),
            CampaignEventKind.MinisterAppointed => Loc.F("{0} {1} {2} 자리에 앉혔다", when, PeopleText.Subject(court), PersonName(e.CharacterA) + ", " + World.SeatList[e.Value].Names.Local()),
            CampaignEventKind.MinisterDismissed => Loc.F("{0} {1} {2} 자리에서 물렸다", when, PeopleText.Subject(court), PersonName(e.CharacterA) + ", " + World.SeatList[e.Value].Names.Local()),
            CampaignEventKind.ReformBegun => Loc.F("{0} {1} 개혁을 시작했다: {2} (조정 찬성 {3})", when, PeopleText.Subject(court), World.LawList[e.Value].Names.Local(), e.Amount),
            CampaignEventKind.ReformAbandoned => Loc.F("{0} {1} 개혁을 그만두었다: {2}", when, PeopleText.Subject(court), World.LawList[e.Value].Names.Local()),
            CampaignEventKind.LawEnacted => Loc.F("{0} ◆ {1} 새 법을 세웠다: {2}", when, PeopleText.Subject(court), World.LawList[e.Value].Names.Local()),
            CampaignEventKind.BlocUnrest => Loc.F("{0} ! {1}의 {2} 들끓는다 (민심 {3}), Shift+C 조정", when, court, PeopleText.Subject(World.BlocList[e.Value].Names.Local()), e.Amount),
            CampaignEventKind.VictoryWon => Loc.F("{0} ★★ {1} {2}를 거두었다 ★★", when, PeopleText.Subject(court), VictoryName((VictoryKind)e.Value)),
            _ => null,
        };
    }
}
