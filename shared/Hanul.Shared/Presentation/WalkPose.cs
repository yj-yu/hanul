namespace Hanul.Shared.Presentation;

/// <summary>Distance-driven pose selection. Invalid presentation samples use the resting frame.</summary>
public static class WalkPose
{
    public static int Frame(float distance, bool directional, float scale = 1f, int phaseOffset = 0)
    {
        if (!float.IsFinite(distance) || distance < 0f || !float.IsFinite(scale) || scale <= 0f)
        {
            return 0;
        }

        int poses = directional ? 8 : 4;
        // Reduce the distance to one gait cycle before converting to an integer. A long
        // journey must never overflow into idle, attack, or a negative atlas column.
        double cycle = 24d * scale;
        int step = (int)((distance % cycle) / (cycle / poses)) % poses;
        int offset = phaseOffset % poses;
        return 1 + (step + offset + poses) % poses;
    }
}
