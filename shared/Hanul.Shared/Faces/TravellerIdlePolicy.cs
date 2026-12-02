namespace Hanul.Shared.Faces;

/// <summary>Limits authored idle details to the travel atlas they were painted for.</summary>
public static class TravellerIdlePolicy
{
    public static bool CanRegister(bool authoredTravel, int frameSize, int columns) =>
        authoredTravel && frameSize == 40 && columns == 9;

    // A detail may change colour, but must not change the figure's silhouette or alpha.
    public static bool CanMoveDetail(float firstAlpha, float secondAlpha) =>
        firstAlpha == 1f && secondAlpha == 1f;
}
