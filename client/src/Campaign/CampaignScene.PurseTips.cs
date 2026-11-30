using System.Text;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// The tooltips of the realm's top-bar chips (ui-principles 5 and 6): what each number is made of, where it is going,
/// and the meaning of its word, so a player learns why the treasury falls or order sags without opening a screen.
/// </summary>
public partial class CampaignScene
{
    private string TreasuryTip(int silver, int balance)
    {
        var tip = new StringBuilder(Loc.T("국고의 은"));
        if (balance < 0 && silver > 0)
        {
            tip.Append('\n').Append(Loc.F("이대로면 {0}일 뒤 바닥난다", silver / -balance + 1));
        }
        else if (balance < 0)
        {
            tip.Append('\n').Append(Loc.T("국고가 비었다: 녹봉을 못 주면 군사가 흩어진다"));
        }
        else
        {
            tip.Append('\n').Append(Loc.F("하루에 {0}씩 는다", balance));
        }

        return tip.ToString();
    }

    private string BalanceTip(int faction, FactionRealm realm)
    {
        var tip = new StringBuilder(Loc.T("하루 수지"));
        tip.Append('\n').Append(Loc.F("수입 +{0} (교역 {1}, 물산 {2} 포함)", realm.LastIncome, World.TradeIncome(faction), World.GoodsIncome(faction)));
        tip.Append('\n').Append(Loc.F("유지비 -{0} · 녹봉 -{1}", realm.LastUpkeep, realm.LastWages));
        if (realm.Unpaid)
        {
            tip.Append('\n').Append(Loc.T("지난번에 군사들이 녹봉을 받지 못했다"));
        }

        return tip.ToString();
    }

    private string OrderTip(int faction)
    {
        int worst = -1;
        int count = 0;
        int low = 0;
        for (int r = 0; r < World.RegionCount; r++)
        {
            if (World.Regions[r].Owner != faction || World.RegionData(r).IsSea)
            {
                continue;
            }

            count++;
            int order = World.RealmOf(r).Order;
            if (order < 50)
            {
                low++;
            }

            if (worst < 0 || order < World.RealmOf(worst).Order)
            {
                worst = r;
            }
        }

        var tip = new StringBuilder(Loc.F("질서 · 영지 {0}곳의 평균", count));
        if (worst >= 0)
        {
            tip.Append('\n').Append(Loc.F("가장 낮은 곳: {0} {1}", _run!.RegionName(worst), World.RealmOf(worst).Order));
        }

        if (low > 0)
        {
            tip.Append('\n').Append(Loc.F("50 아래라 세금이 줄어드는 곳: {0}곳", low));
        }

        return Terms.Annotate(tip.ToString(), "질서");
    }

    private string AuthorityTip(int faction) =>
        Terms.Annotate(Loc.F("권위 · 하루 +{0}", World.AuthorityPerDay(faction)), "권위");

    private string PrestigeTip(House house)
    {
        var tip = new StringBuilder(Loc.F("{0} 가문의 위신 · {1}", house.Shown(), PeopleText.RankName(house.Rank)));
        int next = house.Rank switch
        {
            HouseRank.Common => House.NotablePrestige,
            HouseRank.Notable => House.GreatPrestige,
            HouseRank.Great => House.RoyalPrestige,
            _ => -1,
        };
        if (next > 0)
        {
            tip.Append('\n').Append(Loc.F("{0}까지 {1} 남았다", PeopleText.RankName(House.RankOf(next)), next - house.Prestige));
        }

        return Terms.Annotate(tip.ToString(), "위신");
    }
}
