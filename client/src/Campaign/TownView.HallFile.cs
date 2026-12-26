using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The innermost two columns on each wing turn into the aisle in pairs.
    // Keep vacancies in place so a casualty never changes a neighbour's path.
    private static Vector2 HallFileFeet(int slot, float progress)
    {
        if (slot == 0) return RoomExitPoint + new Vector2(-40, -13);
        int pair = (slot - 1) / 2;
        bool left = (slot & 1) != 0;

        // The left file yields half a step to the standard. Only the leading
        // pair approaches the narrow sill before the view cuts to the street.
        var (leftMark, width, depth, bend) = pair switch
        {
            0 => (11, 9f, left ? 11f : 7f, 7f),
            1 => (3, 16f, 30f, 4f),
            2 => (10, 34f, 40f, 3f),
            _ => (2, 50f, 54f, 2f),
        };
        float side = left ? -1f : 1f;
        Vector2 start = MusterPlace(left ? leftMark : leftMark + 4);
        Vector2 end = RoomExitPoint + new Vector2(side * width, -depth);
        float delay = pair * .045f + (left ? .02f : 0f);
        float t = Mathf.Clamp((progress - delay) / (1f - delay), 0f, 1f);
        return start.Lerp(end, t) - new Vector2(side, 1f) * (bend * 4f * t * (1f - t));
    }
}
