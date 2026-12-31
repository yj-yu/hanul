using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client.Story;

public partial class CodexPanel
{
    internal PhoneBook PhonePage(bool inspect)
    {
        var b = new PhoneBook("lore"+_shelf,Loc.T("세계관"))
        {
            Table = true, Inspect = inspect && _entries.Count>0,
        };
        for (int i=0; i<_shelves.Count; i++)
        {
            var shelf = _shelves[i];
            b.Tabs.Add(new(shelf.Text,_shelfKeys[i]==_shelf,()=>
            {
                if (IsInstanceValid(shelf) && shelf.IsInsideTree())
                    shelf.EmitSignal(BaseButton.SignalName.Pressed);
            }));
        }
        if (!b.Inspect)
        {
            b.Subtitle = _count?.Text ?? "";
            foreach (var button in _entries) b.AddButton(button);
        }
        else
        {
            b.Heading = _title?.Text ?? "";
            b.Subtitle = _sub?.Text ?? "";
            if (_picture != null && _picture.Modulate==Colors.White) b.Art = _picture.Texture;
            b.Text(_body?.Text);
            b.Text(_source?.Text);
            b.Contents(_accounts);
            b.Contents(_visitBox);
        }
        return b;
    }
}

public partial class AnnalsCard
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("annals",Loc.T("천추사"));
        b.Contents(_column);
        b.AddButton(_carry);
        return b;
    }
}
