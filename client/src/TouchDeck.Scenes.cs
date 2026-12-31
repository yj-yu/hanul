using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private bool _panel;
    private (bool Setup, bool Notice, bool Save) _titleStamp;

    private void ResetPhoneScenes()
    {
        _panMode = _panel = false;
        _heroPage = _heroStart = _battalionPage = 0;
        _originalHero = _newHero = null;
        _columns = [];
        _readPage = _commandPage = 0;
        ClearBook();
        _titleStamp = default;
        CloseName();
    }

    private void UpdatePhoneScene()
    {
        if (_scene is BattleScene && _page == Page.Details) UpdateBook();
        if (_scene is TitleScene title)
        {
            if (_page == Page.Details && !title.PhoneDetails) { ClearBook(); BackPage(); }
            else if (_page == Page.Details) UpdateBook();
            var stamp = (title.PhoneSetup != null, title.PhoneNotice, title.PhoneSave != null);
            if (stamp != _titleStamp) { _titleStamp = stamp; QueueRedraw(); }
        }
        if (_scene is not CampaignScene map || _busy) return;
        if (_page == Page.Play && map.PhoneOrder != null) GoTo(Page.MarchPlan);
        else if (_page == Page.Play && map.PhoneHasPanel)
        {
            ClearBook();
            _panel = true;
            GoTo(Page.Details);
            _viewScale = .94f;
        }
        else if (_panel && _page == Page.Details && !map.PhoneHasPanel)
        {
            _panel = false;
            ClearBook();
            BackPage();
        }
        map.PhoneDetails(_page == Page.Details);
        if (_panel && _page == Page.Details) UpdateBook();
    }

    private void SetDetailMode(bool on)
    {
        if (_scene is BattleScene && _page == Page.Details) UpdateBook();
        if (_scene is TitleScene title) title.ShowPhoneDetails(on);
        if (_scene is BattleScene battle) battle.SetPhoneHud(!on);
        if (_scene is CampaignScene map) map.PhoneDetails(on);
    }
}
