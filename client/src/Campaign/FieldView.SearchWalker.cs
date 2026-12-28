using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static ImageTexture? _searchProbe;

    private readonly record struct SearchFigure(int Id, Vector2 Feet, ImageTexture Sheet, Rect2 Body,
        bool Left, bool Rear, bool LampLeft, Vector2 Lamp, bool Working, Rect2 ProbeFrame)
    {
        public Vector2 Probe => ProbeOffset(Left);
    }

    private (ImageTexture? Sheet, Rect2 Frame) SearchWalkerArt(CampaignWorld world, int key, RoadPose pose)
    {
        if (key >= 0) return world.CharacterById(key) is { IsAlive: true } person
            ? RoadWalkerArt(world, person, pose) : default;
        if (!SearchNeighbour.TryRead(key, out var neighbour) || _sprites == null
            || neighbour.Look >= _sprites.FolkLooks.Count) return default;
        var culture = world.RegionData(OnWay ? _wayFrom : _region).Culture;
        var look = _sprites.FolkLooks[neighbour.Look];
        return RoadFolkFrame(culture, look.Id, pose.Rear, pose.Walked, neighbour.Serial, look.Sex == "female", pose.Moving);
    }

    // The gate and the travelling party share the same hands, gait and lantern.
    private SearchFigure? SearchWalkerFigure()
    {
        var walker = _searchWalker;
        if (!OnWay && _searchLead is { } lead)
            walker = (lead.Id, lead.Feet, lead.Heading, lead.Moving, lead.Walked, false);
        if (walker == null && SearcherInsideGate() is { } hand)
            walker = (hand.Id, hand.Feet, hand.Heading, false, 0, false);
        if (walker is not { } actor || !InView(actor.Feet, 36f) || _run is not { } run) return null;

        var direction = FieldScreenDirection(actor.Facing);
        var last = _shownSearchLead is { } shown && shown.Id == actor.Id ? shown : default;
        var (left, rear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y,
            last.Left, last.Rear);
        bool moving = actor.Moving && !actor.AtSite && !UiFx.Still;
        var pose = new RoadPose(direction, left, rear, actor.Walked, moving);
        var (sheet, frame) = SearchWalkerArt(run.World, actor.Id, pose);
        if (sheet == null) return null;

        // Keep the pennant from the town search party. At the wreckage the
        // bearer takes it in the other hand to lift scraps with the hook.
        bool lampLeft = actor.AtSite ? !left : left;
        bool working = actor.AtSite;
        var hero = FieldCommanderPose.Feet;
        if (hero.DistanceSquaredTo(actor.Feet) < 40 * 40)
        {
            // On a tight bend or after an orbit, keep both tools off the
            // commander's boots. Put the hook down if there is no room.
            var boots = FieldPoint(hero, -_camera);
            if (SearchHit(boots, actor.Feet, new Vector2(20, 28), new Vector2(lampLeft ? -9 : 9, -12)))
                lampLeft = !lampLeft;
            working = working && lampLeft != left
                && !SearchHit(boots, actor.Feet, new Vector2(20, 16), new Vector2(left ? -9 : 9, -6));
        }
        bool turned = false;
        float lift = 0f;
        if (!OnWay && _searchLead is { Homeward: true } greeting)
        {
            // Offer the light in the outside hand, leaving both faces
            // clear in projection even when the player orbits the road.
            bool crossing = WalkingSearchHome && actor.Feet.DistanceSquaredTo(_gate) < 39 * 39;
            if (greeting.Walked == 0 || crossing)
                lampLeft = FieldPoint(actor.Feet, -_camera).X < FieldPoint(hero, -_camera).X;
            turned = crossing && lampLeft != left;
            lift = greeting.Lift;
        }
        var lamp = TownView.SearchLampGrip(turned) + new Vector2(1.5f, -6f) * lift;
        if (lampLeft) lamp.X = -lamp.X;
        if (moving && !GameOptions.LowGraphics) lamp.Y += .65f * Mathf.Sin(actor.Walked * Mathf.Tau / 24f);
        return new SearchFigure(actor.Id, actor.Feet, sheet, frame, left, rear, lampLeft, lamp, working,
            working ? SearchProbeFrame() : default);
    }

    private void SearchWalkerHands(SearchFigure figure, TownSpatialView? view)
    {
        var lamp = TownSpatialView.PorterTexture(grain: false, lead: true);
        ShowSearchHand(view, figure.Feet, lamp, new Rect2(Vector2.Zero, lamp.GetSize()), figure.Lamp, figure.LampLeft);
        if (figure.Working) ShowSearchProbe(view, figure.Feet, figure.Left, figure.ProbeFrame);
    }

    private static Vector2 ProbeOffset(bool left) => new(left ? -9 : 9, -6);

    private Rect2 SearchProbeFrame()
    {
        int lift = UiFx.Still || GameOptions.LowGraphics ? 2 : Mathf.RoundToInt(1f + Mathf.Sin(_time * 3f));
        return new Rect2(16 * lift, 0, 16, 12);
    }

    private void ShowSearchProbe(TownSpatialView? view, Vector2 feet, bool left, Rect2? frame = null) =>
        ShowSearchHand(view, feet, _searchProbe ??= PaintSearchProbe(), frame ?? SearchProbeFrame(), ProbeOffset(left), left);

    private void ShowSearchHand(TownSpatialView? view, Vector2 feet, Texture2D sheet, Rect2 frame, Vector2 offset, bool left)
    {
        if (view != null)
        {
            view.ShowSalute(sheet, frame, feet, offset, left);
            return;
        }
        var corner = (feet - _camera + offset - frame.Size * .5f).Round();
        var dest = new Rect2(corner, frame.Size);
        if (left) frame = new Rect2(frame.End.X, frame.Position.Y, -frame.Size.X, frame.Size.Y);
        DrawTextureRectRegion(sheet, dest, frame);
    }

    private bool HitsSearchWalker(Vector2 screen)
    {
        if (_searchWalker is not { } walker || _shownSearchLead is not { } figure
            || walker.Id != figure.Id) return false;
        return HitsSearchFigure(screen, figure);
    }

    private bool SearchHit(Vector2 screen, Vector2 feet, Vector2 size, Vector2 offset) => SpatialActive
        ? _spatial!.TrySpritePixel(screen, feet, size, offset, out _, out _)
        : new Rect2((feet - _camera + offset - size * .5f).Round(), size).HasPoint(screen);

    // Three poses pivot around the cuff. The iron point catches a torn strip
    // of the fallen standard, then lowers it again without moving the feet.
    private static ImageTexture PaintSearchProbe()
    {
        using var sheet = Image.CreateEmpty(48, 12, false, Image.Format.Rgba8);
        Color ink = new("#251a29"), wood = new("#c18444"), gold = new("#ffcc77");
        Color red = new("#ed4732"), hem = new("#9a2630"), iron = new("#fff5cf");
        for (int lift = 0; lift < 3; lift++)
        {
            int x = 16 * lift, end = 10 - lift * 3;
            for (int i = 0; i < 15; i++)
            {
                int y = 3 + Mathf.RoundToInt((end - 3) * i / 14f);
                sheet.FillRect(new Rect2I(x + i, y - 1, 1, 3), ink);
                sheet.SetPixel(x + i, y, i < 12 ? wood : iron);
            }
            sheet.FillRect(new Rect2I(x + 2, 2, 4, 4), ink);
            sheet.FillRect(new Rect2I(x + 3, 3, 2, 2), gold);
            sheet.FillRect(new Rect2I(x + 11, end, 3, 2), hem);
            sheet.FillRect(new Rect2I(x + 12, end, 2, 1), red);
            for (int i = end + 2; i < 12; i++)
            {
                int edge = x + 12 - (i - end) / 3;
                sheet.SetPixel(edge, i, red);
                sheet.SetPixel(edge + 1, i, hem);
            }
        }
        return ImageTexture.CreateFromImage(sheet);
    }
}
