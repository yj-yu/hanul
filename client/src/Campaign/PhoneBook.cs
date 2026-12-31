using Godot;
using Hanul.Sim.Campaign;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>
/// A snapshot of the page the simulation is already showing. Entries keep the
/// original callbacks and their availability checks. No second campaign state.
/// </summary>
internal sealed partial class PhoneBook(string id, string title)
{
    internal sealed record Editor(int Field, string Caption, string Initial, Action<string> Submit);
    internal sealed record Entry(string Text, string Note = "", Action? Choose = null, bool Primary = false,
        bool Selected = false, Texture2D? Face = null, Editor? Input = null, int[]? Abilities = null, string Badge = "")
    {
        internal bool Interactive => Choose != null || Input != null;
    }
    internal sealed record Profile(string Position, string Traits, string Badge, string Context, int[] Stats);
    internal Profile? Officer;
    internal Entry? Offer;
    internal sealed record Tab(string Label, bool Active, Action Open);
    internal readonly string Id = id;
    internal readonly string Title = title;
    internal string Heading = "";
    internal string Subtitle = "";
    internal string Notice = "";
    internal Texture2D? Art;
    internal Texture2D? Face;
    internal List<Entry> Rows { get; } = [];
    internal List<Tab> Tabs { get; } = [];
    internal bool Inspect;
    internal bool Table;

    internal void Ask(int field, string label, string hint, Action<string> submit, string initial = "")
        => Rows.Add(new Entry(label, hint, Input:new Editor(field, label, initial, submit)));

    internal void Text(string? words)
    {
        if (string.IsNullOrWhiteSpace(words)) return;
        string label = words.Trim();
        if (label is "›" or "‹" or "→" or "←") return;
        // On a phone these instructions are already represented by tappable rows.
        if (label.StartsWith("↑↓", StringComparison.Ordinal)) return;
        Rows.Add(new Entry("",label.Replace(", Enter","",StringComparison.Ordinal)));
    }

    internal static string Clean(string value)
    {
        string label = value.Trim().TrimStart('▸','▶','•',' ').Trim();
        if (label.Length > 2 && label[0] is >= '1' and <= '9' && label[1] is ' ' or '.' or ')')
            label = label[2..].TrimStart();
        return label;
    }

    internal void AddTabs(HBoxContainer? strip, int active, Action<int> change, Func<int,bool>? allowed = null)
    {
        if (strip == null) return;
        for (int i=0; i<strip.GetChildCount(); i++)
        {
            if (allowed?.Invoke(i) == false) continue;
            var tab = strip.GetChild<Control>(i);
            string text = tab.GetChildCount() > 0 && tab.GetChild(0) is Label label ? label.Text : tab.TooltipText;
            int slot = i;
            Tabs.Add(new(Clean(text),i==active,()=>change(slot)));
        }
    }

    private static bool Active(Node n)
    {
        if (!GodotObject.IsInstanceValid(n) || !n.IsInsideTree()) return false;
        for (Node? p = n; p != null; p = p.GetParent())
            if (p.IsQueuedForDeletion() || p is Control { Visible:false }) return false;
        return true;
    }

    internal void AddButton(Button? button,string? caption = null,string note = "",bool main = false)
    {
        if (button == null || !Active(button)) return;
        string label = (caption ?? button.Text).Trim() switch
        {
            "◀" or "‹" => Loc.T("이전 항목"),
            "▶" or "›" => Loc.T("다음 항목"),
            var value => Clean(value),
        };
        if (label is "" or "×" or "✕" or "X") return;
        if (label == "?") { Text(button.TooltipText); return; }
        if (button.Disabled && note.Length == 0) note = button.TooltipText;
        Rows.Add(new Entry(label,note,button.Disabled ? null : () =>
        {
            if (Active(button) && !button.Disabled) button.EmitSignal(BaseButton.SignalName.Pressed);
        }, main && !button.Disabled));
    }

    // The journal and people books are made from regular Godot controls. Read
    // labels and real buttons in book order, including off-screen entries.
    internal void Contents(Node? node)
    {
        if (node == null || node.IsQueuedForDeletion() || node is Control { Visible:false }) return;
        if (node is Button button) { AddButton(button); return; }
        if (node is Label label) { Text(label.Text); return; }
        if (node is RichTextLabel rich) { Text(rich.GetParsedText()); return; }
        foreach (Node child in node.GetChildren()) Contents(child);
    }

    internal void Records(int count, int index, Func<int,string[]> get,
        IReadOnlyList<(string Title,int X)> columns, Action<int> choose,
        string? detail, HFlowContainer? actions, Func<int,Texture2D?>? face = null)
    {
        Table = true;
        string[] Cells(int slot) => get(slot).Select((word,j) => string.IsNullOrWhiteSpace(word) ? "" :
            (j > 0 && j < columns.Count && columns[j].Title != "" ? columns[j].Title+"  " : "")+word.Trim()).ToArray();
        if (index >= count || index < 0) Inspect = false;
        if (!Inspect)
        {
            for (int i=0; i<count; i++)
            {
                int slot = i;
                string[] cells = Cells(slot);
                string first = cells.FirstOrDefault(c=>c.Length>0) ?? (slot+1).ToString();
                string note = string.Join("    ",cells.Where(c=>c.Length>0).Skip(1).Take(3));
                Rows.Add(new(first,note,()=>choose(slot),Selected: index==i,Face:face?.Invoke(slot)));
            }
            if (count == 0) Text(detail);
            if (count == 0 || index < 0) Contents(actions);
            return;
        }

        string[] entry = Cells(index);
        Heading = entry.FirstOrDefault(c=>c.Length>0) ?? Heading;
        Face = face?.Invoke(index);
        Text(string.Join("    ", entry.Where(c=>c.Length>0).Skip(1)));
        Text(detail);
        Contents(actions);
    }
}

public partial class RealmPanel
{
    internal PhoneBook PhonePage(bool inspect)
    {
        var b = new PhoneBook("realm"+_page, Loc.T("내정"))
        {
            Subtitle = _title?.Text ?? "", Notice = _notice?.Text ?? "", Inspect = inspect,
        };
        b.AddTabs(_tabs,(int)_page,ShowPage);
        b.Records(_rows.Count,_selected,i=>_text[i],Columns[(int)_page],i =>
        {
            if (i < _rows.Count) { _selected = i; Refresh(); }
        }, _detail?.Text,_actions);
        return b;
    }
}

public partial class TownPanel
{
    internal PhoneBook PhonePage(bool inspect)
    {
        var b = new PhoneBook("town"+_page, Loc.T("저잣거리"))
        {
            Subtitle = _title?.Text ?? "", Notice = _notice?.Text ?? "", Inspect = inspect,
        };
        b.AddTabs(_tabs,(int)(_page==Page.Dealings ? Page.People : _page),i=>{ Turn((Page)i); Refresh(); });
        b.Records(_rows.Count,_selected,i=>_text[i],Columns[(int)_page],i =>
        {
            if (i < _rows.Count) { _selected = i; Refresh(); }
        }, _detail?.Text,_actions);
        if (b.Inspect) b.AddButton(_acceptMarketWork);
        return b;
    }
}

public partial class CourtPanel
{
    internal PhoneBook PhonePage(bool inspect)
    {
        var b = new PhoneBook("court"+_page, Loc.T("궁정"))
        {
            Subtitle = _title?.Text ?? "", Notice = _notice?.Text ?? "", Inspect = inspect,
        };
        if (_run == null) return b;
        int faction = _run.ViewFaction;
        b.AddTabs(_tabs,(int)_page,i=>TurnTo((Page)i),i=>faction>=0 || (Page)i is Page.Drifters or Page.Missions);
        bool profiles = !RoadView && _page is Page.Court or Page.Drifters or Page.Prisoners;
        if (profiles && inspect && Selected is { } officer)
        {
            var world = _run.World;
            var fields = CellsAt(world, faction, _selected);
            b.Table = true;
            b.Heading = officer.Shown();
            b.Face = PortraitArt.ForCharacter(world, officer, _run.HeroId, 112);
            b.Subtitle = _run.CultureName(officer.Culture) + "   " + PeopleText.Sex(officer.Sex) +
                "   " + Loc.F("{0}세", world.AgeOf(officer));
            bool free = _page == Page.Drifters;
            string position = free ? fields[5] + "   " + Loc.T("유랑객") : _page == Page.Prisoners
                ? fields[2] + "   " + Loc.C("page", "포로") + " " + fields[6] : fields[2] + "   " + fields[7];
            string context = free ? Loc.F("등용 비용   은 {0}", fields[6])
                : _page == Page.Prisoners ? fields[7] : Loc.F("명성 {0}", officer.Fame);
            string badge = free ? (fields[7].EndsWith('%') ? Loc.F("등용 확률 {0}", fields[7]) : fields[7])
                : Loc.F("충성 {0}", officer.Loyalty);
            b.Officer = new(position, PeopleText.Traits(officer), badge, context,
                [officer.Valour, officer.Wisdom, officer.Command, officer.Governance, officer.Charm]);
            var notes = new System.Text.StringBuilder();
            AppendPersonNotes(notes, world, faction, officer, includeOffer: false);
            b.Contents(_actions);
            if (free && b.Rows.Count == 1 && b.Rows[0].Interactive)
            {
                bool ready = officer.TravelTo < 0 && world.Day - officer.LastApproach >= CampaignWorld.RefusalDays
                    && world.Factions[faction].Silver >= CampaignWorld.RecruitCost(officer);
                if (_run.RecruitPending(officer.Id))
                {
                    b.Offer = new(Loc.T("등용 제안 중"));
                    b.Notice = Loc.T("시간을 재개하면 등용 결과를 알 수 있어요.");
                }
                else b.Offer = b.Rows[0] with { Primary = ready };
                b.Rows.RemoveAt(0);
            }
            b.Text(notes.ToString());
            return b;
        }
        // Keep the current page's column names and the game's filter/sort order.
        b.Records(RowCount,_selected,i=>CellsAt(_run.World,faction,i),_table.Titles,i =>
        {
            if (i < RowCount) { _selected = i; Refresh(); }
        }, _detail?.Text,_actions, i =>
        {
            if (i >= _rows.Count || _page is not (Page.Court or Page.Drifters or Page.Prisoners)) return null;
            var person = _rows[i];
            return PortraitArt.ForCharacter(_run.World,person,_run.HeroId,64);
        });
        if (!b.Inspect && profiles)
        {
            for (int i = 0; i < Math.Min(_rows.Count, b.Rows.Count); i++)
            {
                var person = _rows[i];
                var world = _run.World;
                string[] fields = CellsAt(world, faction, i);
                string badge = _page == Page.Court ? Loc.F("충성 {0}", person.Loyalty)
                    : _page == Page.Drifters && _run.RecruitPending(person.Id) ? Loc.T("제안 중") : fields[7];
                string role = _page switch
                {
                    Page.Court => fields[2],
                    Page.Drifters => Loc.F("은 {0}", fields[6]) + "   " + fields[5],
                    _ => fields[2] + "   " + fields[6],
                };
                b.Rows[i] = b.Rows[i] with
                {
                    Text = person.Shown(),
                    Note = Loc.F("{0}세", world.AgeOf(person)) + "   " + role,
                    Badge = badge,
                    Abilities = [person.Valour, person.Wisdom, person.Command, person.Governance, person.Charm],
                };
            }
        }
        return b;
    }
}

public partial class ExplorePanel
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("explore"+_page,Loc.T("여행 일지"))
        {
            Heading = _title?.Text ?? "", Subtitle = _summary?.Text ?? "", Notice = _notice?.Text ?? "",
        };
        b.AddTabs(_tabs,_page,Turn);
        b.Contents(_rows);
        return b;
    }
}

public partial class PeoplePanel
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("people"+_page,Loc.T("사람들")) { Subtitle = _summary?.Text ?? "" };
        b.AddTabs(_tabs,_page,Turn,PageAvailable);
        b.Contents(_rows);
        return b;
    }
}

public sealed partial class ChronicleView
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("chronicle"+_tab,Loc.T("연대기"));
        b.AddTabs(_tabs,_tab,SelectTopic);
        b.AddButton(_routineButton);
        b.Contents(_rows);
        return b;
    }
}
