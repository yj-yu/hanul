namespace Hanul.Shared.Presentation;

/// <summary>Distance-driven pose selection. Invalid presentation samples use the resting frame.</summary>
public static class WalkPose
{
    /// <summary>Checks what a horizontal atlas splice would do to a painted head and shoulders.</summary>
    public static bool KeepsUpperBodyConnected(ReadOnlySpan<byte> idle, ReadOnlySpan<byte> walk, int size, int join)
    {
        Span<byte> merged = stackalloc byte[size * size];
        Span<byte> original = stackalloc byte[size * size];
        walk.CopyTo(original);
        walk.CopyTo(merged);
        idle[..(join * size)].CopyTo(merged);
        return DetachedUpperSize(merged, size, join) <= DetachedUpperSize(original, size, join);
    }

    private static int DetachedUpperSize(Span<byte> pixels, int size, int join)
    {
        Span<int> queue = stackalloc int[pixels.Length];
        int largest = 0;
        // Shoulder splices need a little depth to distinguish a neck from a detached head.
        // Near the legs, however, demanding the same margin can classify the entire
        // original figure as detached (there may be only a few rows below the seam).
        int lowerEdge = join >= size * 2 / 3 ? join - 1 : Math.Min(size - 1, join + size / 10);
        for (int start = 0; start < join * size; start++)
        {
            if (pixels[start] == 0)
            {
                continue;
            }

            queue[0] = start;
            pixels[start] = 0;
            int length = 1;
            int bottom = start / size;
            for (int index = 0; index < length; index++)
            {
                int y = queue[index] / size;
                int x = queue[index] % size;
                bottom = Math.Max(bottom, y);
                for (int row = Math.Max(0, y - 1); row <= Math.Min(size - 1, y + 1); row++)
                {
                    for (int column = Math.Max(0, x - 1); column <= Math.Min(size - 1, x + 1); column++)
                    {
                        int neighbor = row * size + column;
                        if (pixels[neighbor] != 0)
                        {
                            pixels[neighbor] = 0;
                            queue[length++] = neighbor;
                        }
                    }
                }
            }

            if (bottom <= lowerEdge && length >= size / 5)
            {
                largest = Math.Max(largest, length);
            }
        }
        return largest;
    }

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
