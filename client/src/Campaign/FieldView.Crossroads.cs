using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Personal travel signs only walk to a milestone. The barracks departure
    // uses separate, explicitly labelled march orders on the same branches.
    private sealed class RoadSign(Exit exit, Vector2[] lane)
    {
        internal readonly Exit Exit = exit;
        internal readonly Vector2[] Lane = lane;
        internal Rect2 Bounds;
        internal Vector2 Foot, Outward;
        internal string Title = "", Fare = "";
        internal string? Report;
        internal bool AtEdge;
        internal bool Closed;
        internal Army? Quarry;
        internal string? Pursuit;
        internal Rect2 PursuitBounds;
        internal Vector2 Size;
    }

    private readonly List<RoadSign> _roadSigns = new();
    private (int Tick, int Hero, string Language, int MissionStop)? _pricedSigns;
    private RoadSign? _pointedRoad, _missionSign, _foxSign;
    private bool _surveyRoads;
    private StyleBoxFlat? _signInk, _signGlow, _signSeal;

    private void ClearCrossroads()
    {
        _surveyRoads = false;
        _pointedRoad = null;
        _missionSign = _foxSign = null;
        _pricedSigns = null;
        ReturnSign = null;
        _postedSortie = null;
        _roadSigns.Clear();
    }

    private bool AtCrossroads => TownWalkAllowed && AtJunction;
    private bool AtJunction => !_followingSwallow && _walkTo == null
        && (!_moving || SortieProgress.HasValue)
        && !_followingCarp && !_walkingWithGuide && _gateGuide == null
        && _hero.DistanceSquaredTo(_gate) <= 54f * 54f && _roads.Count == _exits.Count;

    // Keep the view still when opening a sheet, including the camera settings.
    private void CheckCrossroads()
    {
        if (!AcceptsWorldInput) { _pointedRoad = null; return; }
        if (ChoosingSortie) { CheckSortieRoads(); return; }
        if (_postedSortie != null) ClearCrossroads();
        SurveyCrossroads(AtCrossroads);
        _pointedRoad = _surveyRoads ? PointedSign(GetLocalMousePosition()) : null;
    }

    private void SurveyCrossroads(bool atJunction)
    {
        _surveyRoads = atJunction
            // A ruler commanding the local watch has no personal fare.
            // Do not label every road closed over the returning party.
            && _run!.Hero is { Army: < 0 } leader
            && (leader.Post is not (CharacterPost.Ruler or CharacterPost.Governor) || _run.World.MayTravel(leader));
        if (!_surveyRoads)
        {
            _pointedRoad = null;
            return;
        }

        CampaignRun run = _run!;
        Character hero = run.Hero!;
        // Accepting an errand or changing a detour need not advance the clock.
        int next = run.CurrentMissionTrail() is { } trail && trail.From == _region ? trail.Next : -1;
        var key = (run.World.Tick, hero.Id, Loc.Language, next);
        if (_pricedSigns != key)
        {
            _pricedSigns = key;
            _missionSign = _foxSign = null;
            bool market = run.World.HourOfDay is >= 6 and < 18
                && run.World.RecentMarketDelivery(hero, _region) is { Working: false };
            for (int i = 0; i < _exits.Count; i++)
            {
                Exit exit = _exits[i];
                if (run.Explorer?.Regions[exit.Region] == RegionKnowledge.Unknown) continue;
                RoadSign? sign = SignFor(exit);
                if (sign == null)
                {
                    sign = new RoadSign(exit, BranchLane(i));
                    _roadSigns.Add(sign);
                }
                sign.Title = run.RegionName(exit.Region);
                var quote = run.World.QuoteRoadDeparture(hero, exit.Region, initialClaim: run.AwaitingInitialClaim);
                sign.Closed = !quote.HasValue;
                if (!sign.Closed && next == exit.Region)
                {
                    _missionSign = sign;
                    sign.Title = MissionSeal.Title(sign.Title);
                }
                sign.Fare = quote is { } ride ? RoadFare(ride)
                    : Loc.IsEnglish ? "Passage closed" : "통행 불가";
                // Only one fox waits outside the gate. Prefer the player's errand.
                if (market && (_foxSign == null || sign == _missionSign)
                    && run.World.FoxWaitsAt(hero, exit.Region)) _foxSign = sign;
                float gutter = sign == _missionSign ? MissionSeal.Gutter : 0;
                sign.Size = new Vector2(16f + Mathf.Ceil(Mathf.Max(
                    PixelFont.Title.GetStringSize(sign.Title, fontSize: 11).X + gutter,
                    PixelFont.Small.GetStringSize(sign.Fare, fontSize: 9).X)), 30f);
            }
        }
        _surveyRoads = _roadSigns.Count > 0;
    }

    private RoadSign? SignFor(Exit exit)
    {
        foreach (RoadSign sign in _roadSigns)
            if (sign.Exit == exit) return sign;
        return null;
    }

    private bool CrowdsAnotherSign(Rect2 safe, Vector2 anchor)
    {
        foreach (RoadSign other in _roadSigns)
            if (other.Bounds.HasArea() && (other.Bounds.Intersects(safe)
                || other.Bounds.Grow(6).HasPoint(anchor) || safe.HasPoint(other.Foot)
                || _postedSortie != null && !other.AtEdge && other.Foot.DistanceSquaredTo(anchor) < 12f * 12f))
                return true;
        return false;
    }

    internal static string RoadFare(RoadDepartureQuote ride)
    {
        int silver = ride.RationSilver + ride.GateSilver;
        string time = RoadDuration(ride);
        return silver == 0 ? time : time + (Loc.IsEnglish ? $"  ·  {silver} silver" : $"  ·  은 {silver}");
    }

    private const float PersonalPostRadius = 9f;

    private RoadSign? PointedSign(Vector2 position)
    {
        if (!_surveyRoads || _postcardFrame || !AcceptsWorldInput) return null;
        foreach (RoadSign sign in _roadSigns)
        {
            // Only the painted arrow is actionable, never the rest of the trail.
            float radius = _postedSortie == null ? PersonalPostRadius : 6f;
            if (sign.Bounds.HasArea() && (sign.Bounds.HasPoint(position)
                || !sign.AtEdge && sign.Foot.DistanceSquaredTo(position) < radius * radius)) return sign;
        }
        return null;
    }

    private bool TakeRoad(RoadSign? sign, Vector2? pointer = null)
    {
        if (sign == null)
        {
            // A click in the narrow gap between a march board and its arrow
            // must neither issue an order nor start a walk away from the gate.
            if (_postedSortie == null || !_surveyRoads || _postcardFrame || !AcceptsWorldInput) return false;
            var point = pointer ?? GetLocalMousePosition();
            foreach (var post in _roadSigns)
            {
                if (!post.Bounds.HasArea()) continue;
                if (post.Bounds.Grow(4f).HasPoint(point)) return true;
                if (post.AtEdge) continue;
                var end = post.Foot.Clamp(post.Bounds.Position, post.Bounds.End);
                if (Geometry2D.GetClosestPointToSegment(point, post.Foot, end).DistanceSquaredTo(point) < 25f)
                    return true;
            }
            return false;
        }
        if (_postedSortie is { } sortie)
        {
            TakeSortieRoad(sortie.Army, sign);
            return true;
        }
        if (!TownWalkAllowed || !_exits.Contains(sign.Exit) || _run?.Hero is not { Army: < 0 }) return false;
        BeginSwallowRoad(sign.Exit.Region);
        if (_guide != null)
        {
            _surveyRoads = false;
            _pointedRoad = null;
            QueueRedraw();
        }
        return true;
    }

    private bool RoadKey(InputEventKey key)
    {
        if (!_surveyRoads || !key.Pressed || key.CtrlPressed || key.MetaPressed || key.ShiftPressed) return false;
        if (key.AltPressed && key.Keycode is >= Key.Key1 and <= Key.Key9)
        {
            int slot = (int)key.Keycode - (int)Key.Key1;
            if (slot < _roadSigns.Count && _roadSigns[slot].Bounds.HasArea())
                return key.Echo || TakeRoad(_roadSigns[slot]);
        }
        return false;
    }

    // A ledge or a blocked lane can force the walking planner to detour.
    // Once walking, light the actual itinerary in either direction.
    private Vector2[]? _litSteps;
    private Vector2[]? LitRoad
    {
        get
        {
            if (_followingSwallow || _onTownRoad) return _litSteps;
            if (!AcceptsWorldInput) return null;
            if (_surveyRoads && (_pointedRoad ?? _missionSign) is { } chosen) return chosen.Lane;
            return DepartingLane() ?? (_surveyRoads ? FirstSortieSign?.Lane : null);
        }
    }

    private void LightPlannedWalk() =>
        _litSteps = _walkTo is { } first ? [_hero, first, .. _exitSteps] : null;

    private void DrawFlatRoadRibbon(Vector2 offset)
    {
        var ribbon = LitRoad;
        if (DrawReturnTrail(null, ribbon, offset) || _postcardFrame || ribbon is not { Length: > 1 } lane) return;
        float next = 18.5f;
        for (int i = 1; i < lane.Length; i++)
        {
            Vector2 leg = lane[i] - lane[i - 1];
            float length = leg.Length();
            if (length < 0.001f) continue;
            Vector2 forward = leg / length;
            Vector2 wing = forward.Orthogonal() * 5;
            for (; next < length; next += 37f)
            {
                Vector2 point = lane[i - 1] + offset + next * forward;
                Vector2 tail = point - forward * 4;
                DrawLine(tail - wing, point, UiPalette.Void, 3f);
                DrawLine(tail + wing, point, UiPalette.Void, 3f);
                DrawLine(tail - wing, point, UiPalette.GoldHi, 1.7f);
                DrawLine(tail + wing, point, UiPalette.GoldHi, 1.7f);
            }
            next -= length;
        }
    }

    private void PaintCrossroads()
    {
        foreach (RoadSign sign in _roadSigns)
        {
            sign.Bounds = sign.PursuitBounds = default;
            sign.AtEdge = false;
        }
        if (_postcardFrame || !AcceptsWorldInput) return;
        bool sortie = _postedSortie != null;
        if (ProtectRoadCompany) ReserveSortieRanks();
        if (!_surveyRoads) return;
        _signInk ??= UiTheme.Flat(new Color("#141823e8"), new Color("#987348"), 4);
        _signGlow ??= UiTheme.Flat(new Color("#382515f8"), new Color("#ffdc86"), 4);
        _signSeal ??= UiTheme.Flat(new Color("#141823f8"), UiPalette.Vermilion, 4);
        Rect2 notice = ExitTagObstacle(_fieldNotice, GetGlobalTransformWithCanvas().AffineInverse());
        Vector2 feet = FieldPoint(_hero, -_camera);
        bool shortcuts = !sortie && Input.IsKeyPressed(Key.Alt);
        // Reserve the marked branch before the others without renumbering Alt shortcuts.
        if ((_missionSign ?? ReturnSign) is { } marked)
            LocateSign(marked, marked.Size / Scale, feet, notice);
        if (sortie)
        {
            // Give every branch a chance at its own road before using the margins.
            foreach (var post in _roadSigns)
                if (post != ReturnSign) LocateSign(post, post.Size / Scale, feet, notice);
            foreach (var post in _roadSigns)
                if (!post.Bounds.HasArea()) LocateSortieAtEdge(post, feet, notice);
        }
        for (int index = 0; index < _roadSigns.Count; index++)
        {
            RoadSign sign = _roadSigns[index];
            Vector2 size = sign.Size / Scale;
            bool mission = sign == _missionSign;
            bool returning = sign == ReturnSign;
            if ((mission || sortie) ? !sign.Bounds.HasArea() : !LocateSign(sign, size, feet, notice)) continue;
            Rect2 rect = sign.Bounds;
            _regionalPlaques.Add(rect.Grow(3f));
            bool lit = sign == _pointedRoad;
            Color brass = returning ? ReturnInk : lit ? UiPalette.GoldHi : sign.Closed ? UiPalette.Muted : new Color("#f3c57f");
            Vector2 anchor = sign.Foot;
            if (!sign.AtEdge)
            {
                Vector2 stem = anchor.Clamp(rect.Position, rect.End);
                DrawLine(stem, anchor, UiPalette.Void, 2.4f);
                DrawLine(stem, anchor, brass, 1f);
                if (sortie) DrawSortieArrow(anchor, sign.Outward, brass);
            }
            if (!sortie)
            {
                DrawCircle(anchor, 3.6f, UiPalette.Void);
                DrawArc(anchor, 3.3f, 0, Mathf.Tau, 4, brass, 1.2f);
                DrawCircle(anchor, 1.4f, brass);
            }
            DrawSetTransform(rect.Position, 0, Vector2.One / Scale);
            if (returning)
            {
                PaintReturnSign(sign, lit);
            }
            else
            {
                DrawStyleBox(lit ? _signGlow : mission ? _signSeal : _signInk, new Rect2(Vector2.Zero, sign.Size));
                float gutter = mission ? MissionSeal.Gutter : 0;
                if (mission) MissionSeal.Draw(this, new Vector2(12, 8));
                DrawString(PixelFont.Title, new Vector2(gutter, sortie ? 15 : 13), sign.Title, HorizontalAlignment.Center,
                    sign.Size.X - gutter, sortie ? UiTheme.JourneyPlaceSize : 11, lit ? UiPalette.GoldHi : UiPalette.Cream);
                DrawString(PixelFont.Small, new Vector2(0, sortie ? 29 : 25),
                    shortcuts && index < 9 ? "Alt + " + (index + 1) : sign.Fare, HorizontalAlignment.Center, sign.Size.X,
                    sortie ? SortieActionSize : 9, brass);
            }
            if (sign.Report != null)
                DrawString(PixelFont.Small, new Vector2(0, sign.Size.Y - 6f), sign.Report,
                    HorizontalAlignment.Center, sign.Size.X, SortieActionSize, UiPalette.Cream);
            DrawSetTransform(Vector2.Zero);
        }
    }

    // Sample each real branch from the outside in, so even a route turning behind the
    // town is marked on its own stretch. Lateral offsets leave the lane itself visible.
    private bool LocateSign(RoadSign sign, Vector2 size, Vector2 hero, Rect2 notice, int shoulder = 0)
    {
        Vector2[] branch = _roads[_exits.IndexOf(sign.Exit)];
        Rect2 space = new(6, FieldHeaderHeight + 4, Width - 12, Height - FieldHeaderHeight - 16);
        // The traveller's invitation accepts clicks before the road. Keep both
        // the post's hit area and the fare board clear of its measured caption.
        Rect2 blockedPosts = _travellerHint.HasArea() ? _travellerHint.Grow(PersonalPostRadius) : default;
        for (int i = branch.Length - 1; i > 0; i--)
        {
            Vector2 start = branch[i], end = branch[i - 1];
            bool extended = shoulder != 0;
            Vector2 side = (start - end).Normalized().Orthogonal() * (shoulder * 18f);
            int steps = Math.Max(1, Mathf.CeilToInt(start.DistanceTo(end) / (extended ? 6f : 13f)));
            for (int j = 0; j < steps; j++)
            {
                Vector2 at = start.Lerp(end, j / (float)steps) + side;
                Vector2 anchor = at - _camera;
                if (SpatialActive && !_spatial!.TryProjectFieldGround(at, out anchor)) continue;
                if (!space.HasPoint(anchor) || blockedPosts.HasPoint(anchor)
                    || anchor.DistanceSquaredTo(hero) < 51f * 51f) continue;
                if (_postedSortie != null && SortiePostCrowded(anchor, notice)) continue;
                // Above the gate keep the facade free, putting the board beside its post.
                bool aboveGate = anchor.Y < hero.Y && Mathf.Abs(anchor.X - hero.X) < 104f;
                for (int option = 0; option < (extended ? 13 : 4); option++)
                {
                    int direction = aboveGate ? (option + 2) % 4 : option;
                    Vector2 shift = option >= 4 ? SortieShoulder(option - 4, size) : direction switch
                    {
                        0 => new(-size.X / 2, -size.Y - 10),
                        1 => new(-size.X / 2, 10),
                        2 => new(12, -size.Y / 2),
                        _ => new(-size.X - 12, -size.Y / 2),
                    };
                    Vector2 pos = (anchor + shift).Clamp(space.Position, space.End - size);
                    Rect2 rect = new((pos * Scale).Round() / Scale, size);
                    Rect2 safe = rect.Grow(5);
                    if (safe.HasPoint(anchor) || safe.Grow(18).HasPoint(hero) || FieldActionOverlaps(safe)
                        || _captionClockBounds.Intersects(safe) || notice.Intersects(safe)
                        || _postedSortie != null && LandmarkLabelCrowded(safe)
                        || _travellerHint.Intersects(safe) || _rallyHit.Intersects(safe)
                        || CrowdsAnotherSign(safe, anchor) || SwallowOverlaps(safe)) continue;
                    if (_postedSortie != null && !ClearSortieStem(anchor, rect, notice)) continue;
                    sign.Bounds = rect;
                    sign.Foot = anchor;
                    // We sample from the edge inward. Reverse the projected
                    // tangent so the arrow points down the road out of town.
                    if (_postedSortie != null)
                        sign.Outward = SpatialActive && _spatial!.TryProjectFieldGround(at.MoveToward(end + side, 8f), out var inward)
                            ? anchor - inward : start - end;
                    return true;
                }
            }
        }
        // A passing file can occupy the entire centreline in projection.
        // Sample the two verges of that road, preserving its tangent and key.
        return shoulder == 0 && _postedSortie != null
            && (LocateSign(sign, size, hero, notice, -1) || LocateSign(sign, size, hero, notice, 1));
    }
}
