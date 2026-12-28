using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct TravellerFigure(int Id, Vector2 Feet, ImageTexture Sheet,
        Rect2 Frame, bool Left, bool Rear, Vector2 Pack, bool Waiting)
    {
        public Vector2 Hand => new(Left ? -8 : 8, -12);
    }

    private TravellerFigure? _shownTraveller;

    private TravellerFigure? TravellerPose()
    {
        if (_run is not { } run) return null;
        // The same actor is staged here on inland and tidal roads. Ordinary
        // road traffic has its own renderer, which omits the shore.
        if (OnWay)
        {
            if (MarchArmy != null || _roadRiders is not [{ Shared: true } rider, ..]
                || !StillOnThisRoad(rider, run.World)) return null;
            Vector2 feet = RoadRiderFeet(rider, run.World);
            if (!InView(feet, 36f)) return null;
            bool signalling = _tideFork != null && rider.Progress(run.World) is >= .36f and <= .46f
                && CanChooseStones && run.World.FloodAhead(run.Hero!);
            return Figure(rider.Person.Id, feet, RoadRiderPose(run.World, rider), signalling);
        }
        if (_traveller is not { Visible: true } walk || !InView(walk.Feet, 36f)) return null;
        var last = _shownTraveller is { } old && old.Id == walk.Id ? old : default;
        // During the invitation the traveller turns back on the same step.
        // Only the pose changes. The real post still requires walking there.
        bool inviting = walk.Invitation > 0f;
        var direction = FieldScreenDirection(inviting ? walk.Feet.DirectionTo(_hero) : walk.Heading);
        var (left, rear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, last.Left, last.Rear);
        bool moving = walk.Moving && !walk.Waiting && !inviting && !UiFx.Still;
        var pose = new RoadPose(direction, left, rear, walk.Stride, moving);
        return Figure(walk.Id, walk.Feet, pose, inviting || walk.Waiting);

        TravellerFigure? Figure(int id, Vector2 feet, RoadPose gait, bool waiting)
        {
            if (run.World.CharacterById(id) is not { IsAlive: true } person) return null;
            var (sheet, frame) = RoadWalkerArt(run.World, person, gait);
            if (sheet == null) return null;
            // The bundle rides on the trailing shoulder. Seen from behind, the
            // strap crosses the coat instead of passing behind the sleeve.
            float bob = gait.Moving && !GameOptions.LowGraphics ? .7f * Mathf.Sin(gait.Walked * Mathf.Tau / 24f) : 0f;
            float side = gait.Rear ? 5f : 8f;
            return new TravellerFigure(id, feet, sheet, frame, gait.Left, gait.Rear,
                new Vector2(gait.Left ? side : -side, -10f + bob), waiting);
        }
    }

    private void StageTraveller(TownSpatialView view, Color tint)
    {
        _shownTraveller = TravellerPose();
        if (_shownTraveller is not { } figure) return;
        view.AddContact(figure.Feet, field: true, scale: PersonScale);
        int first = view.StreetSpriteCount;
        view.AddSprite(figure.Sheet, figure.Frame, figure.Feet, PersonSpriteOffset,
            tint.Lerp(Colors.White, .32f), figure.Left, pixelSize: PersonScale);
        view.ShowTravellerBundle(TravellerSilk, BundleFrame, figure.Feet, figure.Pack, figure.Left, figure.Rear);
        if (figure.Waiting) view.ShowSalute(TravellerSilk, HandFrame, figure.Feet, figure.Hand, figure.Left);
        if (_openingLandscape != null) _openingTravellerSlots = (first, view.StreetSpriteCount);
    }

    private void OrderTraveller(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive) return;
        _shownTraveller = TravellerPose();
        if (_shownTraveller is not { } figure) return;
        order.Add((FieldDepth(figure.Feet), () =>
        {
            var at = figure.Feet - _camera;
            WorldContactShadow.Draw(this, at, PersonScale);
            Rect2 Source(Rect2 r) => figure.Left
                ? new Rect2(r.End.X, r.Position.Y, -r.Size.X, r.Size.Y) : r;
            void Silk(Rect2 frame, Vector2 offset) => DrawTextureRectRegion(TravellerSilk,
                new Rect2((at + offset - frame.Size * .5f).Round(), frame.Size), Source(frame));
            if (!figure.Rear) Silk(BundleFrame, figure.Pack);
            DrawTextureRectRegion(figure.Sheet, PersonDestination(at), Source(figure.Frame));
            if (figure.Rear) Silk(BundleFrame, figure.Pack);
            if (figure.Waiting) Silk(HandFrame, figure.Hand);
        }));
    }

    private bool HitsTraveller(Vector2 screen) => !OnWay && _traveller is { Visible: true } walk
        && HitsShownTraveller(screen, walk.Id, walk.Feet);

    private bool HitsShownTraveller(Vector2 screen, int id, Vector2 feet)
    {
        if (_shownTraveller is not { } figure || id != figure.Id || feet != figure.Feet
            || _paintedWorldTick < 0 || _postcardFrame
            || screen.Y < (JourneyHeader ? WayHeaderHeight : FieldHeaderHeight)
            || _captionClockBounds.HasPoint(screen) || FieldActionOverlaps(new Rect2(screen, Vector2.One))
            || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)) return false;
        Vector2 body = new Vector2(22, 33) * PersonScale, centre = Vector2.Up * (16.5f * PersonScale);
        if (SearchHit(screen, FieldCommanderPose.Feet, body, centre)) return false;
        return SearchHit(screen, figure.Feet, body, centre)
            || SilkHit(BundleFrame, figure.Pack) || figure.Waiting && SilkHit(HandFrame, figure.Hand);

        // Sample the same cloth silhouette in both views, without a GPU readback.
        bool SilkHit(Rect2 frame, Vector2 offset)
        {
            Vector2 pixel;
            if (SpatialActive)
            {
                if (!_spatial!.TrySpritePixel(screen, figure.Feet, frame.Size, offset, out pixel, out _)) return false;
            }
            else pixel = screen - (figure.Feet - _camera + offset - frame.Size * .5f).Round();
            if (!new Rect2(Vector2.Zero, frame.Size).HasPoint(pixel)) return false;
            int x = figure.Left ? (int)frame.End.X - 1 - (int)pixel.X : (int)frame.Position.X + (int)pixel.X;
            return TravellerDots[(int)frame.Position.Y + (int)pixel.Y][x] != '.';
        }
    }

    // Knotted indigo wrapping with a saffron cord. At the post the free
    // hand rises above the cuff, legible even with motion reduced.
    private static readonly Rect2 BundleFrame = new(0, 0, 12, 14);
    private static readonly Rect2 HandFrame = new(0, 14, 12, 10);
    private static readonly string[] TravellerDots =
    [
        "..kk...kk...",
        ".kgtk.khgk..",
        "..kaghgak...",
        "...kkgak....",
        "..khttcgkk..",
        ".khttccaghk.",
        "kttcccscgack",
        "ktcccssagcck",
        "kchhssagccsk",
        "kcctcagcsssk",
        ".kscagcssbk.",
        ".kbagssbbbk.",
        "..kbbbbbkk..",
        "...kkkkk....",
        "........kkk.",
        ".......khhgk",
        "......kghkk.",
        ".....kagak..",
        "...kkhtsk...",
        "..ktccsk....",
        ".kctssk.....",
        "kssbbk......",
        "kbkkk.......",
        ".k..........",
    ];
    private static ImageTexture? _travellerSilk;
    private static ImageTexture TravellerSilk => _travellerSilk ??= PaintTravellerSilk();

    // Leave the lantern hand free when meeting again at the destination.
    internal static void ShowTravelPack(TownSpatialView? view, CanvasItem canvas, Vector2 feet, bool lampLeft)
    {
        var offset = new Vector2(lampLeft ? 8 : -8, -10);
        if (view != null) view.ShowTravellerBundle(TravellerSilk, BundleFrame, feet, offset, !lampLeft, true);
        else
        {
            var rect = new Rect2((feet + offset - BundleFrame.Size / 2).Round(), BundleFrame.Size);
            if (!lampLeft) rect.Size = new Vector2(-rect.Size.X, rect.Size.Y);
            canvas.DrawTextureRectRegion(TravellerSilk, rect, BundleFrame);
        }
    }

    private static ImageTexture PaintTravellerSilk()
    {
        const string ink = "kbsctagh";
        Color[] colors = [new("#1c1728"), new("#192945"), new("#165786"),
            new("#08aeaf"), new("#6df4e8"), new("#c16930"), new("#ffbf5c"), new("#fff7c5")];
        using var image = Image.CreateEmpty(TravellerDots[0].Length, TravellerDots.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < TravellerDots.Length; y++)
        for (int x = 0; x < TravellerDots[y].Length; x++)
            if (TravellerDots[y][x] != '.') image.SetPixel(x, y, colors[ink.IndexOf(TravellerDots[y][x])]);
        return ImageTexture.CreateFromImage(image);
    }
}

internal sealed partial class TownSpatialView
{
    internal void ShowTravellerBundle(Texture2D sheet, Rect2 source, Vector2 feet, Vector2 offset, bool left, bool rear)
    {
        var shoulder = SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Z * (rear ? .25f : -.25f);
        AddBillboard(sheet, source, shoulder, offset, Colors.White, left, false);
    }
}
