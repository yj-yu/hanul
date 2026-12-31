using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client.Story;

public partial class SagaCard
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("saga"+_showing,_act?.Text ?? Loc.T("이야기"))
        {
            Heading = _title?.Text ?? "", Art = _scene?.Texture,
        };
        b.Text(_text?.Text);
        foreach (var (_,button) in _answers) b.AddButton(button);
        b.AddButton(_read);
        b.AddButton(_go,main:true);
        b.AddButton(_defer);
        return b;
    }
}

public partial class CompanionStoryCard
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("companion"+_title?.Text,_chip?.Text ?? Loc.T("이야기"))
        {
            Heading = _title?.Text ?? "", Art = _scene?.Texture,
        };
        b.Text(_text?.Text);
        b.Text(_test?.Text);
        foreach (Node child in GetChildren())
            if (child is Button button) b.AddButton(button,main:button==_help);
        return b;
    }
}
