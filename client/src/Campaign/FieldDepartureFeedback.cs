namespace Hanul.Client.Campaign;

/// <summary>Keep the departure notice and its sound consistent; tidal footpaths are not boat journeys.</summary>
internal readonly record struct FieldDepartureFeedback(bool Sailing)
{
    internal bool PlayFootstep => !Sailing;

    internal static FieldDepartureFeedback ForExit(bool fromSea, bool toSea, bool seaTerrain, bool tidalTerrain) =>
        new(fromSea || toSea || (seaTerrain && !tidalTerrain));
}
