namespace Hanul.Shared.Faces;

/// <summary>Where a bust's eyes lie (the band a blink closes) and the skin it is painted with.</summary>
/// <param name="X">Left edge of the eye band, in the bust's pixels.</param>
/// <param name="Y">Top row of the eye band.</param>
/// <param name="W">Width of the band, across both eyes.</param>
/// <param name="H">Height of the band (1 to 3 rows).</param>
/// <param name="Skin">The bust's own skin colour, as painted.</param>
public readonly record struct EyeBand(int X, int Y, int W, int H, Rgb Skin)
{
    /// <summary>Left end of the mouth's line (its lips meeting), in the bust's pixels.</summary>
    public int MouthX { get; init; }

    /// <summary>The row of the mouth's line.</summary>
    public int MouthY { get; init; }

    /// <summary>Length of the mouth's line; 0 when no mouth was found.</summary>
    public int MouthW { get; init; }
}

/// <summary>
/// Finds the eyes of a painted or composed bust so a portrait can blink and age without extra art: the skin is the
/// common colour of the middle of the picture nearest the expected tone, the face is the largest patch of it, and the
/// eyes are the row of the upper face holding the most dark pixels with skin both above and below them (lids and
/// cheeks), the lowest such strong row, which passes over fringes and hat brims.
/// </summary>
public static class PortraitEyes
{
    /// <summary>The eye band of an RGBA picture, or null when no face is found.</summary>
    public static EyeBand? Find(ReadOnlySpan<byte> rgba, int width, int height, Rgb skinHint)
    {
        // Validate before multiplying: malformed dimensions must not wrap the byte count.
        if (width < 16 || height < 16 || width > rgba.Length / 4 / height)
        {
            return null;
        }

        // A caller may pass a larger backing buffer; only the declared portrait contributes.
        rgba = rgba[..(width * height * 4)];
        Rgb skin = EstimateSkin(rgba, width, height, skinHint);
        // Red hair and bright headwear can dominate a painted portrait's swatches.
        if (skin != skinHint && FindWith(rgba, width, height, skinHint, skinHint) is { } hinted)
        {
            return hinted;
        }

        if (FindWith(rgba, width, height, skin, skinHint) is { } found)
        {
            return found;
        }

        // A painted bust whose middle is mostly clothes, or whose skin is too dark for the first look, is tried again
        // with the common colours of where a face sits (the upper middle), darkest skins included, nearest the hint first.
        foreach (Rgb guess in FaceTones(rgba, width, height, skinHint))
        {
            if (guess != skin && guess != skinHint && FindWith(rgba, width, height, guess, skinHint) is { } again)
            {
                return again;
            }
        }

        return null;
    }

    private static EyeBand? FindWith(ReadOnlySpan<byte> rgba, int width, int height, Rgb skin, Rgb skinHint)
    {
        // A composed face uses the given tone exactly, so its skin is told apart from a backdrop of a similar hue
        // more strictly than a painted one's.
        bool exact = skin == skinHint;
        float hueTolerance = exact ? 0.025f : 0.05f;
        (float sr, float sg) = Chroma(skin.R, skin.G, skin.B);
        (float hr, float hg) = Chroma(skinHint.R, skinHint.G, skinHint.B);
        if (MathF.Abs(sr - hr) > 0.12f || MathF.Abs(sg - hg) > 0.08f)
        {
            return null;
        }

        float skinLum = Lum(skin.R, skin.G, skin.B);
        int limit = height * 7 / 10;
        // Face searches stay above limit; the eye detector only looks three rows farther.
        int skinRows = Math.Min(height, limit + 3);
        var isSkin = new bool[width * skinRows];
        for (int y = 0; y < skinRows; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                if (rgba[i + 3] < 128)
                {
                    continue;
                }

                (float r, float g) = Chroma(rgba[i], rgba[i + 1], rgba[i + 2]);
                float lum = Lum(rgba[i], rgba[i + 1], rgba[i + 2]);
                isSkin[y * width + x] = MathF.Abs(r - sr) < hueTolerance && MathF.Abs(g - sg) < hueTolerance * 0.8f
                    && lum > skinLum * (exact ? 0.7f : 0.5f) && (!exact || lum < skinLum * 1.2f);
            }
        }

        // The face: the largest four-connected patch of skin in the upper seven tenths.
        var seen = new bool[width * limit];
        List<int> face = new();
        var stack = new Stack<int>();
        for (int start = 0; start < width * limit; start++)
        {
            if (!isSkin[start] || seen[start])
            {
                continue;
            }

            var patch = new List<int>();
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                patch.Add(p);
                int px = p % width;
                int py = p / width;
                foreach ((int dx, int dy) in Steps)
                {
                    int qx = px + dx;
                    int qy = py + dy;
                    int q = qy * width + qx;
                    if (qx >= 0 && qx < width && qy >= 0 && qy < limit && isSkin[q] && !seen[q])
                    {
                        seen[q] = true;
                        stack.Push(q);
                    }
                }
            }

            if (patch.Count > face.Count)
            {
                face = patch;
            }
        }

        if (face.Count < 30)
        {
            return null;
        }

        var rowMin = new int[height];
        var rowMax = new int[height];
        Array.Fill(rowMin, int.MaxValue);
        Array.Fill(rowMax, -1);
        int top = int.MaxValue;
        int bottom = -1;
        foreach (int p in face)
        {
            int x = p % width;
            int y = p / width;
            rowMin[y] = Math.Min(rowMin[y], x);
            rowMax[y] = Math.Max(rowMax[y], x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }

        bool Skin(int x, int y) => x >= 0 && x < width && y >= 0 && y < skinRows && isSkin[y * width + x];

        // An eye sits inside the face: skin lies on its own row within a few pixels on both sides (or the face's edge
        // row ends there, for the far eye of a turned head).
        bool SkinNear(int x, int y, int step)
        {
            for (int d = 1; d <= 6; d++)
            {
                int q = x + step * d;
                if (q < 0 || q >= width)
                {
                    return false;
                }

                if (isSkin[y * width + q])
                {
                    return true;
                }
            }

            return false;
        }
        var scores = new List<(int Holes, int Y, int X0, int X1)>();
        for (int y = top + 2; y <= top + (bottom - top) * 6 / 10; y++)
        {
            if (rowMax[y] < 0)
            {
                continue;
            }

            int holes = 0;
            for (int x = Math.Max(0, rowMin[y] - 2); x < Math.Min(width, rowMax[y] + 3); x++)
            {
                int i = (y * width + x) * 4;
                if (isSkin[y * width + x] || rgba[i + 3] < 128 || Lum(rgba[i], rgba[i + 1], rgba[i + 2]) > skinLum * 0.85f)
                {
                    continue;
                }

                if ((Skin(x, y - 1) || Skin(x, y - 2) || Skin(x, y - 3)) && (Skin(x, y + 1) || Skin(x, y + 2) || Skin(x, y + 3))
                    && SkinNear(x, y, -1) && SkinNear(x, y, 1))
                {
                    holes++;
                }
            }

            scores.Add((holes, y, rowMin[y], rowMax[y]));
        }

        if (scores.Count == 0)
        {
            return null;
        }

        int most = scores.Max(s => s.Holes);
        if (most < 2)
        {
            return null;
        }

        // Fringes and hat brims lie above the eyes and can hold as many dark gaps, so the lowest strong row wins.
        var best = scores.Where(s => s.Holes * 2 >= most).OrderByDescending(s => s.Y).First();

        // The best row itself always belongs, even when it has a single gap (a weak row can win when the strongest has two).
        var band = scores.Where(s => s == best || (Math.Abs(s.Y - best.Y) <= 1 && s.Holes >= Math.Max(2, best.Holes / 2))).ToList();
        int y1 = band.Max(s => s.Y);
        // A painted eye is two or three rows; the darkest row found is often its lower lash, so the band reaches up.
        int y0 = Math.Max(top, Math.Min(band.Min(s => s.Y), y1 - 2));
        // The band spans the face across those rows, five pixels wider each side (the far eye of a turned head sits at its edge); a blink only shuts its pixels
        // that have lid skin above or cheek below, so hair at its ends stays as it is.
        int x0 = Math.Max(0, band.Min(s => s.X0) - 5);
        int x1 = Math.Min(width - 1, band.Max(s => s.X1) + 5);

        // The mouth: a few rows under the eyes, the row of the face with the most dark pixels that have skin right above
        // and right below them and skin close on both sides (lips meeting), under the eye band.
        int mouthRow = -1;
        int mouthFirst = 0;
        int mouthLast = -1;
        int mouthHoles = 1;
        for (int y = y1 + 4; y <= Math.Min(bottom - 1, y1 + 14); y++)
        {
            int holes = 0;
            int first = int.MaxValue;
            int last = -1;
            for (int x = x0 + 2; x <= x1 - 2; x++)
            {
                int i = (y * width + x) * 4;
                // Lips are darker than the skin or redder than it.
                bool lip = Lum(rgba[i], rgba[i + 1], rgba[i + 2]) < skinLum * 0.9f || Chroma(rgba[i], rgba[i + 1], rgba[i + 2]).R > sr + 0.025f;
                if (rgba[i + 3] < 128 || !lip)
                {
                    continue;
                }

                if ((Skin(x, y - 1) || Skin(x, y - 2)) && (Skin(x, y + 1) || Skin(x, y + 2)) && SkinNear(x, y, -1) && SkinNear(x, y, 1))
                {
                    holes++;
                    first = Math.Min(first, x);
                    last = Math.Max(last, x);
                }
            }

            if (holes > mouthHoles && last - first <= 8)
            {
                mouthHoles = holes;
                mouthRow = y;
                mouthFirst = first;
                mouthLast = last;
            }
        }

        return new EyeBand(x0, y0, x1 - x0 + 1, y1 - y0 + 1, skin)
        {
            MouthX = mouthFirst,
            MouthY = Math.Max(0, mouthRow),
            MouthW = mouthRow < 0 ? 0 : mouthLast - mouthFirst + 1,
        };
    }

    private static readonly (int, int)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>The hinted skin tone when the picture uses it, else the common colour of its middle nearest the hint.</summary>
    private static Rgb EstimateSkin(ReadOnlySpan<byte> rgba, int width, int height, Rgb hint)
    {
        // A composed face is painted with the exact tone it was given; a painted one only near it.
        int exact = 0;
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            if (rgba[i + 3] >= 128 && rgba[i] == hint.R && rgba[i + 1] == hint.G && rgba[i + 2] == hint.B && ++exact >= 20)
            {
                return hint;
            }
        }

        var buckets = new Dictionary<int, (int Count, int R, int G, int B)>();
        for (int y = height / 4; y < height * 3 / 4; y++)
        {
            for (int x = width / 4; x < width * 3 / 4; x++)
            {
                int i = (y * width + x) * 4;
                if (rgba[i + 3] < 128 || Lum(rgba[i], rgba[i + 1], rgba[i + 2]) < 90)
                {
                    continue;
                }

                (float r, float g) = Chroma(rgba[i], rgba[i + 1], rgba[i + 2]);
                int key = ((int)MathF.Round(r * 40) << 8) | (int)MathF.Round(g * 40);
                buckets.TryGetValue(key, out var b);
                buckets[key] = (b.Count + 1, b.R + rgba[i], b.G + rgba[i + 1], b.B + rgba[i + 2]);
            }
        }

        if (buckets.Count == 0)
        {
            return hint;
        }

        (float hr, float hg) = Chroma(hint.R, hint.G, hint.B);
        var pick = buckets.OrderByDescending(b => b.Value.Count).ThenBy(b => b.Key).Take(6)
            .OrderBy(b => MathF.Abs((b.Key >> 8) / 40f - hr) + MathF.Abs((b.Key & 0xFF) / 40f - hg)).ThenBy(b => b.Key).First().Value;
        return new Rgb((byte)(pick.R / pick.Count), (byte)(pick.G / pick.Count), (byte)(pick.B / pick.Count));
    }

    /// <summary>The most common colours of the upper middle of a picture (where a bust's face is), nearest the hint first.</summary>
    private static List<Rgb> FaceTones(ReadOnlySpan<byte> rgba, int width, int height, Rgb hint)
    {
        var buckets = new Dictionary<int, (int Count, int R, int G, int B)>();
        for (int y = height / 5; y < height * 11 / 20; y++)
        {
            for (int x = width / 4; x < width * 3 / 4; x++)
            {
                int i = (y * width + x) * 4;
                if (rgba[i + 3] < 128 || Lum(rgba[i], rgba[i + 1], rgba[i + 2]) < 45)
                {
                    continue;
                }

                (float r, float g) = Chroma(rgba[i], rgba[i + 1], rgba[i + 2]);
                int key = ((int)MathF.Round(r * 40) << 8) | (int)MathF.Round(g * 40);
                buckets.TryGetValue(key, out var b);
                buckets[key] = (b.Count + 1, b.R + rgba[i], b.G + rgba[i + 1], b.B + rgba[i + 2]);
            }
        }

        (float hr, float hg) = Chroma(hint.R, hint.G, hint.B);
        return buckets.Where(b => MathF.Abs((b.Key >> 8) / 40f - hr) <= 0.12f && MathF.Abs((b.Key & 0xFF) / 40f - hg) <= 0.08f)
            .OrderByDescending(b => b.Value.Count).ThenBy(b => b.Key).Take(6)
            .OrderBy(b => MathF.Abs((b.Key >> 8) / 40f - hr) + MathF.Abs((b.Key & 0xFF) / 40f - hg)).ThenBy(b => b.Key)
            .Select(b => new Rgb((byte)(b.Value.R / b.Value.Count), (byte)(b.Value.G / b.Value.Count), (byte)(b.Value.B / b.Value.Count)))
            .ToList();
    }

    private static (float R, float G) Chroma(int r, int g, int b)
    {
        float sum = r + g + b + 1f;
        return (r / sum, g / sum);
    }

    private static float Lum(int r, int g, int b) => 0.299f * r + 0.587f * g + 0.114f * b;
}
