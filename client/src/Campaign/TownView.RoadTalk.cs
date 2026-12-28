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
        if ((_errandWalk != null || WorkTrail != null || RestPartner != null) && (key.Keycode == Key.Escape || key.CtrlPressed && key.Keycode == Key.E))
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
            _acceptRoad = $"E {walk}  ·  {FieldView.RoadFare(ride)}";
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
                    Searcher: offer.Watch is { Won: false } ? SearcherOnTrail(offer.To) : -1) { Contact = offer.Contact });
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
        if (WalkingAfterWork(person) || WaitingWithGear(person))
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
        && ShowsWorkGear(known) && CanAccompany(known) ? known : null;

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
        if (CanHearCall && DepartingHost is { } host && (!WatchHasPriority || HasWarmBowl(host) || CarriesTablewareOrRice(host)))
        {
            PaintCallAt(canvas, (ToView(host.Position) - new Vector2(0, 22 * PersonScale * _zoom)).Round(),
                StopLabel(host), false, hostCall: true);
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
        if (CanHearCall && !WatchHasPriority && NearbyWorker() is { } worker)
        {
            var above = (ToView(worker.Position) - new Vector2(0, 22 * PersonScale * _zoom)).Round();
            bool known = worker == RememberedWalker || worker == _searchShift?.Person;
            var workerTip = known ? above.Clamp(new Vector2(10, 33), new Vector2(Width - 10, Height - 18)) : above;
            var label = StopLabel(worker);
            bool waiting = WaitingWithGear(worker);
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
        if (_caller is not { } offer || _heardCall || !CanHearCall || offer.Speaker.Indoors) return;
        if (!LeadStillHere(offer)) return;
        Vector2 feet = ToView(offer.Speaker.Position);
        if (!new Rect2(5, 26, Width - 10, Height - 36).HasPoint(feet)) return;
        float headroom = offer.Watch.HasValue ? 26f : 22f * PersonScale;
        Vector2 tip = (feet - new Vector2(0, headroom * _zoom)).Round();
        PaintCallAt(canvas, tip, _callLabel, CanFollowResident(offer.Speaker));
    }

    private void PaintCallAt(Node2D canvas, Vector2 tip, string label, bool canFollow, bool hostCall = false,
        bool squareCall = false, bool waiting = false, bool known = false, string? otherHome = null, int house = -1)
    {
        var font = PixelFont.Bold;
        const int size = 9;
        string actionKey = squareCall ? "B" : waiting ? (Loc.IsEnglish ? "Ctrl+E Meet" : "Ctrl+E 만나기")
            : hostCall ? (Loc.IsEnglish ? "Ctrl+E Follow" : "Ctrl+E 따라가기") : "Shift+E";
        float keyWidth = Mathf.Ceil(font.GetStringSize(actionKey, fontSize: size).X) + 10f;
        float width = keyWidth + Mathf.Ceil(font.GetStringSize(label, fontSize: size).X) + 10f;
        string join = otherHome != null ? $"Ctrl+E {otherHome}" : Loc.IsEnglish ? "Ctrl+E Follow" : "Ctrl+E 따라가기";
        float extra = canFollow ? Mathf.Ceil(font.GetStringSize(join, fontSize: size).X) + 10f : 0f;
        float callWidth = width;
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        Rect2 hero = new(ToView(_hero) - new Vector2(10, 22), new Vector2(20, 28));
        Rect2? action = TownActionBounds();
        Rect2? traveller = HostAtRest;
        // Fall back to the short invitation when the street is crowded.
        for (int slot = 0; slot < (known ? 30 : _trailCall ? 18 : extra > 0 || squareCall ? 12 : 6); slot++)
        {
            int i = slot % 6;
            width = callWidth + (slot < 6 || otherHome != null && slot < 12 ? extra : 0);
            float x = tip.X - width * (i % 3 == 0 ? 0.5f : i % 3 == 1 ? 0.1f : 0.9f);
            // Tracks lie at street level. Look below the tread and then
            // above the hero's head when signs occupy the near shoulder.
            float dy = slot < 6 || !_trailCall ? (i < 3 ? -25 : -43)
                : slot < 12 ? (i < 3 ? 10 : 30) : (i < 3 ? -61 : -80);
            if (known && slot >= 6)
            {
                // The clock or a rooftop can fill the entire upper corner.
                // Search down both shoulders before giving up the selected walk.
                int row = (slot - 6) / 3;
                x = tip.X + ((slot % 3) switch { 0 => -width - 10, 1 => 10f, _ => -width / 2 });
                dy = -8f + (row % 2 == 0 ? -(row / 2) : (row + 1) / 2) * 22f;
            }
            if (squareCall && slot >= 6)
            {
                // An eave or the clock can occupy the space above the pole.
                x = tip.X + (i % 2 == 0 ? -width - 22 : 22);
                dy = -7f + i / 2 * 18;
            }
            Vector2 pos = new(Mathf.Clamp(x, 4, Width - width - 4),
                Mathf.Clamp(tip.Y + dy, HeaderHeight / Scale.Y + 3, Height - 32));
            Rect2 area = new(pos.Round(), new Vector2(width, 17));
            Rect2 safe = area.Grow(2);
            if (safe.Intersects(clock) || safe.Intersects(hero) || action?.Intersects(safe) == true
                || traveller?.Intersects(safe) == true) continue;
            if (IntersectsCaption(_visibleVenueSigns, safe) || IntersectsCaption(_ambientBubbleBounds, safe)) continue;
            if (squareCall && safe.Intersects(_callBounds)) continue;
            if (squareCall) _squareCall = area;
            else _callBounds = area;
            if (width > callWidth)
                _followBounds = new Rect2(area.Position + Vector2.Right * callWidth, new Vector2(extra, area.Size.Y));
            DrawStreetCall(canvas, area, tip, actionKey, keyWidth, label, house: house);
            if (!squareCall && _followBounds.HasArea())
            {
                canvas.DrawRect(_followBounds.Grow(-2), new Color(otherHome != null ? "#853d1e" : "#235653"));
                canvas.DrawString(font, _followBounds.Position + new Vector2(5, 12), join, fontSize: size, modulate: UiPalette.Cream);
            }
            break;
        }
    }

    private void DrawStreetCall(Node2D canvas, Rect2 area, Vector2 tip, string key, float keyWidth, string label,
        bool market = false, int house = -1)
    {
        _callInk ??= UiTheme.Flat(new Color("#121923f5"), new Color("#d2a65e"), 4);
        Color ink = area.HasPoint(GetLocalMousePosition()) ? UiPalette.GoldHi
            : house == 0 ? new Color("#70f7c6") : house == 1 ? new Color("#ffac66")
            : market ? UiPalette.Jade : new Color("#ffcd71");
        Vector2 joint = tip.Clamp(area.Position, area.End);
        canvas.DrawLine(joint, tip, UiPalette.Void, 3f);
        canvas.DrawLine(joint, tip, ink, 1f);
        canvas.DrawCircle(tip, 2f, ink);
        canvas.DrawStyleBox(_callInk, area);
        canvas.DrawRect(new Rect2(area.Position + Vector2.One * 2, new Vector2(keyWidth - 3, 13)), ink);
        canvas.DrawString(PixelFont.Bold, area.Position + new Vector2(5, 12), key, fontSize: 9, modulate: UiPalette.Ink);
        canvas.DrawString(PixelFont.Bold, area.Position + new Vector2(keyWidth + 4, 12), label, fontSize: 9, modulate: UiPalette.Cream);
    }
}
