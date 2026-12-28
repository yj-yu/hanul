using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Keep the departure notice and its sound consistent; tidal footpaths are not boat journeys.</summary>
internal readonly record struct FieldDepartureFeedback(bool Sailing)
{
    internal bool PlayUiConfirm => !Sailing;

    internal static FieldDepartureFeedback ForExit(bool fromSea, bool toSea, bool seaTerrain, bool tidalTerrain) =>
        new(fromSea || toSea || (seaTerrain && !tidalTerrain));
}

/// <summary>One field request. The world may advance zero or several ticks before the next frame.</summary>
internal readonly record struct PendingFieldDeparture(Character Rider, int From, int To, int Tick,
    FieldDepartureFeedback Feedback, int Beyond = -1)
{
    internal static FieldDepartureFeedback? Take(ref PendingFieldDeparture? pending, Character hero, int tick)
    {
        if (pending is not { } request) return null;
        bool sameRider = request.Rider == hero && hero.IsAlive && request.From == hero.Region;
        if (sameRider && tick == request.Tick) return null;

        // A refusal must not be replayed on a later trip along this same road.
        pending = null;
        return sameRider && tick > request.Tick && hero.TravelTo == request.To ? request.Feedback : null;
    }
}
