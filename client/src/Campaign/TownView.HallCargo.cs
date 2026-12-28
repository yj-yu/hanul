using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Walking time belongs to the visit. Only opening the sack spends grain
    // and goes into the simulation. An unattended delivery settles in an hour.
    private readonly HashSet<MarketDelivery> _shelved = new();
    internal bool OnShelf(MarketDelivery load) => _shelved.Contains(load);
    internal bool CargoInHall(MarketDelivery load) =>
        OnShelf(load) || World.Tick - load.Until >= CampaignWorld.TicksPerHour;

    internal void StoreMarketSack(MarketDelivery load)
    {
        if (OnShelf(load)) return;
        SetDownSack(load);
        _shelved.RemoveWhere(last => World.Tick - last.Until >= CampaignWorld.TicksPerDay);
        _shelved.Add(load);
    }

    internal void PackMarketSack(MarketSackMeal sack)
    {
        if (HeroMode && OnShelf(sack.Load))
            _simulation.Submit(new PackCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId),
                Sequence = _sequence++, Meals = 1, Sack = sack });
    }
}

public partial class TownView
{
    private bool _sackOpened, _hallMoving, _hallOnSteps;
    private float _hallWait, _cartReady;
    private Vector2 _hallFeet, _hallHeading;
    private static Vector2 CargoDoor => RoomExitPoint + new Vector2(-8f, TownSpatialView.RoomStreetEdge);
    private static Vector2 CargoLanding => RoomExitPoint - new Vector2(8f, 6f);
    // The western pile in the market layout, also used when the hall is offscreen.
    private static Vector2 MarketPile => new(30f, RoomWall + 130f);
    private static Vector2 CargoStand => MarketPile + new Vector2(28f, 5f);
    private bool SackOnShelf => _delivery is { } load && _run?.OnShelf(load) == true;
    private float CartStreetLift => SackOnShelf || _cartPorter is { Indoors: true } ? 1f : CartLift;
    private float HallLift => UiFx.Still ? 1f : 1f - Mathf.SmoothStep(.05f, SetDownTime, _hallWait);

    private void ResetHallCargo()
    {
        if (_cartPorter is { } carrier)
        {
            if (CartLift >= 1f && _delivery is { } load) _run?.StoreMarketSack(load);
            carrier.Indoors = false;
        }
        ReleaseCartPorter();
        _cartReady = _hallWait = 0f;
        _sackOpened = _hallMoving = false;
    }

    private void ReceiveCartPorter(Npc carrier)
    {
        carrier.Indoors = true;
        _hallOnSteps = _spatialDetails != null;
        _hallFeet = _hallOnSteps ? CargoDoor : CargoLanding;
        _hallHeading = Vector2.Up;
        _hallWait = 0f;
        _hallMoving = false;
    }

    private void TickHallCargo(float delta)
    {
        if (_delivery is not { Working: false } load || _run is not { } run) return;
        float step = Math.Min(delta, .1f) * run.Time.LocalWalkMultiplier;
        if (_cartPorter == null)
        {
            if (SackOnShelf) return;
            // A resident sets out when the returning worker appears.
            // An unattended cart can also be collected after a brief wait.
            _cartReady += step;
            if (_unloader != null || CompletedDelivery || _cartReady >= 3f) DispatchCartPorter();
            return;
        }
        if (!_cartPorter.Indoors) return;

        // Continue behind the door even while the player watches the street.
        // The porter goes back out empty-handed along the same clear aisle.
        bool returning = SackOnShelf && !_checkingShelf;
        if (_hallFeet == CargoLanding) _hallOnSteps = returning && _spatialDetails != null;
        Vector2 goal = returning ? (_hallOnSteps ? CargoDoor : CargoLanding)
            : (_hallOnSteps ? CargoLanding : CargoStand);
        _hallMoving = _hallFeet != goal;
        if (_hallMoving)
        {
            _hallHeading = goal - _hallFeet;
            float pace = _checkingShelf ? HeroSpeed : returning ? 35f : 27f;
            Vector2 next = _hallFeet.MoveToward(goal, pace * step);
            _cartPorter.Walked += _hallFeet.DistanceTo(next);
            _hallFeet = next;
        }
        else if (!returning)
        {
            _hallHeading = Vector2.Left;
            _hallWait += step;
            if (_checkingShelf)
            {
                if (_hallWait >= 6f) _checkingShelf = false;
            }
            else if (_hallWait >= SetDownTime) run.StoreMarketSack(load);
        }
        else
        {
            _cartPorter.Indoors = false;
            _cartPorter.FaceAlong(_stallHall != null ? DoorOutward(_stallHall) : Vector2.Down);
            ReleaseCartPorter();
        }
    }

    private Vector2? CargoToFrame =>
        _inside?.Venue == "market" && _cartPorter is { Indoors: true } && (!SackOnShelf || _checkingShelf)
        && !_hallOnSteps && !UiFx.Still && !_steppingIn && !_moving && !InnOpen && !_pendingKeeper.HasValue && !NearKeeper && _fixture < 0
            ? _hallFeet : null;

    private void StageHallCargo(TownSpatialView view, Color tint)
    {
        Vector2? drop = _inside?.Venue == "market" && _roomPartner == null ? _roomDrop : null;
        if (drop == null || _cartPorter is not { Indoors: true } npc)
        {
            if (_windowGrip is { } grip)
                view.ShowHallCargo(grip.Feet, DeliveryBand, 1f, grip, grain: DeliveredGrain);
            else view.ShowHallCargo(drop.HasValue ? ShelfTrace : null, DeliveryBand, opened: _sackOpened, grain: DeliveredGrain);
            return;
        }
        var (left, rear) = FacingAlong(view.FieldDirection(_hallHeading), _hallHeading.X < 0, false);
        AddSpatialPerson(view, npc.Culture, _hallFeet, left, npc.Walked, _hallMoving, tint, npc.Look,
            HallPerson(npc), rear, npc.CostumeTrade, paletteSeed: npc.Id >= 0 ? npc.Id : npc.Serial);
        if (SackOnShelf) view.ShowHallCargo(ShelfTrace, DeliveryBand, opened: _sackOpened, grain: DeliveredGrain);
        else view.ShowHallCargo(drop, DeliveryBand, HallLift, new(_hallFeet, left, npc.Walked, _hallMoving),
            grain: DeliveredGrain);
    }

    private Character? HallPerson(Npc npc) => npc.Id < 0 ? null : _run?.World.CharacterById(npc.Id);

    private void QueueHallPorter(Node2D canvas, List<(float Y, Action Draw)> order)
    {
        if (_inside?.Venue != "market" || _roomDrop is not { } drop || _cartPorter is not { Indoors: true } npc) return;
        var (left, rear) = FacingAlong(_hallHeading, _hallHeading.X < 0, false);
        order.Add((_hallFeet.Y, () => DrawPerson(canvas, npc.Culture, _hallFeet, left, npc.Walked, _hallMoving,
            look: npc.Look, person: HallPerson(npc), trade: npc.CostumeTrade, rear: rear, paletteSeed: npc.Id >= 0 ? npc.Id : npc.Serial)));
        if (!SackOnShelf) QueueRoomSack(canvas, order, _hallFeet, drop, 1f - HallLift, left, grain: DeliveredGrain);
    }
}
