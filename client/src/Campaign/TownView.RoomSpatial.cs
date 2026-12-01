using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private TownSpatialView? _roomSpatial;
    private Image? _roomFloorImage;
    private ImageTexture? _flatRoomFloor;
    private bool _roomPresented;
    private bool _roomPreparationAttempted;
    private Button? _viewMode;

    private bool CanSwitchView => _spatial is not null && !Building && !GameOptions.LowGraphics &&
        (Inside ? _roomPresented : _ground is not null && _sprites is not null);

    private TownSpatialView? CameraView => !Active || !ExplorationViewMode.PreferSpatial ? null : Inside
        ? !GameOptions.LowGraphics && _roomSpatial is { Visible: true } room ? room : null
        : SpatialActive ? _spatial : null;

    private void PrepareSpatialRoom()
    {
        _roomPreparationAttempted = true;
        if (_spatial is null || _sheets is null ||
            InteriorFloor() is not { } roomFloor || _sheets.Piece("in_wall") is not { } wallTile)
        {
            return;
        }

        _roomSpatial ??= new TownSpatialView { RoomView = true, Visible = false };
        if (_roomSpatial.GetParent() is null)
        {
            AddChild(_roomSpatial);
            MoveChild(_roomSpatial, _spatial.GetIndex() + 1);
        }

        using var floor = (Image)roomFloor.Duplicate();
        using var wall = Image.CreateEmpty((int)RoomWidth, RoomWall, false, Image.Format.Rgba8);
        var atlases = new Dictionary<Texture2D, Image>();
        try
        {
            Image Atlas(TownSprite piece)
            {
                if (!atlases.TryGetValue(piece.Sheet, out Image? image))
                {
                    image = piece.Sheet.GetImage();
                    image.Convert(Image.Format.Rgba8);
                    atlases.Add(piece.Sheet, image);
                }
                return image;
            }

            CampaignRun run = _run!;
            TownStyleDef? style = run.World.Content.TownStyleOf(run.World.RegionData(_region).Culture);
            StreetProps props = StreetProps.Load();
            foreach (Adornment adornment in _adornments)
            {
                if (adornment.Flat && RoomAdornment(adornment, props) is { } rug)
                {
                    var topLeft = adornment.Feet - new Vector2(rug.Width / 2f, RoomWall + rug.Height / 2f);
                    floor.BlendRect(Atlas(rug), (Rect2I)rug.Source, (Vector2I)topLeft.Round());
                }
            }

            for (int x = 0; x < RoomCols; x++)
            {
                TownSprite segment = _sheets.Piece(RoomWallPiece(x)) ?? wallTile;
                wall.BlitRect(Atlas(segment), (Rect2I)segment.Source, new Vector2I(x * Tile, 0));
            }
            var fixtures = new List<TownSpatialView.RoomProp>(_furniture.Count + _adornments.Count);
            foreach (Furnishing piece in _furniture)
            {
                if (TownSpatialView.HasRoomModel(piece.Piece) && _sheets.Piece(piece.Piece) is { } art)
                {
                    fixtures.Add(new TownSpatialView.RoomProp(piece.Piece, piece.Feet, art.Source.Size));
                }
            }
            foreach (Adornment adornment in _adornments)
            {
                if (!adornment.Flat && TownSpatialView.HasRoomModel(adornment.Piece) && RoomAdornment(adornment, props) is { } art)
                {
                    fixtures.Add(new TownSpatialView.RoomProp(adornment.Piece, adornment.Feet, art.Source.Size));
                }
            }
            _roomSpatial.PresentRoom(floor, wall, new Rect2(0, RoomWall, RoomWidth, RoomRows * Tile), fixtures, style);
            _roomPresented = true;
        }
        finally
        {
            foreach (Image image in atlases.Values)
            {
                image.Dispose();
            }
        }
    }

    private Image? InteriorFloor()
    {
        if (_roomFloorImage is not null)
        {
            return _roomFloorImage;
        }
        if (_sheets?.Piece("in_floor0") is not { } first || _run is not { } run)
        {
            return null;
        }

        var floor = Image.CreateEmpty((int)RoomWidth, RoomRows * Tile, false, Image.Format.Rgba8);
        bool timberRoom = _inside?.Venue is "market" or "tavern" or "school" or "office";
        TownStyleDef? style = run.World.Content.TownStyleOf(run.World.RegionData(_region).Culture);
        if (!timberRoom || _sheets.HasAuthoredInteriorFloor || !PaintInteriorTimber(floor, style))
        {
            TownSprite alternate = _sheets.Piece("in_floor1") ?? first;
            using Image firstAtlas = first.Sheet.GetImage();
            using Image? alternateAtlas = alternate.Sheet == first.Sheet ? null : alternate.Sheet.GetImage();
            for (int y = 0; y < RoomRows; y++)
            {
                for (int x = 0; x < RoomCols; x++)
                {
                    bool useAlternate = (x * 7 + y * 3) % 5 == 0;
                    Image atlas = useAlternate ? alternateAtlas ?? firstAtlas : firstAtlas;
                    Rect2 source = useAlternate ? alternate.Source : first.Source;
                    floor.BlitRect(atlas, (Rect2I)source, new Vector2I(x * Tile, y * Tile));
                }
            }
        }
        if (_sheets.Culture == "dolme_deephold" && _inside?.Venue is "smithy" or "temple")
        {
            PaintDeepgateStone(floor);
        }
        _roomFloorImage = floor;
        return floor;
    }

    private void ForgetInteriorFloor()
    {
        _roomFloorImage?.Dispose();
        _roomFloorImage = null;
        _flatRoomFloor = null;
    }

    private static void PaintDeepgateStone(Image floor)
    {
        const string path = "res://assets/town/materials/worn_stone_grain.png";
        if (!Godot.FileAccess.FileExists(path))
        {
            return;
        }

        using var grain = new Image();
        if (grain.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) != Error.Ok)
        {
            return;
        }

        grain.Convert(Image.Format.L8);
        int grainWidth = grain.GetWidth();
        int grainHeight = grain.GetHeight();
        byte[] shades = grain.GetData();
        int width = floor.GetWidth();
        int height = floor.GetHeight();
        byte[] rgba = floor.GetData();
        for (int y = 0; y < height; y++)
        {
            int sourceRow = y % grainHeight * grainWidth;
            int shift = y / grainHeight * 11;
            for (int x = 0; x < width; x++)
            {
                // Keep the existing paving pattern and trim palette, and vary only the stone surface.
                float luma = 1f + (shades[sourceRow + (x + shift) % grainWidth] - 128) * (0.21f / 128f);
                int at = (y * width + x) * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    rgba[at + channel] = (byte)Mathf.Clamp(Mathf.Round(rgba[at + channel] * luma), 0f, 255f);
                }
            }
        }

        floor.SetData(width, height, false, Image.Format.Rgba8, rgba);
    }

    private static bool PaintInteriorTimber(Image floor, TownStyleDef? style)
    {
        using Image? grain = TownSpatialView.LoadTownTimber();
        if (grain is null)
        {
            return false;
        }

        grain.Convert(Image.Format.Rgba8);
        byte[] source = grain.GetData();
        int grainWidth = grain.GetWidth();
        int grainHeight = grain.GetHeight();
        int width = floor.GetWidth();
        int height = floor.GetHeight();
        var pixels = new byte[width * height * 4];
        Color baseTint = new Color("#9f7b5c");
        if (style is { } culture && Color.FromString(culture.Colors.Trim, Colors.Transparent) is { A: > 0f } trim)
        {
            baseTint = baseTint.Lerp(trim.Lightened(0.15f), 0.31f);
        }

        for (int y = 0; y < height; y++)
        {
            int row = y / 14;
            int edge = y % 14;
            int offset = (row * 43 + 11) % 88;
            for (int x = 0; x < width; x++)
            {
                int along = x + offset;
                int board = along / 88;
                int join = along % 88;
                int ox = (y + board * 3) % grainWidth;
                int oy = (x + row * 7) % grainHeight;
                int sample = (oy * grainWidth + ox) * 4;
                float figure = (source[sample] + source[sample + 1] + source[sample + 2]) / (3f * 255f);
                float shade = 0.91f + figure * 0.24f + MathF.Sin(board * 2.8f + row * 5.1f) * 0.035f;
                shade *= edge == 0 ? 0.82f : edge == 1 ? 1.04f : 1f;
                if (join == 0 && edge > 1)
                {
                    shade *= 0.84f;
                }
                int at = (y * width + x) * 4;
                pixels[at] = (byte)Mathf.Clamp(baseTint.R * shade * 255f, 0f, 255f);
                pixels[at + 1] = (byte)Mathf.Clamp(baseTint.G * shade * 255f, 0f, 255f);
                pixels[at + 2] = (byte)Mathf.Clamp(baseTint.B * shade * 255f, 0f, 255f);
                pixels[at + 3] = 255;
            }
        }

        using Image timber = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        floor.BlitRect(timber, new Rect2I(Vector2I.Zero, new Vector2I(width, height)), Vector2I.Zero);
        return true;
    }

    private void DrawSpatialRoom(TownSpatialView view, float hour)
    {
        view.BeginRoomFrame(hour);
        Color tint = Colors.White.Lerp(TownSpatialView.RoomCanvasTint(hour), 0.58f);
        foreach (Furnishing piece in _furniture)
        {
            if (!TownSpatialView.HasRoomModel(piece.Piece) && _sheets?.Piece(piece.Piece) is { } art)
            {
                view.AddSprite(art.Sheet, art.Source, piece.Feet, new Vector2(0f, -art.Height / 2f), tint);
            }
        }
        StreetProps props = StreetProps.Load();
        foreach (Adornment piece in _adornments)
        {
            if (!piece.Flat && !TownSpatialView.HasRoomModel(piece.Piece) && RoomAdornment(piece, props) is { } art)
            {
                view.AddSprite(art.Sheet, art.Source, piece.Feet, new Vector2(0f, -art.Height / 2f), tint);
            }
        }

        ContentId culture = _run!.World.RegionData(_region).Culture;
        string? trade = _inside!.Venue;
        int workPose = RoomKeeperWorkPose(culture, trade);
        Vector2 keeperHeading = RoomKeeperHeading(trade);
        (bool keeperLeft, bool keeperRear) = FacingAlong(view.FieldDirection(keeperHeading), keeperHeading.X < 0, false);
        AddSpatialPerson(view, culture, _keeper, keeperLeft, 0f, false, tint,
            RoomLook(_region, _inside.Lot?.Id ?? 0, 7), null, keeperRear, trade, workPose: workPose);
        for (int i = 0; i < _patrons.Count; i++)
        {
            (Vector2 feet, int look) = _patrons[i];
            AddSpatialPerson(view, culture, feet, i % 2 == 1, 0f, false, tint, look, null, false, paletteSeed: _region + i);
        }
        if (_run.Hero is { } hero)
        {
            AddSpatialHero(view, hero, tint);
        }
        view.EndFrame();
    }

    private void PaintSpatialRoomDetails(Node2D canvas)
    {
        var point = (ToView(_hero) - canvas.Position) / _zoom;
        canvas.DrawArc(point, 8f, 0f, Mathf.Tau, 18, new Color(UiPalette.GoldHi, 0.7f), 1f);
        if (_nearKeeper)
        {
            Vector2 keeper = (ToView(_keeper) - canvas.Position) / _zoom;
            float pulse = 0.5f + 0.3f * Mathf.Sin(_time * 5f);
            canvas.DrawArc(keeper, 8f, 0f, Mathf.Tau, 16, new Color(1f, 0.85f, 0.4f, pulse), 1f);
        }
    }

    private int RoomLook(int x, int y, ulong salt)
    {
        int count = _sprites?.FolkLooks.Count ?? 0;
        return count > 0 ? (int)(TownGround.Hash(x, y, salt) % (uint)count) : -1;
    }

    private int RoomPatronLook(int index)
    {
        int local = (int)(TownGround.Hash(index, _region, 11) & int.MaxValue);
        int look = _sprites?.FolkLookFor((index + _region) % 2 == 1, local, includeUnisex: false) ?? -1;
        return look >= 0 ? look : RoomLook(index, _region, 11);
    }

    private static string RoomWallPiece(int x) =>
        x % 6 == 2 ? "in_window" : x == RoomCols / 2 ? "in_scroll" : x % 6 == 5 ? "in_post" : "in_wall";
}
