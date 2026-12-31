namespace Hanul.Shared.Presentation;

/// <summary>
/// Skeleton registration for actors from the older short-bodied batches. The anchors belong to a
/// costume, not a pose, colour variant or character ID. Unregistered sheets pass through unchanged.
/// Both Godot and the offline browser atlas packer run this once when decoding a directional sheet.
/// </summary>
public static class FigureProportions
{
    private const int Cell = 40;
    private const int Row = Cell * 4;

    // Y landmarks in the 40 px idle square, including any crest. Boots stay on the same ground.
    // A 34 px adult has ~8 px from the crown of the skull to the chin. Headwear sits above that.
    // Keep a separate helmet width and taper through the shoulder so a ponytail or veil still joins.
    private readonly record struct Pattern(int Top, int Collar, int Lift, float Head, float Coat, int Axis = 21);

    private static Pattern? Find(string name)
    {
        string key = Path.GetFileNameWithoutExtension(name);
        if (key.EndsWith("_front", StringComparison.Ordinal))
        {
            key = key[..^6];
        }
        else if (key.EndsWith("_rear", StringComparison.Ordinal))
        {
            key = key[..^5];
        }
        else
        {
            return null;
        }

        // Unsuffixed sheets are the faction representative. Some story costumes have their own
        // cut, so only explicitly paired outfits share a fitting.
        return key switch
        {
            "general_cheonwon" or "general_cheonwon_f" or "story_cheonwon_f" => new(6, 24, 6, .70f, .91f),
            "general_cheonwon_m" or "story_cheonwon_m" => new(5, 18, 3, .82f, .95f),
            "general_jargai" or "general_jargai_f" or "story_jargai_f" => new(5, 23, 6, .70f, .91f),
            "general_jargai_m" or "story_jargai_m" => new(6, 18, 3, .81f, .94f),
            "general_eldmark" or "general_eldmark_m" => new(6, 22, 5, .72f, .90f),
            "general_byeotnuri" or "general_byeotnuri_f" or "story_byeotnuri_f" => new(6, 23, 6, .70f, .90f),
            "general_byeotnuri_m" or "story_byeotnuri_m" => new(5, 17, 3, .81f, .94f),
            "general_mahadipa" or "general_mahadipa_m" or "story_mahadipa_m" => new(6, 21, 4, .77f, .94f),
            "general_seorihol" or "general_seorihol_f" or "story_seorihol_f" => new(5, 22, 5, .73f, .90f),
            "general_untamed" or "general_untamed_f" or "story_untamed_f" => new(5, 21, 4, .76f, .92f),
            "general_karamsar" or "general_karamsar_m" => new(5, 21, 4, .79f, .92f),
            "general_moraeiri_pack_m" or "story_moraeiri_pack_m" => new(5, 23, 4, .80f, .94f),
            "general_amanagi_m" or "story_amanagi_m" => new(6, 18, 3, .82f, .96f),
            "basis_hanmoe_f_young" or "basis_hanmoe_f_mature" or
                "basis_hanmoe_m_young" or "basis_hanmoe_m_mature" => new(5, 18, 4, .75f, .90f),
            "cheonwon_archer" or "cheonwon_infantry" => new(9, 21, 3, .79f, .96f),
            "haein_archer" or "haein_conch" or "haein_infantry" => new(7, 19, 3, .80f, .97f),
            _ => null,
        };
    }

    public static bool HasPattern(string sheet) => Find(sheet) is not null;

    /// <summary>Registers a complete RGBA8 battle (20 columns) or travel (9 columns) atlas.</summary>
    public static bool Fit(string sheet, Span<byte> rgba, int width, int height)
    {
        if (width is not (9 * Cell or 20 * Cell) || height <= 0 || height % Cell != 0
            || (long)width * height * 4 != rgba.Length || Find(sheet) is not { } pattern)
        {
            return false;
        }

        Span<byte> frame = stackalloc byte[Row * Cell];
        for (int band = 0; band < height; band += Cell)
        {
            int stride = width * 4;
            for (int pose = 0; pose < width / Cell; pose++)
            {
                int offset = band * stride + pose * Row;
                if (pose >= 18)
                {
                    // The packer's knock-downs are rotations of guard. Rebuild them from the new
                    // guard, as a second vertical fitting would compress their bodies sideways.
                    Fall(rgba[(band * stride)..], stride, frame, pose == 19);
                }
                else
                {
                    Stand(rgba[offset..], stride, frame, pattern);
                }

                for (int y = 0; y < Cell; y++)
                {
                    frame.Slice(y * Row, Row).CopyTo(rgba.Slice(offset + y * stride, Row));
                }
            }
        }

        return true;
    }

    private static void Stand(ReadOnlySpan<byte> pixels, int stride, Span<byte> frame, Pattern cut)
    {
        frame.Clear();
        int collar = cut.Collar - cut.Lift;
        for (int y = 0; y < Cell; y++)
        {
            float line = y + .5f;
            bool top = y < collar;
            float sy = top ? cut.Top + (line - cut.Top) * (cut.Collar - cut.Top) / (collar - cut.Top)
                : Cell - (Cell - line) * (Cell - cut.Collar) / (Cell - collar);
            float blend = Math.Clamp((line - collar + 1f) / 3f, 0f, 1f);
            float scale = cut.Head + (cut.Coat - cut.Head) * blend;
            for (int x = 0; x < Cell; x++)
            {
                float sx = cut.Axis + (x + .5f - cut.Axis) / scale;
                if (sx < 0 || sy < 0 || sx >= Cell || sy >= Cell)
                {
                    continue;
                }

                int dst = y * Row + x * 4;
                if (top || blend < 1)
                {
                    Sample(pixels, stride, sx, sy, frame[dst..]);
                }
                else
                {
                    pixels.Slice((int)sy * stride + (int)sx * 4, 4).CopyTo(frame[dst..]);
                }
            }
        }
    }

    // Coverage-weighted colour with a hard edge. A dark eye and the glint above it must not
    // inherit the RGB of a transparent neighbour on a small, already pixel-painted face.
    private static void Sample(ReadOnlySpan<byte> pixels, int stride, float sx, float sy, Span<byte> output)
    {
        int x = (int)MathF.Floor(sx - .5f);
        int y = (int)MathF.Floor(sy - .5f);
        float fx = sx - .5f - x, fy = sy - .5f - y;
        // Favour the closest cluster over soft bilinear blending. Preserve an ink rim on cut edges.
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float a = 0, r = 0, g = 0, b = 0;
        for (int dy = 0; dy < 2; dy++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                if ((uint)(x + dx) >= Cell || (uint)(y + dy) >= Cell)
                {
                    continue;
                }

                int p = (y + dy) * stride + (x + dx) * 4;
                float weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * pixels[p + 3];
                a += weight;
                r += weight * pixels[p];
                g += weight * pixels[p + 1];
                b += weight * pixels[p + 2];
            }
        }

        if (a > 76)
        {
            float shade = .74f + .26f * Math.Min(1, a / 214f);
            static byte Tone(float value) => (byte)Math.Clamp(MathF.Round((value - 105) * 1.12f + 105), 0, 255);
            output[0] = Tone(r / a * shade);
            output[1] = Tone(g / a * shade);
            output[2] = Tone(b / a * shade);
            output[3] = 255;
        }
    }

    private static void Fall(ReadOnlySpan<byte> idle, int stride, Span<byte> frame, bool prone)
    {
        frame.Clear();
        float c = prone ? 0 : .731354f, s = prone ? 1 : .681998f;
        float min = float.MaxValue, max = float.MinValue, bottom = float.MinValue;
        for (int y = 0; y < Cell; y++)
        {
            for (int x = 0; x < Cell; x++)
            {
                if (idle[y * stride + x * 4 + 3] == 0)
                {
                    continue;
                }

                float u = c * x - s * y;
                min = MathF.Min(min, u);
                max = MathF.Max(max, u);
                bottom = MathF.Max(bottom, s * x + c * y);
            }
        }

        if (min > max)
        {
            return;
        }

        float first = MathF.Floor((min + max - Cell + 1) * .5f);
        for (int y = 0; y < Cell; y++)
        {
            for (int x = 0; x < Cell; x++)
            {
                float u = x + first, v = y + bottom - Cell + 1;
                int col = (int)MathF.Round(c * u + s * v);
                int line = (int)MathF.Round(c * v - s * u);
                if ((uint)col < Cell && (uint)line < Cell)
                {
                    idle.Slice(line * stride + col * 4, 4).CopyTo(frame.Slice(y * Row + x * 4, 4));
                }
            }
        }
    }
}
