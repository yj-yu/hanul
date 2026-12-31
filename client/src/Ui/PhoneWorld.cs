using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

public sealed partial class WorldSettingCard
{
    internal PhoneBook PhonePage()
    {
        string era = Era?.Names.Local() ?? Loc.T("기본");
        var b = new PhoneBook("world"+_era, Loc.IsEnglish ? "Story settings" : "이야기 설정")
        {
            Heading = era, Subtitle = _count?.Text ?? "",
        };
        b.Text(_eraAbout?.Text);
        b.Rows.Add(new(Loc.IsEnglish ? "Choose next era" : "다음 시대로 변경","",()=>StepEra(1)));
        b.Rows.Add(new(Loc.T("기본값"),"",()=>{Defaults();Refresh();}));
        b.Rows.Add(new(Loc.T("모두 켜기"),"",()=>{Array.Fill(_on,true);Refresh();}));
        for (int i=0; i<_chains.Length; i++)
        {
            int index=i;
            string status= _on[i] ? Loc.T("켜짐") : Loc.T("꺼짐");
            b.Rows.Add(new(_chains[i].Names.Local()+" · "+status,_chains[i].Summary.Local(),
                ()=>_toggles[index].EmitSignal(BaseButton.SignalName.Pressed),Selected:_on[index]));
        }
        return b;
    }
}

public sealed partial class NewGamePanel
{
    internal PhoneBook? PhoneSetting => PhoneWorld ? _world?.PhonePage() : null;

    internal string PhoneRowTitle(int i)
    {
        if (_mode == GameStart.Kind.Skirmish) return PhoneName(i);
        return i switch
        {
            1 => Loc.IsEnglish ? "Scenario" : "시나리오",
            WorldRow => Loc.IsEnglish ? "Era" : "시대",
            _ => PhoneName(i),
        };
    }

    internal string PhoneRowValue(int i)
    {
        if (_mode == GameStart.Kind.Skirmish) return PhoneValue(i);
        if (i == WorldRow) return _world?.Era?.Names.Local() ?? Loc.T("기본");
        if (i == 1) return CurrentScenario.Names.Local();
        return PhoneValue(i);
    }
}
