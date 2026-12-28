using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private (Army Army, Vector2 Feet, float Side)? _departingFlag;
    private (Army Own, int From, int Gate, int Exit, Army Target, Rect2 Hint)? _chaseOffer;

    private (Army Own, Army Rival, int Tick, bool Clear)? _branchCheck;

    private bool BranchReachable(Army own, Army rival)
    {
        var world = _run!.World;
        if (_branchCheck is { } check && check.Own == own && check.Rival == rival && check.Tick == world.Tick)
            return check.Clear;
        // A flag going the other way promises a turn here. A route round
        // a different pass would instead march all the way home first.
        bool clear = ArmyRoad.Separating(world, own, rival)
            ? (own.Path.Count == 0 || own.Path[^1] != rival.EdgeTo)
                && world.FindPath(own, own.EdgeTo, own.EdgeFrom) is { Count: 1 }
            : world.ForecastPursuit(own, rival)?.Chase != null;
        _branchCheck = (own, rival, world.Tick, clear);
        return clear;
    }

    // The arriving commander is no longer marching. The gate remains a
    // junction until we leave the muster ground, even on automatic arrival.
    private bool CanFollow(Army own, Army target)
    {
        if (OnContact || Peek || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)
            || _run is not { Autoplay: false, AutoResolvingBattle: null, AwaitingBattle: null } run
            || !run.Commands(own) || own is not { IsAlive: true, Militia: false, AtSea: false }
            || target is not { IsAlive: true, Node: < 0, State: ArmyState.Marching, AtSea: false }
            || own.Pursuing == target.Id || run.PendingArmyManeuver(own.Id) != null) return false;

        if (JourneyHeader)
        {
            if (!CanUseMarchControls || own.Node >= 0 || ArmyRoad.Current(run) is not { } leg || leg.Army != own
                || leg.From != own.EdgeFrom || _march?.From != leg.From || _march?.To != leg.To) return false;
            if (OnWay && ArmyRoad.Separating(run.World, own, target))
                return own.Pursuing < 0 && run.World.CanTurnMarchBack(own)
                    && run.Explorer?.Regions[leg.From] != RegionKnowledge.Unknown
                    && NearbyColumn() is { Separating: true, Framing: > 0f } receding
                    && receding.Company == target && BranchReachable(own, target);
            // A halt leaves us on the same leg. The actual standard ahead
            // can still be followed without reversing or leaving the field.
            if (leg.From == target.EdgeFrom && leg.To == target.EdgeTo)
            {
                if (own.Pursuing >= 0 || target.Progress <= own.Progress || run.World.IsDazed(own)
                    || run.Explorer?.Regions[leg.To] == RegionKnowledge.Unknown) return false;
                bool visible = OnGateMarch ? GateQuarry(leg) == target
                    : NearbyColumn() is { Approaching: false, Behind: false } ahead && ahead.Company == target;
                return visible && BranchReachable(own, target);
            }
            if (!OnWay || leg.To != target.EdgeFrom || leg.From == target.EdgeTo) return false;
        }
        else if (!AtCrossroads || _guide != null || _onTownRoad || _rallyWalk != null
            || GateCompany != own || own.Raiding || own.Pursuing >= 0 || own.Path.Count != 0
            || target.EdgeFrom != _region) return false;

        return !run.World.IsDazed(own) && DepartingColumn(own) == target && BranchReachable(own, target);
    }

    private void DrawDepartureAction()
    {
        _chaseOffer = null;
        if (_departingFlag is not { } flag || (MarchArmy ?? GateCompany) is not { } own || !CanFollow(own, flag.Army)) return;
        Vector2 offset = FlagOffset(flag.Side);
        Vector2 banner = SpatialActive ? _spatial!.StandardCentre(flag.Feet, offset) : flag.Feet - _camera + offset;
        float top = JourneyHeader ? WayHeaderHeight : FieldHeaderHeight;
        // A side label needs only the centre of the travelling cloth
        // clear of the header. Do not accept clicks through the strip.
        float clearance = JourneyHeader ? 5f : 10f;
        if (banner.Y < top + clearance || banner.Y >= Height - 22 || banner.X < 8 || banner.X >= Width - 8
            || _captionClockBounds.Grow(10).HasPoint(banner)) return;

        var other = flag.Army;
        string who = other.General >= 0 ? _run!.PersonName(other.General) : _run!.ArmyLabel(other.Id);
        string words = Hotkeys.Caption("map.follow") + (Loc.IsEnglish ? $"  Pursue {who}" : $"  {who} 추격");
        float width = Mathf.Min(Width - 12, PixelFont.Small.GetStringSize(words, fontSize: PixelFont.SmallSize).X + 16);
        // On the town approach the banner can be level with the clock or
        // the barracks tag. Keep the shortcut close to the actual cloth.
        for (int row = 0; row < 4; row++)
        {
            Vector2 preferred = banner + (row switch
            {
                0 => new Vector2(0, -24),
                1 => new Vector2(0, -47),
                2 => new Vector2(-width / 2 - 17, -8),
                _ => new Vector2(width / 2 + 17, -8),
            });
            float x = Mathf.Clamp(preferred.X, 6 + width / 2, Width - 6 - width / 2);
            // Along a steep lane the cloth is often directly under the
            // progress strip. Keep the side placements below that strip.
            float y = row >= 2 && JourneyHeader ? Mathf.Max(top + 12, preferred.Y) : preferred.Y;
            var centre = new Vector2(x, y);
            var box = new Rect2(centre - new Vector2(width / 2, 12), new Vector2(width, 24));
            if (box.Position.Y < top || _captionClockBounds.Intersects(box) || FieldActionOverlaps(box)
                || box.Grow(11).HasPoint(banner)
                || !JourneyHeader && (LandmarkLabelCrowded(box) || SwallowOverlaps(box))) continue;
            Rect2 hint = BirdCaption(centre, words);
            if (!JourneyHeader) _regionalPlaques.Add(hint.Grow(3));
            _chaseOffer = (own, JourneyHeader ? own.EdgeFrom : -1, other.EdgeFrom, other.EdgeTo, other, hint);
            return;
        }
    }

    private bool GateChaseKey(InputEventKey key)
    {
        if (InteractionOpen
            || Hotkeys.Match(key, HotkeyScope.Map, HotkeyScope.HeroMap) != "map.follow") return false;
        if (_chaseOffer is not { From: -1 })
            return ReturnSign is { PursuitBounds: { } hit } && hit.HasArea() && (key.Echo || FollowReturnTrail(hit.GetCenter()));
        if (!key.Echo) FollowDepartingFlag();
        return true;
    }

    private bool FollowDepartingFlag(Vector2? pointer = null)
    {
        if (_chaseOffer is not { } offer || _departingFlag is not { } flag) return false;
        if (pointer is { } p && !offer.Hint.HasPoint(p))
        {
            if (JourneyHeader && p.Y < WayHeaderHeight) return false;
            var offset = FlagOffset(flag.Side);
            bool hit = SpatialActive
                ? _spatial!.TrySpritePixel(p, flag.Feet, new Vector2(19, 21), offset, out _, out _)
                : new Rect2(flag.Feet - _camera + offset - new Vector2(10, 11), new Vector2(20, 22)).HasPoint(p);
            if (!hit) return false;
        }

        // Consume stale clicks rather than walking to the road underneath.
        if (flag.Army != offer.Target || flag.Army.EdgeFrom != offer.Gate || flag.Army.EdgeTo != offer.Exit
            || (JourneyHeader ? MarchArmy : GateCompany) != offer.Own || (JourneyHeader ? offer.Own.EdgeFrom : -1) != offer.From
            || !CanFollow(offer.Own, flag.Army)) return true;
        CommitPursuit(offer.Own, flag.Army);
        return true;
    }

    private void CommitPursuit(Army own, Army rival)
    {
        _chaseOffer = null;
        _run!.Pursue(own.Id, rival.Id);
        if (!JourneyHeader)
        {
            // Match MarchFromGate, including its single departure tick.
            ClearCrossroads();
            StepPausedField(_run);
            CancelFieldWalk();
        }
        _wayHeaderStamp = null;
        GameAudio.UiConfirm();
    }
}
