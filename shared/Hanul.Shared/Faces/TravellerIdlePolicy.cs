namespace Hanul.Shared.Faces;

/// <summary>Limits authored idle details to the travel atlas they were painted for.</summary>
public static class TravellerIdlePolicy
{
    public static bool CanRegister(bool authoredTravel, int frameSize, int columns) =>
        authoredTravel && frameSize == 40 && columns == 9;


    /// <summary>Both headings must contain the same number of complete palette rows, including single-row outfits.</summary>
    public static bool HasMatchingRows(int frameSize, int height, int oppositeHeight) =>
        frameSize > 0 && height >= frameSize && height % frameSize == 0 && height == oppositeHeight;

    /// <summary>Non-founder travellers need matching multi-row palettes in both headings.</summary>
    public static bool CanUseVariedTravel(int frameSize, int height, int oppositeHeight) =>
        frameSize == 40 && height >= 2 * frameSize && HasMatchingRows(frameSize, height, oppositeHeight);

    /// <summary>Founders may use a complete single-row story outfit; other adults prefer varied story art.</summary>
    public static bool PreferStoryTravel(bool authoredCharacter, int frameSize, int height, int oppositeHeight) =>
        HasMatchingRows(frameSize, height, oppositeHeight)
        && (authoredCharacter || CanUseVariedTravel(frameSize, height, oppositeHeight));

    // Validate actual image geometry for callers that do not go through DirectionalSheet.
    public static bool HasTravelGeometry(int frameSize, int width, int height) =>
        frameSize == 40 && width == 360 && height >= 40 && height % 40 == 0;

    // A detail may change colour, but must not change the figure's silhouette or alpha.
    public static bool CanMoveDetail(float firstAlpha, float secondAlpha) =>
        firstAlpha == 1f && secondAlpha == 1f;
}
