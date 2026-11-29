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

    public void AnswerAffair(int affairId, int option) =>
        _simulation.Submit(new AnswerAffairCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, AffairId = affairId, Option = option });

    public static string VictoryName(VictoryKind kind) => kind switch
    {
        VictoryKind.Conquest => "정복 승리",
        VictoryKind.Prosperity => "번영 승리",
        VictoryKind.Heavenspire => "천추 승리",
        _ => string.Empty,
    };

    public static string TaxName(TaxLevel tax) => tax switch
    {
        TaxLevel.Low => "가벼운 세",
        TaxLevel.High => "무거운 세",
        _ => "보통 세",
    };

    /// <summary>The player's realm in a few words for the top bar: the day's balance, average order and affairs waiting.</summary>
    public string RealmChip()
    {
        int f = ViewFaction;
        if (HeroMode || f < 0 || f >= World.Factions.Count || World.RegionsHeld(f) == 0)
        {
            return string.Empty;
        }

        FactionRealm realm = World.RealmOfFaction(f);
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;
        int waiting = 0;
        foreach (PendingAffair affair in World.PendingAffairs)
        {
            waiting += affair.Faction == f ? 1 : 0;
        }

        string sign = balance >= 0 ? "+" : string.Empty;
        return $"하루 {sign}{balance} · 질서 {World.AverageOrder(f)}{(waiting > 0 ? $" · 나랏일 {waiting}" : string.Empty)} (N)";
    }

    /// <summary>Realm events of other courts stay out of the chronicle; the player's own and the great ones stay in.</summary>
    private bool QuietRealmEvent(CampaignEvent e)
    {
        bool mine = e.Faction == ViewFaction;
        return e.Kind switch
        {
            CampaignEventKind.BuildingStarted or CampaignEventKind.BuildingHurried or CampaignEventKind.FocusSet or CampaignEventKind.TaxChanged or CampaignEventKind.AffairRaised or CampaignEventKind.EdictEnacted
                or CampaignEventKind.EdictRevoked or CampaignEventKind.EdictLapsed or CampaignEventKind.RegionDeveloped => !mine,
            CampaignEventKind.BuildingCompleted => !mine && !World.BuildingList[e.Value].Wonder,
            CampaignEventKind.DoctrineLearned => !mine && !World.DoctrineList[e.Value].Apex,
            CampaignEventKind.AffairAnswered or CampaignEventKind.WagesUnpaid or CampaignEventKind.ArmyRaised => !mine,
            _ => false,
        };
    }

    private string? DescribeRealm(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        string court = FactionName(e.Faction);
        return e.Kind switch
        {
            CampaignEventKind.BuildingStarted => $"{when} {where}에서 {PeopleText.Subject(World.BuildingList[e.Value].Names.Ko)} 공사를 시작했다 (은 {e.Amount})",
            CampaignEventKind.BuildingCompleted => World.BuildingList[e.Value].Wonder
                ? $"{when} ★ {PeopleText.Subject(court)} {where}에 대업 {PeopleText.Object(World.BuildingList[e.Value].Names.Ko)} 완성했다"
                : $"{when} {where}에 {PeopleText.Subject(World.BuildingList[e.Value].Names.Ko)} 들어섰다",
            CampaignEventKind.BuildingHurried => $"{when} 은 {e.Amount}을 들여 {where}의 {PeopleText.Object(World.BuildingList[e.Value].Names.Ko)} 서둘러 마치게 했다",
            CampaignEventKind.FocusSet => e.Value >= 0 ? $"{when} {where}의 방침을 {PeopleText.Object(World.FocusList[e.Value].Names.Ko)} 정했다" : $"{when} {where}의 방침을 거두었다",
            CampaignEventKind.RegionDeveloped => $"{when} {where}의 개발도가 {e.Value}에 이르렀다",
            CampaignEventKind.DoctrineLearned => $"{when} {PeopleText.Subject(court)} 교리 {PeopleText.Object(World.DoctrineList[e.Value].Names.Ko)} 세웠다",
            CampaignEventKind.EdictEnacted => $"{when} {PeopleText.Subject(court)} {PeopleText.Object(World.EdictList[e.Value].Names.Ko)} 반포했다",
            CampaignEventKind.EdictRevoked => $"{when} {PeopleText.Subject(court)} {PeopleText.Object(World.EdictList[e.Value].Names.Ko)} 거두었다",
            CampaignEventKind.EdictLapsed => $"{when} 곳간이 비어 {PeopleText.Subject(World.EdictList[e.Value].Names.Ko)} 멈췄다",
            CampaignEventKind.TaxChanged => $"{when} {PeopleText.Subject(court)} {PeopleText.Object(TaxName((TaxLevel)e.Value))} 정했다",
            CampaignEventKind.AffairRaised => $"{when} 나랏일: {where}의 「{World.AffairList[e.Value].Names.Ko}」 (N 으로 답하기)",
            CampaignEventKind.AffairAnswered => $"{when} 「{World.AffairList[e.Value].Names.Ko}」에 답했다: {World.AffairList[e.Value].Options[e.Amount % 100].Names.Ko}{(e.Amount >= 100 ? " · 뜻대로 되지 않았다" : string.Empty)}",
            CampaignEventKind.RebelsRose => $"{when} {where}에서 {PeopleText.Object(court)} 거스르는 반란이 일어났다 ({e.Amount}명)",
            CampaignEventKind.RegionDefected => $"{when} {PeopleText.Subject(where)} {PeopleText.Object(FactionName(e.Value))} 버리고 {court}에 돌아섰다",
            CampaignEventKind.ArmyRaised => $"{when} {PeopleText.Subject(court)} {where}에서 새 군대를 일으켰다 ({e.Amount}명)",
            CampaignEventKind.WagesUnpaid => $"{when} {PeopleText.Subject(court)} 병사의 녹을 다 치르지 못했다 (은 {e.Amount} 모자람) · 사기가 꺾이고 병사가 떠난다",
            CampaignEventKind.VictoryWon => $"{when} ★★ {PeopleText.Subject(court)} {VictoryName((VictoryKind)e.Value)}를 거두었다 ★★",
            _ => null,
        };
    }
}
