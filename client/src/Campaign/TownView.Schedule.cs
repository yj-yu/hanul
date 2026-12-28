using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// The townsfolk's day: each has a trade and a workplace (the smithy, the market, the office, the temple, the
/// harbour ...). Mornings they go to market, from mid-morning they walk to work and go in for a stint, at noon they
/// eat at the tavern or a stall, after work they gather in the square or at the tavern, and at night they go home.
/// A worker inside shows by the smoke and noise of the place; one coming out says where they have been.
/// Presentation only.
/// </summary>
public sealed partial class TownView
{
    private readonly List<(Vector2I Door, string Venue)> _workplaces = new();
    private Vector2I? _marketDoor;

    private void UpdateResidentMarketShift(Npc npc, Character resident)
    {
        Vector2I? work = _marketDoor.HasValue && _run!.World.IsWorkingMarketShift(resident) ? _marketDoor : null;
        npc.PaidMarketPartner = work.HasValue ? _run!.World.ActiveMarketPartnerOf(resident) ?? -1 : -1;
        if (work == npc.PaidMarketDoor)
        {
            return;
        }

        npc.PaidMarketDoor = work;
        npc.PaidMarketStand = null;
        npc.Wait = 0f;
        npc.Path.Clear();
        npc.Trade = work.HasValue ? "market" : null;
        if (work is { } door)
        {
            npc.Jitter = Vector2.Zero;
            WalkToMarketShoulder(npc, door);
        }
    }

    // A shift already under way outside this scene must not restart at the
    // far end of town on every visit. Keep live arrivals walking and never
    // displace a guest, the player's partner or a reserved return point.
    private void ResumeMarketStands(Vector2? reserved)
    {
        foreach (var worker in _npcs)
        {
            if (worker.PaidMarketStand is not { } stand || worker.Indoors
                || worker.PaidMarketPartner == _run!.HeroId || !OnOrdinaryRoute(worker)
                || worker == _searchShift?.Person || worker == _parted?.Person
                || (reserved is { } spot && TileOf(spot) == stand) || TileOf(_hero) == stand) continue;
            worker.Path.Clear();
            worker.Jitter = Vector2.Zero;
            worker.Position = TileCentre(stand);
            FaceMarketWork(worker);
        }
    }

    private void FaceMarketWork(Npc npc)
    {
        if (npc.PaidMarketStand is not { } stand || npc == _chatNpc)
        {
            return;
        }

        // Talking on the way clears the route. Resume at the interrupted
        // stone before rounding another corner, keeping the assigned place.
        if (!AtMarketStone(npc))
        {
            if (!OnOrdinaryRoute(npc) || WaitingForDeliveryTalk(npc) || !IsLocalStop(stand)) return;
            var from = TileOf(npc.Position);
            var path = PathTo(from, stand, local: true);
            if (from != stand && path.Count == 0) { npc.Wait = 1f; return; }
            npc.Jitter = Vector2.Zero;
            if (npc.Position != TileCentre(from)) path.Insert(0, from);
            npc.Path = path;
            return;
        }

        Vector2 load = MarketLoadPosition(npc, MarketCoworker(npc), out _);
        npc.FaceAlong(load - npc.Position);
    }

    private static bool AtMarketStone(Npc npc) =>
        !npc.Indoors && npc.Path.Count == 0 && npc.PaidMarketStand is { } stand && npc.Position == TileCentre(stand);

    private Npc? MarketCoworker(Npc npc)
    {
        foreach (Npc other in _npcs)
        {
            if (other.Id == npc.PaidMarketPartner && other.PaidMarketPartner == npc.Id && other.PaidMarketStand.HasValue)
            {
                return other;
            }
        }
        return null;
    }

    private Vector2 MarketLoadPosition(Npc npc, Npc? partner, out Vector2 outward)
    {
        // Both workers use the same point, even if only one is currently in the camera.
        Npc lead = partner is not null && partner.Id < npc.Id ? partner : npc;
        Npc? other = lead == npc ? partner : npc;
        Vector2I door = lead.PaidMarketDoor!.Value;
        Vector2 at = TileCentre(lead.PaidMarketStand!.Value);
        Vector2 entrance = TileCentre(door);
        outward = (at - entrance).Normalized();
        if (other?.PaidMarketStand is { } stand && SharedMarketSite(door, at, TileCentre(stand), out var midpoint))
        {
            outward = (midpoint - entrance).Normalized();
            return midpoint;
        }

        return at - outward * 8f;
    }

    private bool SharedMarketSite(Vector2I door, Vector2 at, Vector2 companion, out Vector2 midpoint)
    {
        midpoint = at.Lerp(companion, .5f);
        Vector2I tile = TileOf(midpoint);
        return at != companion && at.DistanceSquaredTo(companion) <= Tile * Tile * 2f && tile != door
            && IsLocalStop(tile) && _street[Index(tile)] && !IsWorkplaceDoor(tile);
    }

    private bool IsWorkplaceDoor(Vector2I tile)
    {
        foreach (var workplace in _workplaces)
        {
            if (workplace.Door == tile)
            {
                return true;
            }
        }
        return false;
    }

    private int StreetMarketWorkPose(Npc npc)
    {
        if (!AtMarketStone(npc) || npc == _chatNpc || npc == _streetSpeaker)
        {
            return -1;
        }

        // Coworkers use the same rhythm. The second begins just after the first.
        int partner = npc.PaidMarketPartner < 0 ? npc.Id : npc.PaidMarketPartner;
        float phase = (Math.Min(npc.Id, partner) & 3) * 0.35f + (npc.Id > partner ? -0.38f : 0f);
        return VenueWorkPose(npc.Culture, "market", close: npc == _nearNpc, phase: phase);
    }

    private float MarketSackLift(Npc first, Npc? second)
    {
        return Math.Max(Lift(StreetMarketWorkPose(first)), second is null ? 0f : Lift(StreetMarketWorkPose(second)));

        // A sack shifts during the lean, then settles onto the same pallet while the workers straighten.
        static float Lift(int frame) => frame switch
        {
            2 or 6 => 0.24f,
            3 or 5 => 0.65f,
            4 => 0.95f,
            _ => 0f,
        };
    }

    private void WalkToMarketShoulder(Npc npc, Vector2I door)
    {
        TownPlan plan = _plan!;
        Vector2I from = TileOf(npc.Position);
        // Leave the interaction point clear for the market keeper.
        ReadOnlySpan<Vector2I> shoulders =
        [
            new(0, 1), new(1, 0), new(-1, 0), new(0, -1),
            new(1, 1), new(-1, 1), new(1, -1), new(-1, -1),
            new(0, 2), new(2, 0), new(-2, 0), new(0, -2),
            new(1, 2), new(-1, 2), new(2, 1), new(-2, 1),
        ];
        // Prefer a reachable stone beside the other hand. If only distant
        // places remain, keep the normal assignment without a shared load.
        Vector2I? mate = OnGrainShift(npc) ? MarketCoworker(npc)?.PaidMarketStand : null;
        var across = mate.HasValue && _stallHall != null ? DoorOutward(_stallHall).Orthogonal() : Vector2.Right;
        for (int pass = mate.HasValue ? 0 : 2; pass < 3; pass++)
        foreach (Vector2I offset in shoulders)
        {
            Vector2I at = door + offset;
            if (!IsLocalStop(at) || !_street[at.Y * plan.Width + at.X] || IsWorkplaceDoor(at)) continue;
            if (mate is { } other)
            {
                // The cutaway compresses depth. Side by side, both workers
                // also fit in the window without moving either street actor.
                int rank = !SharedMarketSite(door, TileCentre(at), TileCentre(other), out _) ? 2
                    : across.Dot(at - other) == 0f ? 1 : 0;
                if (rank != pass) continue;
            }
            if (_npcs.Exists(worker => worker != npc && worker.PaidMarketStand == at)) continue;

            List<Vector2I> path = PathTo(from, at, local: true);
            if (from == at || path.Count > 0)
            {
                npc.Path = path;
                npc.PaidMarketStand = at;
                return;
            }
        }
    }

    /// <summary>The doors folk work behind, read once the town is laid out.</summary>
    private void FindWorkplaces()
    {
        _workplaces.Clear();
        _marketDoor = null;
        foreach (Placed placed in _placed)
        {
            if (placed.Venue is { } venue and not ("alley" or "yard") && placed.Door is { } door)
            {
                _workplaces.Add((new Vector2I(door.X, door.Y), venue));
                if (venue == "market")
                {
                    _marketDoor = new Vector2I(door.X, door.Y);
                }
            }
        }
    }

    /// <summary>Gives a townsperson a workplace (most of them; a few idle).</summary>
    private void AssignWork(Npc npc)
    {
        if (_workplaces.Count > 0 && _rng.Next(10) < 7)
        {
            (Vector2I door, string venue) = _workplaces[_rng.Next(_workplaces.Count)];
            npc.Work = door;
            npc.Trade = venue;
        }
    }

    /// <summary>Where a townsperson heads next by the hour, or null to wander.</summary>
    private Vector2I? ScheduledGoal(Npc npc, float hour)
    {
        if (npc.Id >= 0 || npc.Role != NpcRole.Folk)
        {
            return null;
        }

        if (DueAtWork(npc)) return CanCommute(npc) ? npc.Work : null;

        int roll = _rng.Next(10);
        if (hour < 9f)
        {
            return _marketDoor is { } market && roll < 5 ? market + new Vector2I(_rng.Next(-2, 3), _rng.Next(0, 2)) : null;
        }

        if (hour is >= 12f and < 13f)
        {
            return roll < 4 && _tavernDoor is { } tavern ? tavern + new Vector2I(_rng.Next(-1, 2), 1) : roll < 7 && _marketDoor is { } m ? m + new Vector2I(_rng.Next(-2, 3), 1) : null;
        }

        if (hour is >= 17f and < 22f)
        {
            return roll < 3 ? TileOf(PlazaPoint()) : null;
        }

        return null;
    }

    private bool AvailableForCommute(Npc npc) =>
        npc is { Id: < 0, Role: NpcRole.Folk, AtWork: false, Indoors: false, Homeward: false, PaidMarketShift: false }
        && OnOrdinaryRoute(npc) && !HasBasket(npc) && Collecting(npc) == null
        && npc != _chatNpc && npc != _approachingLead?.Speaker && npc != _unloader;

    private bool CanCommute(Npc npc) => DueAtWork(npc) && AvailableForCommute(npc);

    private bool WalkingToWork(Npc npc) =>
        npc.Path.Count > 0 && npc.Path[^1] == npc.Work && CanCommute(npc);

    // The campaign clock owns the shift, even when a visitor pauses the
    // calendar or returns to town from a save. Opening duty runs into the
    // ordinary morning shift without sending the worker out at nine.
    private bool DueAtWork(Npc npc) => npc.Work.HasValue && (Hour is (>= 9 and < 12) or (>= 13 and < 17)
        || npc.OpeningDay == _run!.World.Day && Hour is >= 5.5f and < 9f);

    // Leave enough room for the longest indoor walk including packing up.
    // Until closing, only the elapsed animation time advances.
    private const float AisleAllowance = 12f;

    /// <summary>On arriving at the workplace in working hours the worker goes in for a stint.</summary>
    private bool StartStint(Npc npc)
    {
        if (npc.Work is not { } work || TileOf(npc.Position) != work || !CanCommute(npc))
        {
            return false;
        }

        // A late arrival must leave the same gap as a restored worker
        // while the hero is still standing at that bench.
        int post = _inside?.Door == (work.X, work.Y) && npc.Trade is { } trade
            && WorkAisles.TryGetValue(trade, out var aisles)
            ? ClearWorkPost(work, aisles, _hero, share: true) : FreeWorkPost(work);
        if (post < 0) return false;
        OccupyWorkPost(npc, post);
        // Keep the old duration draw in the street RNG sequence. A known
        // opening worker has never consumed that draw on arrival or load.
        if (npc.OpeningDay != _run!.World.Day) _ = _rng.NextDouble();
        return true;
    }

    private static void OccupyWorkPost(Npc npc, int post)
    {
        npc.WorkRouteChecked = true;
        npc.WorkPost = post;
        npc.AtWork = true;
        npc.Indoors = true;
        npc.LeavingWork = false;
        npc.StintLength = npc.Stint = AisleAllowance;
    }

    /// <summary>Advance the indoor walk once, including the step onto the street.</summary>
    private bool KeepAtWork(Npc npc, float delta)
    {
        if (!npc.AtWork)
        {
            return false;
        }

        if (!npc.LeavingWork)
        {
            if (DueAtWork(npc))
            {
                if (_callingHand != npc) npc.StintLength += delta;
                return true;
            }

            // Start the return walk at the actual bench or the last point
            // reached in the aisle, preserving the animation phase.
            float elapsed = npc.StintLength - npc.Stint;
            npc.Stint = WorkAisleSeconds(npc);
            npc.StintLength = elapsed + npc.Stint;
            npc.LeavingWork = true;
        }

        npc.Stint -= delta;
        if (npc.Stint > 0) return true;

        npc.OpeningDay = -1;
        npc.WorkRouteChecked = false;
        npc.AtWork = false;
        npc.LeavingWork = false;
        npc.Indoors = false;
        npc.Homeward = false;
        npc.Position = TileCentre(npc.Work!.Value);
        npc.Wait = 0;
        npc.Path.Clear();
        if (BeginAfterWork(npc)) return true;

        OnAfterWorkBlocked(npc);
        npc.Wait = 0.5f + (float)_rng.NextDouble();
        if (_rng.Next(3) == 0)
        {
            npc.Said = StintLine(npc.Trade);
            npc.SaidFor = 3.5f;
        }

        return false;
    }

    private static string StintLine(string? trade) => trade switch
    {
        "smithy" => Loc.T("어깨가 뻐근하다"),
        "market" => Loc.T("오늘 장사 괜찮았지"),
        "office" => Loc.T("문서가 산더미야"),
        "temple" => Loc.T("향 냄새가 배었네"),
        "harbour" => Loc.T("짐 다 부렸다"),
        "tavern" => Loc.T("손님이 많았어"),
        "school" => Loc.T("아이들이 말을 안 들어"),
        "barracks" => Loc.T("훈련 끝!"),
        _ => Loc.T("한숨 돌리자"),
    };

    /// <summary>What workers coming out of a door say, above their heads.</summary>
    private void PaintScheduleTalk(Node2D canvas)
    {
        if (Chatting)
        {
            return;
        }
        Rect2? actionCaption = TownActionBounds();
        foreach (Npc npc in _npcs)
        {
            if (npc.SaidFor <= 0 || npc.Said is null || npc.Indoors || (actionCaption.HasValue && npc == _nearNpc))
            {
                continue;
            }

            float alpha = Mathf.Clamp(npc.SaidFor, 0f, 1f);
            Vector2 at = VisualPoint(npc.Position, new Vector2(0, -SpriteSize - 4));
            float width = PixelFont.Small.GetStringSize(npc.Said, fontSize: PixelFont.SmallSize).X + 6f;
            var box = new Rect2(at.X - width / 2, at.Y - 8, width, 10);
            if (actionCaption is { } action && action.Intersects(new Rect2(box.Position * canvas.Scale + canvas.Position, box.Size * canvas.Scale)))
            {
                continue;
            }
            canvas.DrawRect(box, new Color(0.98f, 0.95f, 0.88f, 0.85f * alpha));
            canvas.DrawString(PixelFont.Small, box.Position + new Vector2(3f, 8f), npc.Said, HorizontalAlignment.Left, -1, PixelFont.SmallSize, new Color(0.15f, 0.1f, 0.08f, alpha));
        }
    }
}
