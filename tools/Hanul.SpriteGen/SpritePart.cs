namespace Hanul.SpriteGen;

/// <summary>A text grid of colour roles placed somewhere on the 40x40 canvas; see content/core/sprites/README.md.</summary>
public sealed class SpritePart
{
    public const int Canvas = 40;

    private SpritePart(string name, char[,] cells, int offsetX, int offsetY, int riderDx, int riderDy, bool hideLegs, bool planted, Rgba? coat, int lift, int handDx, int handDy)
    {
        Lift = lift;
        HandDx = handDx;
        HandDy = handDy;
        Name = name;
        Cells = cells;
        OffsetX = offsetX;
        OffsetY = offsetY;
        RiderDx = riderDx;
        RiderDy = riderDy;
        HideLegs = hideLegs;
        Planted = planted;
        Coat = coat;
    }

    /// <summary>Mounts: the coat colour behind the 'o' role, from an <c>@coat #rrggbb</c> line; null falls back to the name table.</summary>
    public Rgba? Coat { get; }

    public string Name { get; }

    /// <summary>[row, column] of role characters; '.' is transparent.</summary>
    public char[,] Cells { get; }

    public int OffsetX { get; }

    public int OffsetY { get; }

    /// <summary>Mounts: how far the rider's layers shift.</summary>
    public int RiderDx { get; }

    public int RiderDy { get; }

    /// <summary>Mounts: whether the rider's legs are left out.</summary>
    public bool HideLegs { get; }

    /// <summary>Capes: drawn at the mount's height instead of shifting with the rider, for standards planted at the saddle.</summary>
    public bool Planted { get; }

    /// <summary>Heads: how many rows higher than a man's head this one sits, so hats and helmets rise with it.</summary>
    public int Lift { get; }

    /// <summary>Bodies: how far this body's front hand is from a man's, so the weapon moves to it.</summary>
    public int HandDx { get; }

    public int HandDy { get; }

    public int Height => Cells.GetLength(0);

    public int Width => Cells.GetLength(1);

    public static SpritePart Load(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        var rows = new List<string>();
        int offsetX = 0;
        int offsetY = 0;
        int riderDx = 0;
        int riderDy = 0;
        bool hideLegs = false;
        bool planted = false;
        int lift = 0;
        int handDx = 0;
        int handDy = 0;
        Rgba? coat = null;

        foreach (string rawLine in File.ReadLines(path))
        {
            string line = rawLine.TrimEnd();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '@')
            {
                string[] words = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                switch (words[0])
                {
                    case "@offset":
                        (offsetX, offsetY) = ParsePair(words, path);
                        break;
                    case "@rider":
                        (riderDx, riderDy) = ParsePair(words, path);
                        break;
                    case "@lift":
                        lift = int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case "@hand":
                        (handDx, handDy) = ParsePair(words, path);
                        break;
                    case "@hide-legs":
                        hideLegs = true;
                        break;
                    case "@planted":
                        planted = true;
                        break;
                    case "@coat":
                        if (words.Length < 2 || words[1].Length != 7 || words[1][0] != '#')
                        {
                            throw new FormatException($"{path}: '@coat' needs '#rrggbb'.");
                        }

                        coat = Rgba.FromHex(words[1]);
                        break;
                    default:
                        throw new FormatException($"{path}: unknown directive '{words[0]}'.");
                }

                continue;
            }

            rows.Add(line);
        }

        if (rows.Count == 0)
        {
            throw new FormatException($"{path}: part has no rows.");
        }

        int width = rows.Max(r => r.Length);
        var cells = new char[rows.Count, width];
        for (int y = 0; y < rows.Count; y++)
        {
            for (int x = 0; x < width; x++)
            {
                char c = x < rows[y].Length ? rows[y][x] : '.';
                if (!SpritePalette.IsRole(c))
                {
                    throw new FormatException($"{path}: row {y + 1} has unknown role character '{c}'.");
                }

                cells[y, x] = c;
            }
        }

        if (offsetY + rows.Count > Canvas || offsetX + width > Canvas)
        {
            throw new FormatException($"{path}: part does not fit the {Canvas}x{Canvas} canvas.");
        }

        return new SpritePart(name, cells, offsetX, offsetY, riderDx, riderDy, hideLegs, planted, coat, lift, handDx, handDy);
    }

    private static (int, int) ParsePair(string[] words, string path)
    {
        if (words.Length < 2)
        {
            throw new FormatException($"{path}: '{words[0]}' needs 'x,y'.");
        }

        string[] numbers = words[1].Split(',');
        if (numbers.Length != 2
            || !int.TryParse(numbers[0], System.Globalization.CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(numbers[1], System.Globalization.CultureInfo.InvariantCulture, out int y))
        {
            throw new FormatException($"{path}: '{words[0]}' needs 'x,y'.");
        }

        return (x, y);
    }
}

/// <summary>All parts found under every pack's sprites/parts folder, by name.</summary>
public sealed class PartLibrary
{
    private readonly Dictionary<string, SpritePart> _parts = new(StringComparer.Ordinal);

    public static PartLibrary Load(string contentRoot)
    {
        var library = new PartLibrary();
        foreach (string pack in Directory.GetDirectories(contentRoot).OrderBy(p => p, StringComparer.Ordinal))
        {
            string dir = Path.Combine(pack, "sprites", "parts");
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (string file in Directory.GetFiles(dir, "*.txt").OrderBy(f => f, StringComparer.Ordinal))
            {
                SpritePart part = SpritePart.Load(file);
                library._parts[part.Name] = part;
            }
        }

        return library;
    }

    public int Count => _parts.Count;

    public SpritePart Get(string name) =>
        _parts.TryGetValue(name, out SpritePart? part)
            ? part
            : throw new KeyNotFoundException($"Sprite part '{name}' not found. Known parts: {string.Join(", ", _parts.Keys.OrderBy(k => k, StringComparer.Ordinal))}");

    public bool Has(string name) => _parts.ContainsKey(name);
}
