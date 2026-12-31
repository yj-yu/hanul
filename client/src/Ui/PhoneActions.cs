using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Content;
using Hanul.Shared.Sense;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    internal PhoneBook PhonePage()
    {
        if (_historyOverlay is { Visible:true })
        {
            var past = new PhoneBook("dialogue-history", Loc.T("대화 기록"));
            past.Contents(_historyRows);
            return past;
        }

        var b = new PhoneBook("activity"+_category+_page.Index, _title?.Text ?? Loc.T("행동"))
        {
            Subtitle = _subtitle?.Text ?? "",
        };
        b.Contents(_presence);
        b.Contents(_said);
        b.Text(_reply?.Text);
        b.Contents(_replyAction);

        if (_input is { Editable:true } input)
        {
            string hint = _context?.Person == null
                ? (Loc.IsEnglish ? "Try “Find work” or “Go for a drink”." : "‘돈 좀 벌고 싶어’, ‘술 한잔’처럼 말해 보세요.")
                : (Loc.IsEnglish ? "Ask about a dream or share some news." : "‘요즘 어떻게 지내시오?’처럼 말을 걸어 보세요.");
            b.Ask(2, Loc.IsEnglish ? "Ask or give an order" : "직접 말하기", hint, text =>
            {
                if (!IsOpen || !input.Editable || string.IsNullOrWhiteSpace(text)) return;
                input.Text = text;
                Ask(text);
            });
        }
        b.Tabs.Add(new(_recommendedButton?.Text ?? Loc.T("지금 추천"), _recommendedView, ReturnToRecommendations));
        foreach (var (category,button,_) in _categoryButtons)
        {
            if (button.Disabled || !button.Visible) continue;
            b.Tabs.Add(new(PhoneBook.Clean(button.Text), _category == category, () => Show(category)));
        }
        b.Contents(_listTitle);
        // Metadata on the live card includes costs, conditions, relationships
        // and the reason an offer might not be available right now.
        for (int i = 0; i < _shown.Count; i++)
        {
            var option = _shown[i];
            if (_list == null || i >= _list.GetChildCount()) break;
            var card = _list.GetChild(i);
            string detail = card.GetChildren().OfType<Label>().Skip(1).FirstOrDefault()?.Text ?? "";
            b.Rows.Add(new(option.Entry.Names.Local(), detail, !option.Open ? null : () =>
            {
                if (IsOpen && _shown.Contains(option)) Run(option);
            }));
        }
        if (_shown.Count == 0) b.Contents(_list);
        if (_pageLabel is { Visible:true })
        {
            b.Contents(_pageLabel);
            b.AddButton(_previousPage, Loc.IsEnglish ? "Previous actions" : "이전 행동");
            b.AddButton(_nextPage, Loc.IsEnglish ? "More actions" : "다음 행동");
        }
        b.Contents(_chips);
        b.AddButton(_historyButton);
        return b;
    }
}

public partial class CommandBar
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("search", Loc.IsEnglish ? "Search" : "찾기");
        if (_input == null) return b;
        b.Ask(3, Loc.IsEnglish ? "Search by name" : "이름이나 할 일 검색",
            _input.Text.Length > 0 ? _input.Text : Loc.IsEnglish ? "Find places, characters and orders" : "고을, 인물, 할 일, 서책을 찾을 수 있어요.",
            words =>
            {
                if (!IsOpen) return;
                _input.Text = words;
                Refresh(words);
            }, _input.Text);
        if (_input.Text.Length > 0)
            b.Rows.Add(new(Loc.IsEnglish ? "Clear search" : "검색 지우기","",()=>{_input.Text = ""; Refresh("");}));
        b.Text(_emptyMessage);
        foreach (var hit in _hits)
        {
            var item = hit;
            string detail = hit.Kind == MeaningKind.Menu ? "" : hit.Detail;
            b.Rows.Add(new(hit.Text, KindName(hit.Kind)+"    "+detail, () =>
            {
                int at = _hits.FindIndex(item.SameDestination);
                if (IsOpen && at >= 0) Take(at);
            }));
        }
        return b;
    }
}

public sealed partial class NextUp
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("tasks", Loc.T("다음 할 일"));
        b.Contents(_rows);
        return b;
    }
}
