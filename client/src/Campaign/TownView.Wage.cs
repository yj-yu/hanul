using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static string FruitGreeting(CampaignRun run, FruitJourney gift)
    {
        string giver = run.PersonName(gift.Guest);
        if (run.World.LetterFor(gift.Hero) is { } letter && letter.Battle == gift.Battle
            && letter.Carer == gift.Carer && LetterGreeting(run, letter, giver) is { } news)
            return news;
        // The caregiver may also have witnessed a broken promise. The gift doesn't erase it.
        if (RecentKitchenWatch(run, gift.Carer) is { } watch && watch.Value == gift.To
            && run.World.RememberedPledge(gift.Carer, run.HeroId) is { Kind: MemoryKind.WitnessedBattlePledgeBroken } oath
            && oath.Region == watch.Region && oath.Day <= watch.Day)
            return gift.Alone
                ? Loc.F("어긴 약속은 아직 서운해요. 간병하던 절 기억하고 {0} 님이 직접 과일을 가져오셨더군요.", giver)
                : Loc.F("어긴 약속은 아직 서운해요. 그래도 {0} 님이 보낸 과일을 전해 주셔서 고마워요.", giver);
        return gift.Alone
            ? Loc.F("다친 병사들 곁을 지킨 건 잠깐이었는데, {0} 님이 직접 과일을 들고 오셨어요.", giver)
            : Loc.F("{0} 님이 보낸 과일을 여기까지 가져다주셔서 고마워요. 그날 간병하던 때가 떠오르네요.", giver);
    }

    private static string? LetterGreeting(CampaignRun run, HearthLetter l, string giver)
    {
        var world = run.World;
        if (l.InTransit)
            return l.Collecting ? null : Loc.T("편지는 부쳤어요. 그 먼 길을 잘 건너야 할 텐데요.");
        if (run.LetterOathHere(l))
            return Loc.F("과일을 처음 받던 날엔 상상도 못 했죠. 이젠 {0} 님과 한 식구예요. 장수님도 한잔 받으세요.", giver);
        // The speaker knows who helped them even if the hero never saw the exchange.
        if (l.Stage is LetterStage.Delivered or LetterStage.Served or LetterStage.Returned
            && world.SoulOf(l.Carer) is { } soul)
        {
            for (int i = soul.Memories.Count - 1; i >= 0; --i)
            {
                var m = soul.Memories[i];
                if (m.Day < l.Sent / CampaignWorld.TicksPerDay)
                    break;
                if (m.Region != l.From || world.CharacterById(m.Other) is null)
                    continue;
                if (m.Kind == MemoryKind.PersonalFavorRepaid)
                    return m.Value > 0
                        ? Loc.F("그때 도와주신 {0} 님께 이제야 은 {1}냥을 돌려드렸어요.", run.PersonName(m.Other), m.Value)
                        : Loc.F("돈으로 갚지는 못했어요. 대신 오늘은 제가 {0} 님 곁에 앉아 이야기를 들었지요.", run.PersonName(m.Other));
                if (l.Stage == LetterStage.Served && m.Kind == MemoryKind.PersonalSupportReceived
                    && m.Value > 0 && m.Day > l.Tick / CampaignWorld.TicksPerDay)
                    return Loc.F("마을 솥에 곡식이 들어와도 제 살림은 빠듯했어요. {0} 님이 은 {1}냥을 건네셨지요.", run.PersonName(m.Other), m.Value);
            }
        }
        return l.Stage switch
        {
            LetterStage.Served => Loc.F("그날은 병사들 곁을 지켰지요. 이번엔 {0} 님과 장수님 덕에 {1}인분을 이웃과 나눴어요.", giver, l.Portions),
            LetterStage.Returned => Loc.T("솥은 씻어 두었어요. 길 떠날 병사들도 먹어야 하니까요."),
            LetterStage.Expired => Loc.T("허가장에 적힌 약속은 끝났어요. 다음엔 제때 솥을 걸 수 있으면 좋겠네요."),
            LetterStage.Lost => Loc.T("봉투는 끝내 오지 않았어요. 길에서 무슨 일이 있었는지는 몰라요."),
            _ when l.Reply == LetterReply.Help => Loc.F("은 {0}냥이 들어 있더군요. 품삯을 기다리던 {1} 님이 제 걱정을 다 해 주시네요.", l.Amount, giver),
            _ when l.Reply == LetterReply.Grant => Loc.T("도장이 찍힌 답장을 받았어요. 군량을 내실지는 장수님이 정하세요."),
            _ => Loc.T("뜻대로 되진 않았어요. 그래도 답장 한 장이 어디예요."),
        };
    }

    private static string WageCall(CharacterPost post) => post switch
    {
        CharacterPost.Companion => Loc.T("장수님, 저도 갑니다!"),
        CharacterPost.Drifter => Loc.T("장수님, 잠깐만요!"),
        _ => Loc.T("여기서 다시 뵙네요!"),
    };

    // The missed payday is a memory. A post or a market shift can change long after that day.
    private static string WageGreeting(HearthWage wage, CharacterPost post, bool onShift)
    {
        string memory = wage.Reason switch
        {
            HearthReason.Guarded => Loc.T("우리 골목을 지켜 주셨잖아요. 하루 품삯쯤은 기다릴 수 있었어요."),
            HearthReason.Neighbours => Loc.T("품삯이 끊긴 날, 징발 뒤 텅 빈 이웃집이 떠올라 짐을 풀었어요."),
            HearthReason.Family => Loc.T("품삯을 못 받던 날, 식구 곁으로 가야겠다고 마음먹었어요."),
            HearthReason.Livelihood => Loc.T("품삯이 끊기니 제 밥벌이는 제가 찾아야 했어요."),
            HearthReason.Trust => Loc.T("그날 품삯을 못 받아도 장수님을 믿고 따라나섰어요."),
            HearthReason.Road => Loc.T("그날은 품삯을 못 받아도 고향에 자리를 잡을 형편이 아니었어요."),
            _ => Loc.T("그날은 더는 빈손으로 따라나설 수 없었어요."),
        };
        if (onShift)
            return Loc.F("{0} 지금은 장터에서 품을 팔아요.", memory);
        return post switch
        {
            CharacterPost.Companion => Loc.F("{0} 오늘도 같이 가요.", memory),
            CharacterPost.Drifter when wage.Reason == HearthReason.Neighbours =>
                Loc.F("{0} 이웃들 일을 좀 거들려고요.", memory),
            CharacterPost.Drifter => Loc.F("{0} 아직은 떠도는 몸이에요.", memory),
            CharacterPost.Ruler => Loc.F("{0} 이제는 제가 나라를 다스립니다.", memory),
            CharacterPost.Governor => Loc.F("{0} 이젠 고을을 맡고 있어요.", memory),
            CharacterPost.General => Loc.F("{0} 지금은 제가 병사들을 이끌어요.", memory),
            _ => Loc.F("{0} 이젠 조정에서 일해요.", memory),
        };
    }
}
