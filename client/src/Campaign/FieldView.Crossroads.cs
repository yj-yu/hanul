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
        internal int? RoostSide;
        internal float NameWidth;
        internal Rect2 Ink;
        internal (Vector2 Ground, Vector2 Forward, int Side)? PersonalPost;
        internal string Title = "", Fare = "";
        internal string? Report;
        internal bool AtEdge;
        internal bool Closed;
        internal bool SeasonalClosed;
        internal string? ClosedShortcut;
        internal Army? Quarry;
        internal string? Pursuit;
        internal Rect2 PursuitBounds;
        internal Vector2 Size;
    }

    private readonly List<RoadSign> _roadSigns = new();
    private (int Tick, int Hero, string Language, int MissionStop)? _pricedSigns;
    private RoadSign? _pointedRoad, _missionSign, _foxSign;
    private bool _surveyRoads;
    private bool _showRoadFares;
    private StyleBoxFlat? _signInk, _signGlow, _signSeal, _closedSignGlow;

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
            _showRoadFares = DisplayServer.IsTouchscreenAvailable();
            _missionSign = _foxSign = null;
            bool market = run.World.HourOfDay is >= 6 and < 18
                && run.World.RecentMarketDelivery(hero, _region) is { Working: false };
            for (int i = 0; i < _exits.Count; i++)
            {
                Exit exit = _exits[i];
                // A barred trail is marked on the ground even before the traveller knows
                // the far bank. Its name is learned by reading the post and leaving via a detour.
                bool unnamed = run.Explorer?.Regions[exit.Region] == RegionKnowledge.Unknown;
                if (unnamed && !SeasonClosed(exit))
                {
                    if (SignFor(exit) is { } lost) _roadSigns.Remove(lost);
                    continue;
                }
                RoadSign? sign = SignFor(exit);
                if (sign == null)
                {
                    sign = new RoadSign(exit, BranchLane(i));
                    _roadSigns.Add(sign);
                }
                sign.Title = unnamed ? CrossingName(run.World, exit) : run.RegionName(exit.Region);
                var quote = run.World.QuoteRoadDeparture(hero, exit.Region, initialClaim: run.AwaitingInitialClaim);
                sign.Closed = !quote.HasValue;
                sign.SeasonalClosed = sign.Closed && SeasonClosed(exit);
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
                // Measure the actual slot so holding Alt cannot move the clickable sign.
                int slot = sign.SeasonalClosed ? _roadSigns.IndexOf(sign) + 1 : 0;
                sign.ClosedShortcut = slot is >= 1 and <= 9
                    ? (Loc.IsEnglish ? $"Alt+{slot}  Closed" : $"Alt+{slot}  닫힘") : null;
                float fareWidth = PixelFont.Small.GetStringSize(sign.Fare, fontSize: 9).X;
                if (sign.ClosedShortcut is { } shortcut)
                    fareWidth = Mathf.Max(fareWidth, PixelFont.Small.GetStringSize(shortcut, fontSize: 9).X);
                sign.NameWidth = 16f + Mathf.Ceil(PixelFont.Title.GetStringSize(sign.Title, fontSize: 11).X + gutter);
                float badge = sign.Closed || sign == _missionSign ? 0f : 12f;
                sign.Size = new Vector2(Mathf.Max(sign.NameWidth + badge, 16f + Mathf.Ceil(fareWidth)), 30f);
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
        return silver == 0 ? time : time + (Loc.IsEnglish ? $"    {silver} silver" : $"    은 {silver}");
    }

    private const float PersonalPostRadius = 9f;
    private bool ProtectRoadLabels => ProtectRoadCompany || !OnWay && (_surveyRoads || _rallyHit.HasArea());

    private RoadSign? PointedSign(Vector2 position)
    {
        if (!_surveyRoads || _postcardFrame || !AcceptsWorldInput) return null;
        foreach (RoadSign sign in _roadSigns)
        {
            // Only the letters and the mark painted on top of the post take
            // a click. A roof or an actor can hide the rest of the timber.
            float radius = _postedSortie == null ? PersonalPostRadius : 6f;
            if (!sign.Ink.HasArea()) continue;
            if (sign.Ink.HasPoint(position)) return sign;
            if (!sign.AtEdge && sign.Foot.DistanceSquaredTo(position) < radius * radius) return sign;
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
        if (!AtCrossroads || ChoosingSortie || (SpatialActive && (_spatialDirty || _spatial!.OrbitDragging))
            || !_exits.Contains(sign.Exit) || _run?.Hero is not { Army: < 0 }) return true;
        if (GuideToSign(sign.Exit) is { } road)
        {
            if (!road.Landed && !_followingSwallow) ToggleSwallowWalk();
        }
        else BeginSwallowRoad(sign.Exit.Region, personal: true);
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
            if (slot < _roadSigns.Count && _roadSigns[slot].Ink.HasArea())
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

    // Use the queued leg, not the closest point on the road. A switchback
    // can come within one pace of the next turn on the far side of a ford.
    private readonly List<float> _litStops = new();

    private void LightPlannedWalk()
    {
        _litStops.Clear();
        _litSteps = _walkTo is { } first ? [_hero, first, .. _exitSteps] : null;
        if (_litSteps is not { } path) return;
        _litStops.Add(0f);
        for (int i = 1; i < path.Length; i++)
            _litStops.Add(_litStops[^1] + path[i - 1].DistanceTo(path[i]));
    }

    private float FieldRoadPassed(Vector2[]? lane)
    {
        if (lane == null || lane != _litSteps || _walkTo is not { } target) return -1f;
        int end = lane.Length - 1 - _exitSteps.Count;
        if (end < 1 || lane[end] != target) return -1f;
        Vector2 from = lane[end - 1];
        float step = (_hero - from).Dot(from.DirectionTo(target));
        return Mathf.Clamp(_litStops[end - 1] + step, _litStops[end - 1], _litStops[end]);
    }

    private void DrawSeasonStop(Vector2 point, float radius)
    {
        Vector2 a = new Vector2(1, 1) * (radius * .72f);
        Vector2 b = a.Orthogonal();
        DrawLine(point - a, point + a, UiPalette.Void, 3.8f);
        DrawLine(point - b, point + b, UiPalette.Void, 3.8f);
        DrawLine(point - a, point + a, MapRegionLabels.ClosedInk, 2f);
        DrawLine(point - b, point + b, MapRegionLabels.ClosedInk, 2f);
        DrawRect(new Rect2(point - Vector2.One, Vector2.One * 2), UiPalette.Cream);
    }

    private void DrawFlatRoadRibbon(Vector2 offset)
    {
        var ribbon = LitRoad;
        if (DrawReturnTrail(null, ribbon, offset) || _postcardFrame || ribbon is not { Length: > 1 } lane) return;
        bool barred = ApproachingSeasonBar;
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
                if (barred)
                {
                    DrawSeasonStop(point, 5f);
                    continue;
                }
                Vector2 tail = point - forward * 4;
                DrawLine(tail - wing, point, UiPalette.Void, 3f);
                DrawLine(tail + wing, point, UiPalette.Void, 3f);
                DrawLine(tail - wing, point, UiPalette.GoldHi, 1.7f);
                DrawLine(tail + wing, point, UiPalette.GoldHi, 1.7f);
            }
            next -= length;
        }
    }

    private static readonly string[] WaymarkKeys = ["1", "2", "3", "4", "5", "6", "7", "8", "9"];

    // Paint inside the reserved hit rectangle. The name stays centred on
    // the post while the fare or keyboard hint unfolds into the spare room.
    private void PaintWaymark(RoadSign sign, bool lit, bool shortcuts, int index, Color brass, Vector2 inset)
    {
        bool closed = sign.Closed;
        bool details = inset.Y == 0f;
        float left = inset.X;
        float width = sign.Size.X - 2f * left;
        float top = inset.Y;
        float height = sign.Size.Y - 2f * top;
        float baseline = top + 13f;
        Color metal = closed ? MapRegionLabels.ClosedInk : brass;
        Color ink = closed ? UiTheme.JourneyInk.Lerp(UiPalette.Vermilion, lit ? .23f : .11f)
            : lit ? UiPalette.OnGold : details ? UiTheme.JourneyInk : UiTheme.Glass;

        // Stepped ends, a narrow sunlit lip and two brass pins. All cuts
        // land on whole design pixels at the caller's unscaled transform.
        DrawRect(new Rect2(left + 2, top + height - 2, width - 4, 2), UiPalette.Shadow);
        DrawRect(new Rect2(left + 2, top + 1, width - 4, height - 3), ink);
        DrawRect(new Rect2(left, top + 3, 2, height - 7), ink);
        DrawRect(new Rect2(left + width - 2, top + 3, 2, height - 7), ink);
        DrawRect(new Rect2(left + 3, top, width - 6, 1), new Color(metal, lit ? .93f : closed ? .67f : .32f));
        if (details)
        {
            DrawRect(new Rect2(left + 2, top + 16, width - 4, height - 18), UiTheme.Sunk);
            DrawRect(new Rect2(left + 3, top + height - 2, width - 6, 1), new Color(metal, lit ? .72f : .35f));
        }
        // Keep the fare visible for a keyboard traveller comparing the roads.
        bool digit = !closed && shortcuts && (uint)index < (uint)WaymarkKeys.Length;
        if (digit)
        {
            DrawRect(new Rect2(3, 3, 12, 12), metal);
            DrawString(PixelFont.Small, new Vector2(3, 12), WaymarkKeys[index],
                HorizontalAlignment.Center, 12f, UiTheme.JourneyDetailSize, UiPalette.OnGold);
        }
        else Pin(left + 4);
        Pin(left + width - 5);
        float gutter = digit ? 12f : 0f;
        DrawString(PixelFont.Title, new Vector2(gutter, baseline), sign.Title, HorizontalAlignment.Center,
            sign.Size.X - gutter, 11, lit && !closed ? UiPalette.GoldHi : UiPalette.Cream);
        if (!details) return;

        string note = shortcuts && closed && (uint)index < (uint)WaymarkKeys.Length
            ? sign.ClosedShortcut ?? "Alt + " + WaymarkKeys[index] : sign.Fare;
        DrawString(PixelFont.Small, new Vector2(0, 25), note, HorizontalAlignment.Center,
            sign.Size.X, UiTheme.JourneyDetailSize, metal);

        void Pin(float x)
        {
            float y = baseline - 5;
            if (closed)
            {
                // Keep the stop mark even when Alt replaces the fare.
                DrawLine(new Vector2(x - 2, y - 2), new Vector2(x + 2, y + 2), metal, 1f);
                DrawLine(new Vector2(x - 2, y + 2), new Vector2(x + 2, y - 2), metal, 1f);
                return;
            }
            DrawRect(new Rect2(x - 1, y, 3, 1), metal);
            DrawRect(new Rect2(x, y - 1, 1, 3), metal);
        }
    }

    private void PaintCrossroads()
    {
        bool show = !_postcardFrame && AcceptsWorldInput;
        bool sortie = _postedSortie != null;
        foreach (RoadSign sign in _roadSigns)
        {
            if (!show || !_surveyRoads || sortie)
            {
                sign.PersonalPost = null;
                sign.RoostSide = null;
            }
            sign.Ink = sign.Bounds = sign.PursuitBounds = default;
            sign.AtEdge = false;
        }
        if (!show) return;
        if (ProtectRoadCompany) ReserveSortieRanks();
        if (!_surveyRoads) return;
        _signInk ??= UiTheme.Flat(new Color("#141823e8"), new Color("#987348"), 4);
        _signGlow ??= UiTheme.Flat(new Color("#382515f8"), new Color("#ffdc86"), 4);
        _signSeal ??= UiTheme.Flat(new Color("#141823f8"), UiPalette.Vermilion, 4);
        Rect2 notice = ExitTagObstacle(_fieldNotice, GetGlobalTransformWithCanvas().AffineInverse());
        Vector2 feet = FieldPoint(_hero, -_camera);
        bool shortcuts = !sortie && Input.IsKeyPressed(Key.Alt);
        // Reserve the marked branch before the others without renumbering Alt shortcuts.
        var marked = _missionSign ?? ReturnSign;
        if (marked != null) LocateSign(marked, marked.Size / Scale, feet, notice);
        // Give every branch a chance at its own road before using the margins.
        foreach (var post in _roadSigns)
            if (post != marked) LocateSign(post, post.Size / Scale, feet, notice);
        foreach (var post in _roadSigns)
            if (!post.Bounds.HasArea() && (sortie || post.AtEdge)) LocateSortieAtEdge(post, feet, notice);
        for (int index = 0; index < _roadSigns.Count; index++)
        {
            RoadSign sign = _roadSigns[index];
            if (!sign.Bounds.HasArea()) continue;
            bool mission = sign == _missionSign;
            bool returning = sign == ReturnSign;
            Rect2 rect = sign.Bounds;
            if (sortie || sign.AtEdge) _regionalPlaques.Add(rect.Grow(3f));
            bool lit = sign == _pointedRoad;
            bool barred = !sortie && !returning && sign.SeasonalClosed;
            Color brass = barred ? MapRegionLabels.ClosedInk : returning ? ReturnInk
                : lit ? UiPalette.GoldHi : sign.Closed ? UiPalette.Muted : new Color("#f3c57f");
            // Reserve the full quote even for a short name. Hovering or
            // holding Alt can then reveal details without shifting a branch.
            bool personal = !sortie && !mission && !returning && sign.Report == null;
            bool small = personal && !_showRoadFares && !sign.AtEdge && !lit && !shortcuts && !sign.Closed;
            Vector2 inset = small ? new Vector2(Mathf.Floor((sign.Size.X - sign.NameWidth) * .5f), 6f) : default;
            Vector2 padding = inset / Scale;
            sign.Ink = new Rect2(rect.Position + padding, rect.Size - padding * 2f);
            Vector2 anchor = sign.Foot;
            if (!sign.AtEdge)
            {
                Vector2 stem = anchor.Clamp(sign.Ink.Position, sign.Ink.End);
                DrawLine(stem, anchor, UiPalette.Void, 2.4f);
                DrawLine(stem, anchor, brass, 1f);
                if (barred) DrawSeasonStop(anchor.Round(), 5f);
                else if (!sign.RoostSide.HasValue || lit || shortcuts) DrawRoadArrow(anchor, sign.Outward, brass);
                else DrawRect(new Rect2(anchor.Round() - Vector2.One, Vector2.One * 2f), brass);
            }
            DrawSetTransform(rect.Position, 0, Vector2.One / Scale);
            if (returning)
            {
                PaintReturnSign(sign, lit);
            }
            else if (personal)
            {
                PaintWaymark(sign, lit, shortcuts, index, brass, inset);
            }
            else
            {
                var plate = lit ? _signGlow : mission ? _signSeal : _signInk;
                if (barred)
                    plate = lit ? (_closedSignGlow ??= UiTheme.Flat(new Color("#431b25f8"), MapRegionLabels.ClosedInk, 4)) : _signSeal;
                DrawStyleBox(plate, new Rect2(Vector2.Zero, sign.Size));
                float gutter = mission ? MissionSeal.Gutter : 0;
                if (mission) MissionSeal.Draw(this, new Vector2(12, 8));
                DrawString(PixelFont.Title, new Vector2(gutter, sortie ? 15 : 13), sign.Title, HorizontalAlignment.Center,
                    sign.Size.X - gutter, sortie ? UiTheme.JourneyPlaceSize : 11, lit && !barred ? UiPalette.GoldHi : UiPalette.Cream);
                DrawString(PixelFont.Small, new Vector2(0, sortie ? 29 : 25),
                    shortcuts && index < 9 ? sign.ClosedShortcut ?? "Alt + " + (index + 1) : sign.Fare,
                    HorizontalAlignment.Center, sign.Size.X,
                    sortie ? SortieActionSize : 9, brass);
            }
            if (sign.Report != null)
                DrawString(PixelFont.Small, new Vector2(0, sign.Size.Y - 6f), sign.Report,
                    HorizontalAlignment.Center, sign.Size.X, SortieActionSize, UiPalette.Cream);
            DrawSetTransform(Vector2.Zero);
        }
    }

    // The searcher and traveller can take a click before a road sign.
    // Reserve the displayed poses once, including the hand outside the
    // coat. In Light mode those poses may be older than the next step.
    private void ReserveRoadActions()
    {
        void Reserve(Vector2 feet, Vector2 offset, Vector2 size)
        {
            Vector2 corner = offset - size * .5f;
            if (SpatialActive)
            {
                var top = _spatial!.StandardCentre(feet, corner);
                _regionalPlaques.Add(new Rect2(top, _spatial.StandardCentre(feet, corner + size) - top).Grow(1f));
            }
            else _regionalPlaques.Add(FlatRallyBounds(feet, size, offset).Grow(1f));
        }

        void Person(Vector2 feet) => Reserve(feet, PersonSpriteOffset * PersonScale, Vector2.One * PersonSize);
        if (CanMeetCart || _traveller is { Joined: false })
        {
            Person(_hero);
            foreach (var guard in _watchFeet)
                if (guard is { } at) Person(at);
            foreach (var place in _companyFile)
                if (_followerMotion[place.Slot].Gait.Person == place.Person.Id)
                    Person(_followerMotion[place.Slot].Feet);
            if (_stranded is { } friend) Person(friend.Feet);
        }
        if (_rackFeet is { } drying && InView(drying, 72f))
        {
            _regionalPlaques.Add(RackBodyBounds(drying));
            Person(_salterFeet);
        }
        if (SpatialActive) _spatial!.ReserveRoadLights(_regionalPlaques);
        else foreach (var light in _townLights)
        {
            if (!InView(light.Feet, 20f)) continue;
            _regionalPlaques.Add(new Rect2(RackPoint(light.Feet, 0), Vector2.Zero)
                .Expand(RackPoint(light.Feet, light.Gate ? 19 : 16)).Grow(10f));
        }
        if (HostEavesBounds.HasArea()) _regionalPlaques.Add(HostEavesBounds.Grow(2f));
        if (_waitingFeet is { } greeter)
        {
            if (_streetHostSlots.HasValue)
                Reserve(greeter, PersonSpriteOffset * PersonScale, new Vector2(30f, PersonSize + 4f));
            else
                _regionalPlaques.Add(new Rect2(RackPoint(greeter, 10), Vector2.Zero).Grow(14f));
        }
        // The rack is drawn after the destinations and uses the very same
        // bounds for the click, so leave its lettering clear ahead of time.
        Rect2 rack = RackSignBounds();
        if (rack.HasArea()) _regionalPlaques.Add(rack);
        if (_shownSearchLead is { } lead)
        {
            Person(lead.Feet);
            Reserve(lead.Feet, lead.Lamp, TownSpatialView.PorterTexture(false, true).GetSize());
        }
        if (_shownTraveller is { } walker)
        {
            Person(walker.Feet);
            Reserve(walker.Feet, walker.Pack, BundleFrame.Size);
            if (walker.Waiting) Reserve(walker.Feet, walker.Hand, HandFrame.Size);
        }
        if (_foxFeet is { } fox) Reserve(fox, TownSpatialView.MoonFoxOffset(_foxLeft), new(40, 28));
        if (ReturningPorterFeet is { } porter)
        {
            Person(porter);
            Reserve(porter, TownSpatialView.PorterOffset(true, true), TownSpatialView.PorterTexture(true, true).GetSize());
        }
        if (CanMeetCart && ColumnCartFeet is { } cart)
        {
            if (SpatialActive) _spatial!.ReserveRoadCart(_regionalPlaques);
            else if (!LocalStandard) Reserve(cart, TownSpatialView.RallyCartOffset, CartSize);
            if (CartState >= 0) Reserve(_rallyFlag, TownSpatialView.RallyOffset, StandardSize);
            for (int i = 0; i < _escortCount; ++i) Person(_escort[i].Feet);
        }
    }

    // Sample each real branch from the outside in, so even a route turning behind the
    // town is marked on its own stretch. Lateral offsets leave the lane itself visible.
    private bool LocateSign(RoadSign sign, Vector2 size, Vector2 hero, Rect2 notice, int shoulder = 0)
    {
        Vector2[] branch = _roads[_exits.IndexOf(sign.Exit)];
        Rect2 space = new(6, FieldHeaderHeight + 4, Width - 12, Height - FieldHeaderHeight - 16);
        bool personal = _postedSortie == null;
        bool extended = shoulder != 0;
        bool visibleBranch = false;
        Rect2 blockedPosts = _travellerHint.HasArea() ? _travellerHint.Grow(PersonalPostRadius) : default;
        // Use the timber post that the swallow will land on. Docks,
        // special orders and clipped or busy shoulders keep their arrows.
        int? lastSide = sign.RoostSide;
        sign.RoostSide = null;
        if (personal && sign != _missionSign && sign != ReturnSign && !sign.Closed && SpatialActive
            && !sign.Exit.ToSea && sign.Exit.Roost is { } roost && _spatialExitRegions.Contains(sign.Exit.Region)
            && branch.Length >= 2)
        {
            Vector2 forward = branch[^1] - branch[^2];
            if (lastSide.HasValue && Place(roost, forward, lastSide, perch: true)) return true;
            if (Place(roost, forward, perch: true)) return true;
        }
        // Reproject the previous sample first. A small orbit or a moving
        // lantern must not flip a clear sign between opposite shoulders.
        if (personal && sign.PersonalPost is { } previous)
        {
            sign.PersonalPost = null;
            if (Place(previous.Ground, previous.Forward, previous.Side)) return true;
        }
        for (int i = branch.Length - 1; i > 0; i--)
        {
            Vector2 start = branch[i], end = branch[i - 1];
            Vector2 side = (start - end).Normalized().Orthogonal() * (shoulder * 18f);
            int steps = Math.Max(1, Mathf.CeilToInt(start.DistanceTo(end) / (extended ? 6f : 13f)));
            for (int j = 0; j < steps; j++)
                if (Place(start.Lerp(end, j / (float)steps) + side, start - end)) return true;
        }
        if (personal)
        {
            // Preserve the shortcut for a visible, fully occupied branch.
            // A board at the edge has no pretend post on a different road.
            sign.AtEdge = visibleBranch;
            return false;
        }
        // A passing file can occupy the entire centreline in projection.
        // Sample the two verges of that road, preserving its tangent and key.
        return shoulder == 0
            && (LocateSign(sign, size, hero, notice, -1) || LocateSign(sign, size, hero, notice, 1));

        bool Blocked(Rect2 area) => FieldActionOverlaps(area) || _captionClockBounds.Intersects(area)
            || notice.Intersects(area) || LandmarkLabelCrowded(area) || SwallowOverlaps(area);

        bool Place(Vector2 at, Vector2 outward, int? kept = null, bool perch = false)
        {
            Vector2 anchor = at - _camera;
            if (SpatialActive && !_spatial!.TryProjectFieldGround(at, out anchor)) return false;
            if (!space.HasPoint(anchor) || anchor.DistanceSquaredTo(hero) < 51f * 51f) return false;
            Vector2 ground = anchor;
            if (perch)
            {
                anchor = _spatial!.RoostTop(at);
                if (!space.HasPoint(anchor) || anchor.DistanceSquaredTo(hero) < 51f * 51f) return false;
            }
            Rect2 post = new Rect2(anchor, Vector2.Zero).Expand(ground).Grow(PersonalPostRadius);
            if (!perch) visibleBranch = true;
            if (blockedPosts.HasPoint(anchor) || (perch && post.Intersects(_travellerHint))
                || (personal ? Blocked(post) : SortiePostCrowded(anchor, notice))) return false;

            // Place names across the projected tangent, not along it. A
            // quarter turn exchanges the preferred pair of shoulders.
            Vector2 directionOnScreen = SpatialActive && _spatial!.TryProjectFieldGround(at - outward.LimitLength(8f), out var inward)
                ? ground - inward : outward;
            bool aboveGate = anchor.Y < hero.Y && Mathf.Abs(anchor.X - hero.X) < 104f;
            bool horizontal = personal && sign != _missionSign && sign != ReturnSign
                ? Mathf.Abs(directionOnScreen.Y) > Mathf.Abs(directionOnScreen.X) : aboveGate;
            int options = kept.HasValue ? 1 : extended ? 13 : 4;
            for (int option = 0; option < options; option++)
            {
                int direction = kept ?? (horizontal ? (option + 2) % 4 : option);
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
                if (safe.HasPoint(anchor) || safe.Grow(18).HasPoint(hero)
                    || Blocked(safe) || CrowdsAnotherSign(safe, anchor)) continue;
                if (personal)
                {
                    // Use the exact endpoints drawn by PaintCrossroads. The
                    // connector is visible but is never a second click target.
                    var stem = new Rect2(anchor, Vector2.Zero).Expand(anchor.Clamp(rect.Position, rect.End)).Grow(1.5f);
                    if (Blocked(stem) || (perch && rect.Intersects(post))) continue;
                    _regionalPlaques.Add(post);
                    _regionalPlaques.Add(stem);
                    _regionalPlaques.Add(rect.Grow(3f));
                    if (perch)
                    {
                        sign.RoostSide = direction;
                        sign.PersonalPost = null;
                    }
                    else sign.PersonalPost = (at, outward, direction);
                }
                else if (!ClearSortieStem(anchor, rect, notice)) continue;
                // Keep the board upright but turn its arrow with the visible stretch
                // of road, including a post retained across a camera rotation.
                sign.Outward = directionOnScreen;
                sign.Bounds = rect;
                sign.Foot = anchor;
                return true;
            }
            return false;
        }
    }
}

internal sealed partial class TownSpatialView
{
    private readonly List<Rect2> _roadLightBounds = new();
    private (Node3D Batch, Transform3D? Pose, float Fov, bool Opening, int Density, int Count)? _roadLightView;

    // Surveyed lamps can sit away from the flat road. Match HitsGateLight,
    // including the scaled gate lanterns but excluding the glow.
    internal void ReserveRoadLights(List<Rect2> occupied)
    {
        if (RoomView || _gateLantern == null || _gateLightBatch is not { } batch
            || !GodotObject.IsInstanceValid(batch) || !batch.IsVisibleInTree()) return;
        // At rest only the glow changes. Reuse the projected solid parts.
        var key = (batch, _visibleGroundPose, _viewFov, _openingFrustum, _renderDensity, _gateLights.Count);
        if (_roadLightView != key)
        {
            _roadLightView = key;
            _roadLightBounds.Clear();
            var bounds = _gateLantern.GetAabb();
            var visible = VisibleGround(112f);
            foreach (var post in _gateLights)
                if (visible.HasPoint(new Vector2(post.Origin.X, post.Origin.Z / DepthScale)))
                    ReserveStreetProp(_roadLightBounds, post, bounds);
        }
        occupied.AddRange(_roadLightBounds);
    }

    // Include the tilted axle and both handles in a single projection.
    // The ordinary flat cart silhouette cannot cover an overturned rig.
    internal void ReserveRoadCart(List<Rect2> occupied)
    {
        if (_fieldCart is { } cart && AttachedToField(cart.Bed) && cart.Bed.Visible)
            ReserveRig(occupied, cart);
        else if (_fieldWreck is { } wreck && AttachedToField(wreck.Root) && wreck.Root.Visible)
            wreck.ReserveRoadWreck(this, occupied);
    }

    private void ReserveRig(List<Rect2> occupied, WatchCart cart)
    {
        static Aabb Part(MeshInstance3D piece) => piece.Transform * piece.GetAabb();
        var bounds = cart.Bed.GetAabb().Merge(Part(cart.Axle)).Merge(Part(cart.Shafts));
        foreach (var bag in cart.Parcels)
            if (bag.Visible) bounds = bounds.Merge(Part(bag));
        ReserveStreetProp(occupied, cart.Bed.GlobalTransform, bounds);
    }

    internal sealed partial class BattleCart
    {
        internal void ReserveRoadWreck(TownSpatialView view, List<Rect2> occupied) =>
            view.ReserveRig(occupied, _cart);
    }
}
