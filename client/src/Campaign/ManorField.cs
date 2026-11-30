using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The manor's ground drawn tile by tile: grass, the buildings from the painted sheet (sites still going up under
/// scaffolding), the walls of the ring, and the people walking between their homes and their work by the hour of the
/// map's own clock. Reports the tile under the mouse and clicks to <see cref="ManorView"/>, which decides what they mean.
/// </summary>
public partial class ManorField : Control
{
    public const int Tile = 16;
    public const int Width = Manor.GridWidth * Tile;
    public const int Height = Manor.GridHeight * Tile;
    private const int SpriteSize = 40;
    private const int MaxWalkers = 60;
    private static readonly Color Shadow = new(0f, 0f, 0f, 0.28f);
    private static readonly Color Fallow = new(0.08f, 0.06f, 0.12f, 0.55f);

    private ManorArt? _art;
    private float _time;
    private Vector2I _hover = new(-1, -1);

    /// <summary>Raised with the tile clicked and whether it was the right button.</summary>
    public event Action<Vector2I, bool>? TileClicked;

    /// <summary>Raised when the mouse moves onto another tile, or off the field (-1, -1).</summary>
    public event Action<Vector2I>? TileHovered;

    public CampaignRun? Run { get; set; }

    public Manor? Manor { get; set; }

    public UnitSprites? Sprites { get; set; }

    /// <summary>The estate being placed, -1 when none; drawn as a ghost under the mouse.</summary>
    public int Ghost { get; set; } = -1;

    /// <summary>Whether the ghost could go down where it is.</summary>
    public bool GhostFits { get; set; }

    /// <summary>The building drawn with the gold outline, -1 for none.</summary>
    public int Selected { get; set; } = -1;

    /// <summary>The commoner whose home and work are marked, -1 for none.</summary>
    public int Person { get; set; } = -1;

    public Vector2I Hover => _hover;

    public override void _Ready()
    {
        Size = new Vector2(Width, Height);
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        _art = ManorArt.Load();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        _time += (float)delta;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            SetHover(TileAt(motion.Position));
        }
        else if (@event is InputEventMouseButton { Pressed: true } button && button.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            Vector2I tile = TileAt(button.Position);
            SetHover(tile);
            TileClicked?.Invoke(tile, button.ButtonIndex == MouseButton.Right);
            AcceptEvent();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit)
        {
            SetHover(new Vector2I(-1, -1));
        }
    }

    /// <summary>Moves the hovered tile as if the mouse were there, for screenshots.</summary>
    public void SetHover(Vector2I tile)
    {
        if (tile != _hover)
        {
            _hover = tile;
            TileHovered?.Invoke(tile);
        }
    }

    private static Vector2I TileAt(Vector2 position)
    {
        int x = (int)(position.X / Tile);
        int y = (int)(position.Y / Tile);
        return x >= 0 && y >= 0 && x < Manor.GridWidth && y < Manor.GridHeight ? new Vector2I(x, y) : new Vector2I(-1, -1);
    }

    // ---------------------------------------------------------------- drawing

    public override void _Draw()
    {
        if (Run is null || Manor is null || _art is null)
        {
            return;
        }

        CampaignWorld world = Run.World;
        Manor manor = Manor;
        int usable = world.UsableWidth(manor);
        DrawGround(manor, usable);

        var order = new List<(float Y, Action Draw)>();
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            order.Add(((b.Y + def.Height) * Tile - 0.5f, () => DrawBuilding(world, b, def)));
        }

        AddWalkers(world, manor, order);
        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }

        DrawMarks(world, manor);
        DrawGhost(world, manor);
    }

    private void DrawGround(Manor manor, int usable)
    {
        for (int y = 0; y < Manor.GridHeight; y++)
        {
            for (int x = 0; x < Manor.GridWidth; x++)
            {
                int pick = (int)((uint)(x * 73856093 ^ y * 19349663 ^ manor.Region * 83492791) % 7u);
                string name = pick < 4 ? $"grass_{pick}" : "grass_0";
                ManorPiece piece = _art!.Get(name);
                var dest = new Rect2(x * Tile, y * Tile, Tile, Tile);
                if (piece.Texture is not null)
                {
                    DrawTextureRectRegion(piece.Texture, dest, piece.Source);
                }
                else
                {
                    DrawRect(dest, new Color("#68a04a"));
                }
            }
        }

        // the path from the hall's door down to the bottom edge, where the road comes in
        if (Run!.World.HallIndex >= 0)
        {
            foreach (ManorBuilding b in manor.Buildings)
            {
                if (b.Estate == Run.World.HallIndex)
                {
                    EstateDef def = Run.World.EstateList[b.Estate];
                    int doorX = b.X + def.Width / 2;
                    ManorPiece path = _art!.Get("path");
                    for (int y = b.Y + def.Height; y < Manor.GridHeight; y++)
                    {
                        for (int x = doorX - 1; x <= doorX; x++)
                        {
                            if (path.Texture is not null)
                            {
                                DrawTextureRectRegion(path.Texture, new Rect2(x * Tile, y * Tile, Tile, Tile), path.Source);
                            }
                        }
                    }
                }
            }
        }

        if (usable < Manor.GridWidth)
        {
            DrawRect(new Rect2(usable * Tile, 0, (Manor.GridWidth - usable) * Tile, Height), Fallow);
            DrawLine(new Vector2(usable * Tile, 0), new Vector2(usable * Tile, Height), new Color(UiPalette.Gold, 0.35f), 1f);
        }
    }

    private void DrawBuilding(CampaignWorld world, ManorBuilding b, EstateDef def)
    {
        ManorPiece piece = _art!.Get(def.Art ?? def.Id.Value[(def.Id.Value.IndexOf('/') + 1)..]);
        float bottom = (b.Y + def.Height) * Tile;
        var dest = new Rect2(b.X * Tile, bottom - piece.Source.Size.Y, piece.Source.Size.X, piece.Source.Size.Y);
        DrawRect(new Rect2(b.X * Tile + 2, bottom - 3, def.Width * Tile - 4, 3), Shadow);
        if (b.Standing)
        {
            if (piece.Texture is not null)
            {
                DrawTextureRectRegion(piece.Texture, dest, piece.Source);
            }
            else
            {
                DrawRect(new Rect2(b.X * Tile + 1, b.Y * Tile + 1, def.Width * Tile - 2, def.Height * Tile - 2), UiPalette.CreamLo);
            }

            return;
        }

        // a site: the building's ghost, scaffolding over its tiles, and how far along it is
        if (piece.Texture is not null)
        {
            DrawTextureRectRegion(piece.Texture, dest, piece.Source, new Color(1f, 1f, 1f, 0.35f));
        }

        ManorPiece site = _art.Get("site");
        for (int y = b.Y; y < b.Y + def.Height; y++)
        {
            for (int x = b.X; x < b.X + def.Width; x++)
            {
                if (site.Texture is not null)
                {
                    DrawTextureRectRegion(site.Texture, new Rect2(x * Tile, y * Tile, Tile, Tile), site.Source);
                }
            }
        }

        float done = def.Days <= 0 ? 1f : 1f - Mathf.Clamp(b.BuildDays / (float)def.Days, 0f, 1f);
        var bar = new Rect2(b.X * Tile + 2, bottom - 5, def.Width * Tile - 4, 3);
        DrawRect(bar, new Color(0f, 0f, 0f, 0.6f));
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * done, bar.Size.Y)), UiPalette.Gold);
    }

    private void DrawMarks(CampaignWorld world, Manor manor)
    {
        if (manor.BuildingById(Selected) is { } chosen)
        {
            EstateDef def = world.EstateList[chosen.Estate];
            float pulse = 0.6f + 0.4f * Mathf.Sin(_time * 5f);
            DrawRect(new Rect2(chosen.X * Tile, chosen.Y * Tile, def.Width * Tile, def.Height * Tile), new Color(UiPalette.GoldHi, pulse), false, 1f);
        }

        if (manor.CommonerById(Person) is { } person)
        {
            foreach (int id in new[] { person.Home, person.Work })
            {
                if (manor.BuildingById(id) is { } b)
                {
                    EstateDef def = world.EstateList[b.Estate];
                    DrawRect(new Rect2(b.X * Tile, b.Y * Tile, def.Width * Tile, def.Height * Tile), new Color(id == person.Work ? UiPalette.Jade : UiPalette.Sky, 0.9f), false, 1f);
                }
            }
        }

        if (Ghost < 0 && _hover.X >= 0)
        {
            int[] cells = world.ManorCells(manor);
            int under = cells[_hover.Y * Manor.GridWidth + _hover.X];
            if (manor.BuildingById(under) is { } b && b.Id != Selected)
            {
                EstateDef def = world.EstateList[b.Estate];
                DrawRect(new Rect2(b.X * Tile, b.Y * Tile, def.Width * Tile, def.Height * Tile), new Color(UiPalette.Cream, 0.6f), false, 1f);
            }
            else if (under < 0)
            {
                DrawRect(new Rect2(_hover.X * Tile, _hover.Y * Tile, Tile, Tile), new Color(1f, 1f, 1f, 0.12f));
            }
        }
    }

    private void DrawGhost(CampaignWorld world, Manor manor)
    {
        if (Ghost < 0 || _hover.X < 0)
        {
            return;
        }

        EstateDef def = world.EstateList[Ghost];
        Vector2I at = GhostOrigin(def);
        ManorPiece piece = _art!.Get(def.Art ?? def.Id.Value[(def.Id.Value.IndexOf('/') + 1)..]);
        float bottom = (at.Y + def.Height) * Tile;
        Color tint = GhostFits ? new Color(0.75f, 1f, 0.8f, 0.8f) : new Color(1f, 0.55f, 0.5f, 0.6f);
        var footprint = new Rect2(at.X * Tile, at.Y * Tile, def.Width * Tile, def.Height * Tile);
        DrawRect(footprint, GhostFits ? new Color(UiPalette.Jade, 0.25f) : new Color(UiPalette.Vermilion, 0.3f));
        if (piece.Texture is not null)
        {
            DrawTextureRectRegion(piece.Texture, new Rect2(at.X * Tile, bottom - piece.Source.Size.Y, piece.Source.Size.X, piece.Source.Size.Y), piece.Source, tint);
        }

        DrawRect(footprint, GhostFits ? UiPalette.Jade : UiPalette.Vermilion, false, 1f);
    }

    /// <summary>Top-left tile of the ghost: the mouse sits on its bottom-middle tile, so a big building goes where the cursor points.</summary>
    public Vector2I GhostOrigin(EstateDef def) =>
        new(Math.Clamp(_hover.X - (def.Width - 1) / 2, 0, Manor.GridWidth - def.Width), Math.Clamp(_hover.Y - (def.Height - 1), 0, Manor.GridHeight - def.Height));

    // ---------------------------------------------------------------- the people

    private void AddWalkers(CampaignWorld world, Manor manor, List<(float Y, Action Draw)> order)
    {
        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        ImageTexture? sheet = Sprites?.ForGeneral(ContentId.Parse(manor.Culture));
        Vector2 hall = new(Width / 2f, Height / 2f);
        foreach (ManorBuilding b in manor.Buildings)
        {
            if (b.Estate == world.HallIndex)
            {
                hall = DoorOf(world, b);
            }
        }

        int drawn = 0;
        foreach (Commoner c in manor.People)
        {
            if (drawn >= MaxWalkers)
            {
                break;
            }

            (Vector2 feet, bool moving, bool left) = WhereIs(world, manor, c, hall, hour);
            if (feet.X < 0)
            {
                continue;
            }

            drawn++;
            bool marked = c.Id == Person;
            order.Add((feet.Y, () => DrawWalker(sheet, feet, moving, left, c, marked)));
        }
    }

    /// <summary>Where a commoner is at this hour: at work by day, home at night, soldiers on their rounds; (-1, -1) when indoors.</summary>
    private (Vector2 Feet, bool Moving, bool Left) WhereIs(CampaignWorld world, Manor manor, Commoner c, Vector2 hall, float hour)
    {
        float shift = (c.Id * 37 % 11) / 10f;
        float h = hour - shift;
        Vector2 home = manor.BuildingById(c.Home) is { } house ? DoorOf(world, house) : hall + new Vector2((c.Id * 13 % 9 - 4) * 4, 10);
        Vector2 work = c.Job switch
        {
            CommonerJob.Worker when manor.BuildingById(c.Work) is { } place => DoorOf(world, place),
            CommonerJob.Soldier => Post(world, manor, c, hall),
            _ => hall + new Vector2((c.Id * 29 % 17 - 8) * 5, 8 + c.Id * 7 % 5 * 3),
        };

        float jitter = Mathf.Sin(_time * 0.7f + c.Id) * 4f;
        if (h < 5.5f || h >= 21f)
        {
            return c.Job == CommonerJob.Soldier && c.Id % 2 == 0 ? (work + new Vector2(jitter, 0), false, false) : (new Vector2(-1, -1), false, false);
        }

        if (h < 7f)
        {
            float t = (h - 5.5f) / 1.5f;
            return (home.Lerp(work, t), true, work.X < home.X);
        }

        if (h < 18f)
        {
            // at the work: a little to and fro around the door
            float sway = Mathf.Sin(_time * 0.9f + c.Id * 1.3f);
            bool moving = Mathf.Abs(Mathf.Cos(_time * 0.9f + c.Id * 1.3f)) > 0.6f;
            return (work + new Vector2(sway * 7f, (c.Id % 3) * 2f), moving, Mathf.Cos(_time * 0.9f + c.Id * 1.3f) < 0);
        }

        if (h < 19.5f)
        {
            float t = (h - 18f) / 1.5f;
            return (work.Lerp(home, t), true, home.X < work.X);
        }

        // the evening: chatting at the door
        return (home + new Vector2(jitter, 2), false, c.Id % 2 == 0);
    }

    private Vector2 Post(CampaignWorld world, Manor manor, Commoner c, Vector2 hall)
    {
        // soldiers stand at the gates and towers of the ring, else drill by the barracks, else by the hall
        var posts = new List<Vector2>();
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            if (b.Standing && (def.Defense is EstateDefense.Gate or EstateDefense.Tower || def.Garrison > 0 && b.Estate != world.HallIndex))
            {
                posts.Add(DoorOf(world, b));
            }
        }

        return posts.Count > 0 ? posts[c.Id % posts.Count] + new Vector2((c.Id % 3 - 1) * 5, 0) : hall + new Vector2(16, 4);
    }

    private static Vector2 DoorOf(CampaignWorld world, ManorBuilding b)
    {
        EstateDef def = world.EstateList[b.Estate];
        return new Vector2((b.X + def.Width / 2f) * Tile, (b.Y + def.Height) * Tile + 3);
    }

    private void DrawWalker(ImageTexture? sheet, Vector2 feet, bool moving, bool left, Commoner c, bool marked)
    {
        DrawRect(new Rect2(feet.X - 4, feet.Y - 2, 8, 3), Shadow);
        if (marked)
        {
            DrawArc(feet - new Vector2(0, 1), 6f, 0, Mathf.Tau, 14, UiPalette.GoldHi, 1f);
        }

        if (sheet is null || Sprites is null)
        {
            DrawRect(new Rect2(feet.X - 3, feet.Y - 12, 6, 12), c.Job == CommonerJob.Soldier ? UiPalette.Vermilion : UiPalette.Cream);
            return;
        }

        int frame = moving ? 1 + (int)(_time * 8f + c.Id) % 4 : 0;
        Rect2 src = Sprites.FrameRect(frame);
        if (left)
        {
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
        }

        // soldiers wear the culture's colours; the rest of the people are a little plainer
        Color tint = c.Job == CommonerJob.Soldier ? Colors.White : new Color(0.92f, 0.9f, 0.86f);
        DrawTextureRectRegion(sheet, new Rect2(feet.X - SpriteSize / 2f, feet.Y - SpriteSize + 2, SpriteSize, SpriteSize), src, tint);
    }
}

/// <summary>A piece of the manor sheet: the texture it lives on, its rectangle there, and how far it rises above its footprint.</summary>
public readonly record struct ManorPiece(Texture2D? Texture, Rect2 Source, int Rise);

/// <summary>
/// The painted manor sheet (tools/manorpaint) and, when present, a second sheet under hf/ whose pieces win by name,
/// so hand-finished or generated art can replace the painter's piece by piece.
/// </summary>
public sealed class ManorArt
{
    private const string Root = "res://assets/manor/";
    private static ManorArt? _cached;
    private readonly Dictionary<string, ManorPiece> _pieces = new(StringComparer.Ordinal);

    public ManorPiece Get(string name) => _pieces.TryGetValue(name, out ManorPiece piece) ? piece : default;

    public static ManorArt Load()
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var art = new ManorArt();
        art.Add(Root + "manor");
        art.Add(Root + "hf/manor");
        if (art._pieces.Count == 0)
        {
            GD.PushError("Manor art is missing: run tools/manorpaint/paint.py.");
        }

        return _cached = art;
    }

    private void Add(string stem)
    {
        string json = Godot.FileAccess.FileExists(stem + ".json") ? Godot.FileAccess.GetFileAsString(stem + ".json") : string.Empty;
        if (string.IsNullOrEmpty(json) || !Godot.FileAccess.FileExists(stem + ".png"))
        {
            return;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad manor manifest {stem}: {error.Message}");
            return;
        }

        var image = new Image();
        if (manifest is null || image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(stem + ".png")) != Error.Ok)
        {
            return;
        }

        ImageTexture texture = ImageTexture.CreateFromImage(image);
        foreach (KeyValuePair<string, PieceInfo> pair in manifest.Pieces)
        {
            PieceInfo p = pair.Value;
            _pieces[pair.Key] = new ManorPiece(texture, new Rect2(p.X, p.Y, p.W, p.H), p.Rise);
        }
    }

    private sealed class Manifest
    {
        [JsonPropertyName("pieces")]
        public Dictionary<string, PieceInfo> Pieces { get; set; } = new();
    }

    private sealed class PieceInfo
    {
        [JsonPropertyName("x")]
        public int X { get; set; }

        [JsonPropertyName("y")]
        public int Y { get; set; }

        [JsonPropertyName("w")]
        public int W { get; set; }

        [JsonPropertyName("h")]
        public int H { get; set; }

        [JsonPropertyName("rise")]
        public int Rise { get; set; }
    }
}
