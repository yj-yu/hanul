using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    internal const float RoomPersonScale = 0.66f;
    private TownSpatialView? _roomSpatial;
    private Image? _roomFloorImage;
    private ImageTexture? _flatRoomFloor;
    private bool _roomPresented;
    private TownSpatialView.RoomLens? _streetLens;
    private (Vector2 Door, Vector2 Outward, Vector2 Pixel, float PixelsPerUnit)? _doorExitView;

    private TownSpatialView? CameraView => !Active ? null : Inside
        ? _roomSpatial is { Visible: true } room ? room : null
        : SpatialActive ? _spatial : null;

    // WalkStep can already be past the last visible tread on a slow frame.
    // Sample the actor we actually drew, along the billboard's camera-up axis.
    private Vector2 _framedHero;

    private (Vector2 Pixel, float Height)? DoorFrame(float spriteSize)
    {
        if (TownSpatialView.SteadyCamera || CameraView is not { } view) return null;
        Vector2 feet = view.GroundToView(_framedHero);
        if (!new Rect2(0, 0, Width, Height).HasPoint(feet)) return null;
        float height = view.ProjectRoomSpeech(_framedHero, 0f).Y - view.ProjectRoomSpeech(_framedHero, spriteSize).Y;
        return height > 0f ? (feet, height) : null;
    }

    private (Vector2 Feet, Vector2 Outward, float Length)? NextDoorView(Vector2 start)
    {
        if (_streetNeighbour is not { Door: { } door } next || _pendingDoor != next || _walkPath.Count == 0)
            return null;
        float length = 0f;
        foreach (var point in _walkPath)
        {
            length += start.DistanceTo(point);
            start = point;
        }
        return (TileCentre(door), DoorOutward(next), length);
    }

    private void BeginRoomLens(Placed venue)
    {
        _streetLens = null;
        if (DoorFrame(SpriteSize) is not { } frame || _spatial is not { } street) return;
        float size = Height * (TownActorAtlasSize * RoomPersonScale) / frame.Height;
        _streetLens = street.ThroughDoor(DoorOutward(venue), frame.Pixel, size);
    }

    private TownSpatialView RoomViewFor(TownLayer details)
    {
        if (_roomSpatial is null)
        {
            _roomSpatial = new TownSpatialView { RoomView = true, Visible = false };
            AddChild(_roomSpatial);
            MoveChild(_roomSpatial, details.GetIndex());
        }

        return _roomSpatial;
    }

    private void PrepareSpatialRoom(TownLayer details)
    {
        var view = RoomViewFor(details);
        var oldLanes = (view.LaneSteps(-1), view.LaneSteps(1));
        PrepareLanes(view);
        if (_preparedRoom is { Built: true } ahead && ahead.Door == _inside
            && ahead.Compact == GameOptions.LowGraphics && oldLanes == (view.LaneSteps(-1), view.LaneSteps(1)))
        {
            view.FinishRoomPreview(_streetLens);
            ahead.Done = true;
        }
        else
        {
            view.EndFirstView();
            PresentRoomShell(view, _inside!, _furniture, _adornments, _keeper, _streetLens);
            if (_preparedRoom is { } prepared)
            {
                prepared.Built = true;
                prepared.Done = true;
            }
        }
        _visitedRoom = true;
        _streetLens = null;
        _roomPresented = true;
    }

    private IEnumerable<(Vector2 Feet, bool Bush)> RoomPlantings()
    {
        Vector2? landing = _plan?.Walled == true ? RoadLanding(2) : null;
        foreach (var placed in _placed)
        {
            if (!placed.SpatialTree && placed.SpatialProp != "sq_planter") continue;
            var feet = BillboardFeet(placed);
            if (_streetSurvey is { } approach &&
                (approach.Fork.Overlaps(feet, 11f) || approach.NearGatePost(feet, 12f))) continue;
            yield return (feet, !placed.SpatialTree || GatePlanter(placed, landing));
        }
    }

    private void PresentRoomShell(TownSpatialView view, Placed place, List<Furnishing> furniture,
        List<Adornment> adornments, Vector2 keeper, TownSpatialView.RoomLens? lens)
    {
        string venue = place.Venue ?? "home";
        using var floor = CreateInteriorFloor(venue);
        using var wall = Image.CreateEmpty((int)RoomWidth, RoomWall, false, Image.Format.Rgba8);
        wall.Fill(new Color("#8a7361"));
        TownSprite? wallTile = _sheets?.Piece("in_wall");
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
            foreach (Adornment adornment in adornments)
            {
                if (adornment.Flat && RoomAdornment(adornment, props) is { } rug)
                {
                    var topLeft = adornment.Feet - new Vector2(rug.Width / 2f, RoomWall + rug.Height / 2f);
                    floor.BlendRect(Atlas(rug), (Rect2I)rug.Source, (Vector2I)topLeft.Round());
                }
            }

            for (int x = 0; x < RoomCols; x++)
            {
                if ((_sheets?.Piece(RoomWallPiece(x)) ?? wallTile) is { } segment)
                {
                    wall.BlitRect(Atlas(segment), (Rect2I)segment.Source, new Vector2I(x * Tile, 0));
                }
            }
            var fixtures = new List<TownSpatialView.RoomProp>(furniture.Count + adornments.Count);
            foreach (Furnishing piece in furniture)
            {
                if (TownSpatialView.HasRoomModel(piece.Piece) && _sheets?.Piece(piece.Piece) is { } art)
                {
                    fixtures.Add(new TownSpatialView.RoomProp(piece.Piece, piece.Feet, art.Source.Size));
                }
            }
            foreach (Adornment adornment in adornments)
            {
                if (!adornment.Flat && TownSpatialView.HasRoomModel(adornment.Piece) && RoomAdornment(adornment, props) is { } art)
                {
                    fixtures.Add(new TownSpatialView.RoomProp(adornment.Piece, adornment.Feet, art.Source.Size));
                }
            }
            var bounds = new Rect2(0, RoomWall, RoomWidth, RoomRows * Tile);
            view.SurveyRoomStreet(_plan, place.Lot, _defs, bounds, RoomPlantings());
            view.PresentRoom(floor, wall, bounds, fixtures, style, venue, keeper, lens);
        }
        finally
        {
            foreach (Image image in atlases.Values)
            {
                image.Dispose();
            }
        }
    }

    private Image InteriorFloor() => _roomFloorImage ??= CreateInteriorFloor(_inside?.Venue ?? "home");

    private Image CreateInteriorFloor(string venue)
    {
        CampaignRun run = _run!;
        var floor = Image.CreateEmpty((int)RoomWidth, RoomRows * Tile, false, Image.Format.Rgba8);
        TownStyleDef? style = run.World.Content.TownStyleOf(run.World.RegionData(_region).Culture);
        bool painted = _sheets?.HasAuthoredInteriorFloor != true && PaintVenueFloor(floor, venue, style);
        if (!painted && _sheets?.Piece("in_floor0") is { } first)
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
        else if (!painted)
        {
            floor.Fill(new Color("#9b7b5e"));
        }
        if (_sheets?.Culture == "dolme_deephold" && venue is "smithy" or "temple")
        {
            PaintDeepgateStone(floor);
        }
        if (venue == "yard")
        {
            Vector2 size = floor.GetSize();
            TrainingCourt.Paint(floor, size, apron: true);
        }
        if (venue == "barracks") PaintMusterRanks(floor);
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
        using Image? grain = LoadInteriorStone();
        if (grain is null)
        {
            return;
        }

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

    private static Image? LoadInteriorStone()
    {
        const string path = "res://assets/town/materials/worn_stone_grain.png";
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }

        var grain = new Image();
        if (grain.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) != Error.Ok || grain.IsEmpty())
        {
            grain.Dispose();
            return null;
        }
        grain.Convert(Image.Format.L8);
        return grain;
    }

    private static bool PaintInteriorStone(Image floor, Color tint, int length, int depth)
    {
        using Image? grain = LoadInteriorStone();
        if (grain is null)
        {
            return false;
        }

        int grainWidth = grain.GetWidth();
        int grainHeight = grain.GetHeight();
        byte[] source = grain.GetData();
        int width = floor.GetWidth();
        int height = floor.GetHeight();
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int row = y / depth;
            int cross = y % depth;
            int stagger = row % 2 * (length / 2) + 4;
            for (int x = 0; x < width; x++)
            {
                int slab = (x + stagger) / length;
                int along = (x + stagger) % length;
                int sampleX = (x + row * 13 + slab * 19) % grainWidth;
                int sampleY = (y + slab * 31) % grainHeight;
                float shade = 0.88f + source[sampleY * grainWidth + sampleX] * (0.24f / 255f)
                    + ((row * 17 + slab * 13) % 7 - 3) * 0.022f;
                shade *= cross == 0 || along == 0 ? 0.75f : cross == 1 || along == 1 ? 1.08f : 1f;
                int at = (y * width + x) * 4;
                pixels[at] = (byte)Mathf.Clamp(tint.R * shade * 255f, 0f, 255f);
                pixels[at + 1] = (byte)Mathf.Clamp(tint.G * shade * 255f, 0f, 255f);
                pixels[at + 2] = (byte)Mathf.Clamp(tint.B * shade * 255f, 0f, 255f);
                pixels[at + 3] = 255;
            }
        }

        floor.SetData(width, height, false, Image.Format.Rgba8, pixels);
        return true;
    }

    private static bool PaintVenueFloor(Image floor, string? venue, TownStyleDef? style)
    {
        return venue switch
        {
            "smithy" => PaintInteriorStone(floor, new Color("#777574"), 37, 23),
            "temple" => PaintInteriorStone(floor, new Color("#9e9783"), 52, 27),
            "yard" => PaintInteriorStone(floor, new Color("#8c8274"), 41, 20),
            "market" => PaintInteriorTimber(floor, style, new Color("#a48568"), 10, 56),
            "tavern" => PaintInteriorTimber(floor, style, new Color("#9d7958"), 10, 64),
            "home" => PaintInteriorTimber(floor, style, new Color("#ac805c"), 11, 68),
            "school" => PaintInteriorTimber(floor, style, new Color("#ac9277"), 9, 62),
            "office" => PaintInteriorTimber(floor, style, new Color("#927a63"), 11, 72),
            "barracks" => PaintInteriorTimber(floor, style, new Color("#8c806a"), 12, 71),
            "harbour" => PaintInteriorTimber(floor, style, new Color("#8a8574"), 10, 55),
            "alley" => PaintInteriorTimber(floor, style, new Color("#876b58"), 11, 52),
            _ => false,
        };
    }

    private static bool PaintInteriorTimber(Image floor, TownStyleDef? style, Color baseTint, int boardDepth, int boardLength)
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
        if (style is { } culture && Color.FromString(culture.Colors.Trim, Colors.Transparent) is { A: > 0f } trim)
        {
            baseTint = baseTint.Lerp(trim.Lightened(0.15f), 0.22f);
        }

        for (int y = 0; y < height; y++)
        {
            int row = y / boardDepth;
            int edge = y % boardDepth;
            // Break the joints over alternate joists, leaving a little
            // variation between courses without a diagonal staircase.
            int offset = (row & 1) * (boardLength / 2) + 4 + (int)(TownGround.Hash(0, row, 6414) & 15);
            // Follow the long fibres of one saw cut between joints. Each
            // plank keeps its own stain, grain and wear in both room views.
            int grainX = 0, grainY = 0, worn = 0, knot = -1, ring = 0;
            float stain = 0f;
            for (int x = 0; x < width; x++)
            {
                int along = x + offset;
                int join = along % boardLength;
                if (x == 0 || join == 0)
                {
                    uint cut = TownGround.Hash(along / boardLength, row, 6415);
                    grainX = (int)(cut & 255);
                    grainY = (int)((cut >> 8) & 255);
                    stain = ((cut >> 16) & 255) * (.15f / 255f) - .075f;
                    worn = (int)(cut >> 24);
                    // A few elongated, broken rings follow the grain. Compute
                    // the scanline once per board, including partial end cuts.
                    knot = (worn & 7) == 0 ? 10 + grainX % (boardLength - 20) : -12;
                    ring = Math.Abs(edge - (3 + grainY % (boardDepth - 5)));
                }
                int ox = (edge + grainX) % grainWidth;
                int oy = (join + grainY) % grainHeight;
                int sample = (oy * grainWidth + ox) * 4;
                float figure = (source[sample] + source[sample + 1] + source[sample + 2]) / (3f * 255f);
                float shade = .785f + figure * .78f + stain;
                if (edge == 0 || join == 0) shade *= .79f;
                else if (edge == 1 || join == 1) shade *= 1.09f;
                else if (edge == boardDepth - 1) shade *= .94f;
                else if ((join == 3 || join == boardLength - 3) && edge == ((worn & 1) == 0 ? 3 : boardDepth - 3))
                    shade *= .60f;
                else if (ring <= 2 && Math.Abs(join - knot) < 9)
                {
                    int alongRing = Math.Abs(join - knot) + ring * 3;
                    if (alongRing <= 1) shade *= .82f;
                    else if (alongRing is >= 4 and <= 6) shade *= .91f;
                    else if (alongRing < 8) shade *= 1.06f;
                }
                else if ((edge + worn) % 5 == 0 && ((join + grainX) % 29) < 10)
                    shade *= 1.10f;
                int at = (y * width + x) * 4;
                pixels[at] = (byte)Mathf.Clamp(baseTint.R * shade * 255f, 0f, 255f);
                pixels[at + 1] = (byte)Mathf.Clamp(baseTint.G * shade * 255f, 0f, 255f);
                pixels[at + 2] = (byte)Mathf.Clamp(baseTint.B * shade * 255f, 0f, 255f);
                pixels[at + 3] = 255;
            }
        }

        floor.SetData(width, height, false, Image.Format.Rgba8, pixels);
        return true;
    }

    private void DrawSpatialRoom(TownSpatialView view, float hour, float delta)
    {
        Vector2? speaker = _counterCard is { Visible: true } ? _nearKeeperFeet : null;
        if (speaker is { } listener) FaceHero(listener - _hero);
        // The same two-person framing keeps both grips in view at the west wall.
        // Never steer the camera on the steps, in reduced motion or over a counter.
        Vector2? coworker = !TownSpatialView.SteadyCamera && _roomPartner is { Together: > 0f } worker ? worker.Feet : null;
        var guest = RoomSpeakerFeet(_streetSpeaker);
        Vector2? table = null;
        if (!TownSpatialView.SteadyCamera && !guest.HasValue && !speaker.HasValue && !coworker.HasValue)
        {
            if (_innBreak is { } visit && (AtLunchSeat || _walkingToBench == visit.Person)
                && TryRoomHand(visit.Person, out var at)) table = at;
            else if (TogetherAtBench || _walkingToBench != null && _walkingToBench == TableGuest && TableSeated)
                table = TableFeet;
        }
        view.BeginRoomFrame(hour, _grade, _hero, delta, TownSpatialView.SteadyCamera, speaker ?? coworker,
            _windowHasPosts || _laneStall.HasValue || AtOurDoor != null,
            guest ?? table ?? HandToFrame ?? CargoToFrame,
            guest.HasValue ? (new Vector2(288, 119) - Position) / Scale : null, _settled.HasValue,
            leaving: _walkPath.Count != 0 && _walkPath[^1].Y > RoomHeight, dining: table.HasValue);
        Span<(Vector2 At, Vector2 Ahead)> prints = stackalloc (Vector2, Vector2)[RoomPrintLimit];
        view.ShowMarketPath();
        int count = RoomFootsteps(prints, view);
        if (_openSquare && (_exitCrossing.Board || _exitCrossing.Stall))
            count += TownSpatialView.PavingPrints(prints[count..], _exitCrossing.Board ? _toBoard : _toStall);
        else if (_exitCrossing.Steps != 0 || _exitCrossing.Stall)
            count += view.CrossingPrints(prints[count..], _exitCrossing.Steps, _exitCrossing.Stall);
        Vector2? goal = _settled.HasValue || SquareWalk != SquareStop.None ? null : _pendingKeeper ?? _nearKeeperFeet;
        view.ShowRoomFootsteps(prints[..count], goal, goal.HasValue && goal == RoomQuilt);
        Color tint = Colors.White.Lerp(TownSpatialView.RoomCanvasTint(hour), 0.58f);
        view.LightSharedTable(AtLunchSeat || TogetherAtBench,
            AtLunchSeat ? InnGuestAisle.Tool : (GuestBench + TableSeat) * .5f, delta);
        ShowSquareThroughDoor(view);
        DrawWindowWatch(view, view.BeyondDoor.People);
        DrawWindowCrowd(view, view.BeyondDoor.People);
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
        view.ShowBedding(RoomQuilt, outside: false, occupied: _settled.HasValue);
        if (InsideHome) StageHousehold(view, tint);
        else AddSpatialPerson(view, culture, _keeper, keeperLeft, 0f, false, tint,
            RoomLook(_region, _inside.Lot?.Id ?? 0, 7), null, keeperRear, trade, workPose: workPose);
        StageTableGuest(view, null, tint, SupperSetting());
        foreach (RoomPatron patron in _patrons)
        {
            if (TableGuest != null && patron.Feet == GuestBench) continue;
            StageRoomPatron(view, null, culture, patron, tint);
        }
        StageRoomHands(view, tint);
        StageShiftPartner(view, tint);
        MusterHall(view, tint);
        view.ExchangeFoodParcel(speaker, _hero, _counterGift, UiFx.Still ? 0 : _parcelUntil - _time);
        view.UpdateWayfinder(_hero, Vector2.Zero, view.BeyondDoor.Moon,
            _run.Hero == null || AtGuestBench || AtLunchSeat || _settled.HasValue);
        if (_run.Hero is { } hero && !_settled.HasValue)
        {
            if (AtGuestBench || AtLunchSeat)
            {
                view.HideWorkBundle();
                StageTableHero(view, null, tint);
            }
            else AddSpatialHero(view, hero, view.ThresholdTint(tint, _hero, traveller: true));
            if (_soloLoad is { } load)
                view.ShowRoomSack(_hero, load.Drop, load.Progress, _heroScreenFacing?.Left ?? _faceLeft, tint);
        }
        else if (_settled is { } sleeper && RoomQuilt is { } bed
            && _run.World.DailyOf(sleeper.Hero) is { Rations: > 0 })
            view.ShowPackedMeal(bed + Vector2.Right * 16f, 0, 0, RoomPersonScale / PersonScale, setDown: true);
        else view.HideWorkBundle();
        PassInnMeal(view, speaker, tint);
        view.EndFrame();
    }

    private void StageRoomPatron(TownSpatialView? view, Node2D? flat, ContentId culture, RoomPatron patron, Color tint)
    {
        Vector2 heading = RoomPatronHeading(patron);
        Vector2 projected = view?.FieldDirection(heading) ?? heading;
        var (left, rear) = FacingAlong(projected, heading.X < 0, false);
        int pose = patron.Seated && heading != patron.Heading ? -1 : RoomPatronWorkPose(culture, patron);
        if (patron.Seated)
        {
            var (sheet, source) = PersonArt(culture, null, patron.Look, rear, false, 0f, patron.Trade, pose, patron.Dye);
            if (sheet != null)
            {
                SeatAtTable(view, flat, patron.Feet, sheet, source, left, projected, tint);
                return;
            }
        }
        if (view != null)
            AddSpatialPerson(view, culture, patron.Feet, left, 0f, false, tint, patron.Look, null, rear,
                patron.Trade, workPose: pose, paletteSeed: patron.Dye);
        else
            DrawPerson(flat!, culture, patron.Feet, left, 0f, false, look: patron.Look, trade: patron.Trade,
                rear: rear, workPose: pose, paletteSeed: patron.Dye);
    }

    private void PaintSpatialRoomDetails(Node2D canvas)
    {
        PaintNeighbourSigns(canvas);
        PaintShiftGreeting(canvas);
        PaintKeeperSpeech(canvas);
        DrawTableReply(canvas);
    }

    private int RoomLook(int x, int y, ulong salt)
    {
        int count = _sprites?.FolkLooks.Count ?? 0;
        return count > 0 ? (int)(TownGround.Hash(x, y, salt) % (uint)count) : -1;
    }

    private int RoomPatronLook(ContentId culture, bool female, int seed, string? trade, HashSet<ImageTexture> outfits)
    {
        if (_sprites?.FolkLooks is not { Count: > 0 } looks)
        {
            return -1;
        }

        string sex = female ? "female" : "male";
        int start = (int)(TownGround.Hash(seed, _region, 11) % (uint)looks.Count);
        int fallback = -1;
        for (int offset = 0; offset < looks.Count; offset++)
        {
            int look = (start + offset) % looks.Count;
            if (looks[look].Sex != sex)
            {
                continue;
            }
            fallback = fallback < 0 ? look : fallback;
            if (PersonArt(culture, null, look, rear: false, moving: false, 0f, trade).Sheet is { } sheet && outfits.Add(sheet))
            {
                return look;
            }
        }
        return fallback >= 0 ? fallback : RoomLook(seed, _region, 11);
    }

    private int RoomPatronSeed(int index, Placed place)
    {
        ulong venue = (ulong)(12L + (place.Lot?.Id ?? -1));
        // Consecutive seats cover all four dye rows before any repeats, starting at a venue-specific row.
        return unchecked((int)TownGround.Hash(0, _region, venue) + index);
    }

    private static string RoomWallPiece(int x) =>
        x % 6 == 2 ? "in_window" : x == RoomCols / 2 ? "in_scroll" : x % 6 == 5 ? "in_post" : "in_wall";
}
