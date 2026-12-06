using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private int _spoilsPage;
    private int _spoilsCustom = -1;

    private void ShowSpoils() => OpenArmyLogistics(null, spoils: true);

    private void OpenSpoilsPage(bool fromOrders)
    {
        _spoilsPage = 0;
        _spoilsCustom = -1;
        _supplyLineCard!.Open(() => SpoilsChoices(fromOrders));
    }

    private (string, string, IReadOnlyList<DoorChoice>) SpoilsChoices(bool fromOrders)
    {
        CampaignRun run = _run!;
        DoorCard card = _supplyLineCard!;
        string title = Loc.T("전리품 나누기");
        var back = fromOrders
            ? new DoorChoice(Loc.T("전투 뒤 명령으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true)
            : new DoorChoice(Loc.T("닫기"), null, card.Close);
        if (run.Hero is not { } hero || World.ArmyById(_supplyLineArmy) is not { } army
            || World.SpoilsOf(army.Id) is not { } pool || !run.CanShareArmySpoils(army))
        {
            return (title, Loc.T("지금 나눌 수 있는 전리품이 없습니다."), new[] { back });
        }

        if (World.QuoteSpoilsShare(hero, _spoilsCustom) is { } chosen)
        {
            RevelDef definition = World.RevelDefs[chosen.Revel];
            string body = definition.Text.Local() + "\n"
                + Loc.F("장수 몫 은 {0}, 병사 몫 은 {1}", chosen.Kept, chosen.SoldiersShare) + "\n"
                + Loc.F("사기 {0} → {1}, 피로 {2} → {3}", chosen.MoraleBefore.FloorToInt(), chosen.MoraleAfter.FloorToInt(),
                    chosen.FatigueBefore.FloorToInt(), chosen.FatigueAfter.FloorToInt());
            int favorable = 0;
            int critical = 0;
            foreach (SpoilsReaction reaction in World.SpoilsReactions(chosen))
            {
                if (reaction.Regard > 0)
                    favorable++;
                else
                    critical++;
            }
            if (favorable + critical > 0)
                body += "\n" + Loc.F("함께 싸운 이들의 예상 반응, 호의 {0}명, 반감 {1}명", favorable, critical);
            return (definition.Names.Local(), body, new[]
            {
                new DoorChoice(Loc.T("이 풍습으로 나누기"), null, () =>
                {
                    string notice = run.OrderSpoilsShare(chosen);
                    _spoilsCustom = -1;
                    card.Notice(notice);
                }, KeepOpen: true),
                new DoorChoice(Loc.T("다른 풍습 고르기"), null, () => _spoilsCustom = -1, KeepOpen: true),
                back,
            });
        }

        int expiry = (pool.Day + CampaignWorld.SpoilsDays + 1) * CampaignWorld.TicksPerDay;
        string summary = Loc.F("전리품 은 {0}, {1}에 분배 기한이 끝납니다.", pool.Silver, run.Clock(expiry));
        IReadOnlyList<int> customs = World.RevelsFor(army);
        const int pageSize = DoorCard.MaxChoices - 2;
        int pages = (customs.Count + pageSize - 1) / pageSize;
        _spoilsPage = Math.Clamp(_spoilsPage, 0, Math.Max(0, pages - 1));
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        foreach (int custom in customs.Skip(_spoilsPage * pageSize).Take(pageSize))
        {
            if (World.QuoteSpoilsShare(hero, custom) is not { } quote)
                continue;

            string hint = Loc.F("장수 몫 은 {0}, 사기 {1} → {2}, 피로 {3} → {4}", quote.Kept,
                quote.MoraleBefore.FloorToInt(), quote.MoraleAfter.FloorToInt(), quote.FatigueBefore.FloorToInt(), quote.FatigueAfter.FloorToInt());
            choices.Add(new DoorChoice(World.RevelDefs[custom].Names.Local(), null, () => _spoilsCustom = custom, hint, KeepOpen: true));
        }
        if (pages > 1)
        {
            choices.Add(new DoorChoice(Loc.F("다른 풍습 보기 ({0}/{1})", _spoilsPage + 1, pages), null,
                () => _spoilsPage = (_spoilsPage + 1) % pages, KeepOpen: true));
        }

        choices.Add(back);
        return (title, summary, choices);
    }
}
