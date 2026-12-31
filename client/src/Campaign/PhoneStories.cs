using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public sealed partial class HeroScreen
{
    internal PhoneBook PhonePage(int tab)
    {
        var b = new PhoneBook("hero"+_picking+"."+tab, _banner?.Text ?? Loc.T("내 장수"));
        if (_run?.Hero is not { } hero) return b;
        var world = _run.World;
        if (_picking >= 0)
        {
            b.Heading = _pickHead?.Text ?? "";
            foreach (var slot in _choices)
            {
                string? why = world.AgendaObstacle(hero,slot);
                string detail = SlotDetail(world,hero,slot) + (why is null or "busy" ? "" : " · " + ObstacleText(why));
                b.Rows.Add(new(SlotName(world,slot),detail,() =>
                {
                    if (_picking < 0 || !_choices.Contains(slot)) return;
                    Choose(_picking,slot);
                    _picking = -1;
                    Refresh();
                },Selected:_slots[_picking].Equals(slot)));
            }
            return b;
        }
        b.Face = PortraitArt.ForCharacter(world,hero,_run.HeroId,96) ?? PortraitArt.General(hero.Culture,96);
        b.Heading = _name?.Text ?? "";
        b.Subtitle = _title?.Text ?? "";
        if (tab == 0)
        {
            b.Text(_monthHead?.Text);
            for (int i=0; i<_slotRows.Count; i++)
            {
                var (time,_,choice,detail) = _slotRows[i];
                int index = i;
                b.Rows.Add(new(time.Text + "   " + PhoneBook.Clean(choice.Text), detail.Text, () =>
                {
                    _row = index;
                    OpenPicker(index);
                }));
            }
            b.Rows.Add(new(Loc.T("추천 일과"),"",Recommend));
            b.Rows.Add(new(Loc.IsEnglish ? "Carry out this plan" : "일과대로 한 달 보내기","",SendMonth,true));
            b.Text(_report?.Text);
        }
        else if (tab == 1)
        {
            b.Text(_about?.Text);
            b.Text(_purse?.Text);
            b.Text(_state?.Text);
            b.Text(string.Join("    ", _abilityLabels.Select(l=>l.Text)));
            if (_techniqueDetail is {Visible:true}) b.AddButton(_techniqueDetail);
            else b.Text(_techniqueSummary?.Text);
        }
        else
        {
            b.Text(_date?.Text);
            b.Text(_nextStep?.Text);
            b.Text(_ties?.Text);
            b.Text(_due?.Text);
        }
        return b;
    }
    internal bool PhoneChoosing => _picking >= 0;
}

public partial class EncounterDialog
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("encounter"+_drawn,_title?.Text ?? "") { Subtitle = _where?.Text ?? "" };
        b.Text(_text?.Text);
        if (!_outcome)
            foreach (var (button,name,detail) in _options)
                b.AddButton(button,name.Text,detail.Text);
        if (_outcome) b.AddButton(_continue);
        b.Text(_footer?.Text);
        return b;
    }
}

public partial class EventWindow
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("event"+_pending?.Id+_outcome, _kind?.Text ?? Loc.T("사건"))
        {
            Heading = _title?.Text ?? "", Art = _art?.Texture,
        };
        if (_outcome)
        {
            b.Text(_verdict?.Text);
            b.Text(_outcomeText?.Text);
            b.Text(_outcomeEffects?.Text);
            b.Rows.Add(new(Loc.T("확인"),"",()=>Hide(notify:true),true));
        }
        else
        {
            b.Text(_text?.Text);
            foreach (var (button,name,effects,odds) in _options)
                b.AddButton(button,name.Text,string.Join("   ",new[]{effects.Text,odds.Text}.Where(t=>!string.IsNullOrWhiteSpace(t))));
            b.Rows.Add(new(Loc.T("미루기"),"",()=>HandleKey(new InputEventKey {Keycode=Key.Escape,Pressed=true})));
        }
        return b;
    }
}

public partial class CampaignScene
{
    internal PhoneBook? PhoneBookForPanel(bool inspect, int heroTab, Action<int> change)
    {
        if (_eventWindow is {Visible:true}) return _eventWindow.PhonePage();
        if (_encounterCard is {Visible:true}) return _encounterCard.PhonePage();
        if (_codex is {Visible:true}) return _codex.PhonePage(inspect);
        if (_storyCard is {Visible:true}) return _storyCard.PhonePage();
        if (_sagaCard is {Visible:true} && _codex is not {Visible:true}) return _sagaCard.PhonePage();
        if (_retirementDialog is { Visible:true })
        {
            var b = new PhoneBook("retire", Loc.IsEnglish ? "Succession" : "후계자 선택");
            b.Contents(_retirementDialog);
            return b;
        }
        if (_commandBar is { IsOpen:true }) return _commandBar.PhonePage();
        if (_actionMenu is { IsOpen:true }) return _actionMenu.PhonePage();
        if (_hudView?.PhoneDeployment is { } deployment) return deployment;
        if (PhoneDoor() is { } dialog) return dialog;
        if (_hudView?.NextUp is { IsOpen:true } tasks) return tasks.PhonePage();
        if (_hudView?.ChronicleBook is {IsOpen:true} book) return book.PhonePage();
        if (_explorePanel is {BookOpen:true}) return _explorePanel.PhonePage();
        if (_peoplePanel is {BookOpen:true}) return _peoplePanel.PhonePage();
        if (PhoneCouncil() is { } council) return council;
        if (_manorView is { Visible:true }) return _manorView.PhonePage();
        if (_town is {Visible:true}) return _town.PhonePage(inspect);
        if (_heroScreen is {Visible:true} hero)
        {
            var b = hero.PhonePage(heroTab);
            if (!hero.PhoneChoosing)
            {
                string[] pages = Loc.IsEnglish ? ["Schedule","Character","Ties"] : ["일과","능력","인연"];
                for (int i=0; i<pages.Length; i++)
                {
                    int index = i;
                    b.Tabs.Add(new(pages[i],i==heroTab,()=>change(index)));
                }
            }
            return b;
        }
        if (_city is {Visible:true}) return _city.PhonePage(inspect);
        if (_realm is {Visible:true}) return _realm.PhonePage(inspect);
        if (_court is {Visible:true}) return _court.PhonePage(inspect);
        return null;
    }
}
