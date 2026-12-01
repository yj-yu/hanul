using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _reinforcementCard;
    private int _reinforcementArmy;
    private int _reinforcementPage;

    private void OpenReinforcementPriority()
    {
        if (_run is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }

        if (_reinforcementCard is null)
        {
            _reinforcementCard = new DoorCard
            {
                Name = "ReinforcementPriority",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
            };
            _hudLayer.AddChild(_reinforcementCard);
        }

        _reinforcementArmy = _selectedArmy >= 0 ? _selectedArmy : _run.Hero is { } hero ? World.ArmyLedBy(hero.Id)?.Id ?? -1 : -1;
        _reinforcementPage = 0;
        _explorePanel?.DismissArrival();
        _reinforcementCard.Open(ReinforcementChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) ReinforcementChoices()
    {
        CampaignRun run = _run!;
        DoorCard card = _reinforcementCard!;
        string title = Loc.T("우선 충원");
        var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
        if (!World.CanPrioritizeReinforcements(_reinforcementArmy, run.PlayerId) || World.ArmyById(_reinforcementArmy) is not { } army)
        {
            return (title, Loc.T("전투를 치른 지휘 부대가 아군 고을에서 쉬고 있어야 한다."), new[] { close });
        }

        int region = army.Node;
        ContentId? preferred = World.ReinforcementPriorityOf(army.Id);
        var candidates = World.ReinforcementCandidates(army).GroupBy(squad => squad.Unit).ToArray();
        if (candidates.Length == 0)
        {
            return (title, Loc.T("충원할 정규 부대가 없다."), new[] { close });
        }

        const int pageSize = DoorCard.MaxChoices - 3;
        int lastPage = (candidates.Length - 1) / pageSize;
        _reinforcementPage = Math.Min(_reinforcementPage, lastPage);
        var choices = new List<DoorChoice>();
        foreach (var group in candidates.Skip(_reinforcementPage * pageSize).Take(pageSize))
        {
            ContentId unit = group.Key;
            string name = World.Content.GetUnit(unit).Names.Local();
            string row = $"{name} · {group.Sum(squad => squad.Count)}/{group.Sum(squad => squad.Full)}";
            if (preferred == unit)
            {
                row = $"● {row}";
            }

            choices.Add(new DoorChoice(row, null, () =>
                SubmitReinforcementPriority(run, army.Id, region, unit), KeepOpen: true));
        }

        if (lastPage > 0)
        {
            choices.Add(new DoorChoice(Loc.F("병과 더 보기 ({0}/{1})", _reinforcementPage + 1, lastPage + 1),
                null, () => _reinforcementPage = (_reinforcementPage + 1) % (lastPage + 1), KeepOpen: true));
        }

        if (preferred is not null)
        {
            choices.Add(new DoorChoice(Loc.T("우선 지정 취소"), null,
                () => SubmitReinforcementPriority(run, army.Id, region, null), KeepOpen: true));
        }

        choices.Add(close);
        string body = Loc.F("{0} · 현재 징집병 {1}명", run.RegionName(region), World.Regions[region].Recruits);
        body += "\n" + (preferred is { } priority
            ? Loc.F("다음 정규 충원 우선 병과는 {0}이다.", World.Content.GetUnit(priority).Names.Local())
            : Loc.T("다음 정규 충원에서 먼저 채울 병과를 고른다."));
        return (title, body, choices);
    }

    private void SubmitReinforcementPriority(CampaignRun run, int army, int region, ContentId? unit)
    {
        run.PrioritizeReinforcements(army, region, unit);
        if (run.Time.PlayerPaused)
        {
            _reinforcementCard!.Notice(Loc.T("시간이 흐르면 선택이 반영된다"));
        }
    }
}
