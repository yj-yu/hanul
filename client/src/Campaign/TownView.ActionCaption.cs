using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Panel? _townActionCaption;
    private PanelContainer? _townActionKey, _townPostKey;
    private Label? _townActionText;
    private (string Text, bool Keyed, bool StripKey, bool Letter, bool Post, bool Officer)? _townActionLayout;

    private void BuildTownActionCaption()
    {
        _townActionCaption = Widgets.Panel("journey_header", Vector2.Zero, Vector2.Zero);
        _townActionCaption.Name = "TownAction";
        _townActionCaption.Hide();
        _townActionCaption.Hidden += () => _guestInvitation = null;
        AddChild(_townActionCaption);

        _townActionKey = Widgets.KeyCap("E");
        _townActionCaption.AddChild(_townActionKey);
        _townPostKey = Widgets.KeyCap("Enter");
        _townPostKey.Hide();
        _townActionCaption.AddChild(_townPostKey);
        _townActionText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        _townActionText.AddThemeFontOverride("font", PixelFont.Bold);
        _townActionText.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDetailSize);
        _townActionText.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _townActionText.ClipText = true;
        _townActionText.VerticalAlignment = VerticalAlignment.Center;
        _townActionText.TextureFilter = TextureFilterEnum.Linear;
        _townActionCaption.AddChild(_townActionText);
        _townActionCaption.Draw += () =>
        {
            if (_townActionLayout is { Letter: true })
                MissionSeal.Draw(_townActionCaption, new Vector2(_townActionText.Position.X - 8f, _townActionCaption.Size.Y / 2f));
        };
    }

    private void ShowTownAction(string text, Vector2 anchor, bool below = false)
    {
        bool keyed = text.StartsWith("E ", StringComparison.Ordinal);
        PlaceTownAction(text, anchor, keyed, below, stripKey: keyed);
    }

    private void PlaceTownAction(string text, Vector2 anchor, bool keyed, bool below, bool stripKey = false,
        bool post = false, bool officer = false, (Npc Guest, Placed Door)? invitation = null, bool aboveKeeper = false)
    {
        // Identical labels can refer to different residents or different inns.
        _guestInvitation = invitation;
        Panel panel = _townActionCaption!;
        if (_townActionLayout != (text, keyed, stripKey, _outboundRoad?.Mission != null, post, officer))
        {
            _townActionLayout = (text, keyed, stripKey, _outboundRoad?.Mission != null, post, officer);
            string caption = stripKey ? text[2..] : text;
            const float inset = UiTheme.Space3;
            const int fontSize = UiTheme.JourneyDetailSize;
            PanelContainer key = _townActionKey!;
            key.Visible = keyed && !TouchDeck.Portrait;
            if (keyed)
            {
                key.Size = key.GetCombinedMinimumSize();
            }
            float keyRoom = key.Visible ? key.Size.X + UiTheme.Space2 : 0f;
            PanelContainer enter = _townPostKey!;
            enter.Visible = post && !TouchDeck.Portrait;
            if (post)
            {
                enter.Size = enter.GetCombinedMinimumSize();
                if (enter.Visible) keyRoom = Mathf.Max(keyRoom, enter.Size.X + UiTheme.Space2);
            }
            if (_outboundRoad?.Mission != null) keyRoom += MissionSeal.Gutter;
            panel.QueueRedraw();
            float Measure(string line) => Mathf.Ceil(PixelFont.Bold.GetStringSize(line, fontSize: fontSize).X) + 2f;
            float measured = post && keyed ? caption.Split('\n').Max(Measure) : Measure(caption);
            float textWidth = Mathf.Min(measured, 218f - keyRoom);
            bool wraps = textWidth < measured || caption.Contains('\n');
            float textHeight = Mathf.Ceil(PixelFont.Bold.GetHeight(fontSize)) + 1f;
            Label label = _townActionText!;
            label.Position = new Vector2(inset + keyRoom, 3f);
            // Set the new width before wrapping so the previous caption cannot inflate the new minimum height.
            label.AutowrapMode = TextServer.AutowrapMode.Off;
            label.Size = new Vector2(textWidth, textHeight);
            label.AutowrapMode = wraps ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            int localLines = 1;
            if (post && keyed && textWidth < measured)
            {
                label.Text = caption[..caption.LastIndexOf('\n')];
                localLines = label.GetLineCount();
            }
            label.Text = caption;
            if (wraps)
            {
                int lines = label.GetLineCount();
                textHeight = 1f + Math.Max(0, lines - 1) * label.GetThemeConstant("line_spacing");
                for (int i = 0; i < lines; i++)
                {
                    textHeight += label.GetLineHeight(i);
                }
            }

            float rowHeight = Mathf.Max(textHeight, keyed ? key.Size.Y : 0f);
            key.Position = new Vector2(inset, Mathf.Round((rowHeight - key.Size.Y) * 0.5f) + 3f);
            if (post)
            {
                // A long destination can wrap too. Its first line already
                // belongs to Enter and must not send us to the officer.
                float roadTop = 0f;
                if (keyed)
                {
                    key.Position = new Vector2(inset, 3f);
                    for (int i = 0; i < localLines; ++i)
                        roadTop += label.GetLineHeight(i) + label.GetThemeConstant("line_spacing");
                }
                enter.Position = new Vector2(inset, 3f + Mathf.Min(roadTop, rowHeight - enter.Size.Y));
            }
            label.Size = new Vector2(textWidth, rowHeight);
            panel.Size = new Vector2(inset * 2f + keyRoom + textWidth, rowHeight + 6f);
        }

        panel.Scale = Vector2.One / Scale;
        Vector2 size = panel.Size * panel.Scale;
        float x = Mathf.Clamp(anchor.X - size.X * 0.5f, 3f, Width - size.X - 3f);
        float top = x + size.X > _headerRight ? TimeBar.BarHeight + UiTheme.Space2 : HeaderHeight + UiTheme.Space1;
        // The entrance camera can briefly put a head level with the
        // venue name. Only the clear gap between the name and clock is free.
        if (aboveKeeper && _townHeaderPlate is { } plate && _townGuideButton is not { Visible: true }
            && x * Scale.X > plate.Position.X + plate.Size.X + UiTheme.Space2
            && x + size.X < _headerRight - UiTheme.Space2)
            top = UiTheme.Space1;
        float y = Mathf.Clamp(below ? anchor.Y : anchor.Y - size.Y, top / Scale.Y, Height - size.Y - 15f);
        panel.Position = (new Vector2(x, y) * Scale).Round() / Scale;
        panel.Show();
    }

    // The stall, invitations and two-row company choices have their own
    // hit tests. A single E prompt must never become a ground destination.
    private bool StreetActionAt(Vector2 point) =>
        CanOpenTownGuide && !AtFoodStall && (_townActionLayout is { Keyed: true, Post: false } || InvitedEntrance != null || FollowingToInn)
        && TownActionBounds()?.HasPoint(point) == true;

    private void ActivateStreetAction(bool enter)
    {
        if (_waitingOutside != null)
        {
            StopWaitingOutside(offerAgain: true);
            return;
        }
        if (WorkTrail != null || CrossingWithBasket)
        {
            ClearWalk();
            return;
        }
        if (StreetPartner is { } walking)
        {
            if (ConfirmInnWalk(keeper: enter)) return;
            if (enter && _nearNpc == walking && TryEnterTogether()) return;
            ClearWalk();
            if (!_npcs.Contains(walking) || walking.Id >= 0 && !ResidentStillHere(walking)) return;
            if (WithinMeetingGap(walking))
            {
                InteractOnStreet(walking);
                _lastVisitor = walking;
            }
            else ApproachResident(walking);
            return;
        }
        if (LunchDoor is { } lunch)
        {
            WalkToGuidedDoor(lunch);
            return;
        }
        if (ConfirmDoorWalk(keeper: enter)) return;
        if (_walkingToPlaza)
        {
            // Only a deliberate stop can keep a meal visit. Steering
            // or picking another target drops its address in ClearWalk.
            int? contact = WalkingToContact ? _pendingNpc?.Id : null;
            var visit = _dinnerContact;
            StopGateWalk();
            _pausedContact = contact;
            if (contact != null) _dinnerContact = visit;
        }
        else if (enter && _pausedContact is int person && CanOpenTownGuide) ResumeContact(person);
        else if (enter && _pausedSortie is { } sortie && CanOpenTownGuide) BeginDeparture(sortie);
        else if (!enter && OfferingOfficer) ReturnToOfficer();
        else if (enter && OfferingPost) ReturnToStandard();
        else if (enter && TryEnterTogether()) return;
        else InteractOnStreet();
    }

    private readonly List<Rect2> _actionObstacles = new(32);
    private string? _shiftedAction;
    private int _actionSlot;

    // The banner can cross the officer's doorway after the player returns
    // command. Move the actual control, so drawing and picking stay together.
    private void KeepStreetActionClear()
    {
        if (!SpatialActive || _townActionCaption is not { Visible: true } panel)
        {
            _shiftedAction = null;
            return;
        }

        _actionObstacles.Clear();
        int residents = GatherStreetSilhouettes(_actionObstacles);
        Vector2 size = panel.Size * panel.Scale;
        Vector2 origin = panel.Position;
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        Vector2 feet = ToView(_nearNpc is { } speaker && _townActionLayout?.Text == _npcActionText
            ? speaker.Position : _hero);
        float half = size.X * .5f;
        float lower = feet.Y + Mathf.Max(11f, 8f * _zoom);
        float upper = feet.Y - 29f * _zoom - size.Y;
        float side = 17f * _zoom;
        // Keep the speaker's name readable as the market camera settles.
        // The actual key and its pointer target move together.
        bool dialogue = RoadTalkActive && _speechBounds.HasArea();
        bool market = !dialogue && OnMarketWalk;
        float bottom = Height - size.Y - 17f;
        // Keep the prompt below its owner while a post crosses the edge of
        // the caption. A lateral jump can cover the neighbouring doorway.
        Span<Vector2> slots = stackalloc Vector2[]
        {
            origin, new(feet.X - half, lower), new(feet.X - half, upper),
            new(origin.X, Mathf.Min(bottom, lower + 21f)),
            new(feet.X - size.X - side, lower), new(feet.X + side, lower),
            new(feet.X - size.X - side, upper), new(feet.X + side, upper),
            new((market ? Width * .5f : feet.X) - half, bottom), new(6, bottom), new(Width - size.X - 6, bottom),
        };
        // Stay on the chosen side of a passing patrol while the action
        // remains the same. A resident walking by should not chase the key.
        bool sameAction = _shiftedAction == _townActionLayout?.Text;
        // The opening between the cart and the recipient is used by the
        // next porter. Keep both actions below their hands as they pass.
        if (market) slots = slots[^3..];
        else if (!dialogue) slots = slots[..^3];
        int previous = sameAction && _actionSlot < slots.Length ? _actionSlot : 0;
        int best = 0, score = int.MaxValue;
        for (int i = 0; i < slots.Length; ++i)
        {
            int slot = i == 0 ? previous : i == previous ? 0 : i;
            Vector2 pos = slots[slot].Clamp(new Vector2(3f, (HeaderHeight + 2f) / Scale.Y),
                new(Width - size.X - 3f, Height - size.Y - 15f));
            pos = (pos * Scale).Round() / Scale;
            Rect2 box = new Rect2(pos, size).Grow(2f);
            int cost = box.Intersects(clock) ? 1000 : 0;
            // Don't move the control across the screen for an incidental
            // passer-by. A door, stall, or the person we're with still wins.
            if (market && slot != 0) cost += 8;
            if (dialogue && box.Intersects(_speechBounds)) cost += 10000;
            for (int j = 0; j < (sameAction ? residents : _actionObstacles.Count); j++)
                if (box.Intersects(_actionObstacles[j])) cost += j < residents ? 100 : 1;
            if (cost >= score) continue;
            score = cost;
            panel.Position = pos;
            best = slot;
            if (score == 0) break;
        }
        _shiftedAction = _townActionLayout?.Text;
        _actionSlot = best;
    }

    // The same two keys work in the aisle, on a halted march and on return.
    // Derive pointer targets from the laid out keys, including wrapped names.
    private void ShowRoadChoice(string? nearby, string road, bool officer = false) =>
        PlaceTownAction(nearby == null ? road : nearby + "\n" + road, ToView(_hero) + Vector2.Down * 9f,
            nearby != null, below: true, stripKey: nearby?.StartsWith("E ", StringComparison.Ordinal) == true,
            post: true, officer: officer);

    private bool OnLocalAction(Vector2 at) =>
        TownActionBounds()?.HasPoint(at) == true && _townActionLayout is { Keyed: true, Post: true }
        && at.Y < _townActionCaption!.Position.Y + (_townPostKey!.Position.Y - 1f) * _townActionCaption.Scale.Y;

    private Rect2? TownActionBounds() => _townActionCaption is { Visible: true } panel
        ? new Rect2(panel.Position, panel.Size * panel.Scale).Grow(3f)
        : null;
}
