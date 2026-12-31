using Godot;

namespace Hanul.Client.Campaign;

public sealed partial class DoorCard
{
    internal PhoneBook PhonePage()
    {
        var b = new PhoneBook("door"+GetInstanceId()+_title?.Text,_title?.Text ?? "") { Notice = _notice?.Text ?? "" };
        b.Text(_body?.Text);
        for (int i=0; i<_choices.Count; i++)
        {
            int index = i;
            var choice = _choices[i];
            string note = choice.Blocked ?? choice.Hint ?? "";
            b.Rows.Add(new(choice.Label,note,choice.Blocked != null ? null : () =>
            {
                // The world might have moved while a finger was resting on a row.
                if (IsOpen && index < _choices.Count && _choices[index].Label == choice.Label) Pick(index);
            }));
        }
        return b;
    }
}

public partial class CityPanel
{
    internal PhoneBook PhonePage(bool inspect)
    {
        var b = new PhoneBook("city"+_page,Loc.T("도시"))
        {
            Subtitle = _title?.Text ?? "", Notice = _notice?.Text ?? "", Inspect = inspect,
        };
        b.AddTabs(_tabs,(int)_page,ShowPage);
        b.Records(_rows.Count,_selected,i=>_text[i],_table.Titles,i =>
        {
            if (i < _rows.Count) { _selected=i; Refresh(); }
        },_detail?.Text,_actions);
        return b;
    }
}

public partial class TownView
{
    internal PhoneBook? PhoneDoor => _counterCard is { IsOpen:true } ? _counterCard.PhonePage()
        : _card is { IsOpen:true } ? _card.PhonePage() : null;
    internal string? PhonePrompt => _townActionCaption is { Visible:true } && _townActionLayout is {Keyed:true}
        ? _townActionText?.Text.Split('\n')[0] : null;
}

public partial class FieldView
{
    internal PhoneBook? PhoneDoor()
    {
        if (!InteractionOpen) return null;
        DoorCard?[] cards = [_huntCard,_shoreDepartureCard,_roadCampCard,_memorialCard,_trailMealCard];
        foreach (var card in cards) if (card is {IsOpen:true}) return card.PhonePage();
        if (RoadCardOpen)
        {
            var road = new PhoneBook("road"+_roadTitle?.Text,_roadTitle?.Text ?? "") { Subtitle = _roadSub?.Text ?? "" };
            road.Text(_roadBody?.Text);
            foreach (var action in _roadButtons) road.AddButton(action);
            road.Text(_roadWhy?.Text);
            road.AddButton(_roadClose);
            return road;
        }
        if (!CardOpen) return null;
        var b = new PhoneBook("field"+_cardTitle?.Text,_cardTitle?.Text ?? "") { Subtitle = _cardSub?.Text ?? "" };
        b.Text(_cardBody is { Visible:true } ? _cardBody.Text : null);
        b.Text(_cardState?.Text);
        b.Text(_cardWhy?.Text);
        b.AddButton(_cardPress,main:true);
        b.AddButton(_cardSurvey);
        b.AddButton(_cardDetour,note:_cardDetourTradeoff?.Text ?? "");
        b.AddButton(_cardLeave);
        return b;
    }

    internal string? PhonePrompt => _fieldActionCaption is { Visible:true } && _fieldActionCommand.HasValue
        ? _prompt?.Text.Split('\n')[0] : null;

    internal void PhoneAct()
    {
        if (_fieldActionButton is not { Visible:true } button || PhonePrompt == null) return;
        button.EmitSignal(BaseButton.SignalName.ButtonDown);
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }
}

public partial class CampaignScene
{
    internal string? PhonePrompt => PhoneTown ? _townView?.PhonePrompt : _fieldView?.PhonePrompt;

    internal void PhoneAct(string? expected)
    {
        if (expected != PhonePrompt || !PhoneWalking || CampaignOverlayOpen) return;
        if (!PhoneTown && expected != null) _fieldView?.PhoneAct();
        else _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.E });
    }

    private PhoneBook? PhoneDoor()
    {
        DoorCard?[] doors = [_trainingDeparture,_campProvisionCard,_reliefWagonCard,_reinforcementCard,
            _delegationCard,_campGamesCard,_supplyLineCard,_battlefieldRiteCard,_memorialVisitCard];
        foreach (var door in doors)
            if (door is {IsOpen:true}) return door.PhonePage();
        return _townView?.PhoneDoor ?? _fieldView?.PhoneDoor();
    }
}
