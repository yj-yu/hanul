using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    private TownView? _street;
    private FieldView? _road;

    // Companions can answer free questions outside town, but have no
    // town actions there. Reuse the scrollable reply and its close button.
    internal void SpeakOnRoad(FieldView field, int person)
    {
        if (!Visible || _context?.Person?.Id != person || _street != null
            || _personContact is not (CampaignRun.PersonContact.Companion or CampaignRun.PersonContact.Road)
            || _shown.Count != 0) return;
        _road = field;
        _replyScroll!.Reparent(_choices!, false);
        LayoutStreet();
    }

    private void FollowRoadSpeaker()
    {
        if (_context?.Person is not { IsAlive: true } other
            || other.Follows != _context.Actor.Id && _run?.BesideGate(_context.Actor, other) != true
            || _road?.CompanionScreenPoint(other.Id) is not { } screen)
        {
            Close();
            return;
        }
        Vector2 feet = GetGlobalTransformWithCanvas().AffineInverse() * screen;
        float x = Mathf.Clamp(feet.X - _choices!.Size.X / 2, 16, 624 - _choices.Size.X);
        float y = feet.Y - _choices.Size.Y - 34;
        _choices.Position = y < 55 ? new Vector2(340, 224) : new Vector2(x, Math.Min(154, y)).Round();
    }

    private ColorRect? _backdrop;
    private Panel? _choices;

    // Keep the full search result set and command registry. Only the number
    // of visible rows changes while the two speakers occupy the upper frame.
    private int PageCapacity => _street == null ? Cards : 3;

    private void LeaveStreet()
    {
        if (_street == null && _road == null) return;
        if (_road != null)
        {
            _replyScroll!.Reparent(_contextPanel!, false);
            _road = null;
            _list!.Show();
        }
        ClearNewsWalk();
        _street?.EndStreetConversation();
        _street = null;
        _streetOrder = null;
        _reply!.Show();
        _replyScroll!.Show();
        _contextPanel!.AccessibilityDescription = string.Empty;
        LayoutStreet();
    }

    // Leave the questions and the action list in place. Recover the space
    // below the actors when all the words are already visible over the street.
    private void FitStreetContext(bool force = false)
    {
        bool showLog = _reply!.Visible || _said!.Visible || _replyAction!.Visible;
        if (!force && _replyScroll!.Visible == showLog) return;
        _replyScroll!.Visible = showLog;
        int lift = showLog ? 0 : 40;
        _contextPanel!.Position = new Vector2(16, 184 + lift);
        _contextPanel.Size = new Vector2(ContextWidth, 130 - lift);
        _chips!.Position = new Vector2(10, 101 - lift);
    }

    private void LayoutStreet()
    {
        bool street = _street != null || _road != null;
        _backdrop!.Color = new Color(UiPalette.Void, street ? .06f : .72f);
        var talk = _input!.GetParent<Panel>();

        // The original panels keep their focus, shortcuts, history, scrolling
        // and mouse handlers. The backdrop still consumes clicks on the world.
        _contextPanel!.Position = new Vector2(16, street ? 184 : 14);
        _contextPanel.Size = new Vector2(ContextWidth, street ? 130 : 290);
        _title!.Position = new Vector2(65, street ? 8 : 14);
        _subtitle!.Position = new Vector2(65, street ? 28 : 36);
        _presence!.Position = new Vector2(65, street ? 41 : 49);
        _replyScroll!.Position = new Vector2(12, street ? 60 : 174);
        _replyScroll.Size = new Vector2(ContextWidth - 24, street ? 39 : 76);
        _chips!.Position = new Vector2(10, street ? 101 : 258);
        if (_street != null) FitStreetContext(force: true);

        // Keep shortcuts near the edge, clear of the speakers and the camera pan.
        var start = _recommendedButton!;
        start.Position = street ? new Vector2(0, -25) : new Vector2(10, 65);
        float width = street ? 144 : ContextWidth - 20;
        start.Size = new Vector2(width, 21);
        start.GetChild<Label>(0).Position = new Vector2(width - 28, 0);
        int slot = 0;
        foreach (var (_, button, _) in _categoryButtons)
        {
            if (!button.Visible) continue;
            button.Position = street
                ? new Vector2(0, -50 - slot * 24)
                : new Vector2(10 + slot % 2 * 148, 90 + slot / 2 * 25);
            slot++;
        }

        // The rows often disappear after a shared activity. Return unused
        // space to the street instead of leaving a blank ledger over it.
        // A short last page keeps the arrows under the pointer.
        int rows = _page.Count > 1 ? PageCapacity : _shown.Count;
        float height = !street ? 290 : rows == 0 ? 50 : 28 + 34 * rows;
        _choices!.Position = new Vector2(340, street ? 314 - height : 14);
        _choices.Size = new Vector2(CardWidth + 16, height);
        PlaceNewsWalk();
        _list!.Position = new Vector2(8, street ? 25 : 30);
        _list.Size = new Vector2(CardWidth, street ? height - 32 : 254);
        _listTitle!.Size = new Vector2(street && _page.Count > 1 ? 120 : CardWidth - 30, 16);
        _previousPage!.Position = street ? new Vector2(132, 5) : new Vector2(8, 270);
        _nextPage!.Position = street ? new Vector2(212, 5) : new Vector2(CardWidth - 34, 270);
        _pageLabel!.Position = street ? new Vector2(174, 6) : new Vector2(52, 271);
        _pageLabel.Size = new Vector2(street ? 38 : CardWidth - 88, 16);

        talk.Position = new Vector2(16, street ? 317 : 308);
        talk.Size = new Vector2(608, street ? 38 : 46);
        _input.Position = new Vector2(8, street ? 6 : 10);
        _historyButton!.Position = new Vector2(512, street ? 6 : 10);
        if (_road == null) return;

        _list.Hide();
        start.Hide();
        _listTitle.Text = _title.Text;
        _contextPanel.Position = new Vector2(16, 224);
        _contextPanel.Size = new Vector2(ContextWidth, 90);
        _chips.Position = new Vector2(10, 61);
        _choices.Size = new Vector2(CardWidth + 16, 66);
        _replyScroll.Position = new Vector2(10, 26);
        _replyScroll.Size = new Vector2(CardWidth - 4, 32);
        FollowRoadSpeaker();
    }
}
