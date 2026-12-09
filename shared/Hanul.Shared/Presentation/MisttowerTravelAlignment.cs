namespace Hanul.Shared.Presentation;

/// <summary>Keep the authored Misttower female travel poses on their resting waist anchor without cropping the art.</summary>
public static class MisttowerTravelAlignment
{
    public const int Size = 40;

    public static int HorizontalOffset(ReadOnlySpan<byte> idle, ReadOnlySpan<byte> walk)
    {
        if (idle.Length != Size * Size || walk.Length != Size * Size)
        {
            return 0;
        }

        int target = WaistCenter(idle);
        int current = WaistCenter(walk);
        if (target < 0 || current < 0)
        {
            return 0;
        }

        int left = Size;
        int right = -1;
        for (int i = 0; i < walk.Length; i++)
        {
            // Even faint antialiased pixels must remain inside their own frame.
            if (walk[i] != 0)
            {
                int x = i % Size;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
            }
        }

        return Math.Clamp(target - current, -left, Size - 1 - right);
    }

    private static int WaistCenter(ReadOnlySpan<byte> alpha)
    {
        int left = Size;
        int right = -1;
        for (int y = 24; y <= 25; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (alpha[y * Size + x] > 127)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
            }
        }

        return right < 0 ? -1 : (left + right) / 2;
    }
}
