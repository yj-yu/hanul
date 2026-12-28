using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal readonly record struct GateCart(RallyOffer Offer, Vector2 Axle, Vector2 Heading, int Sacks, float Roll);

    // Suspend keeps the actual parked column alive. Never ask the hidden
    // field to simulate a step or replace a cart for the sake of the view.
    internal GateCart? ParkedGateCart(CampaignRun run, GateSurvey gate)
    {
        if (_rallyOffer is not { } offer || _rallyCart == null || ColumnCartFeet is not { } axle
            || _rallyReport != null || _rallyWalk != null || _waitingCart != null || _gateGuide != null
            || !ReferenceEquals(_run, run) || offer.Town != _region || offer.Day != run.World.Day
            || run.Hero?.Id != offer.Hero || _rallyStamp is not { } stamp || stamp.World != run.World
            || stamp.Town != _region || stamp.Hero != offer.Hero || !WaitingAtGate(gate)) return null;

        // The two grids stretch depth before turning the corner. Preserve
        // the length of the transformed vector until the mesh is in 3D.
        Vector2 at = gate.ToTown(axle);
        return new(offer, at, gate.ToTown(axle + ColumnCartHeading) - at, CartLoad, ColumnCartRoll);
    }
}

public partial class TownView
{
    private RallyOffer? _shownGateOffer, _localGateWatch;
    private bool GateEscortStaged => _shownGateOffer.HasValue;

    // Revalidate both on selection and on arrival. A paused picture or
    // yesterday's sign is not authority to take guards from the garrison.
    private RallyOffer? WaitingGateRally(GateSurvey gate) =>
        _shownGateOffer is { } offer && _region == offer.Town && _run is { } run
        && ReferenceEquals(gate, _streetSurvey) && _watchCart == null
        && GateField?.ParkedGateCart(run, gate)?.Offer == offer && run.CanLeadRally(offer) ? offer : null;

    private void StageGateCart(TownSpatialView view)
    {
        // The square already refreshes its quote once per tick. Keep the
        // camera free of route searches, especially on low graphics.
        _shownGateOffer = null;
        if (Building || _watchCart != null || _streetSurvey is not { } gate || _run is not { } run
            || GateField is not { } field || field.ParkedGateCart(run, gate) is not { } cart
            || cart.Offer.Town != _region || (_streetTrip?.Watch ?? _localGateWatch) != cart.Offer)
        {
            view.ShowGateCart(null, null, default, 0, 0f);
            return;
        }
        if (!view.ShowGateCart(gate, cart.Axle, cart.Heading, cart.Sacks, cart.Roll)) return;
        _shownGateOffer = cart.Offer;
        field.StageGateEscort(view, gate, _time);
    }
}
