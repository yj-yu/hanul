using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class HearthScene
    {
        public SideHearthOffer? Offer;
        public SwallowScene? Bird;
        public Rect2 Fold, Knot;
        public bool HasBird;
        public string Road = "";
        public bool? Share;
        public bool Waiting, Grab;
        public float Sent = -1, Arrived = -1;
        public Vector2 Parcel = ParcelRest;
        public EmberStage? Last;
    }

    private static readonly Vector2 ParcelRest = new(Width / 2 + 4, 143);
    private static readonly Vector2 TentFoot = new(Width / 2 - 154, 170);
    private static readonly Vector2 CotFoot = new(Width / 2 + 154, 170);

    private static bool SideDoorAvailable(CampaignRun run) =>
        run.World.EmberFor(run.HeroId) != null || run.World.SideHearthFor(run.HeroId) != null;

    private static bool EnterSideHearth(KeeperScene door, CampaignRun run)
    {
        var w = run.World;
        var ember = w.EmberFor(run.HeroId);
        var offer = w.SideHearthFor(run.HeroId);
        if (ember == null && offer == null) return false;
        var h = new HearthScene { Offer = offer, Last = ember?.Stage };
        if (offer is { } q && w.ArmyById(q.Army) is { } army && w.SealCarriedBy(q.Hero) is { } seal &&
            w.FindPath(army, q.Region, seal.Offer.Home) is { Count: > 0 } path &&
            w.ForecastMarch(army, path, true) is { } route)
            h.Road = Loc.F("{0}까지 {1:0.##}일분 필요", run.RegionName(seal.Offer.Home), route.RationsNeeded.ToDouble());
        h.HasBird = ember?.Stage == EmberStage.Together && HasPaperSwallow(run);
        door.Hearth = h;
        GameAudio.Play("open_001", -6f, 90);
        return true;
    }

    private void TendSideHearth(ArchiveScene g, HearthScene h, CampaignRun run)
    {
        var w = run.World;
        if (h.Bird is { } bird)
        {
            TendSwallow(h, bird, run);
            return;
        }
        if (g.Tick == w.Tick) return;
        g.Tick = w.Tick;
        if (h.Offer != null)
        {
            if (w.SideHearthFor(run.HeroId) != h.Offer) CloseHearth();
            return;
        }
        if (w.EmberFor(run.HeroId) is not { } e)
        {
            CloseHearth();
            return;
        }
        h.HasBird = e.Stage == EmberStage.Together && HasPaperSwallow(run);
        if (h.Last != e.Stage)
        {
            if (h.Waiting && run.ArmyCampWait(e.Army)?.Due == e.Due) run.CancelArmyCampWait();
            h.Waiting = false;
            h.Last = e.Stage;
            h.Arrived = _time;
            GameAudio.Play(e.Stage == EmberStage.Together ? "confirmation_002" : "bookClose", -5f, 80);
        }
        if (h.Waiting && run.ArmyCampWait(e.Army)?.Due != e.Due) h.Waiting = false;
    }

    private void CloseHearth()
    {
        EndArchive();
        Toast(Loc.T("솥을 걸 사정이 달라졌다. 옆문에서 다시 묻자."));
    }

    private static void AimParcel(HearthScene h, bool shared)
    {
        if (h.Offer == null) return;
        if (h.Share != shared) GameAudio.Play("drop_002", -7f, 60);
        h.Grab = false;
        h.Share = shared;
        h.Parcel = (shared ? CotFoot : TentFoot) + Vector2.Up * 45;
    }

    private void ConfirmHearth(HearthScene h, CampaignRun run)
    {
        if (h.Offer is { } q)
        {
            if (h.Share is not bool share || h.Grab) return;
            if (!run.ShareSideHearth(q, share)) { CloseHearth(); return; }
            h.Offer = null;
            h.Last = run.World.EmberFor(q.Hero)?.Stage;
            h.Sent = _time;
            GameAudio.Play(share ? "bong_001" : "handleCoins1", -6f, 90);
            return;
        }
        if (run.World.EmberFor(run.HeroId) is { Stage: EmberStage.Riding } e)
        {
            if (h.Waiting) run.Time.Resume();
            else if (run.WaitForEmber(e)) h.Waiting = true;
            else Toast(Loc.T("지금은 여기서 기다릴 수 없다. 길을 떠나도 소식은 남는다."));
            return;
        }
        EndArchive();
    }

    // Keep the held parcel under the cursor while the court turns. After
    // release, both the bundle and its hit area follow the projected stop.
    private Vector2 HeldParcel(HearthScene h) => !h.Grab && h.Share is bool share
        ? YardScreen(share ? CotFoot : TentFoot) + Vector2.Up * 45 : h.Parcel;

    private void PullParcel(HearthScene h, Vector2 p)
    {
        Vector2 tent = YardScreen(TentFoot), cot = YardScreen(CotFoot);
        h.Parcel = new Vector2(Mathf.Clamp(p.X, tent.X, cot.X), Mathf.Clamp(p.Y + 8, 114, 158));
        h.Share = p.X < tent.X + 63 ? false : p.X > cot.X - 63 ? true : null;
        QueueRedraw();
    }

    private bool HearthPointer(ArchiveScene g, HearthScene h, InputEventMouse mouse)
    {
        if (_run is { } active)
        {
            if (h.Bird is { } b) return SwallowPointer(g, h, b, active, mouse);
            if (h.HasBird && mouse is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
                && (h.Fold.HasPoint(mouse.Position) || h.Knot.HasPoint(mouse.Position))) return FoldSwallow(h, active);
        }
        Vector2 p = mouse.Position;
        if (h.Grab && mouse is InputEventMouseMotion motion)
        {
            PullParcel(h, p);
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0) h.Grab = false;
            return true;
        }
        if (mouse is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return true;
        if (!click.Pressed)
        {
            if (h.Grab)
            {
                h.Grab = false;
                PullParcel(h, p);
                if (h.Share is bool share) AimParcel(h, share);
                else h.Parcel = ParcelRest;
            }
            return true;
        }
        if (g.Confirm.HasPoint(p) && _run is { } run) ConfirmHearth(h, run);
        else if (h.Offer != null)
        {
            if ((HeldParcel(h) - Vector2.Down * 10).DistanceTo(p) < 25)
            {
                h.Parcel = HeldParcel(h);
                h.Grab = true;
            }
            else if (g.Left.HasPoint(p)) AimParcel(h, false);
            else if (g.Right.HasPoint(p)) AimParcel(h, true);
        }
        return true;
    }
}
