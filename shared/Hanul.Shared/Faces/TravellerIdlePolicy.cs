namespace Hanul.Shared.Faces;

/// <summary>Limits authored idle details to the travel atlas they were painted for.</summary>
public static class TravellerIdlePolicy
{
    public static bool CanRegister(bool authoredTravel, int frameSize, int columns) =>
        authoredTravel && frameSize == 40 && columns == 9;


    /// <summary>Both headings must contain the same number of complete palette rows, including single-row outfits.</summary>
    public static bool HasMatchingRows(int frameSize, int height, int oppositeHeight) =>
        frameSize > 0 && height >= frameSize && height % frameSize == 0 && height == oppositeHeight;

    /// <summary>Prefer peaceful travel art for every adult when both headings match, even with one palette row.</summary>
    public static bool PreferStoryTravel(int frameSize, int height, int oppositeHeight) =>
        frameSize == 40 && HasMatchingRows(frameSize, height, oppositeHeight);

    /// <summary>Keep both headings in the same peaceful outfit; use the local commoner only if story art is incomplete.</summary>
    public static (T? Front, T? Rear) ResolvePeacefulTravel<T>(int frameSize,
        Func<bool, T?> story, Func<bool, T?> commoner, Func<T, int> height) where T : class
    {
        if (frameSize != 40)
        {
            return (null, null);
        }

        var front = story(false);
        var rear = story(true);
        if (front is not null && rear is not null && PreferStoryTravel(frameSize, height(front), height(rear)))
        {
            return (front, rear);
        }

        front = commoner(false);
        rear = commoner(true);
        return front is not null && rear is not null && HasMatchingRows(frameSize, height(front), height(rear))
            ? (front, rear) : (null, null);
    }

    // Validate actual image geometry for callers that do not go through DirectionalSheet.
    public static bool HasTravelGeometry(int frameSize, int width, int height) =>
        frameSize == 40 && width == 360 && height >= 40 && height % 40 == 0;

    // A detail may change colour, but must not change the figure's silhouette or alpha.
    public static bool CanMoveDetail(float firstAlpha, float secondAlpha) =>
        firstAlpha == 1f && secondAlpha == 1f;
}
