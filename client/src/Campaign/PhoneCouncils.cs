using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class PhoneBook
{
    // These panels already calculate all availability, costs and messages. Use
    // their current rows and their own activation handlers, including any
    // changed preconditions. Never hold a desktop control past a rebuild.
    internal void Cards(Control? body, bool hitRows = false)
    {
        if (body == null) return;
        var children = body.GetChildren().OfType<Control>().Where(Active).ToArray();
        var consumed = new HashSet<Control>();
        var hits = new Dictionary<Control, List<Control>>();
        if (hitRows)
        {
            // Inventory and stratagem rows have an invisible hit rectangle
            // over sibling labels. Group only the labels inside that row.
            foreach (var hit in children.Where(IsRow))
            {
                var labels = children.Where(c => c is Label && hit.GetRect().HasPoint(c.GetRect().GetCenter())).ToList();
                if (labels.Count == 0) continue;
                hits.Add(hit,labels);
                consumed.UnionWith(labels);
            }
        }
        foreach (Control child in children)
        {
            if (consumed.Contains(child)) continue;
            if (!IsRow(child)) { Contents(child); continue; }
            var text = new PhoneBook("row","");
            if (hits.TryGetValue(child,out var labels)) labels.ForEach(text.Contents);
            else text.Contents(child);
            string[] words = text.Rows.Where(r => r.Text.Length == 0 && r.Note.Length > 0).Select(r=>r.Note).ToArray();
            if (words.Length == 0) { Rows.AddRange(text.Rows); continue; }
            Rows.Add(new(words[0], string.Join("   ",words.Skip(1)), () =>
            {
                if (!Active(child) || !IsRow(child)) return;
                child.EmitSignal(Control.SignalName.GuiInput,new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left, Pressed = true, Position = child.Size / 2,
                });
            }));
            Rows.AddRange(text.Rows.Where(r => r.Text.Length > 0));
        }

        static bool IsRow(Control c) => c is not BaseButton &&
            c.MouseFilter == Control.MouseFilterEnum.Stop &&
            c.MouseDefaultCursorShape == Control.CursorShape.PointingHand;
    }

    internal void Pages(string[] labels, int selected, Action<int> open)
    {
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            Tabs.Add(new(labels[i], i == selected, () => open(index)));
        }
    }
}

public partial class CampaignScene
{
    private PhoneBook? PhoneCouncil()
    {
        if (_goals is { Visible:true }) return _goals.PhonePage();
        if (_dojos is { Visible:true }) return _dojos.PhonePage();
        if (_council is { Visible:true }) return _council.PhonePage();
        if (_culture is { Visible:true }) return _culture.PhonePage();
        if (_faith is { Visible:true }) return _faith.PhonePage();
        if (_books is { Visible:true }) return _books.PhonePage();
        if (_treasury is { Visible:true }) return _treasury.PhonePage();
        if (_stratagems is { Visible:true }) return _stratagems.PhonePage();
        if (_legendPanel is { Visible:true })
        {
            var legend = new PhoneBook("legend", Loc.IsEnglish ? "Legend" : "전설");
            legend.Contents(_legendPanel);
            return legend;
        }
        return null;
    }
}

public partial class GoalsScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("goals"+_page, _title?.Text ?? Loc.T("숙원")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,(int)_page,i=>{ Turn((Page)i); Refresh(); });
        b.Contents(_who);
        b.Contents(_honour);
        b.Contents(_detail);
        b.AddButton(_takeGoal,main:true);
        b.AddButton(_travelGoal);
        b.AddButton(_setAsideGoal);
        b.Cards(_body);
        b.Contents(_worldTallyRange);
        b.AddButton(_worldTallyPrevious);
        b.AddButton(_worldTallyNext);
        return b;
    }
}

public partial class CouncilScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("council"+_page, _title?.Text ?? Loc.T("조정 회의")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,(int)_page,i=>{ Turn((Page)i); Refresh(); });
        b.Contents(_authority);
        b.Contents(_reform);
        b.Contents(_detail);
        b.Contents(_actions);
        b.Cards(_body);
        return b;
    }
}

public partial class CultureScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("culture"+_page, _title?.Text ?? Loc.T("문화")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,(int)_page,i=>{ Turn((Page)i); Refresh(); });
        b.Contents(_age);
        b.Contents(_renown);
        b.Contents(_slots);
        b.Contents(_detail);
        b.Contents(_actions);
        b.Cards(_body);
        return b;
    }
}

public partial class FaithScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("faith"+_page, _title?.Text ?? Loc.T("신앙")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,(int)_page,i=>{ Turn((Page)i); Refresh(); });
        b.Contents(_fervor);
        b.Contents(_piety);
        b.Contents(_detail);
        b.Contents(_actions);
        b.Cards(_body);
        return b;
    }
}

public partial class BookScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("shelf"+_tab, _title?.Text ?? Loc.T("서책")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,_tab,i=>{ Turn(i); Refresh(); });
        b.Contents(_count);
        b.Contents(_actions);
        b.Cards(_body);
        return b;
    }
}

internal sealed partial class DojoScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("dojo",Loc.T("도장"));
        b.Contents(_context);
        b.Contents(_training);
        b.Contents(_detail);
        b.AddButton(_enrol,main:true);
        b.AddButton(_challenge);
        b.Contents(_rows);
        return b;
    }
}

public partial class TreasuryScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("treasury"+_page, _title?.Text ?? Loc.T("보물")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,_page,i=>{ _page = i; _built = ""; Refresh(); });
        if (_page == 0 && _search is { Visible:true } search)
        {
            void Find(string text)
            {
                if (!Visible || !search.Visible) return;
                search.Text = text;
                _built = "";
                Refresh();
            }
            b.Ask(4,Loc.IsEnglish ? "Find a treasure" : "보물 찾기",search.Text,Find,search.Text);
            if (search.Text.Length > 0) b.Rows.Add(new(Loc.IsEnglish ? "Clear" : "검색 지우기","",()=>Find("")));
        }
        if (_page == 1)
        {
            b.Rows.Add(new(Loc.IsEnglish ? "Change artisan" : "장인 바꾸기","",()=>HandleKey(new InputEventKey { Keycode=Key.A,Pressed=true })));
            b.Rows.Add(new(Loc.IsEnglish ? "Change funds" : "자금 바꾸기","",()=>HandleKey(new InputEventKey { Keycode=Key.F,Pressed=true })));
        }
        b.Cards(_body,true);
        return b;
    }
}

public partial class StratagemScreen
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("plots"+_page, _title?.Text ?? Loc.T("계책")) { Notice = _notice?.Text ?? "" };
        b.Pages(PageNames,_page,i=>{ _page = i; _built = ""; Refresh(); });
        if (_page == 0)
        {
            b.Rows.Add(new(Loc.IsEnglish ? "Change target" : "대상 바꾸기","",()=>HandleKey(new InputEventKey { Keycode=Key.A,Pressed=true })));
            b.Rows.Add(new(Loc.IsEnglish ? "Next choice" : "두 번째 대상 바꾸기","",()=>HandleKey(new InputEventKey { Keycode=Key.S,Pressed=true })));
        }
        b.Cards(_body,true);
        return b;
    }
}

public partial class ManorView
{
    internal PhoneBook? PhonePage()
    {
        // While placing a building the player must still be able to touch
        // individual plots on the estate grid. Return to the list afterwards.
        if (_field is { Ghost: >=0 } || _picking) return null;
        var b = new PhoneBook("estate"+_page, _title?.Text ?? Loc.T("장원"))
        {
            Subtitle = _stats?.Text ?? "", Notice = _notice?.Text ?? "",
        };
        b.Pages([Loc.T("건설"),Loc.T("백성"),Loc.T("창고"),Loc.T("방비")], (int)_page, i=>Turn((Page)i));
        b.Contents(_detail);
        b.Contents(_info);
        b.Contents(_actions);
        b.Contents(_policy);
        for (int i=0; i < Math.Min(_text.Count,_rows.Count); i++)
        {
            int item = _rows[i];
            b.Rows.Add(new(_text[i].Left,_text[i].Right,()=>
            {
                int at = _rows.IndexOf(item);
                if (Visible && at >= 0) Choose(at);
            },Selected:item == _row));
        }
        return b;
    }
}
