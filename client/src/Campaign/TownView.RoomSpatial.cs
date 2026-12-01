using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private TownSpatialView? _roomSpatial;
    private bool _roomPresented;
    private bool _roomPreparationAttempted;
    private bool _useSpatial = true;
    private Button? _viewMode;

    private bool CanSwitchView => _spatial is not null && !Building && !GameOptions.LowGraphics &&
        (Inside ? _roomPresented : _ground is not null && _sprites is not null);

    private TownSpatialView? CameraView => !Active || !_useSpatial ? null : Inside
        ? !GameOptions.LowGraphics && _roomSpatial is { Visible: true } room ? room : null
        : SpatialActive ? _spatial : null;

    private void PrepareSpatialRoom()
    {
        _roomPreparationAttempted = true;
        if (_spatial is null || _sheets is null ||
            _sheets.Piece("in_floor0") is not { } floorTile || _sheets.Piece("in_wall") is not { } wallTile)
        {
            return;
        }

        _roomSpatial ??= new TownSpatialView { RoomView = true, Visible = false };
        if (_roomSpatial.GetParent() is null)
        {
            AddChild(_roomSpatial);
            MoveChild(_roomSpatial, _spatial.GetIndex() + 1);
        }

        using var floor = Image.CreateEmpty((int)RoomWidth, RoomRows * Tile, false, Image.Format.Rgba8);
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

            TownSprite floorAlternate = _sheets.Piece("in_floor1") ?? floorTile;
            for (int y = 0; y < RoomRows; y++)
            {
                for (int x = 0; x < RoomCols; x++)
                {
                    TownSprite tile = (x * 7 + y * 3) % 5 == 0 ? floorAlternate : floorTile;
                    floor.BlitRect(Atlas(tile), (Rect2I)tile.Source, new Vector2I(x * Tile, y * Tile));
                }
            }
            StreetProps props = StreetProps.Load();
            foreach (Adornment adornment in _adornments)
            {
                if (adornment.Flat && props.Sprite(adornment.Piece) is { } rug)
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
                if (!adornment.Flat && TownSpatialView.HasRoomModel(adornment.Piece) && props.Sprite(adornment.Piece) is { } art)
                {
                    fixtures.Add(new TownSpatialView.RoomProp(adornment.Piece, adornment.Feet, art.Source.Size));
                }
            }
            CampaignRun run = _run!;
            TownStyleDef? style = run.World.Content.TownStyleOf(run.World.RegionData(_region).Culture);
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
            if (!piece.Flat && !TownSpatialView.HasRoomModel(piece.Piece) && props.Sprite(piece.Piece) is { } art)
            {
                view.AddSprite(art.Sheet, art.Source, piece.Feet, new Vector2(0f, -art.Height / 2f), tint);
            }
        }

        ContentId culture = _run!.World.RegionData(_region).Culture;
        string? trade = _inside!.Venue;
        int workPose = RoomKeeperWorkPose(trade);
        (bool keeperLeft, bool keeperRear) = FacingAlong(view.FieldDirection(_hero - _keeper), _hero.X < _keeper.X, false);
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
