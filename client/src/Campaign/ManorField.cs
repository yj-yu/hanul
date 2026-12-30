using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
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
    private static readonly Color CivilianClothing = new(0.92f, 0.9f, 0.86f);

    private ManorArt? _art;
    private GroundArt? _groundArt;
    private ManorGround.Layout? _ground;
    private ulong _groundFor;
    private float _time;
    private Vector2I _hover = new(-1, -1);
    private readonly Dictionary<(Texture2D, Rect2), Vector2?> _ridges = new();
    private readonly Dictionary<Texture2D, Image?> _images = new();
    private readonly Dictionary<int, WalkerMotion> _walkerMotions = new();
    private Manor? _walkingManor;
    private readonly List<Vector2> _guardPosts = new();
    private (string Culture, ContentId Fallback) _guardCultures;
    private readonly Dictionary<UnitRole, ContentId?> _guardUnits = new();

    private readonly record struct WalkerMotion(Vector2 Feet, Vector2 Heading, float Distance);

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
        _groundArt = GroundArt.Load();
        _estateSpatialSupported = TownSpatialView.ExplorationEnabled;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            _estateView?.SetActive(false);
            _walkerMotions.Clear();
            _walkingManor = null;
            return;
        }

        _time += (float)delta;
        UpdateEstateView();
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (EstateSpatial && _estateView is { } view && view.HandleCameraPointer(@event, inView: true, fieldZoom: true))
        {
            AcceptEvent();
            return;
        }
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

    private Vector2I TileAt(Vector2 position)
    {
        if (EstateSpatial && _estateView is { } view)
        {
            position = view.EstatePick(position);
        }
        int x = Mathf.FloorToInt(position.X / Tile);
        int y = Mathf.FloorToInt(position.Y / Tile);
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
        if (EstateSpatial)
        {
            DrawMarks(world, manor);
            DrawGhost(world, manor);
            DrawHarmony(world, manor);
            return;
        }
        int usable = world.UsableWidth(manor);
        DrawGround(manor, usable);

        _lanterns.Clear();
        var order = new List<(float Y, Action Draw)>();
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            order.Add(((b.Y + def.Height) * Tile - 0.5f, () => DrawBuilding(world, b, def)));
        }

        AddDecor(order);
        AddWalkers(world, manor, order);
        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }

        DrawSky(world, manor);
        DrawMarks(world, manor);
        DrawGhost(world, manor);
        DrawHarmony(world, manor);
    }

    /// <summary>
    /// While placing: a badge on every building with how glad it is where it stands, and from the ghost a dashed line to
    /// each neighbour it weighs (green glad, red sorry) with the points, and its total over it.
    /// </summary>
    private void DrawHarmony(CampaignWorld world, Manor manor)
    {
        if (Ghost < 0)
        {
            return;
        }

        int[] cells = world.ManorCells(manor);
        var good = new Color("#7be08a");
        var bad = new Color("#ff7466");
        Font font = PixelFont.Small;
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            if (!b.Standing || def.Category == EstateCategory.Defense)
            {
                continue;
            }

            int score = world.BuildingHarmony(manor, cells, b);
            string text = score > 0 ? "+" + score : score.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Color colour = score > 0 ? good : score < 0 ? bad : UiPalette.CreamLo;
            float width = 4 + text.Length * 4;
            Vector2 at = EstateOverlayPoint(new Vector2((b.X + def.Width / 2f) * Tile,
                (b.Y + def.Height) * Tile)) - new Vector2(0f, 5f);
            DrawRect(new Rect2(at.X - width / 2, at.Y - 4, width, 8), new Color(0.06f, 0.05f, 0.08f, 0.78f));
            DrawRect(new Rect2(at.X - width / 2, at.Y - 4, width, 8), new Color(colour, 0.9f), false, 1f);
            DrawString(font, new Vector2(at.X - width / 2 + 2, at.Y + 3), text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, colour);
        }

        if (_hover.X < 0)
        {
            return;
        }

        EstateDef ghost = world.EstateList[Ghost];
        Vector2I origin = GhostOrigin(ghost);
        Vector2 from = EstateOverlayPoint(new Vector2((origin.X + ghost.Width / 2f) * Tile,
            (origin.Y + ghost.Height / 2f) * Tile));
        float pulse = 0.65f + 0.35f * Mathf.Sin(_time * 5f);
        int total = 0;
        var labelled = new HashSet<(int, bool)>();
        foreach (HarmonyLink link in world.ManorHarmonyAt(manor, cells, Ghost, origin.X, origin.Y))
        {
            total += link.Points;
            Vector2 to = EstateOverlayPoint(new Vector2((link.X + 0.5f) * Tile, (link.Y + 0.5f) * Tile));
            Color colour = link.Points > 0 ? good : bad;
            DrawDashedLine(from, to, new Color(colour, 0.8f * pulse), 1f, 3f);
            DrawCircle(to, 2f, colour);
            if (labelled.Add((link.Lot, link.Theirs)))
            {
                string text = (link.Points > 0 ? "+" : string.Empty) + link.Points.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Vector2 label = to + new Vector2(3, link.Theirs ? 9 : -2);
                DrawString(font, label + Vector2.One, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, new Color(0, 0, 0, 0.7f));
                DrawString(font, label, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, colour);
            }
        }

        string sum = (total > 0 ? "+" : string.Empty) + total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Color sumColour = total > 0 ? good : total < 0 ? bad : UiPalette.Cream;
        DrawString(font, from + new Vector2(-5, -9), sum, HorizontalAlignment.Left, -1, PixelFont.SmallSize + 4, new Color(0, 0, 0, 0.8f));
        DrawString(font, from + new Vector2(-6, -10), sum, HorizontalAlignment.Left, -1, PixelFont.SmallSize + 4, sumColour);
    }

    private void DrawGround(Manor manor, int usable)
    {
        CampaignWorld world = Run!.World;
        EnsureEstateGround(world, manor, usable);

        if (_ground is not null)
        {
            DrawTexture(_ground.Texture, Vector2.Zero);
            if (usable < Manor.GridWidth)
            {
                // A low hedge along the edge of the lord's land.
                for (int y = 0; y < Manor.GridHeight * Tile; y += 4)
                {
                    float sway = (TownGround.Hash(usable, y, 7) % 3) - 1;
                    DrawRect(new Rect2(usable * Tile - 2 + sway, y, 3, 4), new Color("#3f6a2c"));
                    DrawRect(new Rect2(usable * Tile - 1 + sway, y, 1, 2), new Color("#5c8c3c"));
                }
            }

            return;
        }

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
                if (b.Estate == world.HallIndex && RidgeOf(piece.Texture, piece.Source) is { } ridge)
                {
                    DrawLordBanner(world, dest.Position + ridge);
                }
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

    /// <summary>The lord's house banner on a pole from the hall's ridge, stirring in the breeze.</summary>
    private void DrawLordBanner(CampaignWorld world, Vector2 foot)
    {
        if (Manor is not { Lord: >= 0 } manor || world.CharacterById(manor.Lord) is not { } lord || world.HouseOf(lord) is not { } house)
        {
            return;
        }

        (int charge, Color field) = Heraldry.Shared.ArmsOf(world, house, r => new Color(Run!.Content.GetCulture(world.Factions[r].Culture).Palette.Base));
        ImageTexture cloth = Heraldry.Shared.Woven(charge, lord.Culture, field, 13, 16);
        const int pole = 24;
        Heraldry.DrawPole(this, foot, pole);
        Heraldry.DrawFlying(this, cloth, foot + new Vector2(1, -pole + 1), _time + foot.X * 0.05f, 1.2f, false);
    }

    /// <summary>The highest opaque point near the middle of a piece (its roof ridge), within the piece.</summary>
    private Vector2? RidgeOf(Texture2D texture, Rect2 source)
    {
        if (_ridges.TryGetValue((texture, source), out Vector2? known))
        {
            return known;
        }

        if (!_images.TryGetValue(texture, out Image? image))
        {
            image = texture.GetImage();
            _images[texture] = image;
        }

        Vector2? found = null;
        var src = (Rect2I)source;
        int half = src.Size.X / 6;
        for (int y = 0; image is not null && y < src.Size.Y && found is null; y++)
        {
            for (int dx = 0; dx <= half && found is null; dx++)
            {
                foreach (int lx in new[] { src.Size.X / 2 - dx, src.Size.X / 2 + dx })
                {
                    if (image.GetPixel(src.Position.X + lx, src.Position.Y + y).A > 0.5f)
                    {
                        found = new Vector2(lx + 0.5f, y + 2);
                        break;
                    }
                }
            }
        }

        _ridges[(texture, source)] = found;
        return found;
    }

    private void DrawMarks(CampaignWorld world, Manor manor)
    {
        if (manor.BuildingById(Selected) is { } chosen)
        {
            EstateDef def = world.EstateList[chosen.Estate];
            float pulse = 0.6f + 0.4f * Mathf.Sin(_time * 5f);
            DrawLotMark(new Rect2(chosen.X * Tile, chosen.Y * Tile, def.Width * Tile, def.Height * Tile), new Color(UiPalette.GoldHi, pulse));
        }

        if (manor.CommonerById(Person) is { } person)
        {
            foreach (int id in new[] { person.Home, person.Work })
            {
                if (manor.BuildingById(id) is { } b)
                {
                    EstateDef def = world.EstateList[b.Estate];
                    DrawLotMark(new Rect2(b.X * Tile, b.Y * Tile, def.Width * Tile, def.Height * Tile),
                        new Color(id == person.Work ? UiPalette.Jade : UiPalette.Sky, 0.9f));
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
                DrawLotMark(new Rect2(b.X * Tile, b.Y * Tile, def.Width * Tile, def.Height * Tile), new Color(UiPalette.Cream, 0.6f));
            }
            else if (under < 0)
            {
                DrawLotMark(new Rect2(_hover.X * Tile, _hover.Y * Tile, Tile, Tile), new Color(1f, 1f, 1f, 0.12f), fill: true);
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
        var footprint = new Rect2(at.X * Tile, at.Y * Tile, def.Width * Tile, def.Height * Tile);
        if (EstateSpatial)
        {
            DrawEstatePlacement(footprint, world.UsableWidth(manor));
            return;
        }

        ManorPiece piece = _art!.Get(def.Art ?? def.Id.Value[(def.Id.Value.IndexOf('/') + 1)..]);
        float bottom = (at.Y + def.Height) * Tile;
        Color tint = GhostFits ? new Color(0.75f, 1f, 0.8f, 0.8f) : new Color(1f, 0.55f, 0.5f, 0.6f);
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

    // ---------------------------------------------------------------- the land and the sky

    private static ulong GroundSignature(CampaignWorld world, Manor manor, int usable)
    {
        ulong h = 1469598103934665603UL ^ (ulong)usable ^ world.Seed * 1099511628211UL ^ (ulong)manor.Region;
        foreach (ManorBuilding b in manor.Buildings)
        {
            h = (h ^ (ulong)(b.Id * 7919 + b.Estate * 31 + b.X * 1009 + b.Y * 17)) * 1099511628211UL;
        }

        return h;
    }

    /// <summary>The trees, bushes and stones of the ground, sorted in with the buildings and people by their feet.</summary>
    private void AddDecor(List<(float Y, Action Draw)> order)
    {
        if (_ground is null || _groundArt is null)
        {
            return;
        }

        foreach ((Vector2 feet, string name) in _ground.Props)
        {
            AddProp(order, feet, name);
        }

        foreach ((Vector2 feet, string name, bool wild) in _ground.Decor)
        {
            if (name.StartsWith("prop_", StringComparison.Ordinal))
            {
                AddProp(order, feet, name);
                continue;
            }

            if (_groundArt.Piece(name, feet) is not { } piece)
            {
                continue;
            }

            float sway = name is "oak" or "pine" or "palm" or "thicket" ? Mathf.Sin(_time * 1.3f + feet.X * 0.13f) * 0.6f : 0f;
            Color tint = wild ? new Color(0.72f, 0.78f, 0.72f) : Colors.White;
            order.Add((feet.Y, () =>
            {
                Rect2 dest = piece.Destination;
                DrawRect(new Rect2(feet.X - dest.Size.X * 0.3f, feet.Y - 2, dest.Size.X * 0.6f, 3), Shadow);
                DrawTextureRectRegion(_groundArt.SheetOf(piece), new Rect2(dest.Position + new Vector2(sway, 0), dest.Size), piece.Source, tint);
            }));
        }
    }

    /// <summary>A prop from the manor sheet standing with its feet at the point, sorted in by its feet.</summary>
    private void AddProp(List<(float Y, Action Draw)> order, Vector2 feet, string name)
    {
        ManorPiece piece = _art!.Get(name);
        if (piece.Texture is null)
        {
            return;
        }

        Vector2 size = piece.Source.Size;
        bool tree = name is "prop_persimmon" or "prop_bamboo" or "prop_pine";
        order.Add((feet.Y, () =>
        {
            float sway = tree ? Mathf.Sin(_time * 1.2f + feet.X * 0.11f) * 0.5f : 0f;
            DrawRect(new Rect2(feet.X - size.X * 0.35f, feet.Y - 2, size.X * 0.7f, 3), Shadow);
            DrawTextureRectRegion(piece.Texture, new Rect2(new Vector2(Mathf.Round(feet.X - size.X / 2f + sway), feet.Y - size.Y), size), piece.Source);
            if (name == "prop_lantern_post")
            {
                _lanterns.Add(feet - new Vector2(-2, size.Y - 9));
            }
        }));
    }

    private readonly List<Vector2> _lanterns = new();

    /// <summary>The hour over the manor: dawn and dusk warmth, night blue with lit windows and fireflies, drifting cloud shade and butterflies by day.</summary>
    private void DrawSky(CampaignWorld world, Manor manor)
    {
        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        float night = hour < 5f || hour > 20.5f ? 1f : hour < 7f ? (7f - hour) / 2f : hour > 18.5f ? (hour - 18.5f) / 2f : 0f;
        float golden = hour is > 16.5f and < 20f ? 1f - Mathf.Abs(hour - 18.2f) / 1.8f : hour is > 5f and < 8f ? 1f - Mathf.Abs(hour - 6.5f) / 1.5f : 0f;

        // Clouds' shadows drift across by day.
        if (night < 0.9f)
        {
            for (int i = 0; i < 3; i++)
            {
                float x = (_time * (6f + i * 2f) + i * 190f) % (Width + 160f) - 80f;
                float y = 40f + i * 70f + Mathf.Sin(_time * 0.1f + i) * 10f;
                for (int k = 0; k < 4; k++)
                {
                    DrawCircle(new Vector2(x + k * 18f, y + (k % 2) * 6f), 22f - k * 2f, new Color(0.05f, 0.08f, 0.15f, 0.06f * (1f - night)));
                }
            }
        }

        if (golden > 0)
        {
            DrawRect(new Rect2(0, 0, Width, Height), new Color(1f, 0.62f, 0.3f, 0.12f * golden));
        }

        if (night > 0)
        {
            DrawRect(new Rect2(0, 0, Width, Height), new Color(0.06f, 0.08f, 0.22f, 0.36f * night));
            foreach (ManorBuilding b in manor.Buildings)
            {
                EstateDef def = world.EstateList[b.Estate];
                if (!b.Standing || def.Category is not (EstateCategory.Housing or EstateCategory.Hall or EstateCategory.Civic or EstateCategory.Military))
                {
                    continue;
                }

                Vector2 at = new((b.X + def.Width / 2f) * Tile, (b.Y + def.Height) * Tile - 7);
                float flicker = 1f + 0.12f * Mathf.Sin(_time * 3f + b.Id);
                DrawCircle(at, 9f * flicker, new Color(1f, 0.7f, 0.35f, 0.12f * night));
                DrawCircle(at, 4f * flicker, new Color(1f, 0.78f, 0.45f, 0.22f * night));
                DrawRect(new Rect2(at.X - 1, at.Y - 1, 2, 2), new Color(1f, 0.85f, 0.5f, 0.9f * night));
            }

            foreach (Vector2 lamp in _lanterns)
            {
                float flicker = 1f + 0.15f * Mathf.Sin(_time * 4f + lamp.X);
                DrawCircle(lamp, 12f * flicker, new Color(1f, 0.66f, 0.3f, 0.1f * night));
                DrawCircle(lamp, 5f * flicker, new Color(1f, 0.8f, 0.45f, 0.25f * night));
            }

            for (int i = 0; i < 14; i++)
            {
                float x = (TownGround.Hash(i, 3, (ulong)manor.Region) % (uint)Width) + Mathf.Sin(_time * 0.7f + i) * 12f;
                float y = (TownGround.Hash(i, 9, (ulong)manor.Region) % (uint)Height) + Mathf.Cos(_time * 0.5f + i * 2f) * 8f;
                float blink = Mathf.Max(0f, Mathf.Sin(_time * 2.4f + i * 1.7f));
                DrawRect(new Rect2(x, y, 1, 1), new Color(0.85f, 1f, 0.5f, blink * night));
            }
        }
        else
        {
            // Butterflies over the grass.
            for (int i = 0; i < 6; i++)
            {
                float x = (TownGround.Hash(i, 5, (ulong)manor.Region) % (uint)(world.UsableWidth(manor) * Tile)) + Mathf.Sin(_time * 0.8f + i * 2.1f) * 20f;
                float y = (TownGround.Hash(i, 11, (ulong)manor.Region) % (uint)Height) + Mathf.Sin(_time * 1.7f + i) * 8f;
                bool open = (int)(_time * 9f + i) % 2 == 0;
                Color wing = i % 3 == 0 ? new Color("#f4e27a") : i % 3 == 1 ? new Color("#f2f2f8") : new Color("#f2a8c0");
                DrawRect(new Rect2(x - (open ? 2 : 1), y, open ? 2 : 1, 2), wing);
                DrawRect(new Rect2(x + 1, y, open ? 2 : 1, 2), wing);
            }
        }
    }

    // ---------------------------------------------------------------- the people

    private void AddWalkers(CampaignWorld world, Manor manor, List<(float Y, Action Draw)>? order)
    {
        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        ContentId culture = ContentId.Parse(manor.Culture);
        Vector2 hall = new(Width / 2f, Height / 2f);
        _guardPosts.Clear();
        foreach (ManorBuilding b in manor.Buildings)
        {
            if (b.Estate == world.HallIndex)
            {
                hall = DoorOf(world, b);
            }

            EstateDef def = world.EstateList[b.Estate];
            if (b.Standing && (def.Defense is EstateDefense.Gate or EstateDefense.Tower || def.Garrison > 0 && b.Estate != world.HallIndex))
            {
                _guardPosts.Add(DoorOf(world, b));
            }
        }

        if (!ReferenceEquals(_walkingManor, manor) || _walkerMotions.Count > 2 * MaxWalkers)
        {
            _walkerMotions.Clear();
            _walkingManor = manor;
        }

        Vector2 screenRight = Vector2.Right;
        Vector2 screenDown = Vector2.Down;
        if (order is null && _estateView is { } spatial)
        {
            Vector2 centre = spatial.GroundToView(hall);
            screenRight = spatial.GroundToView(hall + Vector2.Right * Tile) - centre;
            screenDown = spatial.GroundToView(hall + Vector2.Down * Tile) - centre;
        }

        ContentId fallback = world.CharacterById(manor.Lord)?.Culture ?? culture;
        if (_guardCultures != (manor.Culture, fallback))
        {
            _guardCultures = (manor.Culture, fallback);
            _guardUnits.Clear();
        }

        int drawn = 0;
        int nextGuard = 0;
        foreach (Commoner c in manor.People)
        {
            if (drawn >= MaxWalkers)
            {
                break;
            }

            ManorBuilding? workplace = c.Job == CommonerJob.Worker ? manor.BuildingById(c.Work) : null;
            bool soldier = c.Job == CommonerJob.Soldier;
            int guard = soldier ? nextGuard++ : -1;
            (Vector2 feet, bool moving, Vector2 heading) = WhereIs(world, manor, c, workplace, hall, hour, guard);
            if (feet.X < 0)
            {
                _walkerMotions.Remove(c.Id);
                continue;
            }

            drawn++;
            float distance = 0f;
            if (_walkerMotions.TryGetValue(c.Id, out WalkerMotion previous))
            {
                float step = feet.DistanceTo(previous.Feet);
                // Keep the visual gait phase bounded; do not count jumps between workplaces.
                distance = EstateWalkerPace.AdvanceStride(previous.Distance, step, moving, 2 * Tile);
                if (!moving && previous.Heading != Vector2.Zero)
                {
                    heading = previous.Heading;
                }
            }
            _walkerMotions[c.Id] = new WalkerMotion(feet, heading, distance);

            Vector2 facing = (screenRight * heading.X + screenDown * heading.Y).Normalized();
            bool left = facing.X < -0.1f;
            bool rear = facing.Y < -0.1f;
            Color tint = soldier ? Colors.White : CivilianClothing;
            EstateDef? work = workplace is null ? null : world.EstateList[workplace.Estate];
            var (sheet, source) = EstateWalkerArt(world, manor, culture, fallback, c, work, rear, moving, distance);
            bool marked = c.Id == Person;
            if (order is null)
            {
                StageEstateWalker(sheet, source, feet, left, tint, marked, hour);
            }
            else
            {
                order.Add((feet.Y, () => DrawWalker(sheet, source, feet, left, tint, soldier, marked)));
            }
        }
    }

    private (ImageTexture? Sheet, Rect2 Source) EstateWalkerArt(CampaignWorld world, Manor manor, ContentId culture, ContentId fallback, Commoner person,
        EstateDef? work, bool rear, bool moving, float distance)
    {
        if (Sprites is not { } sprites)
        {
            return default;
        }

        if (person.Job == CommonerJob.Soldier)
        {
            UnitRole guardRole = world.GarrisonRole(person);
            if (!_guardUnits.TryGetValue(guardRole, out ContentId? unit))
            {
                unit = world.GarrisonUnitFor(manor, fallback, guardRole);
                _guardUnits.Add(guardRole, unit);
            }

            ImageTexture? directional = unit is ContentId type ? sprites.ForDirectionalUnit(type, rear) : null;
            ImageTexture? guardSheet = directional ?? (unit is ContentId basic ? sprites.ForUnit(basic) : null);
            if (guardSheet is null)
            {
                directional = sprites.ForDirectionalGeneral(culture, rear);
                guardSheet = directional ?? sprites.ForGeneral(culture);
            }

            int phaseCount = directional is not null ? 8 : 4;
            int pose = moving ? UnitSprites.WalkFrame(distance, directional is not null, phaseOffset: person.Id % phaseCount) : 0;
            return guardSheet is null ? default : (guardSheet, sprites.FrameRect(pose, guardSheet, person.Id));
        }

        bool female = person.Sex == Sex.Female;
        string role = work switch
        {
            { Market: true } => "merchant",
            { School: true } => "scholar",
            { Category: EstateCategory.Food } => female ? "farmwife" : "farmer",
            { Category: EstateCategory.Industry } => "smith",
            { Category: EstateCategory.Storage } => "porter",
            _ => person.AgeAt(world.Day, world.DaysPerYear) >= 55 ? "elder" : female ? "maid" : "porter",
        };
        if (sprites.ForDirectionalFolk(culture, role, rear, female) is not { } sheet)
        {
            return default;
        }

        int frame = moving ? UnitSprites.WalkFrame(distance, directional: true, phaseOffset: person.Id % 8) : 0;
        return (sheet, sprites.CivilianFrameRect(frame, sheet, culture, person.Id));
    }

    /// <summary>Where a commoner is at this hour: at work by day, home at night, soldiers on their rounds; (-1, -1) when indoors.</summary>
    private (Vector2 Feet, bool Moving, Vector2 Heading) WhereIs(CampaignWorld world, Manor manor, Commoner c,
        ManorBuilding? workplace, Vector2 hall, float hour, int guard)
    {
        float shift = (c.Id * 37 % 11) / 10f;
        float h = hour - shift;
        Vector2 home = manor.BuildingById(c.Home) is { } house ? DoorOf(world, house) : hall + new Vector2((c.Id * 13 % 9 - 4) * 4, 10);
        Vector2 work = c.Job switch
        {
            CommonerJob.Worker when workplace is not null => DoorOf(world, workplace),
            CommonerJob.Soldier => GuardPost(guard, hall),
            _ => hall + new Vector2((c.Id * 29 % 17 - 8) * 5, 8 + c.Id * 7 % 5 * 3),
        };

        if (h < 5.5f || h >= 21f)
        {
            return c.Job == CommonerJob.Soldier && c.Id % 2 == 0
                ? (work, false, Vector2.Right)
                : (new Vector2(-1, -1), false, Vector2.Zero);
        }

        if (h < 7f)
        {
            float t = (h - 5.5f) / 1.5f;
            return (home.Lerp(work, t), home != work, work - home);
        }

        if (h < 18f)
        {
            // at the work: a little to and fro around the door
            float phase = _time * 0.9f + c.Id * 1.3f;
            float step = c.Job == CommonerJob.Soldier ? 3f : 7f;
            var pace = EstateWalkerPace.Sample(phase, step);
            return (work + new Vector2(pace.Offset, (c.Id % 3) * 2f), pace.Moving,
                pace.Left ? Vector2.Left : Vector2.Right);
        }

        if (h < 19.5f)
        {
            float t = (h - 18f) / 1.5f;
            return (work.Lerp(home, t), home != work, home - work);
        }

        // the evening: chatting at the door
        return (home + new Vector2(0, 2), false, c.Id % 2 == 0 ? Vector2.Left : Vector2.Right);
    }

    private Vector2 GuardPost(int guard, Vector2 hall)
    {
        int posts = Math.Max(1, _guardPosts.Count);
        Vector2 station = _guardPosts.Count > 0 ? _guardPosts[guard % posts] : hall + new Vector2(18f, 22f);
        int seat = guard / posts;
        int place = seat % 5;
        // Keep the centre post readable and put the next guards to either side before using another row.
        int column = (place + 1) / 2 * (place % 2 == 0 ? 1 : -1);
        Vector2 feet = station + new Vector2(column * 17f, seat / 5 * 14f + Math.Abs(column) * 5f);
        return feet.Clamp(new Vector2(5f, 5f), new Vector2(Width - 5f, Height - 5f));
    }

    private static Vector2 DoorOf(CampaignWorld world, ManorBuilding b)
    {
        EstateDef def = world.EstateList[b.Estate];
        return new Vector2((b.X + def.Width / 2f) * Tile, (b.Y + def.Height) * Tile + 3);
    }

    private void DrawWalker(ImageTexture? sheet, Rect2 src, Vector2 feet, bool left, Color tint, bool soldier, bool marked)
    {
        DrawRect(new Rect2(feet.X - 4, feet.Y - 2, 8, 3), Shadow);
        if (marked)
        {
            DrawArc(feet - new Vector2(0, 1), 6f, 0, Mathf.Tau, 14, UiPalette.GoldHi, 1f);
        }

        if (sheet is null)
        {
            DrawRect(new Rect2(feet.X - 3, feet.Y - 12, 6, 12), soldier ? UiPalette.Vermilion : UiPalette.Cream);
            return;
        }

        if (left)
        {
            src = MirrorFrame.Horizontal(src);
        }

        DrawTextureRectRegion(sheet, new Rect2(feet.X - SpriteSize / 2f, feet.Y - SpriteSize + 2, SpriteSize, SpriteSize), src, tint);
    }
}

/// <summary>A piece of the manor sheet: the texture it lives on, its rectangle there, and how far it rises above its footprint.</summary>
public readonly record struct ManorPiece(Texture2D? Texture, Rect2 Source, int Rise);

/// <summary>
/// The painted manor sheet (tools/manorpaint) and, when present, a second sheet under hf/ whose pieces win by name,
/// so hand-finished or generated art can replace the painter's piece by piece.
/// </summary>
public sealed partial class ManorArt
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
            manifest = JsonSerializer.Deserialize(json, ManorFieldJson.Default.Manifest);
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

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Manifest))]
    private sealed partial class ManorFieldJson : JsonSerializerContext { }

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
