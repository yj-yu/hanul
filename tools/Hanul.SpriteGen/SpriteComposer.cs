using Hanul.Sim.Content;

namespace Hanul.SpriteGen;

/// <summary>
/// Builds the animation frames of one unit from its parts: idle, four walk frames, wind-up and strike, a dead
/// frame, then a follow-through, a flinch and a half-fallen frame. Animation is procedural (leg swing, bob,
/// weapon arcs turned about the hand, thrusts, bow draws, the fall) so a part only has to be drawn once. The
/// first eight frames keep their old meaning so every reader of the sheets still works.
/// </summary>
public static class SpriteComposer
{
    public const int FrameSize = SpritePart.Canvas;
    public static readonly string[] FrameNames = { "idle", "walk0", "walk1", "walk2", "walk3", "attack0", "attack1", "dead", "attack2", "hit", "fall" };

    /// <summary>Where the front hand holds a weapon on the canvas: weapons turn about this point.</summary>
    private const double HandX = 23.5;
    private const double HandY = 25.5;

    /// <summary>The lowest canvas row of a standing man's hips (the hands hang to it).</summary>
    private const int HipRow = 25;

    private const int Dead = 7;
    private const int Windup = 5;
    private const int Strike = 6;
    private const int Follow = 8;
    private const int Hit = 9;
    private const int Fall = 10;

    /// <summary>Weapons that are thrust straight out rather than swung.</summary>
    private static readonly HashSet<string> Thrust = new(StringComparer.Ordinal) { "spear", "long_spear", "pike", "lance", "naginata", "harpoon" };

    /// <summary>Weapons that are drawn, aimed or blown: they recoil a pixel instead of swinging.</summary>
    private static readonly HashSet<string> Shot = new(StringComparer.Ordinal) { "horn_bow", "longbow", "recurve_bow", "yumi", "heavy_crossbow", "sling", "blowgun", "conch", "boulder", "spirit_staff" };

    private static readonly int[] LegSwing = { 2, 0, -2, 0 };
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
                    Rgba color = canvas[y, x] == 'k' ? SelOut(canvas, x, y, palette) : palette[canvas[y, x]];
                    if (frame == Dead && color.A > 0)
                    {
                        color = color.Shade(-0.3);
                    }

                    sheet[y, frame * FrameSize + x] = color;
                }
            }
        }

        return sheet;
    }

    /// <summary>
    /// Selective outlining (sel-out): an outline pixel on the silhouette takes a dark, hue-shifted step of the colour it
    /// borders instead of flat ink, lighter on the lit top and left, deeper on the right; the bottom edge where the
    /// figure meets the ground and every inner line keep the full dark so the sprite still reads at 1x on any ground.
    /// </summary>
    private static Rgba SelOut(char[,] canvas, int x, int y, SpritePalette palette)
    {
        Rgba ink = palette['k'];
        bool Empty(int cx, int cy) => cx < 0 || cy < 0 || cx >= FrameSize || cy >= FrameSize || canvas[cy, cx] == '.';
        bool up = Empty(x, y - 1), down = Empty(x, y + 1), left = Empty(x - 1, y), right = Empty(x + 1, y);
        if (!(up || down || left || right) || down)
        {
            return ink;
        }

        // The colour this outline wraps: across from the open side first, then any filled neighbour.
        (int dx, int dy)[] look = up ? new[] { (0, 1), (1, 0), (-1, 0) }
            : left ? new[] { (1, 0), (0, 1), (0, -1) }
            : new[] { (-1, 0), (0, 1), (0, -1) };
        foreach ((int dx, int dy) in look)
        {
            int nx = x + dx, ny = y + dy;
            if (Empty(nx, ny))
            {
                continue;
            }

            char role = canvas[ny, nx];
            if (role == 'k' || role == 'e' || role == 'E')
            {
                continue;
            }

            Rgba wrapped = palette[role];
            if (wrapped.A == 0)
            {
                continue;
            }

            Rgba step = wrapped.Ramp(up || left ? -0.5 : -0.62);
            // Never lighter than a readable edge: very light fills (linen, metal) still get a firm line.
            return Rgba.Mix(step, ink, up || left ? 0.25 : 0.4);
        }

        return ink;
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
        bool thrust = Thrust.Contains(kit.Weapon);
        bool shot = Shot.Contains(kit.Weapon);
        int lunge = frame switch
        {
            Windup => shot ? 0 : -1,
            Strike or Follow => shot ? 0 : 1,
            Hit => -1,
            _ => 0,
        };
        int bodyDx = riderDx + lunge;
        int bodyDy = riderDy + bob;

        // Squash for anticipation and for taking a blow: the head sinks a pixel into the shoulders while the feet stay
        // planted, so the wind-up reads as gathering and the flinch as a jolt.
        int squash = frame is Windup or Hit ? 1 : 0;

        if (frame == Fall)
        {
            // Half-way down: the flinching pose tipping forward about the feet, towards where the dead frame lies.
            char[,] standing = Frame(kit, parts, Hit);
            char[,] tipped = Rotate(standing, FrameSize / 2f, FrameSize - 1, 35);
            var fallen = new char[FrameSize, FrameSize];
            Fill(fallen, '.');
            Overlay(fallen, tipped, -8, 0);
            return fallen;
        }

        if (frame == Dead)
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

        // A riderless beast (body "none") is the mount alone, so the mount itself lunges and flinches.
        bool riderless = kit.Body == "none";
        if (mount is not null)
        {
            Blit(canvas, mount, riderless ? lunge : 0, (walk >= 0 && walk % 2 == 1 ? -1 : 0) + (riderless ? squash : 0), false);
        }

        int legSwing = walk >= 0 ? LegSwing[walk] : 0;
        SpritePart body = parts.Get(kit.Body);
        SpritePart head = parts.Get(kit.Head ?? "head");
        BlitBody(canvas, body, bodyDx, bodyDy, hideLegs, legSwing);
        Blit(canvas, head, bodyDx, bodyDy + squash, false);
        Blit(canvas, parts.Get(kit.Helmet), bodyDx, bodyDy + squash - head.Lift, false);
        if (kit.Shield is not null)
        {
            Blit(canvas, parts.Get(kit.Shield), bodyDx, bodyDy, false);
        }

        // The weapon is drawn on its own layer so it can be turned about the hand or pushed out.
        var weapon = new char[FrameSize, FrameSize];
        Fill(weapon, '.');
        Blit(weapon, parts.Get(kit.Weapon), 0, 0, false);
        double angle = 0;
        int weaponDx = 0;
        int weaponDy = 0;
        if (thrust)
        {
            (weaponDx, weaponDy) = frame switch { Windup => (-2, 0), Strike => (3, 0), Follow => (2, 1), Hit => (-1, 1), _ => (0, 0) };
        }
        else if (shot)
        {
            (weaponDx, weaponDy) = frame switch { Windup => (-1, -1), Strike => (0, -1), Follow => (1, 0), Hit => (0, 1), _ => (0, 0) };
        }
        else
        {
            angle = frame switch { Windup => -40, Strike => 45, Follow => 85, Hit => 20, _ => 0 };
        }

        if (angle != 0)
        {
            weapon = Rotate(weapon, HandX, HandY, angle);
        }

        Overlay(canvas, weapon, bodyDx + weaponDx + body.HandDx, bodyDy + weaponDy + body.HandDy);
        return canvas;
    }

    /// <summary>
    /// Turns a frame layer about a pivot by some degrees (clockwise on screen). Each target pixel takes the
    /// commonest role of nine samples taken back through the turn, which keeps thin shafts and outlines whole.
    /// </summary>
    private static char[,] Rotate(char[,] source, double pivotX, double pivotY, double degrees)
    {
        var target = new char[FrameSize, FrameSize];
        double radians = degrees * Math.PI / 180.0;
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);
        Span<int> counts = stackalloc int[128];
        for (int y = 0; y < FrameSize; y++)
        {
            for (int x = 0; x < FrameSize; x++)
            {
                counts.Clear();
                char best = '.';
                int bestCount = 0;
                for (int sy = 0; sy < 3; sy++)
                {
                    for (int sx = 0; sx < 3; sx++)
                    {
                        double dx = x + (sx + 0.5) / 3.0 - pivotX;
                        double dy = y + (sy + 0.5) / 3.0 - pivotY;
                        int ux = (int)Math.Floor(pivotX + dx * cos + dy * sin);
                        int uy = (int)Math.Floor(pivotY - dx * sin + dy * cos);
                        if (ux < 0 || uy < 0 || ux >= FrameSize || uy >= FrameSize)
                        {
                            continue;
                        }

                        char c = source[uy, ux];
                        if (c == '.')
                        {
                            continue;
                        }

                        int n = ++counts[c];
                        if (n > bestCount)
                        {
                            bestCount = n;
                            best = c;
                        }
                    }
                }

                int filled = 0;
                foreach (int n in counts)
                {
                    filled += n;
                }

                target[y, x] = filled >= 3 ? best : '.';
            }
        }

        return target;
    }

    private static void Overlay(char[,] canvas, char[,] layer, int dx, int dy)
    {
        for (int y = 0; y < FrameSize; y++)
        {
            for (int x = 0; x < FrameSize; x++)
            {
                if (layer[y, x] != '.')
                {
                    Set(canvas, x + dx, y + dy, layer[y, x]);
                }
            }
        }
    }

    /// <summary>Back leg and its boot swing one way, front leg and its boot the other.</summary>
    private static int LegSide(char c) => c is 'L' or 'f' ? -1 : c is 'R' or 'F' ? 1 : 0;

    private static void BlitBody(char[,] canvas, SpritePart body, int dx, int dy, bool hideLegs, int legSwing)
    {
        // A leg turns about the hip: the foot moves the whole swing, the knee half of it, the thigh hardly at all.
        int top = int.MaxValue, bottom = int.MinValue;
        for (int y = 0; y < body.Height; y++)
        {
            for (int x = 0; x < body.Width; x++)
            {
                if (LegSide(body.Cells[y, x]) != 0)
                {
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        int Swing(char c, int y)
        {
            int side = LegSide(c);
            if (side == 0 || legSwing == 0)
            {
                return 0;
            }

            double reach = (y - top + 1) / (double)(bottom - top + 1);
            return side * (int)Math.Round(legSwing * reach, MidpointRounding.AwayFromZero);
        }

        for (int y = 0; y < body.Height; y++)
        {
            for (int x = 0; x < body.Width; x++)
            {
                char c = body.Cells[y, x];
                // In the saddle everything below the hips is hidden: the mount draws the rider's leg on its flank.
                if (c == '.' || (hideLegs && (LegSide(c) != 0 || body.OffsetY + y > HipRow)))
                {
                    continue;
                }

                Set(canvas, body.OffsetX + x + dx + Swing(c, y), body.OffsetY + y + dy, c);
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
                    if (LegSide(c) == 0)
                    {
                        continue;
                    }

                    int cx = body.OffsetX + x + dx + Swing(c, y);
                    int cy = body.OffsetY + y + dy;
                    OutlineIfEmpty(canvas, cx - 1, cy);
                    OutlineIfEmpty(canvas, cx + 1, cy);
                    OutlineIfEmpty(canvas, cx, cy + 1);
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
                if (c == '.' || (hideLegs && LegSide(c) != 0))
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
