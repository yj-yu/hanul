using Hanul.Shared.Mind;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class TownView
{
    private int _witnessLine = -1;
    private string[]? _witnessReactions;
    private CancellationTokenSource? _witnessCancel;
    private Task<int?>? _witnessChoice;

    private enum WitnessStage { Waiting, Arrived, Remembered, LetDown }

    private bool AddCrisisWitness(string trade)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Hardship? current = world.HardshipsIn(_region)
            .Where(h => h.Until > world.Day && !world.HardshipList[h.Def].Boon)
            .OrderByDescending(h => h.Until).ThenBy(h => h.Def)
            .Select(h => (Hardship?)h).FirstOrDefault();

        WitnessStage stage;
        string account;
        if (current is { } crisis)
        {
            string trouble = world.HardshipList[crisis.Def].Names.Local();
            Mission? delivery = world.Missions.LastOrDefault(m => m.Kind == MissionKind.DeliverRelief
                && m.Region == _region && m.Faction == crisis.Relieved && m.State == MissionState.Done && m.ClosedDay >= crisis.Since);
            if (crisis.Relieved >= 0 && delivery is not null)
            {
                stage = WitnessStage.Arrived;
                account = Loc.F("{0} 구호 물자를 들여온 뒤에도 {1}의 여파가 남아 있어요.",
                    PeopleText.Subject(run.PersonName(delivery.Assignee)), trouble);
            }
            else if (crisis.Relieved >= 0)
            {
                stage = WitnessStage.Arrived;
                account = Loc.F("{0} 때문에 들어온 구호 물자는 받았어요. 아직 다 끝난 건 아니죠.", trouble);
            }
            else
            {
                stage = WitnessStage.Waiting;
                account = Loc.F("아직 {0}의 여파가 남아 있습니다. 우리 고을엔 구호가 닿지 않았어요.", trouble);
            }
        }
        else if (world.MemoryOf(_region) is { } memory)
        {
            string trouble = world.HardshipList[memory.Def].Names.Local();
            stage = memory.Grateful ? WitnessStage.Remembered : WitnessStage.LetDown;
            account = memory.Grateful
                ? Loc.F("{0} 때 조정에서 보내 준 물자를 아직 기억하는 사람이 많아요.", trouble)
                : Loc.F("{0}은 지나갔어도 구호가 오기를 기다렸던 날은 잊기 어렵죠.", trouble);
        }
        else
        {
            return false;
        }

        string[] reactions = stage switch
        {
            WitnessStage.Waiting => new[] {
                Loc.T("내일 장을 봐도 된다면 오늘 저녁 한 끼는 더 나눌 수 있을 텐데."),
                Loc.T("물자를 보낸다는 말이야 반갑죠. 마차가 이 문을 통과하는 걸 봐야 마음이 놓이겠어요."),
                Loc.T("어느 집부터 챙길지 정하는 사람이 가장 배고픈 집을 알아야 할 텐데."),
            },
            WitnessStage.Arrived => new[] {
                Loc.T("한 끼 더 먹을 수 있다는 것만으로도 오늘은 숨이 좀 쉬어져요."),
                Loc.T("다음 수레가 올 때까지 길이 끊기지 않았으면 좋겠군요."),
                Loc.T("곳간을 열기로 한 사람도 있고 수레를 몰고 온 사람도 있죠. 둘 다 기억하고 싶어요."),
            },
            WitnessStage.Remembered => new[] {
                Loc.T("끼니를 얻어먹고 나니 남의 집 굴뚝도 한번 더 쳐다보게 되더군요."),
                Loc.T("그 뒤로 먼 길을 간다는 사람에게 쉬었다 가라고 한 번쯤은 말을 걸어요."),
                Loc.T("은혜를 기억한다는 게 이제부터 무슨 일이든 따르겠다는 뜻은 아니죠."),
            },
            _ => new[] {
                Loc.T("다음에 또 흉하면 우리 집 몫부터 챙기게 될까 봐 그게 더 겁나요."),
                Loc.T("다음에는 약속을 적은 종이보다 실제로 오가는 수레를 세겠어요."),
                Loc.T("기다린 사람들과 왜 늦었는지 설명하는 사람을 한자리에 앉혀 보고 싶어요."),
            },
        };
        int preference = trade switch
        {
            "merchant" or "porter" => 1,
            "scholar" or "monk" or "elder" => 2,
            _ => 0,
        };

        _chatLines.Add(account);
        int reactionLine = _chatLines.Count;
        _chatLines.Add(reactions[preference]);
        IWorldMind mind = CampaignRun.Mind;
        if (mind.HasModel)
        {
            _witnessReactions = reactions;
            _witnessLine = reactionLine;
            _witnessCancel = new CancellationTokenSource();
            _witnessChoice = mind.PickWitnessReactionAsync(new WitnessCard(TradeWord(trade), account, reactions, Loc.IsEnglish),
                _witnessCancel.Token);
        }

        return true;
    }

    private void UpdateWitnessReaction()
    {
        if (_witnessChoice is not { IsCompleted: true } choice)
        {
            return;
        }

        if (_witnessLine > _chatIndex && choice.IsCompletedSuccessfully && choice.Result is int angle)
        {
            _chatLines[_witnessLine] = _witnessReactions![angle];
        }

        StopWitnessReaction();
    }

    private void StopWitnessReaction()
    {
        _witnessCancel?.Cancel();
        _witnessCancel?.Dispose();
        _witnessCancel = null;
        _witnessChoice = null;
        _witnessReactions = null;
        _witnessLine = -1;
    }

    public override void _ExitTree() => StopWitnessReaction();
}
