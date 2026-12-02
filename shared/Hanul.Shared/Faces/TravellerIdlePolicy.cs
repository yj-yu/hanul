namespace Hanul.Shared.Faces;

/// <summary>Limits authored idle details to the travel atlas they were painted for.</summary>
public static class TravellerIdlePolicy
{
    public static bool CanRegister(bool authoredTravel, int frameSize, int columns) =>
        authoredTravel && frameSize == 40 && columns == 9;

    /// <summary>Travel sheets carry separately authored walking poses; do not overwrite their upper bodies.</summary>
    public static bool KeepAuthoredWalk(bool authoredTravel, int frameSize, int columns) =>
        authoredTravel && frameSize == 40 && columns == 9;

    /// <summary>Non-founder travellers need matching multi-row palettes in both headings.</summary>
    public static bool CanUseVariedTravel(int frameSize, int height, int oppositeHeight) =>
        frameSize == 40 && height >= 2 * frameSize && height % frameSize == 0 && height == oppositeHeight;

    // Validate actual image geometry for callers that do not go through DirectionalSheet.
    public static bool HasTravelGeometry(int frameSize, int width, int height) =>
        frameSize == 40 && width == 360 && height >= 40 && height % 40 == 0;

    // A detail may change colour, but must not change the figure's silhouette or alpha.
    public static bool CanMoveDetail(float firstAlpha, float secondAlpha) =>
        firstAlpha == 1f && secondAlpha == 1f;
}
