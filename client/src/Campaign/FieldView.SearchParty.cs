using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private SearchFigure? _shownSearchLead;
    private int _searchLeadSlot = -1;

    // The brightest paper sits below the pennant and outside the pole.
    private static Vector2 SearchFlame(SearchFigure figure) =>
        figure.Lamp + new Vector2(figure.LampLeft ? -2.5f : 2.5f, 4f);

    private void StageSearchParty(TownSpatialView view, CampaignWorld world, Color tint)
    {
        var previous = _shownSearchLead?.Id;
        _shownSearchLead = SearchWalkerFigure();
        if (_shownSearchLead?.Id != previous) view.RefreshFieldPicture();
        _searchLeadSlot = -1;
        if (_shownSearchLead is not { } figure)
        {
            view.HideSearchLeadGlow();
            return;
        }
        float night = FieldClock(world).Moon;
        view.AddContact(figure.Feet, field: true, scale: PersonScale);
        _searchLeadSlot = view.StreetSpriteCount;
        view.AddSprite(figure.Sheet, figure.Body, figure.Feet, PersonSpriteOffset,
            tint.Lerp(new Color("#ffdfae"), .32f + .4f * night), figure.Left, pixelSize: PersonScale);
        SearchWalkerHands(figure, view);
        view.ShowSearchLeadGlow(figure.Feet, SearchFlame(figure), night);
    }

    private void OrderSearchParty(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive) return;
        _searchLeadSlot = -1;
        var world = _run!.World;
        _shownSearchLead = SearchWalkerFigure();
        if (_shownSearchLead is not { } figure) return;
        order.Add((FieldDepth(figure.Feet), () =>
        {
            Vector2 at = figure.Feet - _camera;
            WorldContactShadow.Draw(this, at, PersonScale);
            if (!GameOptions.LowGraphics)
                DrawFieldGlow(at + SearchFlame(figure), 12f, new Color(1f, .55f, .14f, .22f + .2f * FieldClock(world).Moon));
            var frame = figure.Body;
            if (figure.Left) frame = new Rect2(frame.End.X, frame.Position.Y, -frame.Size.X, frame.Size.Y);
            DrawTextureRectRegion(figure.Sheet, PersonDestination(at), frame);
            SearchWalkerHands(figure, null);
        }));
    }

    private bool HitsSearchLead(Vector2 at)
    {
        return !OnWay && _searchLead is { } lead && _shownSearchLead is { } figure
            && lead.Id == figure.Id && HitsSearchFigure(at, figure);
    }

    private bool HitsSearchFigure(Vector2 at, SearchFigure figure)
    {
        if (_paintedWorldTick < 0 || _postcardFrame || at.Y < (JourneyHeader ? WayHeaderHeight : FieldHeaderHeight)
            || _captionClockBounds.HasPoint(at) || FieldActionOverlaps(new Rect2(at, Vector2.One))) return false;
        if (SpatialActive)
            return !_spatialDirty && !_spatial!.OrbitDragging && _spatial.HitsSearchBearer(at, _searchLeadSlot, figure.Working);
        if (_searchLeadSlot != -1 || _run?.Hero is not { } hero) return false;

        var lamp = TownSpatialView.PorterTexture(false, true);
        var silk = FlatRallyBounds(figure.Feet, lamp.GetSize(), figure.Lamp);
        if (!TownSpatialView.FlatSearchInk(at, lamp, new Rect2(Vector2.Zero, silk.Size), silk, figure.LampLeft)
            && !TownSpatialView.FlatSearchInk(at, figure.Sheet, figure.Body,
                PersonDestination(figure.Feet - _camera), figure.Left)
            && !(figure.Working && _searchProbe != null && TownSpatialView.FlatSearchInk(at, _searchProbe, figure.ProbeFrame,
                FlatRallyBounds(figure.Feet, figure.ProbeFrame.Size, figure.Probe), figure.Left))) return false;
        if (ColumnCartFeet is { } cart && cart.Y > figure.Feet.Y && HitsWreck(at)) return false;

        // The flat company draws in order of foot Y, with the commander
        // winning ties. A gap between sleeves still shows the lantern.
        var leader = FieldCommanderPose;
        if (Covers(hero, leader.Feet, leader.Walked, leader.Moving, _faceLeft, _faceRear)) return false;
        int slot = 0;
        foreach (var follower in _visualFollowers)
        {
            var motion = _followerMotion[++slot];
            if (motion.Gait.Person == follower.Id && _flatFollowerFacings[slot].Facing is { } facing
                && Covers(follower, motion.Feet, motion.Gait.Phase, motion.Gait.Moving, facing.Left, facing.Rear))
                return false;
        }
        return true;

        bool Covers(Character person, Vector2 feet, float walked, bool moving, bool left, bool rear)
        {
            if (feet.Y + (person == hero ? .1f : 0f) < figure.Feet.Y) return false;
            var front = PersonDestination(feet - _camera);
            if (!front.HasPoint(at)) return false;
            var (sheet, frame) = FieldPersonArt(_run!.World, person.Culture, person, walked, moving, rear);
            return sheet != null && TownSpatialView.FlatSearchInk(at, sheet, frame, front, left);
        }
    }
}

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _searchLeadGlow;

    internal void HideSearchLeadGlow() => _searchLeadGlow?.Hide();

    internal void ShowSearchLeadGlow(Vector2 feet, Vector2 flame, float night)
    {
        if (GameOptions.LowGraphics)
        {
            HideSearchLeadGlow();
            return;
        }
        if (_searchLeadGlow == null)
        {
            _searchLeadGlow = new MeshInstance3D
            {
                Mesh = new QuadMesh
                {
                    Size = Vector2.One * 26f,
                    Material = WatchGlow(.33f, BaseMaterial3D.BillboardModeEnum.Enabled),
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _viewport.AddChild(_searchLeadGlow);
        }
        var axes = _camera.GlobalTransform.Basis;
        _searchLeadGlow.Position = SpriteOrigin(feet) + axes.X * flame.X - axes.Y * flame.Y + axes.Z * .3f;
        _searchLeadGlow.Scale = Vector3.One * (.75f + .45f * night);
        _searchLeadGlow.Show();
    }

    internal bool HitsSearchBearer(Vector2 at, int body, bool working) =>
        HitsFieldParty(at, body, body + (working ? 3 : 2), exactGate: SurveyedGate != null);

    // Test the actual staged frames, including a searcher's nearer hand
    // or the returning guard file around the standard.
    internal bool HitsFieldParty(Vector2 at, int first, int end, bool exactGate = false)
    {
        if (first < 0 || end <= first || end > _visibleBillboards || !new Rect2(Vector2.Zero, RenderSize).HasPoint(at))
            return false;
        var (pixel, camera, ray) = StreetRay(at);
        for (int i = end - 1; i >= first; i--)
        {
            var sprite = _billboards[i];
            float depth = (camera.Origin - sprite.Feet).Dot(camera.Basis.Z);
            if (depth <= CameraNear || depth >= CameraFar) continue;
            Vector3 gap = camera.Origin + ray * depth - sprite.Feet;
            var point = new Vector2(gap.Dot(camera.Basis.X), -gap.Dot(camera.Basis.Y)) / sprite.PixelSize;
            if (!StreetInk(sprite, point - sprite.Offset + sprite.Source.Size * .5f)) continue;
            if (!FieldCartObscured(camera, ray, pixel, depth, exactGate) && !FieldWreckInFront(camera, ray, depth)) return true;
        }
        return false;
    }

    internal static bool FlatSearchInk(Vector2 at, Texture2D sheet, Rect2 frame, Rect2 bounds, bool left)
    {
        if (!bounds.HasPoint(at)) return false;
        var pixel = (at - bounds.Position) * frame.Size / bounds.Size;
        if (left) pixel.X = frame.Size.X - 1 - (int)pixel.X;
        var mask = DeliveryMasks.GetValue(sheet, static texture =>
        {
            using var image = texture.GetImage();
            var bits = new Bitmap();
            bits.CreateFromImageAlpha(image, BillboardAlphaThreshold);
            return bits;
        });
        return mask.GetBitv((Vector2I)(frame.Position + pixel));
    }
}
