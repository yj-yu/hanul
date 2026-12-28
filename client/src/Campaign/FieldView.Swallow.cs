using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private enum BirdPhase { Story, Ready, Glide, Turn, Perch, Sent }

    private sealed class SwallowScene(SwallowOffer family)
    {
        public readonly SwallowOffer Family = family;
        public SwallowFlight? Sent;
        public BirdPhase Phase;
        public Vector2 Bird = LaunchBranch;
        public float Aim, Last, Pitch, LaunchTime;
        // Only the transition seen in this view starts a greeting. Reopening
        // the saved visit goes directly to the settled pose.
        public float MetAt = -1, ReturningAt = -1;
        public bool Flame, Tower, Waiting, Miss;
        public Rect2 Retry;
    }

    private static readonly Vector2 LaunchBranch = new(52, 123);
    private static readonly Vector2 EmberLoop = new(157, 92);
    private static readonly Vector2 TowerLoop = new(292, 82);
    private static readonly Vector2 CottageLoop = new(292, 155);

    private static bool HasPaperSwallow(CampaignRun run) => run.World.SwallowSentBy(run.HeroId) != null
        || run.World.SwallowFor(run.HeroId) != null;

    private bool FoldSwallow(HearthScene h, CampaignRun run)
    {
        var sent = run.World.SwallowSentBy(run.HeroId);
        if ((sent?.Offer ?? run.World.SwallowFor(run.HeroId)) is not { } q) { CloseHearth(); return true; }
        h.Bird = new SwallowScene(q) { Phase = sent == null ? BirdPhase.Story : BirdPhase.Sent, Sent = sent };
        GameAudio.Play("bookFlip1", -3);
        QueueRedraw();
        return true;
    }

    private void ReadySwallow(SwallowScene b, bool missed = false)
    {
        if (b.Phase is BirdPhase.Story or BirdPhase.Perch) b.LaunchTime = _time;
        b.Phase = BirdPhase.Ready;
        b.Miss = missed;
        b.Flame = false;
        b.Pitch = 0;
        b.Bird = LaunchBranch;
        b.Retry = default;
        GameAudio.Play(missed ? "bookClose" : "bookFlip2", -5);
    }

    private void LiftSwallow(SwallowScene b, float aim)
    {
        if (b.Phase == BirdPhase.Ready)
        {
            b.Phase = BirdPhase.Glide;
            b.Last = _time;
            b.Miss = false;
        }
        if (b.Phase == BirdPhase.Glide)
        {
            b.Aim = Mathf.Clamp(aim, 66, 166);
            GameAudio.Play("drop_001", -12, 200);
        }
    }

    // Wind belongs to the local scene. The only simulation input is the
    // confirmed address. Pausing, missing or replaying can't spend the ember.
    private void TendSwallow(HearthScene h, SwallowScene b, CampaignRun run)
    {
        if (b.Sent is { } old)
        {
            if (run.World.SwallowSentBy(run.HeroId) is not { } now) { CloseHearth(); return; }
            if (b.Waiting && run.ArmyCampWait(b.Family.Army)?.Due != old.Due) b.Waiting = false;
            if (now.Stage != old.Stage)
            {
                if (b.Waiting) run.CancelArmyCampWait();
                b.Waiting = false;
                b.Sent = now;
                if (old.Stage == SwallowStage.Riding && now.Stage == SwallowStage.Arrived)
                    b.MetAt = _time;
                GameAudio.Play(now.Stage == SwallowStage.Arrived ? "confirmation_002" : "bookClose", -4);
            }
            if (b.ReturningAt >= 0 && (_time - b.ReturningAt >= ReturnSeconds || UiFx.Still || GameOptions.LowGraphics))
            {
                h.Bird = null;
                GameAudio.Play("bong_001", -10, 100);
                QueueRedraw();
            }
            return;
        }
        if (b.Phase is not (BirdPhase.Glide or BirdPhase.Turn)) return;
        float dt = Mathf.Clamp(_time - b.Last, 0, 0.2f);
        b.Last = _time;
        if (!AcceptsWorldInput) return;
        float dx = dt * 66;
        if (b.Phase == BirdPhase.Turn)
        {
            float x = Mathf.Min(b.Bird.X + dx * 1.4f, WindowX);
            float t = (x - TowerLoop.X) / (WindowX - TowerLoop.X);
            b.Bird = new Vector2(x, (b.Tower ? 85 : 156) - 13 * Mathf.Sin(t * Mathf.Pi));
            b.Pitch = Mathf.Cos(t * Mathf.Pi);
            if (x >= WindowX)
            {
                b.Phase = BirdPhase.Perch;
                GameAudio.Play("open_001", -3);
            }
        }
        else
        {
            float target = b.Aim + Mathf.Sin(b.Bird.X * 0.047f) * (b.Flame ? 6 : 4);
            b.Pitch = Mathf.Clamp((b.Bird.Y - target) / 18, -1, 1);
            b.Bird = new Vector2(b.Bird.X + dx, Mathf.MoveToward(b.Bird.Y, target, dt * 87));
            if (!b.Flame && b.Bird.X >= EmberLoop.X)
            {
                if (Mathf.Abs(b.Bird.Y - EmberLoop.Y) > 19) ReadySwallow(b, true);
                else
                {
                    b.Flame = true;
                    b.Aim = 119;
                    GameAudio.Play("bong_001", -3);
                }
            }
            else if (b.Flame && b.Bird.X >= TowerLoop.X)
            {
                b.Tower = b.Bird.Y < 119;
                Vector2 loop = b.Tower ? TowerLoop : CottageLoop;
                if (Mathf.Abs(b.Bird.Y - loop.Y) > 21) ReadySwallow(b, true);
                else
                {
                    b.Phase = BirdPhase.Turn;
                    b.Bird = loop;
                    GameAudio.Play(b.Tower ? "metalClick" : "drop_002", -3);
                }
            }
        }
        QueueRedraw();
    }

    private static bool CanRecallSwallow(CampaignRun run, SwallowScene b) =>
        b.Sent is { Stage: SwallowStage.Arrived } && b.MetAt >= 0 && b.ReturningAt < 0 &&
        !GameOptions.LowGraphics && !UiFx.Still && HasCradleAt(run.World, b.Family.Child, b.Family.From);

    private void SendOrWait(HearthScene h, SwallowScene b, CampaignRun run)
    {
        switch (b.Phase)
        {
            case BirdPhase.Story: ReadySwallow(b); break;
            case BirdPhase.Perch:
                if (!run.SendPaperSwallow(b.Family, b.Tower) ||
                    run.World.SwallowSentBy(run.HeroId) is not { } s) { CloseHearth(); return; }
                b.Phase = BirdPhase.Sent;
                b.Sent = s;
                h.Arrived = -1;
                GameAudio.Play("confirmation_002", -4);
                break;
            case BirdPhase.Sent:
                if (b.Sent is not { Stage: SwallowStage.Riding } flight)
                {
                    if (CanRecallSwallow(run, b))
                    {
                        b.ReturningAt = _time;
                        GameAudio.Play("bookFlip1", -6);
                    }
                    else h.Bird = null;
                    break;
                }
                if (b.Waiting) run.Time.Resume();
                else if (run.WaitForSwallow(flight)) b.Waiting = true;
                else Toast(Loc.T("지금은 여기서 기다릴 수 없다. 길을 떠나도 소식은 남는다."));
                break;
        }
        QueueRedraw();
    }

    private bool SwallowKey(HearthScene h, SwallowScene b, CampaignRun run, Key key)
    {
        if (b.Waiting && key is Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4) return false;
        if (key is Key.E or Key.Enter or Key.KpEnter) SendOrWait(h, b, run);
        else if (key is Key.Up or Key.Down) LiftSwallow(b, key == Key.Up ? 87 : 155);
        else if (key == Key.R && b.Phase is BirdPhase.Glide or BirdPhase.Turn or BirdPhase.Perch) ReadySwallow(b);
        return true;
    }

    private bool SwallowPointer(ArchiveScene g, HearthScene h, SwallowScene b, CampaignRun run, InputEventMouse mouse)
    {
        if (mouse is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            if (b.Phase is BirdPhase.Ready or BirdPhase.Glide) LiftSwallow(b, mouse.Position.Y);
            else if (b.Phase == BirdPhase.Perch && b.Retry.HasPoint(mouse.Position)) ReadySwallow(b);
            else if (CanRecallSwallow(run, b) && b.Sent is { } visit &&
                ReturnPerch(visit.Tower).DistanceTo(mouse.Position) < 19) SendOrWait(h, b, run);
            else if (g.Confirm.HasPoint(mouse.Position)) SendOrWait(h, b, run);
        }
        else if (mouse is InputEventMouseMotion m && (m.ButtonMask & MouseButtonMask.Left) != 0
            && b.Phase == BirdPhase.Glide) LiftSwallow(b, mouse.Position.Y);
        return true;
    }
}
