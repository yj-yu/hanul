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
        string ours = Loc.IsEnglish ? "Allies" : "아군";
        string theirs = Loc.IsEnglish ? "Enemy" : "적군";
        var b = new PhoneBook("battle-roster", Loc.IsEnglish ? "Field report" : "전장 상세")
        {
            Heading = $"{time / 60:00}:{time % 60:00}   {PhoneSpeed}",
            Subtitle = $"{ours}  {field.AliveCount(PhoneSide)}      {theirs}  {field.AliveCount(1-PhoneSide)}",
        };
        var regiments = new List<Regiment>();
        PhoneUnits(regiments);
        foreach (var group in regiments)
        {
            string line = $"{group.Number} / {group.Max}";
            if (PhoneOrders && group.Selected) line += Loc.IsEnglish ? "     Selected" : "     선택됨";
            b.Rows.Add(new(group.Name, line, Selected:group.Selected && PhoneOrders));
        }
        return b;
    }
}

public partial class BattleResultPanel
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("battle-result"+_page, Loc.IsEnglish ? "Battle report" : "전투 기록")
        {
            Heading = _banner?.Text ?? "",
            Subtitle = _subtitle?.Text ?? "",
        };
        string[] tabs = Loc.IsEnglish ? ["Summary","Squads","Tactics"] : ["종합","부대","전술"];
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
