using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Core;

namespace Hanul.Client;

public partial class BattleScene
{
    internal PhoneBook? PhoneReport()
    {
        if (PhoneResult) return _result?.PhonePage();
        if (PhoneField is not { } field) return null;
        int time = field.Tick / SimClock.BattleTicksPerSecond;
        string ours = Loc.T("아군");
        string theirs = Loc.T("적군");
        var b = new PhoneBook("battle-roster", Loc.T("전장 상세"))
        {
            Heading = $"{time / 60:00}:{time % 60:00}   {PhoneSpeed}",
            Subtitle = $"{ours}  {field.AliveCount(PhoneSide)}      {theirs}  {field.AliveCount(1-PhoneSide)}",
        };
        var regiments = new List<Regiment>();
        PhoneUnits(regiments);
        foreach (var group in regiments)
        {
            string line = $"{group.Number} / {group.Max}";
            if (PhoneOrders && group.Selected) line += Loc.T("     선택됨");
            b.Rows.Add(new(group.Name, line, Selected:group.Selected && PhoneOrders));
        }
        return b;
    }
}

public partial class BattleResultPanel
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("battle-result"+_page, Loc.T("전투 기록"))
        {
            Heading = _banner?.Text ?? "",
            Subtitle = _subtitle?.Text ?? "",
        };
        string[] tabs = [Loc.T("종합"), Loc.T("부대"), Loc.T("전술")];
        for (int i = 0; i < tabs.Length; i++)
        {
            var next = (Page)i;
            b.Tabs.Add(new(tabs[i], _page == next, () => ShowPage(next)));
        }
        if (_page == Page.Summary)
        {
            b.Contents(_grade);
            for (int i = 0; i < _sideTitles.Length; i++)
                b.Rows.Add(new(_sideTitles[i]?.Text ?? "", _sideBodies[i]?.Text ?? ""));
            b.Contents(_siegeSummary);
        }
        else
        {
            foreach (var card in _page == Page.Tactics ? _tacticsCards : _squadCards) b.Contents(card);
        }
        return b;
    }
}
