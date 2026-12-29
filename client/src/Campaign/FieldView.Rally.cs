using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The gate and the milestone are two distinct decisions. Nothing is spent
    // on a walk, and the road remains usable if the player changes their mind.
    internal Action<RallyOffer>? RallyRequested { get; set; }
    private (CampaignWorld World, int Tick, int Hero, int Town)? _rallyStamp;
    private RallyOffer? _rallyOffer, _rallyWalk;
    private RallyReport? _rallyReport;
    private (RallyOffer Offer, Vector2 Stop)? _waitingCart;
    private bool _rejoiningCart;
    private bool WaitingForEscort => _waitingCart is { } wait && _rallyOffer == wait.Offer && _rallyCart != null;
    private Vector2? _rallyCart;
    private const float FlagGap = 26f;
    private const float CartGap = SavedEscortPost.MaxTravel16 / 16f - FlagGap;
    private static readonly Vector2 CartSize = new Vector2(55, 38) * TownSpatialView.RallyCartScale;
    private static readonly Vector2 StandardSize = new Vector2(40, 56) * TownSpatialView.RallyFlagScale;
    private Vector2 _cartJoin;
    private Vector2[] _cartApproach = [];
    private float _cartApproachLength, _cartProgress;
    private Vector2 _parkedFlag;
    private Vector2 _rallyFlag;
    private Rect2 _rallyHit;
    private int _watchFirstSlot, _watchEndSlot;
    private int _rallyPhase;

    private bool RallyReady => _rallyWalk is { } walk && !_onTownRoad && _walkTo == null
        && !_moving && _nearExit?.Region == walk.To;
    private int CartState => _rallyReport is { } r ? r.Won ? 1 : -1 : 0;
    // A local watch has already unloaded inside. Its formation closes round
    // the standard on the old cart footing, without a second load at the gate.
    private bool LocalStandard => _rallyReport is { Local: true, Won: true };
    private bool CartAtMarket => _rallyReport is { Local: false, Won: true }
        && _run?.MarketGrain(_region) != null;
    private int CartLoad => _rallyReport is not { } report ? _rallyOffer?.Delivery(0) ?? 0
        : CartAtMarket || _run?.ArrivedWatches.GetValueOrDefault(_region) == report
            || _run?.RecentRiceHandoff(_region)?.Day == report.Offer.Day ? 0
        : report.Grain - (ReturningPorterFeet.HasValue ? 1 : 0);
    private bool CanMeetCart => _rallyCart is { } post && TownWalkAllowed && !_moving && _walkTo == null
        && (_rallyWalk == null ? WaitingForEscort || _hero.DistanceSquaredTo(_gate) < 110f * 110f
            || _rallyReport is { Local: true } && _hero.DistanceSquaredTo(post) < 48f * 48f : RallyReady);

    // Stop the file, not the assignment. The leader may leave the head of
    // the column and walk all the way back past the cart and its standard.
    private void HaltRallyWalk()
    {
        if (_rallyWalk is { } offer && _onTownRoad && _walkTo != null && _rallyCart != null)
        {
            CaptureRallyTrail();
            _waitingCart = (offer, _hero);
            _rallyWalk = null;
            _rallyHit = default;
        }
        CancelFieldWalk();
    }

    private void ForgetWaitingCart()
    {
        if (_waitingCart == null) return;
        if (_rejoiningCart) CancelFieldWalk();
        _waitingCart = null;
        _rallyCart = null;
        _rallyHit = default;
        ClearCartColumn();
    }

    private bool UpdateRally(CampaignWorld world)
    {
        var before = (_rallyCart, _rallyFlag, _rallyPhase, _rallyReport, _rallyWalk, _rallyOffer);
        if (_run is not { Autoplay: false, Hero: { Army: < 0, TravelTo: < 0 } hero } run
            || OnWay || !_hasTown || _sea || Peek || _postcardFrame)
        {
            _rallyCart = null;
            _rallyWalk = null;
            ForgetWaitingCart();
            _rallyStamp = null;
            ClearCartColumn();
            ClearReturningPorter();
            return before._rallyCart != null;
        }

        var stamp = (world, world.Tick, hero.Id, _region);
        bool refresh = stamp != _rallyStamp;
        if (refresh)
        {
            if (_rallyStamp is not { } old || old.World != world || old.Hero != hero.Id || old.Town != _region)
            {
                _rallyWalk = null;
                _rallyCart = null;
                ForgetWaitingCart();
                _rallyHit = default;
                ClearCartColumn();
                ClearReturningPorter();
            }
            _rallyStamp = stamp;
            // The toppled cart at the gate points to the salvage on this road.
            // Once picked clean, neither the wreck nor its invitation remains.
            _rallyReport = world.RallyAt(_region) is { } r
                && (r.Won || world.Ways[r.Offer.Way].Remains >= CampaignWorld.SpentStock)
                && (r.Offer.Day == world.Day
                    || r.Offer.Day + 1 == world.Day && (r.Local
                        ? _rallyWalk == null && _waitingCart == null
                        : world.Tick % CampaignWorld.TicksPerDay == 0)) ? r : null;
            if (_rallyReport != before._rallyReport)
            {
                _rallyHit = default;
                if (_rallyReport is { Local: true } || before._rallyReport is { Local: true })
                    _rallyCart = null;
            }
            _searchVolunteer = SearchVolunteer(run, _rallyReport);
            _rallyOffer = _rallyReport == null ? world.QuoteRally(hero) : null;
            if (_rallyOffer is { } offer && (offer.Town != _region || !_exits.Exists(e => e.Region == offer.To)))
                _rallyOffer = null;
            if (_rallyWalk != _rallyOffer && _rallyWalk != null) CancelFieldWalk();
        }
        // Distance alone never disbands a column on this field. A new offer,
        // a different guide or leaving the field ends that particular watch.
        if (_waitingCart != null && (!WaitingForEscort || _gateGuide != null)) ForgetWaitingCart();
        if (_rallyWalk == null && _waitingCart == null)
        {
            if ((_rallyOffer == null || _gateGuide != null) && _rallyReport == null)
                _rallyCart = null;
            else if (_rallyCart == null || before._rallyWalk != null || _rallyCart.Value.DistanceTo(_gate) > 122f)
                PlaceRallyCart();
        }
        else if (_rallyWalk != null && !_rallyHalt.HasValue)
        {
            // The cart rolls from its parking spot to the first footprint while
            // the column opens up. Thereafter it follows the actual turns.
            _cartProgress = Math.Min(CartGap + FlagGap, _cartProgress + _localRouteTravelled);
            _rallyCart = ColumnFoot(CartGap, _rallyCart ?? _hero);
            _rallyFlag = ColumnFoot(CartGap + FlagGap, _rallyFlag);
        }
        _rallyPhase = _rallyCart == null || GameOptions.LowGraphics || UiFx.Still ? 0 : (int)(_time * 5f) & 7;
        bool changed = UpdateReturningPorter(run, refresh);
        changed |= UpdateCartColumn();
        changed |= UpdateEscort();
        return changed || before != (_rallyCart, _rallyFlag, _rallyPhase, _rallyReport, _rallyWalk, _rallyOffer);
    }

    // The standard follows the cart round each bend instead of flipping
    // between its left and right edges whenever the road changes direction.
    private Vector2 ColumnFoot(float gap, Vector2 previous)
    {
        float remaining = gap - _cartProgress;
        Vector2 point;
        if (remaining <= 0f || _cartApproach.Length == 0)
            point = FieldFollowerMotion.Sample(ColumnHead, RallyTrail, gap,
                static (a,b) => a.DistanceTo(b), static (a,b,t) => a.Lerp(b,t)).Feet;
        else if (remaining > CartGap)
            point = _parkedFlag.Lerp(_cartApproach[^1], _cartProgress / FlagGap);
        else
            point = FieldFollowerMotion.Sample(_cartJoin, _cartApproach, _cartApproachLength * remaining / CartGap,
                static (a,b) => a.DistanceTo(b), static (a,b,t) => a.Lerp(b,t)).Feet;
        return Walkable(point) ? point : previous;
    }

    private void PlaceRallyCart()
    {
        ClearCartColumn();
        _rallyCart = null;
        // Meet the returning traveller on their side of the gate. Pick once
        // when the field opens, never as the hero orbits the parked formation.
        int firstSide = _rallyReport is { Local: true } && _hero.X > _gate.X + 32 ? 1 : -1;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int side = attempt == 0 ? firstSide : -firstSide;
            var feet = ClosestFieldFooting(_gate + new Vector2(75 * side, 43), 24);
            if (!Walkable(feet) || IsWater(feet) || feet.DistanceTo(_gate) < 48f) continue;
            _rallyCart = feet;
            var flag = ClosestFieldFooting(feet + new Vector2(FlagGap * side, -3));
            _rallyFlag = !LocalStandard && CanWalkStraight(feet, flag) ? flag : feet;
            if (CartState < 0)
            {
                // A bearer needs more space than a flag. Leave the downhill
                // wheel visible, with the lamp on the road side of the wreck.
                foreach (var offset in new Vector2[] { new(22 * side, 33), new(38 * side, 0), new(0, 37) })
                {
                    var verge = feet + offset;
                    if (IsWater(verge) || !CanWalkStraight(feet, verge)
                        || _decor.Exists(d => d.Feet.DistanceSquaredTo(verge) < 16 * 16)) continue;
                    _rallyFlag = verge;
                    break;
                }
            }
            return;
        }
    }

    private void PlanCartApproach(Vector2 join)
    {
        _cartJoin = join;
        _parkedFlag = _rallyFlag;
        _cartProgress = _cartApproachLength = 0;
        _cartApproach = [];
        if (_rallyCart is not { } parked) return;
        // Crossing the bank diagonally would cut through water. Reuse the
        // ground planner in reverse, without altering the hero's own route.
        if (CanWalkStraight(join, parked)) _cartApproach = [parked];
        else
        {
            var bends = new Queue<Vector2>();
            if (!PlanFieldWalk(join, parked, bends)) return;
            _cartApproach = bends.ToArray();
        }
        Vector2 from = join;
        foreach (var step in _cartApproach)
        {
            _cartApproachLength += from.DistanceTo(step);
            from = step;
        }
    }

    private void MeetRally()
    {
        if (!CanMeetCart || _rallyOffer is not { } offer || _run is not { Hero: { } hero } run
            || run.AwaitingBattle != null || run.AutoResolvingBattle != null || SceneFade.Busy) return;
        if (run.World.QuoteRally(hero) != offer) return;
        if (RallyReady)
        {
            RallyRequested?.Invoke(offer);
            return;
        }
        BeginRallyWalk(offer);
    }

    // The town walk can reach this gate before the first field frame. Initialise
    // the cart here too, or the stamp change would discard the walk next frame.
    internal bool BeginRallyWalk(RallyOffer offer)
    {
        if (!TownWalkAllowed || _run is not { } run || _region != offer.Town
            || !run.CanLeadRally(offer)) return false;
        UpdateRally(run.World);
        // A new order from the square supersedes yesterday's local watch,
        // but simply passing the gate leaves the homecoming visible.
        bool replace = _rallyReport is { Local: true } old && old.Offer.Day < offer.Day;
        if (_rallyOffer != offer && !replace || !WaitingForEscort && _hero.DistanceSquaredTo(_gate) >= 110f * 110f)
            return false;
        int index = _exits.FindIndex(e => e.Region == offer.To);
        if (index < 0 || index >= _roads.Count) return false;
        if (_waitingCart is { } waiting && !AtFileHead(waiting.Stop))
        {
            // Return on foot using the ordinary bridge and collision checks.
            // A second interruption cancels only this approach. Revalidate
            // the post on arrival, and leave the battle itself to the player.
            if (!WalkToFieldPoint(waiting.Stop, () =>
            {
                _onTownRoad = _rejoiningCart = false;
                _townLook = Vector2.Zero;
                if (_waitingCart == waiting && AtFileHead(waiting.Stop)
                    && !SceneFade.Busy) BeginRallyWalk(offer);
            })) return false;
            run.Time.Pause();
            _onTownRoad = _rejoiningCart = true;
            _rallyHit = default;
            LightPlannedWalk();
            return true;
        }
        // The path follower treats the last hundredth of a step as arrived.
        if (_waitingCart is { } post) _hero = post.Stop;
        if (!WalkAlongLane(BranchLane(index))) return false;
        if (replace)
        {
            ReplaceOldWatch(offer);
        }
        if (_waitingCart == null || !RallyTrailMatchesStop)
        {
            ClearRallyTrail();
            PlanCartApproach(_hero);
        }
        _waitingCart = null;
        _rallyHit = default;
        run.Time.Pause();
        _guide = null;
        _rallyWalk = offer;
        _onTownRoad = true;
        _fieldArrival = () => { _onTownRoad = false; _townLook = Vector2.Zero; };
        LightPlannedWalk();
        GameAudio.Play("bong_001", -7f, 180);
        return true;
    }

    private bool AtFileHead(Vector2 stop) => _hero.DistanceSquaredTo(stop) < .0001f;

    private void ReplaceOldWatch(RallyOffer offer)
    {
        _rallyReport = null;
        _rallyOffer = offer;
        _rallyHit = default;
        _searchVolunteer = -1;
        PlaceRallyCart();
    }

    private void EnterWithPorters(RallyReport report)
    {
        if (!TownWalkAllowed || _run!.ReturningPorters(_region) != report) return;
        if (_onTownRoad) { CancelFieldWalk(); return; }

        // A click from the road and E at the cart meet at the same sill. A
        // second E at the sill must never walk us backwards to play a cue.
        Vector2 sill = _gate + Vector2.Down * 2f;
        if (_nearGate && (_hero.Y <= sill.Y + 2f || !CanWalkStraight(_hero, sill)))
        {
            CrossWithPorters(report);
            return;
        }
        if (!WalkToFieldPoint(sill, () =>
        {
            _onTownRoad = false;
            _townLook = Vector2.Zero;
            _crossingPorters = false;
            if (!EnterForNight(report.Offer.Town)) CrossWithPorters(report);
        }, approach: true)) return;

        _onTownRoad = _crossingPorters = true;
        LightPlannedWalk();
    }

    private bool _crossingPorters;

    private void CrossWithPorters(RallyReport report)
    {
        // The cart can settle, or the hero can be recalled, during the approach.
        if (!TownWalkAllowed || _run is not { } run || run.ReturningPorters(_region) != report
            || _hero.DistanceSquaredTo(_gate) >= Reach * Reach) return;
        run.ReturningWithWatch = report;
        try { TownEntered?.Invoke(); }
        finally { run.ReturningWithWatch = null; }
    }

    private void VisitRallyMarket(RallyReport report)
    {
        if (_run?.World.RallyAt(_region) != report || SearchRoad != null || SceneFade.Busy) return;
        string? venue = report.Won ? "market" : null;
        int? receiver = CartAtMarket ? _run.MarketGrain(_region)?.Receiver : null;
        if (!_nearGate)
        {
            WalkToTownGate(square: true, venue: venue, worker: receiver);
            return;
        }
        GateDestinationWorker = receiver;
        try { CrossTownGate(_region, square: true, venue: venue); }
        finally { GateDestinationWorker = null; }
    }

    private bool RallyKey(InputEventKey key)
    {
        if (!key.Pressed || key.ShiftPressed || key.MetaPressed || key.CtrlPressed || key.AltPressed) return false;
        if ((_rallyWalk != null || _rejoiningCart) && TownWalkAllowed
            && (key.Keycode == Key.Escape || _onTownRoad && _walkTo != null
                && key.Keycode is Key.E or Key.Enter or Key.KpEnter))
        {
            if (!key.Echo) HaltRallyWalk();
            return true;
        }
        if (key.Keycode != Key.B && !(key.Keycode == Key.E && RallyReady)) return false;
        if (!CanMeetCart) return false;
        if (_rallyReport is { } local && (local.Local || CartAtMarket) && SearchRoad == null)
        {
            if (!key.Echo) VisitRallyMarket(local);
            return true;
        }
        if (_rallyOffer == null) return false;
        if (!key.Echo) MeetRally();
        return true;
    }

    private Rect2 FlatRallyBounds(Vector2 feet, Vector2 size, Vector2 offset) =>
        new((feet - _camera + offset - size * .5f).Round(), size);

    private bool CoversEscort(Rect2 box, Vector2 cart)
    {
        bool Covers(Vector2 foot, float halfWidth, float height)
        {
            var mark = FieldPoint(foot, -_camera);
            return box.Intersects(new Rect2(mark.X - halfWidth, mark.Y - height, 2f * halfWidth, height + 4f));
        }
        if (Covers(cart, 27f, 28f) || Covers(_rallyFlag, 13f, 32f)) return true;
        for (int i = 0; i < _escortCount; ++i)
            if (Covers(_escort[i].Feet, 11f, 22f)) return true;
        return false;
    }

    private bool ClickRally(Vector2 at)
    {
        if (!CanMeetCart || ColumnCartFeet is not { } feet
            || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)) return false;
        var porters = _run?.ReturningPorters(_region);
        if (_rallyOffer == null && porters == null && _rallyReport is not { Local: true } && !CartAtMarket) return false;
        bool HitCart() => SpatialActive ? _spatial!.HitsFieldCart(at)
            : TownSpatialView.RallyInk(TownSpatialView.RallyCartTexture(CartState, CartLoad),
                (at - FlatRallyBounds(feet, CartSize, TownSpatialView.RallyCartOffset).Position)
                    / TownSpatialView.RallyCartScale);
        bool HitFlag()
        {
            Vector2 pixel;
            var shift = TownSpatialView.RallyOffset;
            if (!SpatialActive) pixel = at - FlatRallyBounds(_rallyFlag, StandardSize, shift).Position;
            else if (!_spatial!.TrySpritePixel(at, _rallyFlag, StandardSize, shift, out pixel, out _)) return false;
            return TownSpatialView.RallyInk(TownSpatialView.RallyTexture(CartState > 0, _time, UiFx.Still),
                pixel / TownSpatialView.RallyFlagScale);
        }
        if (_rallyReport is { Local: true } local)
        {
            if (SearchRoad != null || _captionClockBounds.HasPoint(at) || FieldActionOverlaps(new Rect2(at, Vector2.One)))
                return false;
            // The two pennants have a slit down the middle. A tap between
            // them still belongs to the standard if its visible ink is within
            // one logical pixel. Each sample keeps the normal depth test.
            bool PartyAt(Vector2 point) => _spatial!.HitsFieldParty(point, _watchFirstSlot, _watchEndSlot);
            if (!_rallyHit.HasPoint(at) && !HitsWreck(at) && !(SpatialActive
                ? PartyAt(at) || local.Won && (PartyAt(at + Vector2.Right) || PartyAt(at + Vector2.Left)
                    || PartyAt(at + Vector2.Up) || PartyAt(at + Vector2.Down))
                : local.Won && HitFlag() || HitsFlatEscort(at))) return false;
            VisitRallyMarket(local);
            return true;
        }
        if (!_rallyHit.HasPoint(at) && !HitCart() && !HitFlag()
            && !(WaitingForEscort && (SpatialActive ? _spatial!.HitsFieldParty(at, _watchFirstSlot, _watchEndSlot)
                : HitsFlatEscort(at)))
            && !(porters != null && HitsReturningPorter(at))) return false;
        if (CartAtMarket && _rallyReport is { } stored) VisitRallyMarket(stored);
        else if (porters is { } report) EnterWithPorters(report);
        else MeetRally();
        return true;
    }

    private void StageRally(TownSpatialView spatial, Color light)
    {
        var cart = ColumnCartFeet;
        // A wreck stays where it fell. Clear the rig on leaving the road
        // even if the field mesh survives the next visit.
        spatial.ShowFieldCart(CartState < 0 || LocalStandard ? null : cart, ColumnCartHeading, CartLoad, ColumnCartRoll);
        if (!StageRoadWreck(spatial)) spatial.ShowFieldWreck(CartState < 0 ? cart : null, ColumnCartHeading);
        if (cart == null) return;
        Color tint = light.Lerp(Colors.White, .24f);
        _watchFirstSlot = spatial.StreetSpriteCount;
        if (CartState >= 0) spatial.ShowRally(_rallyFlag, CartState > 0, _time, UiFx.Still, tint);
        StageEscort(spatial, tint);
        _watchEndSlot = spatial.StreetSpriteCount;
        StageReturningPorter(spatial, tint);
    }

    private void OrderRally(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || ColumnCartFeet is not { } feet) return;
        OrderEscort(order);
        OrderReturningPorter(order);
        if (CartState >= 0)
            order.Add((FieldDepth(_rallyFlag), () =>
            {
                WorldContactShadow.Draw(this, _rallyFlag - _camera, 1.1f * TownSpatialView.RallyFlagScale);
                DrawTextureRect(TownSpatialView.RallyTexture(CartState > 0, _time, UiFx.Still),
                    FlatRallyBounds(_rallyFlag, StandardSize, TownSpatialView.RallyOffset), false);
            }));
        if (LocalStandard) return;
        order.Add((FieldDepth(feet), () =>
        {
            WorldContactShadow.Draw(this, feet - _camera, 1.4f * TownSpatialView.RallyCartScale);
            DrawTextureRect(TownSpatialView.RallyCartTexture(CartState, CartLoad),
                FlatRallyBounds(feet, CartSize, TownSpatialView.RallyCartOffset), false);
        }));
    }

    private string LocalWatchLabel(CampaignRun run, RallyReport report)
    {
        string captain = run.PersonName(report.Offer.Hero);
        bool en = Loc.IsEnglish;
        if (report.Won)
            return en ? $"{captain}’s watch    B Grain at market" : $"{captain} 지휘    B 구휼미가 도착한 장터";
        if (CanJoinSearch && _searchLead is { } lead)
            return en ? $"{captain}’s cart lost    Shift+E Search with {SearchName(lead.Id)}"
                : $"{captain} 지휘    수레 파손    Shift+E {PeopleText.With(SearchName(lead.Id))} 수색";
        return en ? $"{captain}’s cart lost    B Enter town" : $"{captain} 지휘    수레 파손    B 마을로";
    }

    private void DrawRally()
    {
        _rallyHit = default;
        if (!CanMeetCart || ColumnCartFeet is not { } feet || _run is not { } run) return;
        bool en = Loc.IsEnglish;
        string line;
        if (_rallyReport is { } report)
        {
            int back = report.Offer.Guards - report.Losses;
            if (!report.Won && SearchRoad != null) return;
            line = report.Local ? LocalWatchLabel(run, report)
                : CartAtMarket
                ? en ? $"B  Grain at market    {back} guards home" : $"B  구휼미가 도착한 장터    {back}명 귀환"
                : CanJoinSearch && _searchLead is { } lead
                ? en ? $"Shift+E  Search with {SearchName(lead.Id)}    {back} home"
                    : $"Shift+E  {PeopleText.With(SearchName(lead.Id))} 수색    {back}명 귀환"
                : report.Won
                ? en ? $"Grain delivered  {report.Grain}    {back} guards home" : $"구휼미 {report.Grain} 도착    {back}명 귀환"
                : en ? $"Cart lost    {back} guards home" : $"수레를 잃었다    {back}명 귀환";
        }
        else if (_rallyOffer is { } q)
        {
            var to = run.RegionName(q.To);
            line = RallyReady
                ? en ? $"B/E  Guard for 30s  {q.Guards} locals    Esc  Stand down" : $"B/E  {q.Guards}명과 30초 방어    Esc  물러서기"
                : _waitingCart is { } wait ? !AtFileHead(wait.Stop)
                    ? en ? $"B  Rejoin escort    {to}" : $"B  호위대에 합류    {to} 방면"
                    : en ? $"B  Resume escort    {to}" : $"B  호위 계속    {to} 방면"
                : en ? $"B  Guard the grain cart    {to} road" : $"B  구휼 수레 호위    {to} 방면";
        }
        else return;

        if (CanJoinSearch && _shownSearchLead is { } bearer && _searchLead?.Id == bearer.Id
            && DrawSearchCall(line, bearer.Feet, feet)) return;

        _rallyHit = DrawRoadInvitation(line, feet, 18, RallyReady || WaitingForEscort);
    }

    // Slide along the same shoulder before leaving the person or cart.
    // Use the final clamped, rounded box for drawing, picking and later signs.
    private Rect2 DrawRoadInvitation(string words, Vector2 feet, float drop, bool docked = false)
    {
        Vector2 size = BirdCaptionSize(words);
        Vector2 at = FieldPoint(feet, -_camera);
        Vector2 hero = FieldPoint(_hero, -_camera);
        Vector2? searcher = _searchLead is { } search ? FieldPoint(search.Feet, -_camera) : null;
        Vector2? porter = ReturningPorterFeet is { } leader ? FieldPoint(leader, -_camera) : null;
        float shift = (at.X < hero.X ? -1 : 1) * size.X * .3f;
        Vector2 lower = at + Vector2.Down * drop;
        Vector2 upper = at + Vector2.Up * 42;
        Vector2 side = Vector2.Right * shift;
        Vector2 dock = new(Width / 2, Height - 24);
        Span<Vector2> slots = stackalloc Vector2[]
        {
            lower, lower + side, lower + Vector2.Down * 10, lower + side + Vector2.Down * 10,
            upper, upper + side, lower - side, upper - side,
            dock, new(at.X, dock.Y), dock + side * 2, dock - side * 2, dock + Vector2.Up * (size.Y + 6),
        };
        if (docked || !new Rect2(0, 0, Width, Height).HasPoint(at)) slots = slots[8..];
        var notice = ExitTagObstacle(_fieldNotice, GetGlobalTransformWithCanvas().AffineInverse());
        Rect2 chosen = BirdCaptionBox(dock, size);
        foreach (var centre in slots)
        {
            Rect2 candidate = BirdCaptionBox(centre, size);
            Rect2 safe = candidate.Grow(2f);
            if (safe.Position.Y < FieldHeaderHeight || safe.End.Y > Height - 4
                || safe.Grow(12).HasPoint(hero) || _captionClockBounds.Intersects(safe)
                || notice.Intersects(safe) || FieldActionOverlaps(safe) || SwallowOverlaps(safe)
                || searcher is { } lead && candidate.Grow(22).HasPoint(lead)
                || porter is { } home && candidate.Grow(20).HasPoint(home)
                || LandmarkLabelCrowded(safe)) continue;
            chosen = candidate;
            break;
        }
        _regionalPlaques.Add(chosen.Grow(3));
        return PaintBirdCaption(chosen, words);
    }

    // Keep the single actionable caption beside the actual lantern. Reserve
    // it before arranging the destination signs, even in reduced motion.
    private bool DrawSearchCall(string line, Vector2 feet, Vector2 cart)
    {
        var focus = RackPoint(feet, 12f);
        var hero = FieldPoint(_hero, -_camera);
        Vector2 size = BirdCaptionSize(line);
        float width = size.X;
        float side = focus.X < hero.X ? -1 : 1;
        for (int i = 0; i < 3; i++)
        {
            var centre = i == 2 ? FieldPoint(feet, -_camera) + Vector2.Down * 22
                : focus + new Vector2((i == 0 ? side : -side) * (width / 2 + 22), 0);
            centre.X = Mathf.Clamp(centre.X, width / 2 + 6, Width - width / 2 - 6);
            var box = BirdCaptionBox(centre, size);
            var area = box.Grow(3f);
            if (area.Position.Y < FieldHeaderHeight + 3 || area.End.Y > Height - 8
                || area.Grow(18).HasPoint(focus) || area.Grow(25).HasPoint(hero)
                || area.Grow(25).HasPoint(FieldPoint(cart, -_camera))
                || _captionClockBounds.Intersects(area) || FieldActionOverlaps(area)
                || LandmarkLabelCrowded(area) || SwallowOverlaps(area)) continue;
            _rallyHit = PaintBirdCaption(box, line);
            centre = box.GetCenter();
            _regionalPlaques.Add(_rallyHit.Grow(3));
            var tip = i == 2 ? new Vector2(centre.X, _rallyHit.Position.Y)
                : new Vector2(focus.X > centre.X ? _rallyHit.End.X : _rallyHit.Position.X, centre.Y);
            var step = i == 2 ? Vector2.Up : focus.X > centre.X ? Vector2.Right : Vector2.Left;
            for (int n = 0; n < 4; n++)
                DrawLine(tip + step * n - step.Orthogonal() * (3 - n),
                    tip + step * n + step.Orthogonal() * (3 - n), UiPalette.GoldHi, 1);
            return true;
        }
        return false;
    }
}
