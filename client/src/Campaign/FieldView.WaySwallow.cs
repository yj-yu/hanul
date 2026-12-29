using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A local walk, never a travel order. The ordinary exit rechecks the world when E is pressed.
    internal void FollowMapRoad(int road)
    {
        if (_run is not { } run || !_exits.Exists(exit => exit.Region == road)) return;
        if (_guide is { Returning: false } prior && prior.Exit.Region == road
            && (prior.Personal || prior.Directions is { WalkToSign: true }))
        {
            // The same pin resumes a detour or an accepted guide. Replacing
            // it with a private walk would dismiss the bearer at this sign.
            if (!prior.Landed && !_followingSwallow) ToggleSwallowWalk();
            return;
        }
        run.ForgetNewsLeg();
        run.ForgetMarketLeg();
        if (run.CanMusterForRoad(_region, road) && HasGateVenue("barracks"))
            WalkToTownGate(square: true, venue: "barracks",
                back: new TownDirections(_region, road, run.HeroId, "", -1, null));
        if (!_onTownRoad) BeginSwallowRoad(road, personal: true);
    }

    private sealed class RoadGuide(Exit exit, Vector2[] lane)
    {
        public readonly Exit Exit = exit;
        // Escort stationing always counts outwards from the gate.
        public readonly Vector2[] Lane = lane;
        public Vector2[]? HomeLane;
        public Vector2[]? ArrivalLane;
        public CampaignRoadPlan? Plan;
        public TownDirections? Directions;
        public int? ResumeAfterTideChoice;
        public bool Landed, Returning;
        // Only a sign chosen for oneself. An appointment, companion or
        // marching order must reconstruct its own guide, or none at all.
        public bool Personal;
        public int Watcher = -1;
        public int Beyond = -1;
        public DojoCourse? ReturnCourse;
        public Vector2 Feet, Heading;
        public Vector2? Hit;
        public Rect2 Hint;
        public bool? Tower;
    }

    private RoadGuide? _guide;
    private bool _followingSwallow;
    private bool _checkNextPost;

    // At an intermediate stop, wait by the road the rider will actually take.
    // V accepts the walk. It never accepts the ride, even after loading mid-journey.
    private bool PerchAtNextPost()
    {
        if (!OnTownGround || _guide != null || _walkTo != null || _directions != null
            || _gateGuide != null || _carpRoute != null || !GuideInput || InteractionOpen
            || _run is not { Autoplay: false, AwaitingBattle: null, Hero: { Army: < 0 } hero,
                RoadPlan: { Stops.Count: > 1 } plan } run || hero.Id != plan.Hero
            || _exits.Count != _roads.Count) return false;

        int i = run.IntermediateStop;
        if (i < 0 || plan.Stops[i] != _region) return false;
        int from = i == 0 ? plan.Origin : plan.Stops[i - 1];
        int next = plan.Stops[i + 1];
        int target = _exits.FindIndex(e => e.Region == next);
        if (target < 0 || IsSailingExit(run.World, _exits[target])
            || run.Explorer?.Regions[next] == RegionKnowledge.Unknown
            || run.World.LocationOf(hero) != _region) return false;
        int entrance = _exits.FindIndex(e => e.Region == from);
        Vector2[] branch = BranchLane(target);
        Vector2[] path = entrance < 0 || entrance == target || _hero.DistanceTo(_gate) < 70f
            ? branch : JoinFieldRoads(BranchLane(entrance).Reverse().ToArray(), branch);
        PlaceGuide(_exits[target], branch, path, plan);
        return true;
    }

    // A perched bird shows the next bend, with no motion, cost or order
    // until the player takes the trail again. Recompute from today's lane.
    private void PlaceGuide(Exit exit, Vector2[] branch, Vector2[] path, CampaignRoadPlan? plan,
        SavedWaypost? post = null)
    {
        var (join, foot) = NearestLaneStep(path);
        float lead = 51f;
        Vector2 heading = _hero.DirectionTo(foot);
        while (join < path.Length && lead > 0f)
        {
            Vector2 step = path[join++] - foot;
            if (step.IsZeroApprox()) continue;
            heading = step.Normalized();
            foot += heading * Math.Min(lead, step.Length());
            lead -= step.Length();
        }
        bool returning = post is { Returning: true };
        // E resumes a search until ReachSwallow actually fires. The final
        // steps share the paid exit's reach, even when the player stops early.
        bool landed = !returning && post?.Guide is not { Landed: false }
            && _hero.DistanceSquaredTo(exit.Point) < 20f * 20f;
        if (landed)
        {
            foot = exit.Roost ?? exit.Point + heading.Orthogonal() * 21f;
            heading = foot.DirectionTo(_hero);
        }
        _guide = new RoadGuide(exit, branch)
        {
            Plan = plan, ArrivalLane = plan == null ? null : path, Feet = foot, Heading = heading, Landed = landed,
            Personal = post is { Guide: null }, Beyond = post?.Beyond ?? -1, Returning = returning, HomeLane = returning ? path : null,
        };
    }

    private void BeginSwallowRoad(int region, int beyond = -1, bool personal = false)
    {
        int index = _exits.FindIndex(e => e.Region == region);
        if (index < 0 || index >= _roads.Count) return;

        var guide = new RoadGuide(_exits[index], BranchLane(index)) { Beyond = beyond, Personal = personal };
        if (!FollowSwallow(guide)) return;
        _guide = guide;
        UpdateWaySwallow();
    }

    private bool FollowSwallow(RoadGuide guide)
    {
        if (!WalkAlongLane(guide.HomeLane ?? guide.ArrivalLane ?? guide.Lane)) return false;
        _followingSwallow = true;
        LightPlannedWalk();
        _fieldArrival = ReachSwallow;
        GameAudio.Play("bookFlip2", -8f, 110);
        return true;
    }

    // The first and last steps of the return are still in reach of the
    // sign or gate. Stopping there must not issue a march or enter alone.
    private bool WalkingCompanyHome => _followingSwallow &&
        _guide is { Returning: true, Watcher: < 0, ReturnCourse: null, Directions.Sortie: not null };

    private void ToggleSwallowWalk()
    {
        if (_followingSwallow) CancelFieldWalk();
        else if (_guide is { } guide)
        {
            if (guide.Landed)
            {
                // The same road home ends at the side door only if someone is
                // still keeping watch. A letter is not proof of current presence.
                guide.Watcher = SwallowWatcher(guide);
                guide.ReturnCourse = guide.Watcher < 0 ? CurrentLesson : null;
                var home = guide.Lane.Reverse().ToList();
                if (guide.Watcher >= 0)
                {
                    home.Add(_archiveStand!.Value);
                    home.Add(_keeperFeet!.Value);
                }
                guide.HomeLane = home.ToArray();
                guide.Returning = true;
                guide.Landed = false;
            }
            if (FollowSwallow(guide)) UpdateWaySwallow();
            else _guide = null;
        }
        QueueRedraw();
    }

    private int SwallowWatcher(RoadGuide guide) =>
        guide.Tower != null && _keeperFeet != null && CanVisitArchive && _run is { } run &&
        run.World.EmberFor(run.HeroId) is { } home && AtCradle(run, home) ? WatchingCot(run, home) : -1;

    private void ReachSwallow()
    {
        _followingSwallow = false;
        if (_guide is not { } guide) return;
        if (guide.Returning)
        {
            _guide = null;
            if (guide.Watcher >= 0 && SwallowWatcher(guide) == guide.Watcher && _keeperFeet is { } door &&
                _hero.DistanceTo(door) < 12f) VisitArchive();
            else if (guide.Watcher < 0)
            {
                // Check again at the threshold. A course can end during the walk.
                string? venue = guide.ReturnCourse == CurrentLesson ? LessonVenue(guide.ReturnCourse) : null;
                var post = venue == null && guide.Directions is { Sortie: not null } trip
                    && trip.To == guide.Exit.Region ? trip : null;
                CrossTownGate(_region, square: true, venue, back: post, keeper: venue != null);
            }
            return;
        }

        // Perch off the road. The traveller and the confirmed exit keep the centre clear.
        guide.Landed = true;
        guide.Feet = guide.Exit.Roost ?? guide.Exit.Point + guide.Heading.Orthogonal() * 21f;
        guide.Heading = (_hero - guide.Feet).Normalized();
        GameAudio.Play(guide.Tower == true ? "metalClick" : "drop_002", -8f, 220);
    }

    private bool SwallowOverlaps(Rect2 bounds)
    {
        if (JourneyHeader)
            return (SpatialActive ? _spatial!.WaySwallowPoint : _flatJourneyWing) is { } bird
                && bounds.Grow(14f).HasPoint(bird);
        return _guide is { } guide && ((guide.Hit is { } hit && bounds.Grow(13).HasPoint(hit)) ||
            (guide.Hint.HasArea() && bounds.Intersects(guide.Hint)));
    }

    private bool ClickWaySwallow(Vector2 point)
    {
        if (_guide == null && ContactWingReady)
        {
            var anchor = SpatialActive ? _spatial!.WaySwallowPoint : _flatJourneyWing;
            if (anchor is { } centre && centre.DistanceSquaredTo(point) <= 14 * 14)
            {
                if (_seeking.HasValue) CancelFieldWalk();
                else TakeSuggestedWalk();
                return true;
            }
        }
        if (_guide is not { } guide || InteractionOpen || (!guide.Hint.HasPoint(point)
            && (guide.Hit is not { } hit || hit.DistanceSquaredTo(point) > 12 * 12))) return false;
        ToggleSwallowWalk();
        return true;
    }

    private bool UpdateWaySwallow()
    {
        if (_guide is not { } guide || _run is not { } run) return false;
        if (_way >= 0 || _archive != null || run.Hero is not { TravelTo: < 0 } hero ||
            run.StationaryTownOf(hero) != _region ||
            (guide.Plan != null && !guide.Returning && !ReferenceEquals(guide.Plan, run.RoadPlan)) ||
            (!guide.Returning && guide.Directions?.News is { } news && !run.StillNews(news)))
        {
            if (_followingSwallow) CancelFieldWalk();
            _guide = null;
            return true;
        }

        // An answer may arrive while the player stops to look at the river.
        bool? tower = run.World.SwallowSentBy(run.HeroId) is { Stage: SwallowStage.Arrived } reply
            && reply.Offer.From == _region && reply.Offer.To == guide.Exit.Region ? reply.Tower : null;
        bool changed = guide.Tower != tower;
        guide.Tower = tower;
        if (!_followingSwallow || _walkTo is not { } first) return changed;

        // Lead by road distance, so the bird turns *before* the walker at a fork.
        float ahead = 48f;
        Vector2 cursor = _hero;
        void Advance(Vector2 point)
        {
            Vector2 segment = point - cursor;
            float length = segment.Length();
            if (length < 0.001f) return;
            guide.Heading = segment / length;
            cursor += guide.Heading * Math.Min(length, ahead);
            ahead -= length;
        }
        Advance(first);
        foreach (var p in _exitSteps)
        {
            if (ahead <= 0) break;
            Advance(p);
        }
        if (!guide.Returning && guide.Exit.Roost is { } roost)
        {
            float distance = _hero.DistanceTo(guide.Exit.Point);
            cursor = cursor.Lerp(roost, 1f - Mathf.SmoothStep(5f, 49f, distance));
        }
        guide.Feet = cursor;
        return true;
    }

    // There is one bird, even when the order also follows a rumour. Lift
    // from the roadside perch, then take the bends ahead of the escort.
    private bool TryJourneyWing(out Vector2 feet, out Vector2 heading, out float rise, out float scale)
    {
        rise = 0f;
        scale = 1f;
        if (!JourneyHeader && ContactWingReady && TraceContactRoad(out feet, out heading))
        {
            scale = 1f;
            return true;
        }
        if (ReturnLane is not { } lane || UiFx.Still)
            return TryNewsWing(out feet, out heading, out _);

        feet = heading = default;
        if (OnContact || InteractionOpen || _foxFeet.HasValue) return false;
        float launch = Mathf.SmoothStep(0f, .14f, ReturnPhase);
        float lead = ReturnEscort ? FileGap(SignEscort - 1) + 22f : 48f;
        float arc = ReturnArc - Mathf.Min(lead, .8f * (ReturnArc - GateDistance)) * launch;
        float turn = 0f;
        // Wheel out over the same bends if a news guide will stay with
        // the scouts. Otherwise fold down into the ranks at the gate.
        if (ReturnBlend < 1f && TryNewsWing(out _, out _, out float newsArc))
        {
            turn = 1f - ReturnBlend;
            arc = Mathf.Lerp(arc, newsArc, turn);
        }
        else scale = Mathf.SmoothStep(0f, .52f, ReturnBlend);
        if (scale <= .02f) return false;
        rise = 18f * launch * ReturnBlend - 14f * (1f - scale);
        feet = ApproachLane(lane, arc, out _);
        var ahead = ApproachLane(lane, Mathf.Max(0f, arc - FileSpacing / 2f), out _);
        var behind = ApproachLane(lane, arc + FileSpacing / 2f, out _);
        heading = behind.DirectionTo(ahead).Rotated(Mathf.Pi * turn);
        if (launch < 1f)
        {
            Vector2 perch = lane[^1];
            if (!SpatialActive) perch = FlatSwallowPerch(perch - _camera) + _camera + Vector2.Down * 16f;
            else
            {
                foreach (var exit in _exits)
                {
                    if (exit.Region != _wayTo || exit.Roost is not { } roost) continue;
                    perch = roost;
                    break;
                }
            }
            feet = perch.Lerp(feet, launch);
            heading = perch.DirectionTo(ahead).Slerp(heading, launch);
        }
        return true;
    }

    private void StageWaySwallow(TownSpatialView view)
    {
        StageSeasonBars(view);
        view.ShowCacheMark(CacheMark);
        if (TryJourneyWing(out var feet, out var heading, out var rise, out var scale))
            view.ShowWaySwallow(feet, heading, _time, UiFx.Still || GameOptions.LowGraphics, rise: rise, scale: scale);
        else if (!JourneyHeader && _guide is { } guide)
            view.ShowWaySwallow(guide.Feet, guide.Heading, _time, guide.Landed || GameOptions.LowGraphics || UiFx.Still, guide.Tower);
        else if (CacheMark is { } mark) view.ShowWaySwallow(mark, Vector2.Down, _time, true);
        else view.HideWaySwallow();
    }

    // The northern border ends behind the header. Perch on the inner
    // shoulder and take off from the same spot when an order is given.
    private Vector2 FlatSwallowPerch(Vector2 shoulder)
    {
        shoulder.X += shoulder.X < Width - 54 ? 32 : -32;
        shoulder.Y = Mathf.Clamp(shoulder.Y - 16, FieldHeaderHeight + 19, Height - 20);
        if (FieldActionOverlaps(new Rect2(shoulder - Vector2.One * 16, Vector2.One * 32))
            && _fieldActionCaption is { } panel)
        {
            float right = panel.Position.X + panel.Size.X * panel.Scale.X + 20f;
            shoulder.X = right <= Width - 18 ? right : panel.Position.X - 20f;
        }
        return MoveCaptionBelowClock(new Rect2(shoulder - Vector2.One * 16, Vector2.One * 32)).GetCenter();
    }

    private void DrawWaySwallow(Vector2 offset)
    {
        if (_guide is not { } guide) return;
        guide.Hint = default;
        guide.Hit = null;
        if (InteractionOpen || _archive != null || _run == null) return;
        Vector2? screen = SpatialActive ? _spatial!.WaySwallowPoint : guide.Feet + offset + Vector2.Up * 16;
        if (!SpatialActive && guide.Landed) screen = FlatSwallowPerch(guide.Exit.Point + offset);
        if (screen is { } bird && new Rect2(0, FieldHeaderHeight, Width, Height - FieldHeaderHeight).HasPoint(bird))
        {
            guide.Hit = bird;
            if (!SpatialActive)
            {
                WorldContactShadow.Draw(this, bird + Vector2.Down * 16, .6f);
                DrawPaperSwallow(bird, -guide.Heading.Y, guide.Landed || GameOptions.LowGraphics || UiFx.Still, guide.Heading.X < 0);
                if (guide.Tower is bool tower) DrawReplyKnot(bird + Vector2.Down * 7f, .65f, tower);
            }
        }
        if (!_followingSwallow && !_postcardFrame && _walkTo == null && !CanToggleSearch)
        {
            int watcher = guide.Landed ? SwallowWatcher(guide) : guide.Returning ? guide.Watcher : -1;
            string goal = guide.Landed || guide.Returning
                ? (watcher >= 0 ? _run.PersonName(watcher) : _run.RegionName(_region))
                : _run.Explorer?.Regions[guide.Exit.Region] == RegionKnowledge.Unknown && SeasonClosed(guide.Exit)
                    ? CrossingName(_run.World, guide.Exit) : _run.RegionName(guide.Exit.Region);
            string action = guide.Landed
                ? Loc.IsEnglish ? $"Back to {goal}" : watcher >= 0 ? $"{goal}에게 돌아가기" : $"{goal} 방면으로 돌아가기"
                : !guide.Returning && SeasonClosed(guide.Exit)
                    ? Loc.IsEnglish ? $"Check the way to {goal}" : $"{goal} 방면 길 살피기"
                    : Loc.T("따라가기") + "  " + goal;
            if (watcher < 0 && (guide.Landed || guide.Returning))
            {
                var course = guide.Landed ? CurrentLesson : guide.ReturnCourse;
                if (course != null && course == CurrentLesson && LessonVenue(course) is { } venue)
                {
                    int days = Math.Max(0, course.DueDay - _run.World.Day);
                    action = Loc.IsEnglish
                        ? $"Back to {LifeText.Venue(venue)}  {days} {(days == 1 ? "day" : "days")} left"
                        : $"{LifeText.Venue(venue)}으로 돌아가기  수련 {days}일 남음";
                }
                else if (_hasTown) action = Loc.IsEnglish ? $"Back to {goal} square" : $"{goal} 광장까지 돌아가기";
            }
            Vector2 centre = !guide.Landed && guide.Hit is { Y: > FieldHeaderHeight + 40 } anchor
                ? anchor + Vector2.Up * 22 : new Vector2(Width / 2, Height - 22);
            string caption = KeyMap.Hotkeys.Caption("hero.fields") + "  " + action;
            // On a northbound bend the paused swallow's caption can sit on
            // the pack. Move its painted and clickable area together.
            if (_marketBody.HasArea())
            {
                Vector2 size = PixelFont.Small.GetStringSize(caption, fontSize: PixelFont.SmallSize) + new Vector2(14, 8);
                if (new Rect2(centre - size / 2, size).Intersects(_marketBody))
                    centre = new Vector2(Width / 2, centre.Y < Height / 2 ? Height - 22 : FieldHeaderHeight + 15);
            }
            guide.Hint = BirdCaption(centre, caption);
        }
    }
}
