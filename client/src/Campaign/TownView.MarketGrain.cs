using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Refresh with the resident roster. A camera turn never consults the
    // activity history or chooses a new pair.
    private RallyCrew? _grainCrew;

    // Only a walk chosen at the empty cart follows the load. Buying food,
    // following news and visiting a particular roof keep their own stops.
    private bool WalkToGrainCrew(int receiver)
    {
        if (_grainCrew is not { } crew || crew.Receiver != receiver || _stallHall == null
            || _run?.ReturnToPost != null || _run?.WalkToContactId != null) return false;
        if (DeliveredGrain)
        {
            if (SackOnShelf)
            {
                WalkIntoMarketHall(allowRoad: false);
                return _walkPath.Count > 0;
            }
            if (!WalkBackToLoad(followGrain: true)) return false;
        }
        else
        {
            var hand = _npcs.Find(n => n.Id == receiver);
            if (hand == null || !OnGrainShift(hand) || !AtMarketStone(hand)) return false;

            // End within the normal E reach, clear of the other carrier and
            // door. The player can watch, greet them, or walk straight past.
            var space = new MeetingSpace(this, hand.Position, hand);
            Vector2? best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < 16; i++)
            {
                var point = hand.Position + Vector2.FromAngle(Mathf.Tau * i / 16f) * 12.5f;
                if (!OpenHostLane(hand.Position, point, stayInside: true) || !FreeToTalk(hand, point)) continue;
                var gap = space.FaceGap(point);
                float score = Mathf.Abs(gap.X) - .6f * Mathf.Abs(gap.Y)
                    - space.Obstruction(point, gap) - .24f * point.DistanceTo(_hero);
                if (score <= bestScore) continue;
                best = point;
                bestScore = score;
            }
            if (best == null) return false;
            ClearWalk();
            WalkTo(best.Value);
            if (_walkPath.Count == 0) return false;
            _walkingToPlaza = true;
            _returningToLoad = hand;
            LightResidentWalk();
        }
        BeginGateWalk(-1);
        return true;
    }

    private int PlaceGrainCrew(CampaignWorld world, int slots)
    {
        if (slots <= 0 || _grainCrew is not { } crew) return 0;
        if (world.Tick >= crew.Until)
        {
            // A crowded doorway must not replace the last carrier on a
            // reload. No need to call anyone back once the load is inside.
            if (world.Tick - crew.Until >= UnloadingTime || _run is not { Hero: { } hero } run
                || _npcs.Exists(n => n.Id == crew.Receiver)
                || run.WorkMeeting(_region)?.Contact == crew.Receiver
                || world.RecentMarketDelivery(hero, _region) != null || DeliveryAtCart(world, hero) != null
                || world.CharacterById(crew.Receiver) is not { } hand || !CanShowResident(hand)
                || !run.CanFinishDelivery(hand, _region, personal: false)
                || world.CharacterById(crew.Giver) is not { } lead
                || world.RecentMarketDelivery(lead, _region) is not { Working: false } load
                || load.Partner != hand.Id || load.Until != crew.Until || run.CargoInHall(load)
                || run.FinishedUnloading(load) || world.MarketSackOpened(load)) return 0;
            AddNamedResident(hand);
            return 1;
        }
        if (world.CharacterById(crew.Giver) is not { } first || !CanShowResident(first)
            || world.CharacterById(crew.Receiver) is not { } second || !CanShowResident(second)
            || world.ActiveMarketPartnerOf(first) != second.Id || world.ActiveMarketPartnerOf(second) != first.Id)
            return 0;
        bool addFirst = true, addSecond = true;
        foreach (var npc in _npcs)
        {
            if (npc.Id == first.Id) addFirst = false;
            if (npc.Id == second.Id) addSecond = false;
        }
        int needed = (addFirst ? 1 : 0) + (addSecond ? 1 : 0);
        if (needed > slots) return 0;
        if (addFirst) AddNamedResident(first);
        if (addSecond) AddNamedResident(second);
        return needed;
    }

    private bool OnGrainShift(Npc npc) => _grainCrew is { } crew && crew.Town == _region && _run!.World.Tick < crew.Until
        && (npc.Id == crew.Giver && npc.PaidMarketPartner == crew.Receiver
            || npc.Id == crew.Receiver && npc.PaidMarketPartner == crew.Giver);

    private bool SharedGrainLoad(Npc npc, Npc? mate) =>
        mate != null && OnGrainShift(npc) && mate.Id == npc.PaidMarketPartner && mate.PaidMarketPartner == npc.Id
        && AtMarketStone(npc) && AtMarketStone(mate) && _marketDoor is { } door
        && npc.PaidMarketDoor == door && mate.PaidMarketDoor == door
        && SharedMarketSite(door, npc.Position, mate.Position, out _);

    // The counter and the workers may be on opposite sides of a roof.
    // Use the third cutaway at the actual work site, including when a
    // street save reopens with no stall or conversation selected.
    private Vector2? MarketHandsInSight(out float radius)
    {
        radius = 35f;
        if (Building || _grainCrew is not { } crew) return null;
        Vector2? target = null;
        if (_run!.World.Tick < crew.Until)
        {
            foreach (var hand in _npcs)
            {
                if (!OnGrainShift(hand) || !AtMarketStone(hand)) continue;
                target = MarketLoadPosition(hand, MarketCoworker(hand), out _);
                break;
            }
        }
        else if (DeliveredGrain && !SackOnShelf)
        {
            target = (_unloader ?? _cartPorter) is { Indoors: false } porter ? porter.Position : _deliveryAt;
        }
        if (target is not { } feet || feet.DistanceSquaredTo(_hero) >= 96 * 96) return null;
        radius *= 1f - Mathf.SmoothStep(72f, 96f, feet.DistanceTo(_hero));
        return target;
    }

    // MarketDelivery stores the other hand's ID. Either direction identifies
    // the same shift. A newer pallet or the player's own load keeps its dye.
    private bool DeliveredGrain => !_personalLoad && !_sackOpened && _delivery is { Working: false } load
        && _grainCrew is { } crew && crew.Town == _region && crew.Town == load.Region && crew.Until == load.Until
        && crew.Start / CampaignWorld.TicksPerDay == load.Day
        && (load.Partner == crew.Receiver || load.Partner == crew.Giver)
        && _run!.World.Tick - crew.Until is >= 0 and < CampaignWorld.TicksPerDay;

    private static ImageTexture? _flatGrainArt;
    private static ImageTexture GrainSackArt => _flatGrainArt ??= PaintHandLoad(
    [
        "....kk..kk...",
        "....khkkak...",
        ".....ktsk....",
        "....kktck....",
        "..kkhhahakk..",
        ".khhhaaaaddk.",
        ".kaaaahadddk.",
        "kccccccccccck",
        "ktswtsswwstck",
        "ktswwswssstck",
        "kccccccccccck",
        ".kaaaaaddddk.",
        "..kkkkkkkkk..",
    ], "kdahctsw", [new("#301d2b"), new("#864833"), new("#dc9953"), new("#ffe29c"),
        new("#1a4457"), new("#56c5c1"), new("#29869d"), new("#fff9da")]);

    // Flat streets sort the pallet and the actual moving sack separately.
    // The hand can be around the corner while the cart stays at the stall.
    private Vector2 _flatGrainDeck, _flatGrainFeet;

    private void OrderGrainLoad(List<(float Y, int Kind, int Index)> order, Rect2 view)
    {
        if (_grainCrew is not { } crew) return;
        if (_run!.World.Tick < crew.Until)
        {
            foreach (Npc npc in _npcs)
            {
                if (npc.Id != crew.Giver) continue;
                var mate = MarketCoworker(npc);
                if (!SharedGrainLoad(npc, mate)) return;
                _flatGrainDeck = MarketLoadPosition(npc, mate, out _);
                if (!view.HasPoint(_flatGrainDeck)) return;
                _flatGrainFeet = _flatGrainDeck + Vector2.Up * (1f + MarketSackLift(npc, mate));
                order.Add((_flatGrainDeck.Y, 18, 0));
                order.Add((_flatGrainDeck.Y + .05f, 18, 2));
                return;
            }
            return;
        }

        if (!DeliveredGrain || _deliveryAt is not { } at) return;
        _flatGrainDeck = at;
        if (view.HasPoint(at)) order.Add((at.Y, 18, 1));
        if (SackOnShelf || _cartPorter is { Indoors: true }) return;
        float lift = _unloader is { } worker ? DeliveryLift(worker) : CartStreetLift;
        _flatGrainFeet = at - new Vector2(4, 2);
        float y = at.Y;
        if (lift > 0f)
        {
            if ((_unloader ?? _cartPorter) is not { Indoors: false } hand) return;
            _flatGrainFeet = _flatGrainFeet.Lerp(hand.Position + new Vector2(hand.FaceLeft ? -8 : 8, -3), lift);
            y = Mathf.Lerp(y, hand.Position.Y, lift);
        }
        if (view.HasPoint(_flatGrainFeet)) order.Add((y + .05f, 18, 2));
    }

    private void PaintGrainLoad(Node2D canvas, int part)
    {
        if (part == 2)
        {
            canvas.DrawTexture(GrainSackArt, (_flatGrainFeet - new Vector2(6, 13)).Round());
            return;
        }
        var at = _flatGrainDeck.Round();
        int span = part == 0 ? 7 : 10;
        WorldContactShadow.Draw(canvas, at, span / 6f);
        canvas.DrawRect(new Rect2(at.X - span, at.Y - 3, span * 2, 5), new Color("#492631"));
        canvas.DrawRect(new Rect2(at.X - span, at.Y - 3, span * 2, 2), new Color("#df9548"));
        if (part == 0) return;
        canvas.DrawRect(new Rect2(at.X + 2, at.Y - 3, 6, 4), new Color("#28768a"));
        canvas.DrawRect(new Rect2(at.X + 3, at.Y - 2, 2, 1), new Color("#fff9da"));
        canvas.DrawRect(new Rect2(at.X + 6, at.Y - 3, 1, 2), new Color("#fff9da"));
    }
}
