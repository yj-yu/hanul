using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class KeeperScene(KeeperGateOffer? offer, int entry)
    {
        public readonly KeeperGateOffer? Offer = offer;
        public readonly int Entry = entry;
        public float Next = -1, LitUntil, Opened = -1;
        public int Sounded, Count, Reply, Lit = -1;
        public bool Wrong;
        public int Line = -1;
        public HearthScene? Hearth;
    }

    private KeeperGateOffer? _keeperOffer;
    private Conversation? _keeperTalk;
    private List<string>? _keeperLines;
    private float _readerAt = -1;
    private bool _visiting;
    private int _keeperEntry = -1;
    private Vector2? _keeperFeet;
    private Rect2 _gateHit, _potReturn;
    private static readonly Vector2 DoorFoot = new(Width / 2, 181);
    private const float DoorSize = 1.82f;

    private void ResetKeeper()
    {
        _keeperOffer = null;
        _keeperLines = null;
        _keeperTalk = null;
        _readerAt = -1;
        _visiting = false;
        _keeperEntry = -1;
        _keeperFeet = null;
        _gateHit = _potReturn = default;
    }

    private void RefreshKeeper(CampaignRun run)
    {
        if (_archiveVisit == null || _archiveStand is not { } from)
        {
            ResetKeeper();
            return;
        }
        _keeperEntry = run.World.KeeperHearing(run.HeroId);
        _keeperOffer = _keeperEntry < 0 ? run.World.KeeperGateFor(run.HeroId) : null;
        if (_keeperOffer == null && (_keeperEntry < 0 || run.World.SagaLog[_keeperEntry].Region != _region))
        {
            ResetKeeper();
            return;
        }
        if (run.World.KeeperConversation(_keeperEntry) is { } talk)
        {
            if (_keeperTalk != talk)
            {
                _keeperTalk = talk;
                _keeperLines = SoulText.Talk(run, talk);
                _readerAt = -1;
            }
            bool Here(int id) => run.World.CharacterById(id) is { IsAlive: true, HeldBy: < 0, TravelTo: < 0, Army: < 0 } who
                && run.World.LocationOf(who) == _region && !run.World.IsJailed(who)
                && !run.World.IsBusy(who) && !run.World.IsAsleep(who);
            _visiting = talk.Day == run.World.Day && Here(talk.A) && Here(talk.B);
        }
        else
        {
            _keeperTalk = null;
            _keeperLines = null;
            _visiting = false;
        }
        if (_keeperFeet != null) return;
        // Find a real piece of the lane beside the archive, reachable on foot.
        foreach (var delta in new Vector2[] { new(-78, 32), new(-60, 50), new(84, 46), new(10, 65) })
        {
            var place = ClosestFieldFooting(from + delta);
            if (place.DistanceTo(from) < 54 || !Walkable(place) || !CanWalkStraight(from, place)) continue;
            _keeperFeet = place;
            return;
        }
        _keeperFeet = from;
    }

    private void TendKeeper(ArchiveScene g, KeeperScene door, CampaignRun run)
    {
        if (door.Hearth is { } hearth)
        {
            TendSideHearth(g, hearth, run);
            return;
        }
        if (g.Tick != run.World.Tick)
        {
            g.Tick = run.World.Tick;
            if ((door.Offer is { } shown && run.World.KeeperGateFor(run.HeroId) != shown) ||
                (door.Entry >= 0 && run.World.KeeperHearing(run.HeroId) != door.Entry))
            {
                EndArchive();
                Toast(Loc.T("문 안의 기척이 끊겼다."));
                return;
            }
        }
        if (!AtArchive || !AcceptsWorldInput || door.Offer is not { } offer || door.Opened >= 0) return;
        if (door.Next < 0) door.Next = _time + 0.35f;
        if (_time < door.Next) return;
        if (door.Wrong) ReplayCall(door);
        if (door.Sounded >= 4) return;
        Ring(door, (offer.Pattern >> (3 - door.Sounded)) & 1);
        ++door.Sounded;
        door.Next = _time + 0.62f;
    }

    private void Ring(KeeperScene door, int side)
    {
        door.Lit = side;
        door.LitUntil = _time + 0.36f;
        GameAudio.Play(side == 0 ? "bong_001" : "metalClick", -4f, 0);
    }

    private static void ReplayCall(KeeperScene door)
    {
        door.Sounded = door.Count = door.Reply = 0;
        door.Lit = -1;
        door.Next = -1;
        door.Wrong = false;
    }

    private void AnswerKnock(KeeperScene door, int side)
    {
        if (door.Offer is not { } offer || door.Opened >= 0 || door.Sounded < 4 || door.Wrong) return;
        Ring(door, side);
        door.Reply = (door.Reply << 1) | side;
        ++door.Count;
        if (door.Reply != offer.Answer >> (4 - door.Count))
        {
            door.Wrong = true;
            door.Next = _time + 1.25f;
            GameAudio.Play("bookClose", -7f, 50);
        }
        else if (door.Count == 4)
        {
            door.Opened = _time;
            GameAudio.Play("metalLatch", -4f, 90);
        }
    }

    private void EnterKeeper(KeeperScene door)
    {
        if (_run is not { } run || !AtArchive) return;
        if (door.Offer is { } offer)
        {
            if (door.Opened < 0)
            {
                ReplayCall(door);
                return;
            }
            EndArchive();
            if (!run.MeetKeeper(offer, door.Reply)) Toast(Loc.T("문 안의 기척이 끊겼다."));
            return;
        }
        if (door.Hearth is { } hearth)
        {
            ConfirmHearth(hearth, run);
            return;
        }
        if (run.World.SagaChosen(door.Entry) == 2 && EnterSideHearth(door, run)) return;
        if (_keeperLines is { Count: > 0 } lines && door.Line + 1 < lines.Count)
        {
            ++door.Line;
            GameAudio.Play("bookFlip2", -11f, 80);
            return;
        }
        EndArchive();
        if (door.Entry >= 0 && run.CanAnswer(door.Entry)) OpenHeirLetter?.Invoke(door.Entry);
    }

    private bool KeeperKey(ArchiveScene g, KeeperScene door, InputEventKey key)
    {
        if (KeyMap.Hotkeys.Match(key, KeyMap.HotkeyScope.Map) is "map.save" or "map.load") return false;
        if (!AtArchive || key.Echo || key.CtrlPressed) return true;
        if (door.Hearth is { } hearth)
        {
            if (_run is { } active)
            {
                if (hearth.Bird is { } b) return SwallowKey(hearth, b, active, key.Keycode);
                if (hearth.HasBird && key.Keycode == Key.Up) return FoldSwallow(hearth, active);
            }
            if (hearth.Waiting && key.Keycode is Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4) return false;
            if (key.Keycode is Key.Left or Key.Key1) AimParcel(hearth, false);
            if (key.Keycode is Key.Right or Key.Key2) AimParcel(hearth, true);
        }
        switch (key.Keycode)
        {
            case Key.Left: case Key.Key1: AnswerKnock(door, 0); break;
            case Key.Right: case Key.Key2: AnswerKnock(door, 1); break;
            case Key.E: case Key.Enter: case Key.KpEnter:
                if (g.Confirm.Size.X > 0) EnterKeeper(door);
                break;
        }
        return true;
    }

    private bool KeeperPointer(ArchiveScene g, KeeperScene door, InputEventMouse mouse)
    {
        if (door.Hearth is { } hearth) return HearthPointer(g, hearth, mouse);
        if (mouse is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return true;
        if (g.Confirm.HasPoint(mouse.Position)) EnterKeeper(door);
        else if (g.Left.HasPoint(mouse.Position)) AnswerKnock(door, 0);
        else if (g.Right.HasPoint(mouse.Position)) AnswerKnock(door, 1);
        return true;
    }
}
