using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private LocalLead? _caller, _approachingLead, _roadTalk;
    private Rect2 _callBounds, _followBounds;
    private Npc? _hostCall;
    private Npc? StreetPartner => _errandWalk is { Following: true, Leader.Indoors: false } walk ? walk.Leader : RestPartner;

    private bool StreetPartnerKey(InputEventKey key)
    {
        if (!key.Pressed || Chatting || !AcceptsWorldInput || key.MetaPressed || key.AltPressed || key.ShiftPressed) return false;
        // The last few steps to the inn belong to the same walk, even
        // after the resident has handed the route over to the door.
        if ((_errandWalk != null || WorkTrail != null || RestPartner != null
                || _tableEntry != null && _pendingDoor?.Venue == "tavern")
            && (key.Keycode == Key.Escape || key.CtrlPressed && key.Keycode == Key.E))
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (!key.CtrlPressed || key.Keycode != Key.E) return false;
        if (key.Echo) return true;
        if (AtFoodStall) { FollowStallCompanion(); return true; }
        if (!CanHearCall) return true;
        if (_hostCall is { } marked)
        {
            if (marked == DepartingHost || OnWorkWalk(marked)) TryFollowResident(marked);
            else VisitWaitingWorker(marked);
            return true;
        }
        if (DepartingHost is { } host && ((HasWarmBowl(host) || CarriesTablewareOrRice(host)) || !_trailCall && !_callBounds.HasArea()) && TryFollowResident(host)) return true;
        if (!_trailCall && !_followBounds.HasArea() && RejoinWorker is { } worker)
        {
            if (WaitingWithGear(worker)) VisitWaitingWorker(worker);
            else TryFollowResident(worker);
            return true;
        }
        if (_followBounds.HasArea() && _caller is { } call) TryFollowResident(call.Speaker);
        else
        {
            // A nearby resident can be joined even in a quiet street.
            Npc? nearest = null;
            float best = float.PositiveInfinity;
            foreach (var npc in _npcs)
            {
                float distance = npc.Position.DistanceSquaredTo(_hero);
                if (distance >= 72 * 72 || !CanFollowResident(npc) || !OpenHostLane(_hero, npc.Position)) continue;
                // Favour someone on the way to a job over an idle passer-by.
                if (!OnWorkWalk(npc)) distance += 72 * 72;
                if (distance >= best) continue;
                nearest = npc;
                best = distance;
            }
            if (nearest != null) TryFollowResident(nearest);
        }
        return true;
    }

    private float _nextCall;
    private int _callTick;
    private bool _heardCall, _askAtGate;
    private StyleBoxFlat? _callInk;
    private string _callLabel = "", _acceptRoad = "";

    private void ResetRoadTalk()
    {
        _caller = _approachingLead = _roadTalk = null;
        _hostCall = null;
        _houseCall = _secondCall = -1;
        _followBounds = _callBounds = default;
        _nextCall = 0.25f;
        _heardCall = _trailCall = false;
    }

    private bool CanMeetCaller => CanOpenTownGuide && !AtFoodStall && AcceptsWorldInput
        && !BesideLantern && FishAction() == null && _lanternWalk?.Table == null
        && _run is { Sleeping: false, Autoplay: false, AwaitingBattle: null };

    // A passer-by can still offer news after we part. Keep the label
    // and its hit area off the neighbour we just walked here with.
    private bool CanHearCall => CanMeetCaller && _walkPath.Count == 0 && !_moving && DeliveryFocus() == null
        && RestPartner == null && LunchDoor == null;

    private bool RoadTalkActive => _roadTalk != null && _chatNpc == _roadTalk.Speaker;

    private bool TalkingToWatch(Npc npc) =>
        (_approachingLead is { Watch: not null } meeting && meeting.Speaker == npc)
        || (_roadTalk is { Watch: not null } talk && talk.Speaker == npc && _chatNpc == npc);

    private void UpdateRoadTalk(float delta)
    {
        // The watch is on duty. Keep ordinary festival chatter on bystanders,
        // not on people searching for missing guards or carrying the grain.
        if (WatchSpeaker != null)
        {
            for (int i = _barks.Count - 1; i >= 0; i--)
                if (InWatch(_barks[i].Npc)) _barks.RemoveAt(i);
        }

        if (RoadTalkActive)
        {
            if (_moving || !LeadStillHere(_roadTalk!))
            {
                EndChat();
                _roadTalk = null;
                return;
            }
            ShowTownAction(_acceptRoad, ToView(_hero) + Vector2.Down * 10f, below: true);
            return;
        }
        _roadTalk = null;
        // Only the explicit search can change course at the gate. Sample
        // once after projection has settled, before the witness leaves view.
        if (_askAtGate && CanMeetCaller && !_heardCall)
        {
            if ((_nextCall -= delta) > 0) return;
            _askAtGate = false;
            if (_walkingToPlaza && FindLocalLead() is { Trail: not null } witness)
                ApproachCaller(witness);
            return;
        }
        if (_heardCall || !CanHearCall || (_nextCall -= delta) > 0) return;
        if (!WatchHasPriority && (_gateHost != null || DepartingHost != null)) return;
        _nextCall = 1.25f;
        if (_caller != null && _callTick == _run!.World.Tick && LeadStillHere(_caller)
            && (_caller.Watch.HasValue || !WatchHasPriority)
            && new Rect2(6, 27, Width - 12, Height - 40).HasPoint(ToView(_caller.Speaker.Position))) return;

        _callTick = _run!.World.Tick;
        _caller = FindLocalLead();
        if (_caller is not { } offer) return;
        if (offer.Watch is { } watch)
        {
            _callLabel = watch is { Local: true, Won: true }
                ? Loc.IsEnglish ? $"{_run!.PersonName(watch.Offer.Hero)}’s watch" : $"{_run!.PersonName(watch.Offer.Hero)}의 경비대"
                : watch.Won
                ? Loc.IsEnglish ? "Grain porters" : "구휼미 행렬"
                : Loc.IsEnglish ? "Search party" : "등불 수색대";
            return;
        }
        string place = _run!.RegionName(offer.To);
        _callLabel = offer.Trail is { } trail
            ? Loc.IsEnglish ? $"Word of {_run.PersonName(trail.Rumor.Other)}" : $"{_run.PersonName(trail.Rumor.Other)} 소식"
            : Loc.IsEnglish ? $"News from {place}" : $"{place} 소식";
        offer.Speaker.FaceAlong(_hero - offer.Speaker.Position);
        offer.Speaker.Wait = Math.Max(offer.Speaker.Wait, 3f);
    }

    private void ApproachCaller(LocalLead offer)
    {
        if (!CanMeetCaller || !LeadStillHere(offer)) return;
        Vector2 at = offer.Speaker.Position;
        _hostCall = null;
        _houseCall = _secondCall = -1;
        _followBounds = _callBounds = default;
        ClearWalk();
        if (at.DistanceTo(_hero) < 20f) { HearRoadTalk(offer); return; }
        // Stand beside the speaker, with room for both silhouettes in projection.
        Vector2 goal = at;
        float best = float.NegativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            Vector2 point = at + Vector2.FromAngle(i * Mathf.Tau / 8f) * 21f;
            if (!_plan!.InBounds(TileOf(point).X, TileOf(point).Y) || BlockedAt(point)) continue;
            Vector2 gap = ToView(point) - ToView(at);
            float score = Mathf.Abs(gap.X) - Mathf.Abs(gap.Y) * 0.4f - point.DistanceTo(_hero) * 0.18f;
            if (score > best) { goal = point; best = score; }
        }
        WalkTo(goal);
        if (_walkPath.Count == 0) { ReportGuideWalkFailure(); return; }
        _approachingLead = offer;
        _walkingToPlaza = true;
        LightStreetWalk();
        GameAudio.Play("select_001", -12f, 150);
    }

    // Reuse the street speech bubble without spending the speaker's first greeting
    // or recording an unrelated family or witness conversation as heard.
    private void HearRoadTalk(LocalLead offer)
    {
        Npc speaker = offer.Speaker;
        if (offer.Trail != null && FreshSighting(offer) == null) return;
        if (!CanOpenTownGuide || !LeadStillHere(offer) || speaker.Position.DistanceTo(_hero) > ChatReach
            || _run is not { Hero: { } hero } run) return;
        string place = run.RegionName(offer.To);
        if (offer.Watch is { } watch)
        {
            _acceptRoad = watch is { Local: true, Won: true } && BesideRiceStall
                ? Loc.IsEnglish ? "E Back to the stall" : "E 좌판으로 돌아가기"
                : watch.Won
                ? Loc.IsEnglish ? "E Walk together to the market" : "E 장터까지 함께 걷기"
                : Loc.IsEnglish ? $"E Walk together to the {place} sign" : $"E {place} 이정표까지 함께 걷기";
        }
        else
        {
            if (run.World.QuoteRoadDeparture(hero, offer.To) is not { } ride) return;
            string walk = Loc.IsEnglish ? $"Walk to the {place} sign" : $"{place} 이정표로 걷기";
            _acceptRoad = $"E {walk}    {FieldView.RoadFare(ride)}";
        }
        _roadTalk = offer;
        _chatNpc = speaker;
        _chatLines.Add(offer.Line);
        _chatIndex = 0;
        _chatShown = offer.Line.Length;
        speaker.Wait = 999f;
        speaker.FaceAlong(_hero - speaker.Position);
        FaceHero(speaker.Position - _hero);
        GameAudio.Play("bookOpen", -10f, 150);
    }

    private bool WalkWithPorters()
    {
        if (WalkToFoodStall(withPorters: true)) return true;
        if (_marketDoor is not { } door || !CanOpenTownGuide) return false;
        // Stay outside the market. Trading or entering the hall is a separate decision.
        ClearWalk();
        WalkTo(TileCentre(door));
        if (_walkPath.Count == 0) return false;
        _walkingToPlaza = true;
        LightStreetWalk();
        return true;
    }

    private void AnswerRoadTalk(bool walk)
    {
        if (_roadTalk is not { } offer || !RoadTalkActive) return;
        _roadTalk = null;
        _caller = null;
        EndChat();
        _townActionCaption!.Hide();
        if (!walk) { _heardCall = true; return; }
        if (_run is not { Hero: { } hero } run) return;
        string who = offer.Speaker.Id >= 0 ? run.PersonName(offer.Speaker.Id) : FolkLabel(offer.Speaker);
        // Searchers only walk to a milestone. Passage and fare are decided at the sign.
        bool started = false;
        if (LeadStillHere(offer))
        {
            if (offer.Watch is { Local: true, Won: true } && BesideRiceStall)
            {
                _heardCall = true;
                FaceFoodStall();
                return;
            }
            if (offer.Watch is { Won: true }) started = WalkWithPorters();
            else if (offer.Trail != null)
            {
                // A turn can pass while listening.
                if (FreshSighting(offer) is { } next && run.World.QuoteRoadDeparture(hero, offer.To) != null)
                {
                    var trip = TownDirections.ForNews(_region, offer.To, hero.Army, next with { Words = "" });
                    started = WalkOutToRoad(trip);
                    if (started) run.RememberNews(offer.Speaker.Id, next);
                }
            }
            else if (offer.Watch.HasValue || run.World.QuoteRoadDeparture(hero, offer.To) != null)
                started = WalkOutToRoad(new TownDirections(_region, offer.To, hero.Id, who, offer.Site, offer.Venue,
                    Searcher: offer.Watch is { Won: false } ? SearcherOnTrail(offer.To) : -1)
                {
                    Contact = offer.Contact,
                    LocalSpeaker = offer.Watch == null && offer.Contact == null && offer.Site < 0
                        && offer.Venue is "market" or "tavern" ? Math.Max(-1, offer.Speaker.Id) : null,
                });
        }
        if (!started)
        {
            _nextCall = 0f;
            SetBuilderFooter(Loc.T("지금은 길을 떠날 수 없다"));
            _flash = 2.5f;
            return;
        }
        if (offer.Watch.HasValue)
        {
            _heardCall = true;
            JoinWatch();
        }
        run.Note($"{who}  “{offer.Line}”");
    }

    private bool RoadTalkKey(InputEventKey key)
    {
        if (!key.Pressed || key.AltPressed || key.CtrlPressed || key.MetaPressed) return false;
        if (key.Keycode == Key.Escape && _approachingLead?.Watch != null)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (RoadTalkActive && key.Keycode is Key.E or Key.Enter or Key.KpEnter or Key.Space or Key.Escape)
        {
            if (!key.Echo) AnswerRoadTalk(key.Keycode is not (Key.Escape or Key.Space));
            return true;
        }
        if (!key.ShiftPressed || key.Keycode != Key.E || !CanHearCall) return false;
        if (_hostCall != null) return false;
        if ((_trailCall || !_callBounds.HasArea()) && NearWatchTrace(out _))
        {
            if (!key.Echo) FollowWatchTrace();
            return true;
        }
        if (_trailCall || !_callBounds.HasArea()) return false;
        if (!key.Echo && _caller is { } offer) ApproachCaller(offer);
        return true;
    }

    private bool HitsWatchCaller(Vector2 at)
    {
        if (_heardCall || !CanMeetCaller || WatchSpeaker is not { } speaker || SignedDoorAt(at) != null) return false;
        var target = NpcAtView(at, direct: false, out int slot);
        return target == speaker || (SpatialActive
            ? target != null && InWatch(target) && _spatial!.IsPorterLoad(slot)
            : HitsFlatWatchLoad(at));
    }

    private bool RoadTalkHit(Vector2 at) => RoadTalkActive ? TownActionBounds()?.HasPoint(at) == true
        : (_callBounds.HasPoint(at) && CanHearCall) || HitsWatchCaller(at);

    private bool ClickRoadTalk(Vector2 at)
    {
        if (RoadTalkActive)
        {
            if (TownActionBounds()?.HasPoint(at) != true) return false;
            AnswerRoadTalk(true);
        }
        else if (_houseCall >= 0 && _callBounds.HasPoint(at) && CanHearCall)
            WalkHouseTrack(_followBounds.HasPoint(at) && _secondCall >= 0 ? _secondCall : _houseCall);
        else if (_trailCall && _callBounds.HasPoint(at) && NearWatchTrace(out _)) FollowWatchTrace();
        else if (_hostCall is { } host && _callBounds.HasPoint(at) && CanHearCall)
        {
            if (host == DepartingHost || OnWorkWalk(host)) TryFollowResident(host);
            else VisitWaitingWorker(host);
        }
        else if (_followBounds.HasPoint(at) && CanHearCall && _caller is { } walking) TryFollowResident(walking.Speaker);
        else if (!_trailCall && _callBounds.HasPoint(at) && CanHearCall && _caller is { } offer) ApproachCaller(offer);
        else if (HitsWatchCaller(at) && WatchInvitation() is { } watch) ApproachCaller(watch);
        else return false;
        return true;
    }

    private string? StopPlace(Npc person, bool compact = false)
    {
        if (WalkingAfterWork(person) || CanVisitWorkStop(person))
            return compact && Loc.IsEnglish && person.AfterWorkVenue == "plaza" ? "Square" : AfterWorkPlace(person);
        if (person.Trade is { } trade && WalkingToWork(person)) return LifeText.Venue(trade);
        if (ReturningBowl(person)) return LifeText.Venue("tavern");
        if (HasWarmBowl(person)) return Loc.IsEnglish ? "Home" : "집";
        if (_hostTrip is not { } trip || trip.Walker != person || trip.Path != person.Path) return null;
        if (trip.Venue is { } venue)
            return compact && Loc.IsEnglish && venue == "tavern" ? "Inn" : LifeText.Venue(venue);
        // A stop without a venue can also be a bend in the street.
        var stop = trip.Path.Count > 0 ? trip.Path[^1] : TileOf(person.Position);
        if (person.Id >= 0 && _run!.World.CharacterById(person.Id) is { } resident
            && FamilyDoor(resident) is { } home && Doorsteps(home).Contains(stop))
            return Loc.IsEnglish ? "Home" : "집";
        return null;
    }

    private string StopLabel(Npc person)
    {
        string name = person.Id < 0 ? FolkName(person) : _run!.PersonName(person.Id);
        return StopPlace(person) is { } place ? $"{name} → {place}" : name;
    }

    private Npc? RejoinWorker => (_searchShift?.Person ?? RememberedWalker) is { } known && !WatchHasPriority && _gateHost == null
        && HasWorkPriority(known) && CanAccompany(known) ? known : null;

    private Npc? NearbyWorker()
    {
        if (RejoinWorker is { } known) return known;
        // Offer the nearest worker across open paving.
        // News and other street choices still have their own shortcuts.
        Npc? best = null;
        float nearest = 72f * 72f;
        var visible = new Rect2(8f, 36f, Width - 16f, Height - 52f);
        foreach (var npc in _npcs)
        {
            if (!OnWorkWalk(npc) || npc.Trade == null) continue;
            float distance = npc.Position.DistanceSquaredTo(_hero);
            if (distance >= nearest || !visible.HasPoint(ToView(npc.Position))
                || !CanFollowResident(npc) || !OpenHostLane(_hero, npc.Position)) continue;
            nearest = distance;
            best = npc;
        }
        // Keep Ctrl+E usable after the last step. Give an active lead
        // and a worker who is still walking the same priority as before.
        if (best != null || _caller is { Speaker.Indoors: false } call && !_heardCall && LeadStillHere(call))
            return best;
        foreach (var npc in _npcs)
        {
            if (!AtOrdinaryWorkStop(npc)) continue;
            float distance = npc.Position.DistanceSquaredTo(_hero);
            if (distance >= nearest || !visible.HasPoint(ToView(npc.Position))
                || !CanAccompany(npc) || !OpenHostLane(_hero, npc.Position)) continue;
            nearest = distance;
            best = npc;
        }
        return best;
    }

    // A roof sign can move around this space while the chosen worker is
    // outside the street camera or behind the clock.
    private Rect2 ReunionSpace => new(116, Mathf.Ceil(HeaderHeight / Scale.Y + 3), 186, 17);

    private void PaintRoadCall(Node2D canvas)
    {
        _hostCall = null;
        _houseCall = _secondCall = -1;
        _followBounds = _callBounds = default;
        _trailCall = false;
        // While walking, neither residents nor square guides offer a choice.
        if (!CanHearCall)
        {
            _readingCall = null;
            return;
        }
        PrepareStreetCalls();
        Vector2 Above(Npc person, float height) => (CameraView?.ProjectRoomSpeech(person.Position, height)
            ?? ToView(person.Position) - Vector2.Down * (height * _zoom)).Round();
        float crown = SpriteSize * .5f - PersonSpriteOffset.Y * PersonScale;
        if (DepartingHost is { } host && (!WatchHasPriority || HasWarmBowl(host) || CarriesTablewareOrRice(host)))
        {
            PaintCallAt(canvas, Above(host, crown), StopLabel(host), false, hostCall: true);
            if (_callBounds.HasArea()) _hostCall = host;
            return;
        }
        if (PaintHouseCall(canvas)) return;
        _trailCall = NearWatchTrace(out var trace);
        if (_trailCall)
        {
            string label = RiceWalker is { } neighbour ? StopLabel(neighbour) : _watchTrail!.Report.Won
                ? Loc.IsEnglish ? "Follow grain to market" : "낟알 따라 장터로"
                : Loc.IsEnglish ? "Follow the search" : "수색대 따라 길목으로";
            PaintCallAt(canvas, ToView(trace).Round(), label, false);
            return;
        }
        if (VisitedSill != null && OnPorch(_houseVisit) != null) return;
        if (!WatchHasPriority && _gateHost != null) return;
        if (!WatchHasPriority && NearbyWorker() is { } worker)
        {
            var above = Above(worker, crown);
            bool known = worker == RememberedWalker || worker == _searchShift?.Person;
            var workerTip = known ? above.Clamp(new Vector2(10, 33), new Vector2(Width - 10, Height - 18)) : above;
            var label = StopLabel(worker);
            bool waiting = CanVisitWorkStop(worker);
            PaintCallAt(canvas, workerTip, label, false, hostCall: true, waiting: waiting, known: known);
            if (known && !_callBounds.HasArea())
            {
                // A distant worker can be behind the clock and several signs.
                // Keep a directional cue in the clear strip between the town and guide.
                workerTip = ReunionSpace.GetCenter() + Vector2.Down * 17;
                PaintCallAt(canvas, workerTip, label, false, hostCall: true, waiting: waiting);
            }
            if (_callBounds.HasArea())
            {
                _hostCall = worker;
                if (above != workerTip)
                {
                    Vector2 arrow = (above - workerTip).Normalized() * 6;
                    canvas.DrawLine(workerTip, workerTip + arrow, UiPalette.GoldHi, 2f);
                    canvas.DrawLine(workerTip + arrow, workerTip + arrow.Rotated(.8f) * .65f, UiPalette.GoldHi, 2f);
                    canvas.DrawLine(workerTip + arrow, workerTip + arrow.Rotated(-.8f) * .65f, UiPalette.GoldHi, 2f);
                }
                return;
            }
            if (known) return;
        }
        if (_caller is not { } offer || _heardCall || offer.Speaker.Indoors) return;
        if (!LeadStillHere(offer)) return;
        Vector2 feet = ToView(offer.Speaker.Position);
        if (!new Rect2(5, 26, Width - 10, Height - 36).HasPoint(feet)) return;
        Vector2 tip = Above(offer.Speaker, offer.Watch.HasValue ? 26f : crown);
        PaintCallAt(canvas, tip, _callLabel, CanFollowResident(offer.Speaker),
            compact: offer.Watch.HasValue ? null : Loc.T("소식"));
    }

    private void PaintCallAt(Node2D canvas, Vector2 tip, string label, bool canFollow, bool hostCall = false,
        bool squareCall = false, bool waiting = false, bool known = false, string? otherHome = null, int house = -1,
        string? compact = null)
    {
        string key = squareCall ? "B" : hostCall ? "Ctrl+E" : "Shift+E";
        if (squareCall) compact = IsMarketGuide ? Loc.T("장터 동행") : Loc.T("호위");
        if (hostCall)
        {
            compact = waiting ? Loc.T("만나기") : Loc.T("따라가기");
            label = $"{compact}  {label}";
        }
        string? join = !canFollow ? null : otherHome != null ? $"Ctrl+E {otherHome}" : Loc.T("Ctrl+E 따라가기");
        bool trail = _trailCall && !squareCall;
        // Keep both choices together whenever possible. Asking for full names
        // must not cost the player the second key when space is tight.
        if (compact != null && ShowCallDetail(label) && Place(new StreetCall(key, label, join))) return;
        if (Place(new StreetCall(key, compact ?? label, join))) return;
        if (join != null) Place(new StreetCall(key, compact ?? label));

        bool Place(StreetCall call)
        {
            Vector2 size = new Vector2(call.Width, StreetCall.Height) / Scale;
            if (size.X > Width - 8) return false;
            int slots = known ? 30 : trail ? 18 : 12;
            for (int slot = 0; slot < slots; slot++)
            {
                int i = slot % 6;
                float x = tip.X - size.X * (i % 3 == 0 ? .5f : i % 3 == 1 ? .1f : .9f);
                float dy = -size.Y - 5f - (i / 3) * (size.Y + 3f);
                if (trail && slot >= 6)
                {
                    // Tracks lie on the paving. Try below them, then above the crowd.
                    dy = slot < 12 ? 6f + (i / 3) * (size.Y + 3f) : dy - 2f * (size.Y + 3f);
                }
                else if (slot >= 6)
                {
                    // At the edge of a roof or the clock, try both shoulders.
                    int row = (slot - 6) / 2;
                    x = tip.X + (i % 2 == 0 ? -size.X - 10f : 10f);
                    dy = -size.Y * .5f + (row % 2 == 0 ? -(row / 2) : (row + 1) / 2) * (size.Y + 3f);
                }
                Rect2 area = CallArea(new Vector2(x, tip.Y + dy), size);
                if (CallBlocked(area))
                {
                    if (slot != slots - 1 || FreeCallBeside(tip, size, tip.X > Width / 2f) is not { } gap) continue;
                    area = gap;
                }
                area = DrawStreetCall(canvas, area, tip, call, label, squareCall && IsMarketGuide, house);
                if (squareCall) _squareCall = area;
                else _callBounds = area;
                return true;
            }
            return false;
        }
    }
}
