using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private ActionExecution RunRumourAftermath(Character hero, RumourAftermath offer)
    {
        if (World.CharacterById(offer.Person) is not { } other || World.QuoteRumourAftermath(hero, other, offer.Choice) != offer)
            return new(Loc.T("지금은 그 이야기를 나눌 수 없다."), Blocked: true);

        int first = _fresh.Count;
        _simulation.Submit(new DiscussRumourAftermathCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer,
        });
        if (Time.Running || !StepOnce(wait: false))
            return new(Loc.T("지난 소문 이야기를 꺼냈다."), AlreadyNoted: true);

        if (!_fresh.Skip(first).Any(e => e.CharacterA == hero.Id && e.RumourAftermath == offer))
            return new(Loc.T("지금은 그 이야기를 나눌 수 없다."), Blocked: true);

        return new(RumourAftermathReply(offer), AlreadyNoted: true);
    }

    private void RecordRumourAftermath(CampaignEvent e)
    {
        if (e.CharacterA != HeroId || e.RumourAftermath is not { } offer)
            return;

        string topic = offer.Choice switch
        {
            RumourAftermathChoice.AskForGoodWord => Loc.T("이 고을에서 좋은 말을 부탁했다."),
            RumourAftermathChoice.OfferTruce => Loc.T("지난 일의 앙금을 풀자고 했다."),
            _ => Loc.T("지난 이야기를 더 꺼내지 않기로 했다."),
        };
        RememberConversation(e.CharacterA, offer.Person, PersonName(offer.Person), topic, RumourAftermathReply(offer));
    }

    private static string RumourAftermathReply(RumourAftermath offer) => offer.Choice switch
    {
        RumourAftermathChoice.OfferTruce when !offer.Accepted =>
            Loc.T("“당신이 내 이름을 밝힌 뒤에 무슨 일이 있었는지 아십니까? 나는 아직 그 일을 덮을 생각이 없습니다.”"),
        RumourAftermathChoice.OfferTruce =>
            Loc.T("“내 이름을 밝힌 건 아직도 서운합니다. 그래도 지난 일은 여기까지 합시다.”"),
        RumourAftermathChoice.AskForGoodWord when !offer.Accepted =>
            Loc.T("“내 이름이 또 사람들 입에 오르는 건 싫습니다. 그 부탁만은 들어드리기 어렵겠군요.”"),
        RumourAftermathChoice.AskForGoodWord =>
            Loc.T("“이 고을 사람들한테는 내가 직접 말하겠습니다. 당신이 나를 도왔다고요.”"),
        _ when offer.WasPublic =>
            Loc.T("“그날 내 편에 서 준 건 잊지 않겠습니다. 이제 그 이야기는 여기 두고 갑시다.”"),
        _ when offer.Warm =>
            Loc.T("“그때 내 말부터 들어 준 건 당신뿐이었어요. 덕분에 이제 길에서 고개를 들고 다닙니다.”"),
        _ => Loc.T("“내 이름이 더 오르내리지 않게 해 줘서 고맙습니다. 나도 그 이야기는 더 하지 않겠습니다.”"),
    };
}
