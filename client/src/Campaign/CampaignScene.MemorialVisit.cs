using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool AskToHearMemorialStory(MemorialInvitation visit)
    {
        if (Hero is not { } hero || AwaitingBattle is not null || AutoResolvingBattle is not null
            || !World.CanHearMemorialStory(hero, visit)
            || _simulation.Commands.Snapshot().OfType<HearMemorialStoryCommand>().Any(command => command.PlayerId == HeroPlayer))
            return false;

        _simulation.Submit(new HearMemorialStoryCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Invitation = visit,
        });
        if (Time.PlayerPaused)
            StepOnce(wait: false);
        return true;
    }
}

public partial class CampaignScene
{
    private DoorCard? _memorialVisitCard;

    private bool CanOpenMemorialVisit(CampaignRun run, MemorialInvitation visit) =>
        _run == run && !CampaignOverlayOpen && !WalkingField && _townView is not { Active: true, InnOpen: true }
        && run.AwaitingBattle is null && run.AutoResolvingBattle is null && run.Hero is { } hero
        && run.StationaryTownOf(hero) == visit.Town && run.World.CanHearMemorialStory(hero, visit);

    private void OpenMemorialVisit(MemorialInvitation visit)
    {
        if (_run is not { Hero: { } hero } run || _hudLayer is null || !CanOpenMemorialVisit(run, visit))
            return;

        if (_memorialVisitCard is null)
        {
            _memorialVisitCard = new DoorCard
            {
                Name = "MemorialVisit", Position = new Vector2((ViewWidth - 320f) / 2, 50), ZIndex = 9,
                BodyMaxHeight = 72, SelectedHintHeight = 38,
            };
            _hudLayer.AddChild(_memorialVisitCard);
        }

        _explorePanel?.DismissArrival();
        DoorCard card = _memorialVisitCard;
        int? askedAt = null;
        card.Open(() =>
        {
            string title = Loc.F("{0}의 전갈", run.PersonName(visit.Mourner));
            var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
            if (_run == run && World.SoulOf(hero.Id)?.Memories.Any(memory => memory.Kind == MemoryKind.MemorialStoryHeard
                && memory.Other == visit.Mourner && memory.Value == visit.Fallen && memory.Region == visit.Town) == true)
            {
                return (title, Loc.F("“{0} 이야기를 이렇게 오래 들어 준 사람은 없었어요. 와 줘서 고마워요.”",
                    run.PersonName(visit.Fallen)), new[] { close });
            }

            if (askedAt == World.Tick)
                return (title, Loc.T("유족에게 이야기를 청했다."), new[] { close });

            if (!CanOpenMemorialVisit(run, visit))
                return (title, Loc.T("지금은 유족을 만날 수 없다."), new[] { close });

            string body = Loc.F("“위령제 소식은 들었어요. 괜찮다면 제가 기억하는 {0} 이야기도 들어 주실래요?”",
                run.PersonName(visit.Fallen));
            var listen = new DoorChoice(Loc.T("한 시간 동안 이야기를 듣는다"), null, () =>
            {
                int tick = World.Tick;
                if (run.AskToHearMemorialStory(visit))
                    askedAt = tick;
                else
                    card.Notice(Loc.T("지금은 유족을 만날 수 없다."));
            }, Hint: Loc.T("유족은 마음을 조금 덜고, 당신이 찾아온 일을 기억합니다."), KeepOpen: true);
            var later = new DoorChoice(Loc.T("나중에 다시 찾아온다"), null, card.Close);
            return (title, body, new[] { listen, later });
        });
    }
}
