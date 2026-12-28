using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private struct SquareGuard
    {
        public Vector2 Feet, Heading;
        public FieldFollowerMotion.Gait Gait;
        public (bool Left, bool Rear)? Facing;
        public (Texture2D Sheet, Rect2 Source, Rect2 Body, bool Left)? Flat;
    }

    // The first infantryman holds the pennant. Use the same remaining
    // ranks (bow, infantry, infantry) and levy scale as the field escort.
    // Tighten the file between the posts. A full tile between each pair
    // would put every helmet in line with the hanging street lamps.
    private const float SquareGuardGap = Tile * .75f;
    private readonly SquareGuard[] _squareGuards = new SquareGuard[3];
    private readonly List<Vector2> _squareTrack = new(42);
    private int _squareRanks, _squareSegment;
    private PatrolWalk? _squareLeader;
    private Vector2 _lastStandard;
    private UnitType? _squareBow;

    private void PrepareSquareUnits(CampaignRun run, ContentId culture)
    {
        if (_watchVanguard?.Culture == culture) return;
        (_watchVanguard, _squareBow) = run.RallyUnits(_region);
        _watchBearerFacing = null;
    }

    private void UpdateSquareGuards()
    {
        if (_vanguard is not { } lead || _streetTrip?.Watch is not { } offer || IsMarketGuide || Building || Inside)
        {
            _squareLeader = null;
            _squareRanks = 0;
            return;
        }
        if (_squareLeader != lead)
        {
            // Accepting a walk or resuming after a stop replaces the walk
            // object at the same stone. Keep the rear file on its own feet.
            if (_squareLeader == null || lead.Points.Length == 1 || lead.Points[0] != _lastStandard)
            {
                _lastStandard = lead.Points[0];
                MusterSquareGuards(Math.Clamp(offer.Guards / 5 - 1, 0, _squareGuards.Length));
            }
            _squareLeader = lead;
            _squareSegment = 0;
        }
        if (_squareRanks == 0) return;
        if (_outboundRoad?.Watch != null && _lastStandard != lead.Feet)
        {
            FieldFollowerMotion.RecordRoadStep(_squareTrack, lead.Points, _squareSegment, lead.Segment,
                _lastStandard, lead.Feet, static (a, b) => a.DistanceTo(b));
            _squareSegment = lead.Segment;
            _lastStandard = lead.Feet;
        }
        for (int i = 0; i < _squareRanks; ++i)
        {
            ref var guard = ref _squareGuards[i];
            var (feet, segment) = FieldFollowerMotion.Sample(lead.Feet, _squareTrack, (i + 1) * SquareGuardGap,
                static (a, b) => a.DistanceTo(b), static (a, b, t) => a.Lerp(b, t));
            guard.Gait.Update(i, feet.X, feet.Y);
            guard.Feet = feet;
            guard.Heading = (_outboundRoad?.Watch == null ? _hero
                : segment == 0 ? lead.Feet : _squareTrack[segment - 1]) - feet;
        }
    }

    private void MusterSquareGuards(int count)
    {
        _squareTrack.Clear();
        _squareRanks = 0;
        Array.Clear(_squareGuards);
        if (_plan == null || _watchSearch is not { } square || _run is not { } run) return;
        // The flat street may draw the back rank before the bearer.
        PrepareSquareUnits(run, run.World.RegionData(_region).Culture);
        if (_watchVanguard == null) return;
        // Form up once, preferably on the stones between the standard
        // and the square. A turn of the camera cannot swap these posts.
        Vector2 stop = TileCentre(square), best = default;
        float bestScore = float.NegativeInfinity;
        foreach (var (dx, dy) in Steps)
        {
            Vector2 step = new Vector2(dx, dy) * SquareGuardGap;
            float toward = _lastStandard.DirectionTo(stop).Dot(step.Normalized());
            if (toward < -.1f) continue;
            int depth = 0;
            while (depth < count)
            {
                Vector2 at = _lastStandard + step * (depth + 1);
                if (!ClearPost(at) || !ClearOfResidents(at)
                    || stop.DistanceSquaredTo(at) < 12 * 12 || _secondTrader?.Feet.DistanceSquaredTo(at) < 18 * 18
                    || _deliveryAt?.DistanceSquaredTo(at) < 18 * 18) break;
                depth++;
            }
            float score = depth + toward * 1.5f;
            if (depth == 0 || score <= bestScore) continue;
            bestScore = score;
            best = step;
            _squareRanks = depth;
        }
        // Keep the first corner, even when the opening stride is shorter than one tile.
        for (int i = 0; i <= _squareRanks; ++i) _squareTrack.Add(_lastStandard + best * i);
    }

    private bool VisibleRank(Vector2 feet) => _vanguard is { } lead
        && lead.Feet.DistanceSquaredTo(_hero) >= 13 * 13 && feet.DistanceSquaredTo(_hero) >= 9 * 9
        && CompanyGround(feet);

    private void OrderSquareGuards(List<(float Y, int Kind, int Index)> order)
    {
        for (int i = 0; i < _squareRanks; ++i)
        {
            ref var guard = ref _squareGuards[i];
            guard.Flat = null;
            if (VisibleRank(guard.Feet)) order.Add((guard.Feet.Y, 16, i));
        }
    }

    private void DrawFlatSquareGuard(Node2D canvas, int index)
    {
        if (_sprites == null || _watchVanguard == null) return;
        ref var guard = ref _squareGuards[index];
        var (left, rear) = ProjectedFacing(guard.Heading, false, ref guard.Facing);
        var unit = (index == 0 ? _squareBow ?? _watchVanguard : _watchVanguard).Id;
        var directional = _sprites.ForDirectionalUnit(unit, rear);
        var sheet = directional ?? _sprites.ForUnit(unit);
        if (sheet == null) return;
        int pose = guard.Gait.Moving && !UiFx.Still
            ? UnitSprites.WalkFrame(guard.Gait.Phase, directional != null, phaseOffset: index + 1) : 0;
        var source = _sprites.FrameRect(pose, sheet, index + 1);
        Vector2 size = Vector2.One * SpriteSize;
        var body = new Rect2((guard.Feet + PersonSpriteOffset * PersonScale - size * .5f).Round(), size);
        guard.Flat = (sheet, source, body, left);
        WorldContactShadow.Draw(canvas, guard.Feet, PersonScale);
        if (left) source = new Rect2(source.End.X, source.Position.Y, -source.Size.X, source.Size.Y);
        canvas.DrawTextureRectRegion(sheet, body, source);
    }

    private bool FlatSquareGuardAt(Vector2 point)
    {
        for (int i = 0; i < _squareRanks; ++i)
        {
            ref var guard = ref _squareGuards[i];
            if (guard.Flat is not { } drawn || !drawn.Body.HasPoint(point)) continue;
            var pixel = (point - drawn.Body.Position) * drawn.Source.Size / drawn.Body.Size;
            if (FlatGearInk(drawn.Sheet, drawn.Source, pixel, drawn.Left)
                && FlatGearVisible(guard.Feet.Y, point, _world!.Position + point * _zoom)) return true;
        }
        return false;
    }

    private void StageSquareGuards(TownSpatialView view, Color tint)
    {
        // In an unbroken street view the rest of this file is already
        // on duty at the cart. Keep the standard itself as the guide.
        if (GateEscortStaged) return;
        for (int i = 0; i < _squareRanks; ++i)
        {
            ref var guard = ref _squareGuards[i];
            if (!VisibleRank(guard.Feet) || CoversConversation(view, guard.Feet)) continue;
            var (left, rear) = ProjectedFacing(view.FieldDirection(guard.Heading), false, ref guard.Facing);
            var unit = (i == 0 ? _squareBow ?? _watchVanguard : _watchVanguard)!.Id;
            DrawCompanySprite(null, guard.Feet, unit, i + 1, left, rear, guard.Gait.Moving, view, null, tint,
                walked: guard.Gait.Phase);
        }
    }
}
