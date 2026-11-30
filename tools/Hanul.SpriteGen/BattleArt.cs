using System.IO.Compression;
using System.Text.Json;
using Hanul.Sim.Content;

namespace Hanul.SpriteGen;

/// <summary>Composes portrait-derived battle figures with the unit kit and the existing frame contract.</summary>
internal sealed class BattleArt
{
    private const int Size = SpriteComposer.FrameSize;
    private const int Floor = Size - 1;
    private readonly Dictionary<string, Figure[]> _bases;
    private readonly Dictionary<string, Rgba[][,]> _poses;

    private BattleArt(Dictionary<string, Figure[]> bases, Dictionary<string, Rgba[][,]> poses)
    {
        _bases = bases;
        _poses = poses;
    }

    public static BattleArt? Load(string contentRoot)
    {
        string path = Path.Combine(contentRoot, "core", "sprites", "battle_bases.json");
        if (!File.Exists(path))
        {
            return null;
        }

        using var source = JsonDocument.Parse(File.ReadAllText(path));
        var bases = source.RootElement.EnumerateObject().ToDictionary(
            p => p.Name, p => p.Value.EnumerateArray().Select(Figure.Load).ToArray(), StringComparer.Ordinal);
        var poses = new Dictionary<string, Rgba[][,]>(StringComparer.Ordinal);
        string posePath = Path.Combine(Path.GetDirectoryName(path)!, "battle_poses.json");
        if (File.Exists(posePath))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(posePath));
            foreach (JsonProperty unit in document.RootElement.EnumerateObject())
            {
                poses.Add(unit.Name, LoadPoses(unit.Value.GetBytesFromBase64()));
            }
        }

        return new BattleArt(bases, poses);
    }

    public Rgba[,] Sheet(string unitId, SpriteKit kit, PartLibrary parts, SpritePalette palette, int look, bool ranged)
    {
        var sheet = new Rgba[Size, Size * SpriteComposer.FrameNames.Length];
        bool beast = kit.Body == "none";
        string key = kit.Head == "dueok_head" ? "dueok" : kit.Body;
        bool human = !_bases.TryGetValue(key, out Figure[]? figures);
        bool heavy = kit.Body is "lamellar" or "brigandine" or "karamsar_mail" or "eldmark_mail" or "eldmark_plate"
            or "amanagi_do" or "mahadipa_kavach";
        figures ??= _bases[heavy ? "human_heavy" : "human_light"];
        Figure figure = figures[look % figures.Length];
        SpritePart? mount = kit.Mount is { } mountName ? parts.Get(mountName) : null;
        // One hand-selected look per covered unit. The other rows keep the modular kits for squad variation.
        Rgba[][,]? poses = look == 0 ? _poses.GetValueOrDefault(unitId) : null;

        for (int frame = 0; frame < SpriteComposer.FrameNames.Length; frame++)
        {
            // Death uses the kit's standing silhouette. Fall uses that same silhouette while it tips over.
            int poseFrame = frame is 7 or 10 ? 0 : frame;
            Rgba[,] pose = poses is null
                ? Pose(kit, parts, palette, figure, mount, poseFrame, human, beast, ranged, look)
                : ApprovedPose(poses, poseFrame);
            if (frame is 7 or 10)
            {
                pose = Fallen(pose, frame == 7);
            }

            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                sheet[y, frame * Size + x] = pose[y, x];
            }
        }

        return sheet;
    }

    private static Rgba[][,] LoadPoses(byte[] data)
    {
        using var compressed = new MemoryStream(data);
        using var stream = new ZLibStream(compressed, CompressionMode.Decompress);
        var poses = new Rgba[8][,];
        var pixels = new byte[Size * Size * 4];
        for (int frame = 0; frame < poses.Length; frame++)
        {
            stream.ReadExactly(pixels);
            var pose = new Rgba[Size, Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = (y * Size + x) * 4;
                pose[y, x] = new Rgba(pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
            }

            poses[frame] = pose;
        }

        if (stream.ReadByte() != -1)
        {
            throw new FormatException("Unexpected data after the eight approved battle poses.");
        }

        return poses;
    }

    private static Rgba[,] ApprovedPose(Rgba[][,] poses, int frame)
    {
        if (frame != 9)
        {
            return poses[frame == 8 ? 7 : frame];
        }

        var recoil = new Rgba[Size, Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            Put(recoil, x - 1, y, poses[0][y, x]);
        }

        return recoil;
    }

    private static Rgba[,] Pose(SpriteKit kit, PartLibrary parts, SpritePalette palette, Figure figure,
        SpritePart? mount, int frame, bool human, bool beast, bool ranged, int look)
    {
        var layer = new Rgba[Size, Size];
        int stride = frame switch { 1 => 2, 3 => -2, _ => 0 };
        int lift = frame switch { 2 or 4 => -1, 5 or 9 => 1, _ => 0 };
        bool thrust = kit.Weapon is "spear" or "long_spear" or "pike" or "lance" or "naginata" or "harpoon";
        (int lunge, int angle) = frame switch
        {
            5 when thrust && !ranged => (-2, -15),
            6 when thrust && !ranged => (2, 40),
            8 when thrust && !ranged => (1, 24),
            5 when ranged => (-1, -15),
            6 when ranged => (1, 8),
            8 when ranged => (0, 3),
            5 => (-2, -45),
            6 => (2, 45),
            8 => (1, 65),
            9 => (-1, -10),
            _ => (0, stride * 4),
        };

        if (mount is not null)
        {
            DrawMount(layer, mount, palette, frame, stride, lift, beast ? lunge : 0);
        }

        if (beast)
        {
            return layer;
        }

        bool riding = mount?.HideLegs == true;
        if (riding)
        {
            figure = figure.AsRider();
        }

        int left = (Size - figure.Width) / 2 + (mount?.RiderDx ?? 0);
        int top = Size - figure.Height;
        // For a rider, seat the hips at the saddle and keep the legs drawn by its mount part.
        int hip = (figure.Height * 70 + 50) / 100;
        if (riding)
        {
            top = 26 + (mount?.RiderDy ?? 0) - hip;
        }

        int wristX = left + figure.HandX + lunge;
        int wristY = top + figure.HandY + lift;
        int handX = wristX + (frame == 6 ? 2 : frame == 5 && ranged ? -1 : 0);
        int handY = wristY - (ranged ? frame == 5 ? 2 : frame == 6 ? 3 : 0 : 0);
        int chest = figure.Height * 37 / 100;
        if (kit.Cape is { } cape)
        {
            DrawGear(layer, parts.Get(cape), palette, left + figure.Width / 2 + lunge, top + chest + lift, 20, 19, 0);
        }

        for (int y = 0; y < (riding ? hip : figure.Height); y++)
        for (int x = 0; x < figure.Width; x++)
        {
            Rgba pixel = figure.Pixels[y * figure.Width + x];
            if (pixel.A == 0)
            {
                continue;
            }

            int legDepth = Math.Max(0, y - hip);
            int leg = x < figure.Width / 2 ? -1 : 1;
            int swing = leg * stride * legDepth / Math.Max(1, figure.Height - hip - 1);
            int dx = left + x + (legDepth > 0 ? swing : lunge);
            bool passingFoot = legDepth > 2 && ((frame == 2 && leg < 0) || (frame == 4 && leg > 0));
            int dy = top + y + (legDepth > 0 ? passingFoot ? -1 : 0 : lift);
            // The hem meets the planted feet, while the shoulders rise on passing poses.
            if (!riding && y == hip && lift < 0)
            {
                Put(layer, dx, dy + 1, TintCloth(pixel, palette, y, chest, hip, look));
            }

            Put(layer, dx, dy, TintCloth(pixel, palette, y, chest, hip, look));
        }

        if (human)
        {
            DrawArmor(layer, parts.Get(kit.Body), palette, left + figure.Width / 2 + lunge, top + chest + lift, figure.Width);
            DrawHelmet(layer, parts.Get(kit.Helmet), palette, figure, left + lunge, top + lift, ranged, look);
        }

        if (kit.Shield is { } shield)
        {
            DrawGear(layer, parts.Get(shield), palette, left + lunge + 2, handY - 2, 22, 22, 0);
        }

        for (int i = 0; i <= 3; i++)
        {
            if (handX != wristX || handY != wristY)
            {
                Put(layer, (wristX * (3 - i) + handX * i) / 3, (wristY * (3 - i) + handY * i) / 3, palette['B']);
            }
        }

        DrawGear(layer, parts.Get(kit.Weapon), palette, handX, handY, 23, 25, angle, scale: 0.84);
        // Keep fingers in front of the grip, without copying the background over the weapon.
        Rgba grip = figure.Pixels[figure.HandY * figure.Width + figure.HandX];
        Put(layer, handX, handY, grip.A == 0 ? palette['S'] : grip);
        return layer;
    }

    private static Rgba TintCloth(Rgba pixel, SpritePalette palette, int y, int chest, int hip, int look)
    {
        int high = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
        int low = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
        if (y < chest || y > hip + 3 || high < 47 || high > 165 || high - low < 13)
        {
            return pixel;
        }

        bool accent = (look & 2) != 0 && y >= hip - 3 && y <= hip;
        Rgba cloth = palette[accent ? high < 83 ? 'C' : 'c' : high < 83 ? 'B' : high < 125 ? 'b' : 'd'];
        return Rgba.Mix(pixel, cloth, 0.44);
    }

    private static void DrawHelmet(Rgba[,] target, SpritePart helmet, SpritePalette palette, Figure figure,
        int left, int top, bool ranged, int look)
    {
        int middle = left + figure.Width / 2;
        DrawGear(target, helmet, palette, middle, top + 1, 19, 6, 0, 8);

        // Cover the jaw through the same moving pose as the head. The original upper eye and its outline stay readable.
        int cheek = figure.Height * 26 / 100;
        int jaw = figure.Height * 34 / 100;
        Rgba edge = palette['k'];
        Rgba cover = ranged ? palette['C'] : palette[(look & 2) == 0 ? 'M' : 'm'];
        for (int y = cheek; y <= jaw; y++)
        for (int x = figure.Width / 3; x < figure.Width; x++)
        {
            Rgba face = figure.Pixels[y * figure.Width + x];
            if (face.A != 0 && face.R >= 112 && face.R > face.G + 8 && face.G > face.B + 4)
            {
                Put(target, left + x, top + y, y == jaw || x == figure.Width - 1 ? edge : cover);
            }
        }
    }

    private static void DrawArmor(Rgba[,] target, SpritePart part, SpritePalette palette, int cx, int cy, int width)
    {
        int end = Math.Min(9, part.Height);
        for (int y = 1; y < end; y++)
        for (int x = 0; x < part.Width; x++)
        {
            char mark = part.Cells[y, x];
            if (mark is not ('m' or 'M' or 'b' or 'B' or 'c' or 'C'))
            {
                continue;
            }

            int dx = cx + (x - part.Width / 2) * Math.Min(width, 15) / 15;
            int dy = cy + (y - 1) * 2 / 3;
            if (dx >= 0 && dx < Size && dy >= 0 && dy < Size && target[dy, dx].A != 0)
            {
                target[dy, dx] = Rgba.Mix(target[dy, dx], palette[mark], mark is 'm' or 'M' ? 0.45 : 0.27);
            }
        }
    }

    private static void DrawMount(Rgba[,] target, SpritePart part, SpritePalette palette, int frame, int stride, int lift, int lunge)
    {
        int ground = Math.Min(Floor, part.OffsetY + part.Height - 1);
        int rise = Math.Max(0, Floor - ground);
        for (int y = 0; y < part.Height; y++)
        for (int x = 0; x < part.Width; x++)
        {
            char material = part.Cells[y, x];
            if (material == '.')
            {
                continue;
            }

            int row = part.OffsetY + y;
            bool rear = x < part.Width / 2;
            int depth = Math.Max(0, row - ground + 6);
            int swing = (rear ? -1 : 1) * stride * depth / 6;
            int step = (frame == 2 && rear || frame == 4 && !rear) && depth > 3 ? -1 : 0;
            int bob = depth == 0 ? Math.Min(0, lift) : 0;
            bool topEdge = y > 0 && part.Cells[y - 1, x] == 'k';
            bool underside = y + 1 < part.Height && part.Cells[y + 1, x] is 'k' or 'O';
            Rgba color = palette[material];
            if (material is 'o' or 'O' or 'w' or 'W' or 'b' or 'B')
            {
                color = topEdge ? color.Ramp(0.18) : underside ? color.Ramp(-0.16) : color;
            }
            else if (material == 'k')
            {
                color = Rgba.Mix(color, new Rgba(32, 27, 43, 255), 0.5);
            }

            Put(target, part.OffsetX + x + swing + lunge, row + rise + step + bob, color);
        }
    }

    private static void DrawGear(Rgba[,] target, SpritePart part, SpritePalette palette, int handX, int handY,
        int pivotX, int pivotY, int angle, int rows = int.MaxValue, double scale = 1)
    {
        double radians = angle * Math.PI / 180;
        double cosine = Math.Cos(radians);
        double sine = Math.Sin(radians);
        // Inverse rotation keeps diagonal shafts connected. Sampling happens in the original part grid.
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int sx = (int)Math.Round(((x - handX) * cosine + (y - handY) * sine) / scale) + pivotX - part.OffsetX;
            int sy = (int)Math.Round(((y - handY) * cosine - (x - handX) * sine) / scale) + pivotY - part.OffsetY;
            if (sx >= 0 && sx < part.Width && sy >= 0 && sy < Math.Min(rows, part.Height))
            {
                Put(target, x, y, palette[part.Cells[sy, sx]]);
            }
        }
    }

    private static Rgba[,] Fallen(Rgba[,] pose, bool dead)
    {
        var fallen = new Rgba[Size, Size];
        double radians = (dead ? 90 : 43) * Math.PI / 180;
        double cosine = Math.Cos(radians);
        double sine = Math.Sin(radians);
        int lowest = 0;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int sx = (int)Math.Round((x - 6) * cosine + (y - 23) * sine) + Size / 2;
            int sy = (int)Math.Round((y - 23) * cosine - (x - 6) * sine) + Floor;
            if (sx >= 0 && sx < Size && sy >= 0 && sy < Size && pose[sy, sx].A != 0)
            {
                fallen[y, x] = dead ? pose[sy, sx].Shade(-0.3) : pose[sy, sx];
                lowest = y;
            }
        }

        int shift = Floor - lowest;
        for (int y = Floor; y >= 0; y--)
        for (int x = 0; x < Size; x++)
        {
            fallen[y, x] = y >= shift ? fallen[y - shift, x] : Rgba.Transparent;
        }

        return fallen;
    }

    private static void Put(Rgba[,] target, int x, int y, Rgba pixel)
    {
        if (pixel.A != 0 && x >= 0 && x < Size && y >= 0 && y < Size)
        {
            target[y, x] = pixel;
        }
    }

    private sealed record Figure(int Width, int Height, int HandX, int HandY, Rgba[] Pixels)
    {
        public Figure AsRider()
        {
            int height = Math.Min(27, Height);
            if (height == Height)
            {
                return this;
            }

            int width = Math.Max(1, (Width * height + Height / 2) / Height);
            var pixels = new Rgba[height * width];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                pixels[y * width + x] = Pixels[((2 * y + 1) * Height / (2 * height)) * Width + (2 * x + 1) * Width / (2 * width)];
            }

            return new Figure(width, height, HandX * width / Width, HandY * height / Height, pixels);
        }

        public static Figure Load(JsonElement element)
        {
            int width = element.GetProperty("width").GetInt32();
            int height = element.GetProperty("height").GetInt32();
            int handX = element.GetProperty("handX").GetInt32();
            int handY = element.GetProperty("handY").GetInt32();
            byte[] bytes = element.GetProperty("pixels").GetBytesFromBase64();
            if (width is <= 0 or > Size || height is <= 0 or > Size || handX < 0 || handX >= width
                || handY < 0 || handY >= height || bytes.Length != width * height * 4)
            {
                throw new FormatException("Invalid battle figure dimensions or hand anchor.");
            }

            var pixels = new Rgba[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                int offset = i * 4;
                pixels[i] = new Rgba(bytes[offset], bytes[offset + 1], bytes[offset + 2], bytes[offset + 3]);
            }

            return new Figure(width, height, handX, handY, pixels);
        }
    }
}
