using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class ArchiveScene(HeirSealOffer route, Vector2 feet, ArchiveMealOffer? offer, ArchiveReceipt? receipt)
    {
        public readonly HeirSealOffer Route = route;
        public readonly Vector2 Feet = feet;
        public readonly ArchiveMealOffer? Offer = offer;
        public ArchiveReceipt? Receipt = receipt;
        public KeeperScene? Door;
        public bool? Kitchen;
        public bool Paired;
        public float PairedAt, SettledAt;
        public int Tick = -1;
        public bool Waiting, Listening, BoltHeard;
        public float ListenedAt;
        public Vector2 Slip = new(70, -14);
        public Vector2? Grab;
        public Rect2 Left, Right, Confirm;
        public int DueDay => Receipt?.DueDay ?? Offer!.Value.DueDay;
    }

    private ArchiveScene? _archive;
    private ArchiveMealOffer? _archiveOffer;
    private ArchiveReceipt? _archiveVisit;
    private int _archiveTick = -1;
    private Rect2 _archiveInvite;
    private Vector2? _archiveStand;
    private bool AtArchive => _archive is { } g && _walkTo == null && _hero.DistanceTo(g.Feet) < 12;
    private bool ArchiveWaiting(ArchiveScene g) => g.Waiting && _run?.ArmyCampWait(g.Route.Army)
        is { Resting: false } wait && wait.Due == g.DueDay * CampaignWorld.TicksPerDay;

    private void EndArchive()
    {
        if (_archive is { } scene && ArchiveWaiting(scene)) _run?.CancelArmyCampWait();
        if (_archive?.Door?.Hearth is { Waiting: true } && _run is { } run &&
            run.World.EmberFor(run.HeroId) is { } ember && run.ArmyCampWait(ember.Army)?.Due == ember.Due)
            run.CancelArmyCampWait();
        if (_archive?.Door?.Hearth?.Bird is { Waiting: true, Sent: { } s } && _run is { } owner
            && owner.ArmyCampWait(s.Offer.Army)?.Due == s.Due) owner.CancelArmyCampWait();
        _archive = null;
        _archiveOffer = null;
        _archiveVisit = null;
        _archiveInvite = default;
        _archiveStand = null;
        _archiveTick = -1;
        ResetKeeper();
    }

    private void TendArchive()
    {
        if (_run is not { } run || _sea || !_hasTown || Peek || InteractionOpen || _way >= 0 ||
            run.World.SealCarriedBy(run.HeroId) is not { Served: true } seal || seal.Offer.Archive != _region ||
            run.World.ArmyById(seal.Offer.Army) is not { IsAlive: true, State: ArmyState.Idle } army ||
            army.Node != _region || army.General != run.HeroId)
        {
            if (_archive != null || _archiveStand != null) EndArchive();
            return;
        }
        if (_archive is not { } g)
        {
            if (_archiveTick == run.World.Tick) return;
            _archiveTick = run.World.Tick;
            _archiveVisit = run.World.ArchiveReceiptFor(run.HeroId);
            _archiveOffer = _archiveVisit == null ? run.World.ArchiveMealFor(run.HeroId) : null;
            if (_archiveVisit == null && _archiveOffer == null) _archiveStand = null;
            else _archiveStand ??= GrainPlaces(false)?.Guard;
            RefreshKeeper(run);
            return;
        }
        if (g.Route != seal.Offer || (_walkTo == null && !AtArchive))
        {
            EndArchive();
            return;
        }
        if (g.Door is { } door)
        {
            TendKeeper(g, door, run);
            return;
        }
        if (g.Listening && !g.BoltHeard && _time - g.ListenedAt >= 1.15f)
        {
            g.BoltHeard = true;
            GameAudio.Play("metalClick", -8f, 100);
        }
        if (g.Tick == run.World.Tick) return;
        g.Tick = run.World.Tick;
        if (g.Waiting && run.World.Day >= g.DueDay)
        {
            g.Waiting = false;
            GameAudio.Play("bong_001", -4f, 180);
        }
        if (g.Receipt == null && run.World.ArchiveMealFor(g.Route.Hero) != g.Offer)
        {
            EndArchive();
            Toast(Loc.T("배급 사정이 바뀌었다. 표를 다시 확인하자."));
        }
    }

    private bool ArchiveAvailable => _archiveStand != null && _archive == null && _sealScene == null &&
        _grain == null && _vein == null && _teaBirds.Count == 0 && !PotVisible && !GrainInvited;

    private bool WarmArchive(ArchiveReceipt? receipt) => receipt is { Kitchen: true } pot &&
        _run is { } run && run.World.Day - pot.Day < run.World.MonthDays;

    private int ArchivePage()
    {
        if (_run is { } run)
            foreach (var pending in run.World.SagaPendings)
            {
                var entry = run.World.SagaLog[pending.Entry];
                if (entry.Hero == run.HeroId && run.World.SagaBeats[entry.Beat].Id.Name == "lh2_archive" &&
                    run.CanAnswer(pending.Entry)) return pending.Entry;
            }
        return -1;
    }

    private bool CanVisitArchive => ArchiveAvailable && _run is { } run &&
        run.World.SealCarriedBy(run.HeroId) is { } seal && run.SealReady(seal.Offer.Army) && (_archiveOffer != null ||
        _archiveVisit is { } note && (run.World.Day < note.DueDay || WarmArchive(note) || ArchivePage() >= 0 || _keeperFeet != null));

    private void VisitArchive(bool pot = false)
    {
        if (!CanVisitArchive || _archiveStand is not { } feet || _run is not { } run
            || run.World.SealCarriedBy(run.HeroId) is not { Served: true } seal) return;
        KeeperScene? door = null;
        if (!pot && _keeperFeet is { } step)
        {
            feet = step;
            door = new KeeperScene(_keeperOffer, _keeperEntry);
        }
        if (!WalkToFieldPoint(feet)) return;
        _archive = new(seal.Offer, feet, _archiveOffer, _archiveVisit) { SettledAt = _time - 3, Door = door };
        ResetMoonTrail();
        run.Time.Pause();
        GameAudio.Play("open_001", -9f, 100);
    }

    // Paper moves in field coordinates, independent of zoom, FPS and world time.
    // Mouse and keys both register on the same seven-pixel grid.
    private static readonly Vector2 ArchiveCentre = new(Width / 2 - 28, Height / 2 + 4);
    private void SlideSlip(ArchiveScene g, Vector2 delta)
    {
        if (g.Paired || g.Receipt != null) return;
        g.Slip = delta.Snapped(Vector2.One * 7).Clamp(new Vector2(-105, -14), new Vector2(140, 14));
        if (g.Slip == Vector2.Zero)
        {
            g.Grab = null;
            g.Paired = true;
            g.PairedAt = _time;
            GameAudio.Play("bong_001", -5f, 160);
        }
        QueueRedraw();
    }

    private void ArchiveConfirm(ArchiveScene g)
    {
        if (_run is not { } run || g.Confirm.Size.X == 0 || !AtArchive) return;
        g.Confirm = default;
        if (g.Receipt != null)
        {
            int page = run.World.Day >= g.DueDay ? ArchivePage() : -1;
            if (page >= 0)
            {
                EndArchive();
                OpenHeirLetter?.Invoke(page);
                return;
            }
            if (ArchiveWaiting(g)) run.Time.Resume();
            else if (WarmArchive(g.Receipt) && !g.Listening)
            {
                g.Listening = true;
                g.ListenedAt = _time;
                GameAudio.Play("bong_001", -8f, 100);
            }
            else
            {
                run.WaitForArchive(g.Route.Army, _region, g.DueDay);
                g.Listening = false;
                g.Waiting = true;
            }
        }
        else if (g.Paired && g.Kitchen is bool kitchen && g.Offer is { } offer)
        {
            if (!run.GiveArchiveMeal(offer, kitchen))
            {
                EndArchive();
                Toast(Loc.T("배급 사정이 바뀌었다. 표를 다시 확인하자."));
                return;
            }
            g.Receipt = run.World.ArchiveReceiptFor(g.Route.Hero);
            g.SettledAt = _time;
            GameAudio.Play(kitchen ? "bong_001" : "handleCoins1", -7f, 100);
        }
        QueueRedraw();
    }

    private bool ArchiveKey(InputEventKey key)
    {
        if (!AcceptsWorldInput || InteractionOpen || _way >= 0 || key.MetaPressed || key.AltPressed) return false;
        if (_archive == null)
        {
            if (key.Keycode != Key.E || !key.CtrlPressed || !CanVisitArchive) return false;
            if (key.ShiftPressed && !WarmArchive(_archiveVisit)) return false;
            if (!key.Echo) VisitArchive(key.ShiftPressed);
            return true;
        }
        var g = _archive;
        if (key.Keycode == Key.Escape)
        {
            CancelFieldWalk();
            EndArchive();
            return true;
        }
        if (g.Door is { } door) return KeeperKey(g, door, key);
        if (key.Keycode is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (AtArchive)
            {
                Vector2 nudge = key.Keycode switch
                {
                    Key.Left => Vector2.Left, Key.Right => Vector2.Right,
                    Key.Up => Vector2.Up, _ => Vector2.Down
                };
                SlideSlip(g, g.Slip + nudge * 7);
            }
            return true;
        }
        if (key.Keycode is Key.Key1 or Key.Key2 && g.Receipt == null)
        {
            if (g.Paired && AtArchive && !key.Echo)
            {
                g.Kitchen = key.Keycode == Key.Key2;
                g.Confirm = default;
                QueueRedraw();
            }
            return true;
        }
        if (key.Keycode is Key.E or Key.Enter or Key.KpEnter)
        {
            if (!key.Echo && !key.CtrlPressed) ArchiveConfirm(g);
            return true;
        }
        return g.Receipt == null &&
            KeyMap.Hotkeys.Match(key, KeyMap.HotkeyScope.Map) is not ("map.save" or "map.load");
    }

    private bool ArchivePointer(InputEvent input)
    {
        if (input is not InputEventMouse mouse) return false;
        if (_archive is not { } g)
        {
            if (CanVisitArchive && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
                && (_archiveInvite.HasPoint(mouse.Position) || _gateHit.HasPoint(mouse.Position) || _potReturn.HasPoint(mouse.Position)))
            {
                VisitArchive(_potReturn.HasPoint(mouse.Position));
                return true;
            }
            return false;
        }
        if (!AtArchive) return true;
        if (g.Door is { } door) return KeeperPointer(g, door, mouse);
        if (mouse is InputEventMouseMotion motion && g.Grab is { } grab)
        {
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0) g.Grab = null;
            else
            {
                // Enough play to catch the two seals on a single continuous drag.
                var delta = motion.Position - grab - ArchiveCentre;
                SlideSlip(g, delta.LengthSquared() <= 81 ? Vector2.Zero : delta);
            }
        }
        if (mouse is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return true;
        if (!click.Pressed)
        {
            g.Grab = null;
            return true;
        }
        if (g.Confirm.HasPoint(click.Position)) ArchiveConfirm(g);
        else if (g.Receipt == null && !g.Paired)
        {
            var lift = click.Position - ArchiveCentre - g.Slip;
            if (Mathf.Abs(lift.X) <= 56 && Mathf.Abs(lift.Y) <= 42) g.Grab = lift;
        }
        else if (g.Receipt == null && (g.Left.HasPoint(click.Position) || g.Right.HasPoint(click.Position)))
        {
            g.Kitchen = g.Right.HasPoint(click.Position);
            g.Confirm = default;
            QueueRedraw();
        }
        return true;
    }
}
