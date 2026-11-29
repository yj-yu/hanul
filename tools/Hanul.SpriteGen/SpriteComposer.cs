using Hanul.Sim.Content;

namespace Hanul.SpriteGen;

/// <summary>
/// Builds the eight animation frames of one unit from its parts: idle, four walk frames, two attack
/// frames and a dead frame. Animation is procedural (leg swing, bob, lunge, fall) so a part only has to
/// be drawn once.
/// </summary>
public static class SpriteComposer
{
    public const int FrameSize = SpritePart.Canvas;
    public static readonly string[] FrameNames = { "idle", "walk0", "walk1", "walk2", "walk3", "attack0", "attack1", "dead" };

    private static readonly int[] LegSwing = { 1, 0, -1, 0 };
    private static readonly int[] Bob = { 0, -1, 0, -1 };

    public static Rgba[,] Sheet(SpriteKit kit, PartLibrary parts, SpritePalette palette)
    {
        ArgumentNullException.ThrowIfNull(kit);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(palette);

        var sheet = new Rgba[FrameSize, FrameSize * FrameNames.Length];
        for (int frame = 0; frame < FrameNames.Length; frame++)
        {
            char[,] canvas = Frame(kit, parts, frame);
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    Rgba color = palette[canvas[y, x]];
                    if (frame == FrameNames.Length - 1 && color.A > 0)
                    {
                        color = color.Shade(-0.3);
                    }

                    sheet[y, frame * FrameSize + x] = color;
                }
            }
        }

        return sheet;
    }

    /// <summary>Stacks sheets of the same width into one picture, one sheet per row.</summary>
    public static Rgba[,] Stack(IReadOnlyList<Rgba[,]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int width = rows[0].GetLength(1);
        var stacked = new Rgba[FrameSize * rows.Count, width];
        for (int r = 0; r < rows.Count; r++)
        {
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    stacked[r * FrameSize + y, x] = rows[r][y, x];
                }
            }
        }

        return stacked;
    }

    private static char[,] Frame(SpriteKit kit, PartLibrary parts, int frame)
    {
        var canvas = new char[FrameSize, FrameSize];
        Fill(canvas, '.');

        SpritePart? mount = kit.Mount is null ? null : parts.Get(kit.Mount);
        int riderDx = mount?.RiderDx ?? 0;
        int riderDy = mount?.RiderDy ?? 0;
        bool hideLegs = mount?.HideLegs ?? false;

        int walk = frame is >= 1 and <= 4 ? frame - 1 : -1;
        int bob = walk >= 0 ? Bob[walk] : 0;
        int lunge = frame == 6 ? 1 : 0;
        int bodyDx = riderDx + lunge;
        int bodyDy = riderDy + bob;

        if (frame == FrameNames.Length - 1)
        {
            // Dead: the idle pose on its back, lying along the ground.
            char[,] standing = Frame(kit, parts, 0);
            Fill(canvas, '.');
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    char c = standing[y, x];
                    if (c == '.')
                    {
                        continue;
                    }

                    // Rotate 90 degrees clockwise (head to the right), then drop to the ground line.
                    int nx = FrameSize - 1 - y;
                    int ny = x;
                    Set(canvas, nx, ny + 2, c);
                }
            }

            DropToGround(canvas);
            return canvas;
        }

        if (kit.Cape is not null)
        {
            SpritePart cape = parts.Get(kit.Cape);
            if (cape.Planted)
            {
                Blit(canvas, cape, lunge, bob, hideLegs);
            }
            else
            {
                Blit(canvas, cape, bodyDx, bodyDy, hideLegs);
            }
        }

        if (mount is not null)
        {
            Blit(canvas, mount, 0, walk >= 0 && walk % 2 == 1 ? -1 : 0, false);
        }

        int legSwing = walk >= 0 ? LegSwing[walk] : 0;
        BlitBody(canvas, parts.Get(kit.Body), bodyDx, bodyDy, hideLegs, legSwing);
        Blit(canvas, parts.Get(kit.Head ?? "head"), bodyDx, bodyDy, false);
        Blit(canvas, parts.Get(kit.Helmet), bodyDx, bodyDy, false);
        if (kit.Shield is not null)
        {
            Blit(canvas, parts.Get(kit.Shield), bodyDx, bodyDy, false);
        }

        int weaponDx = frame switch { 5 => -1, 6 => 3, _ => 0 };
        int weaponDy = frame == 5 ? -1 : 0;
        Blit(canvas, parts.Get(kit.Weapon), bodyDx + weaponDx, bodyDy + weaponDy, false);
        return canvas;
    }

    private static void BlitBody(char[,] canvas, SpritePart body, int dx, int dy, bool hideLegs, int legSwing)
    {
        for (int y = 0; y < body.Height; y++)
        {
            for (int x = 0; x < body.Width; x++)
            {
                char c = body.Cells[y, x];
                if (c == '.')
                {
                    continue;
                }

                bool leg = c is 'L' or 'R';
                if (leg && hideLegs)
                {
                    continue;
                }

                int swing = c == 'L' ? -legSwing : c == 'R' ? legSwing : 0;
                Set(canvas, body.OffsetX + x + dx + swing, body.OffsetY + y + dy, c);
            }
        }

        // Legs drag their outline with them: re-outline moved leg pixels so they never float.
        if (legSwing != 0 && !hideLegs)
        {
            for (int y = 0; y < body.Height; y++)
            {
                for (int x = 0; x < body.Width; x++)
                {
                    char c = body.Cells[y, x];
                    if (c is not ('L' or 'R'))
                    {
                        continue;
                    }

                    int swing = c == 'L' ? -legSwing : legSwing;
                    int cx = body.OffsetX + x + dx + swing;
                    int cy = body.OffsetY + y + dy;
                    OutlineIfEmpty(canvas, cx - 1, cy);
                    OutlineIfEmpty(canvas, cx + 1, cy);
                }
            }
        }
    }

    private static void Blit(char[,] canvas, SpritePart part, int dx, int dy, bool hideLegs)
    {
        for (int y = 0; y < part.Height; y++)
        {
            for (int x = 0; x < part.Width; x++)
            {
                char c = part.Cells[y, x];
                if (c == '.' || (hideLegs && c is 'L' or 'R'))
                {
                    continue;
                }

                Set(canvas, part.OffsetX + x + dx, part.OffsetY + y + dy, c);
            }
        }
    }

    private static void DropToGround(char[,] canvas)
    {
        int lowest = -1;
        for (int y = 0; y < FrameSize; y++)
        {
            for (int x = 0; x < FrameSize; x++)
            {
                if (canvas[y, x] != '.')
                {
                    lowest = y;
                }
            }
        }

        int shift = FrameSize - 1 - lowest;
        if (shift <= 0)
        {
            return;
        }

        for (int y = FrameSize - 1; y >= 0; y--)
        {
            for (int x = 0; x < FrameSize; x++)
            {
                canvas[y, x] = y - shift >= 0 ? canvas[y - shift, x] : '.';
            }
        }
    }

    private static void OutlineIfEmpty(char[,] canvas, int x, int y)
    {
        if (x >= 0 && y >= 0 && x < FrameSize && y < FrameSize && canvas[y, x] == '.')
        {
            canvas[y, x] = 'k';
        }
    }

    private static void Set(char[,] canvas, int x, int y, char c)
    {
        if (x >= 0 && y >= 0 && x < FrameSize && y < FrameSize)
        {
            canvas[y, x] = c;
        }
    }

    private static void Fill(char[,] canvas, char c)
    {
        for (int y = 0; y < FrameSize; y++)
        {
            for (int x = 0; x < FrameSize; x++)
            {
                canvas[y, x] = c;
            }
        }
    }
}
