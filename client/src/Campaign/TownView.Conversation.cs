using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Npc? _streetSpeaker;
    private Npc? _framedSpeaker;
    private Vector2 _speakerStart;
    private float _speakerStartZoom;
    private float _speakerZoom;
    private float _speakerBlend;
    private bool _turnedAway;
    private Npc? _roomCaller;

    // Only a call made here can open the cutaway. Selecting a remote
    // contact in the people list must not move the room camera.
    private void MeetInRoom(Npc guest, string? greeting = null)
    {
        _roomCaller = guest;
        try
        {
            if (greeting == null) PersonMet?.Invoke(guest.Id);
            else ContinueStreetTalk(guest, greeting);
        }
        finally { _roomCaller = null; }
    }

    private Vector2? RoomSpeakerFeet(Npc? npc)
    {
        if (npc == null || !Inside || InnOpen || CameraView == null) return null;
        if (npc == TableGuest && !LeavingTable) return TableFeet;
        return IsVisitingHand(npc) && TryRoomHand(npc, out var feet) ? feet : null;
    }

    internal void RespondInStreet(bool success) => _turnedAway = !success;

    private bool StreetPairInReach(Npc npc) => SpatialActive && !npc.Indoors
        && npc.Position.DistanceSquaredTo(_hero) <= ChatReach * ChatReach
        && _run?.Hero is { } hero && _run.StationaryTownOf(hero) == _region && ResidentStillHere(npc);

    internal bool BeginStreetConversation(int person)
    {
        EndStreetConversation();
        if (person < 0 || _npcs.Find(n => n.Id == person) is not { } npc) return false;
        if (Inside ? npc != _roomCaller || RoomSpeakerFeet(npc) == null || !ResidentStillHere(npc)
                   : !CanOpenTownGuide || !StreetPairInReach(npc))
            return false;

        _streetSpeaker = npc;
        _turnedAway = false;
        _doorTargets.Clear();
        _townActionCaption?.Hide();
        return true;
    }

    // The first line and the action menu may show the same person. Track the
    // actors, not the lifetime of either panel. A road call still frames the file.
    private float FrameStreetConversation(TownSpatialView view, float delta)
    {
        var speaker = _streetSpeaker ?? (RoadTalkActive || Building || _moving ? null : _chatNpc);
        if (speaker is not { Indoors: false })
        {
            ReleaseStreetFrame();
            return _zoom;
        }

        Vector2 middle = _hero.Lerp(speaker.Position, .5f);
        if (_framedSpeaker != speaker)
        {
            _framedSpeaker = speaker;
            _speakerStart = view.GroundToView(middle);
            _speakerStartZoom = view.ActorZoom / view.FieldZoom;
            _speakerBlend = 0f;

            // On slopes or when the pair stand along the camera axis, leave
            // room for the nearer contact shadow above the choices at y=184.
            float span = Mathf.Abs(view.GroundToView(_hero).Y - view.GroundToView(speaker.Position).Y) * Scale.Y;
            _speakerZoom = Mathf.Clamp(_speakerStartZoom * 32f / Mathf.Max(span, 1f), StreetZoom, StreetZoom * 1.84f);
        }

        var target = (new Vector2(320f, 158f) - Position) / Scale;
        float ease = TownSpatialView.SteadyCamera ? 1f : Mathf.SmoothStep(0f, 1f, _speakerBlend);
        view.SetScreenAnchor(middle, _speakerStart.Lerp(target, ease), 1f);
        _speakerBlend = Mathf.Min(1f, _speakerBlend + delta * 3.5f);
        return !TownSpatialView.SteadyCamera && !_manualFocus && CameraZoom == StreetZoom
            ? Mathf.Lerp(_speakerStartZoom, _speakerZoom, ease) : _zoom;
    }

    private void ReleaseStreetFrame()
    {
        if (_framedSpeaker == null) return;
        _framedSpeaker = null;
        _spatial?.ReleaseStreetSpeaker();
    }

    // Project both billboards at their actual depths. The tail still points
    // at the speaker when the listener's head is higher in the frame.
    internal Vector2? StreetSpeechTip()
    {
        if (!SpatialActive || (_streetSpeaker ?? _chatNpc) is not { Indoors: false } speaker) return null;
        float crown = SpriteSize * .5f - PersonSpriteOffset.Y * PersonScale;
        var voice = _spatial!.SpriteCrown(speaker.Position, crown);
        var listener = _spatial.SpriteCrown(_hero, crown);
        return GetGlobalTransform() * new Vector2(voice.X, Mathf.Min(voice.Y, listener.Y) - 2f);
    }

    // Keep the same cutaway for drawing and picking until the next rendered
    // frame, including idle frames skipped by the low graphics setting.
    private readonly HashSet<Npc> _conversationCutaway = new();
    private Vector2 _listenerPixel, _speakerPixel;

    private void PrepareConversationCutaway(TownSpatialView view)
    {
        _conversationCutaway.Clear();
        if (_framedSpeaker == null) return;
        _listenerPixel = view.GroundToView(_hero);
        _speakerPixel = view.GroundToView(_framedSpeaker.Position);
    }

    // Check nearby shoulders on both sides of the face. A walker behind
    // the speaker can still put a second head in the same handful of pixels.
    private bool CoversConversation(TownSpatialView view, Vector2 feet)
    {
        if (_framedSpeaker == null || feet.DistanceSquaredTo(_hero) > 80 * 80) return false;
        var pixel = view.GroundToView(feet);
        return Overlaps(_listenerPixel) || Overlaps(_speakerPixel);

        bool Overlaps(Vector2 subject)
        {
            var gap = (pixel - subject) / view.ActorZoom;
            return Mathf.Abs(gap.X) < 10f && gap.Y is > -9f and < 11f;
        }
    }

    internal void EndStreetConversation()
    {
        if (_streetSpeaker is not { } speaker) return;
        _streetSpeaker = null;
        _spokenReply = null;
        ReleaseStreetFrame();
        PartAtSquare(speaker);
        // The next walking frame rebuilds the prompts, signs and pointer bounds
        // using the same camera that eases out of the conversation.
    }

    // The action menu pauses the town. Advance the actual camera and redraw its
    // actors without running movement, schedules or any held movement keys.
    internal bool AdvanceStreetConversation(float delta)
    {
        if (_streetSpeaker is not { } npc) return false;
        var roomFeet = RoomSpeakerFeet(npc);
        if (!_npcs.Contains(npc) || (Inside ? roomFeet == null || !ResidentStillHere(npc) : !StreetPairInReach(npc)))
        {
            EndStreetConversation();
            return false;
        }

        _townActionCaption?.Hide();
        _moving = false;
        FaceHero((roomFeet ?? npc.Position) - _hero);
        if (!Inside)
        {
            npc.Moving = false;
            npc.FaceAlong(_turnedAway ? npc.Position - _hero : _hero - npc.Position);
        }

        UpdateSpatialTown(_world!.Position, Hour, delta);
        _glow!.QueueRedraw();
        _sky!.QueueRedraw();
        return true;
    }
}

internal sealed partial class TownSpatialView
{
    internal float ActorZoom => _opticalZoom;

    internal Vector2 SpriteCrown(Vector2 feet, float height) =>
        ProjectToView(SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Y * height);

    internal void ReleaseStreetSpeaker()
    {
        SetScreenAnchor(default, default, 0f);
        if (SteadyCamera) _followReady = false;
    }
}
