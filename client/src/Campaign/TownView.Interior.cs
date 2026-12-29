using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Inside a venue: a room in the culture's materials (floor, back wall with windows and a hanging scroll) furnished
/// for what goes on there (the tavern's counter, tables and hearth, the smithy's forge and anvil, the temple's altar
/// ...), its keeper at their post and a few townsfolk about. The hero walks in at the door; speaking to the keeper
/// opens the venue's doings, the room's fixtures start its deeds (TownView.Fixtures), and walking back out of the door returns to the street.
/// </summary>
public partial class TownView
{
    private const int RoomCols = 20;
    private const int RoomRows = 9;
    private const int RoomWall = 40;
    private const string RoomPractice = "practice";
    private Placed? _inside;
    private Vector2 _streetHero;
    private float _streetZoom;
    private readonly List<Furnishing> _furniture = new();
    private readonly List<RoomPatron> _patrons = new();
    private Vector2 _keeper;
    private Vector2? _secondKeeper;
    private Vector2? _nearKeeperFeet;
    private bool NearKeeper => _nearKeeperFeet is not null;

    private readonly record struct RoomPatron(Vector2 Feet, Vector2 Heading, int Look, int Dye, string? Trade, bool Seated);

    private bool _steppingIn;
    // Both “walk over” and “talk” belong to the same counter. Once in reach,
    // clicking the raised caption should not start a walk behind the speaker.
    private bool ShouldOfferRoomKeeper => Inside && !InnOpen && (NearKeeper || _fixture < 0 && !RoomExitInReach)
        && !_moving && _walkPath.Count == 0 && AcceptsWorldInput;

    private bool Inside => _inside is not null;

    private static float RoomWidth => RoomCols * Tile;

    private int RoomKeeperWorkPose(ContentId culture, string? venue) => VenueWorkPose(culture, venue, (_pendingKeeper ?? _nearKeeperFeet) == _keeper);


    private int VenueWorkPose(ContentId culture, string? venue, bool close, float phase = 0f)
    {
        if (UiFx.Still || close)
        {
            return -1;
        }

        (float interval, float rate) = (culture.Name, venue) switch
        {
            (_, "smithy") => (6.8f, 5.5f),
            (_, "market") => (10f, 6f),
            ("haein_tidecourt", "harbour") => (11.4f, 5f),
            ("misttower", "temple") => (12f, 5f),
            ("amanagi", "tavern") => (10f, 6f),
            _ => (0f, 0f),
        };
        if (interval == 0f)
        {
            return -1;
        }

        int frame = (int)((_time + _region % 5 + phase) % interval * rate);
        return frame < 8 ? frame : -1;
    }

    private Vector2 RoomKeeperHeading(string? venue) =>
        venue == "smithy" && !NearKeeper && _pendingKeeper == null ? Vector2.Right : _hero - _keeper;

    private Vector2 RoomPatronHeading(RoomPatron patron)
    {
        if ((_pendingKeeper ?? _nearKeeperFeet) == patron.Feet) return _hero - patron.Feet;
        // Only the neighbour across the table glances up when the worker
        // answers. Don't twist round on the stool to follow a passer-by.
        if (patron.Seated && !UiFx.Still && !GameOptions.LowGraphics
            && _callingHand is { } speaker && TryRoomHand(speaker, out var at))
        {
            var glance = at - patron.Feet;
            if (glance.LengthSquared() < 78f * 78f && glance.Dot(patron.Heading) > 0f) return glance;
        }
        return patron.Heading;
    }

    private int RoomPatronWorkPose(ContentId culture, RoomPatron patron)
    {
        // Stagger the short reach across the table by seat.
        if (patron.Seated)
        {
            if (UiFx.Still || GameOptions.LowGraphics) return -1;
            int reach = (int)((_time + (patron.Dye & 3) * 2.25f) % 9f * 6f);
            return reach < 8 ? reach : -1;
        }

        if (patron.Trade == "market" && culture.Name == "misttower")
        {
            return VenueWorkPose(culture, patron.Trade, close: _pendingKeeper == patron.Feet || KeeperInReach(patron.Feet), phase: 5f);
        }

        if (patron.Trade != RoomPractice || UiFx.Still || Hour is < 6f or >= 20f ||
            _hero.DistanceSquaredTo(patron.Feet) < 18f * 18f)
        {
            return -1;
        }

        // Each student repeats a short exercise with several seconds of still guard between sets.
        int frame = (int)((_time + patron.Feet.X * 0.061f) % 9.6f * 5f);
        return frame < 8 ? frame : -1;
    }

    private static float RoomHeight => RoomWall + RoomRows * Tile;

    private void EnterInterior(Placed venue, bool meetInstructor = false)
    {
        RecheckMusterAtSill(venue);
        _doorExitView = null;
        BeginRoomLens(venue);
        TakeThreshold(venue);
        ForgetInteriorFloor();
        _inside = venue;
        if (venue.Venue == "barracks") RememberGateDuty();
        _townActionCaption!.Hide();
        _streetHero = _hero;
        _streetZoom = _beforeSpeechZoom ?? _zoom;
        ClearWalk();
        _moving = false;
        _hero = RoomExitPoint + Vector2.Down * (_spatialDetails == null ? -4f : TownSpatialView.LastRoomStep);
        _faceLeft = false;
        _faceRear = true;
        _heroHeading = Vector2.Up;
        _fixture = -1;
        _fixtureFx.Clear();
        RememberThresholdPose(_streetLens.HasValue);
        UseRoom(TakeRoomLayout(venue));
        GatherHousehold();
        PrepareShiftPartner();
        ReceiveWorker(venue);
        BeginTableWalk();
        RecogniseRoomHand(venue);
        BeginHallEscort();
        // A return from the road continues to the instructor on the same
        // cancellable path as a click. Keep the usual landing if no path exists.
        bool walking = meetInstructor ? WalkToRoomKeeper() : WalkToMarketLoad();
        if (!walking)
        {
            Vector2 aisle = RoomExitPoint + new Vector2(venue.Venue == "tavern" ? 18f : 0f, -23f);
            WalkInsideTo(aisle, null);
            _steppingIn = _walkPath.Count > 0;
        }
        _roomPresented = false;
        ZoomTo(_zoom);
        GameAudio.Play("creak1", -12f, 150);
    }

    private void LeaveInterior(bool bedtime = false, bool walkedOut = false)
    {
        var lastStep = DoorFrame(TownActorAtlasSize * RoomPersonScale);
        EndTableWalk();
        _clerkLine = null;
        ForgetRoomHands();
        ForgetInteriorFloor();
        if (_inside is { Door: { } door })
        {
            _hero = TileCentre(door);
        }
        else
        {
            _hero = _streetHero;
        }

        var outward = _inside == null ? Vector2.Down : DoorOutward(_inside);
        if (_inside?.Venue == "barracks" && _outboundRoad?.Sortie is int id && TownCompany is { } army && army.Id == id)
            StartStreetFile(army, outward);
        _hallEscort = null;
        _doorApproach = Vector2.Zero;
        // The same local +Y exit can point up or sideways on screen.
        // Carry only a real outward stride, never a sidestep or Escape.
        _crossingKey = walkedOut ? HeldDirection() : Vector2.Zero;
        if (_crossingKey != Vector2.Zero)
        {
            Vector2 exit = CameraView?.FieldDirection(Vector2.Down) ?? Vector2.Down;
            if (_crossingKey.Normalized().Dot(exit.Normalized()) < .7f) _crossingKey = Vector2.Zero;
        }
        _crossingDirection = outward;
        RememberMusterAtSill();
        if (_inside?.Venue == "barracks") SendRelief();
        _run?.StopMusterWait();
        _inside = null;
        _musterForNews = null;
        _barracksPost = null;
        _roomPartner = null;
        _soloLoad = null;
        RememberThresholdPose(!bedtime && lastStep.HasValue);
        FaceHero(outward);
        _townActionCaption!.Hide();
        ClearWalk();
        _moving = false;
        if (BlockedAt(_hero)) _hero = TileCentre(NearestStreet(TileOf(_hero)));
        ZoomTo(_streetZoom);
        if (bedtime) return;
        if (lastStep is { } frame)
            _doorExitView = (_hero, outward, frame.Pixel, frame.Height / SpriteSize);
        GameAudio.Play("creak1", -14f, 120);
    }

    /// <summary>Lays out the room for the venue: its furniture, where its keeper stands and where townsfolk sit.</summary>
    private void Furnish(RoomLayout layout, Placed place, string venue)
    {
        ContentId culture = _run!.World.RegionData(_region).Culture;
        var outfits = new HashSet<ImageTexture>();
        int keeperLook = RoomLook(_region, place.Lot?.Id ?? 0, 7);
        if (PersonArt(culture, null, keeperLook, rear: false, moving: false, 0f, venue).Sheet is { } keeper)
        {
            outfits.Add(keeper);
        }
        bool femaleFirst = venue == "market" && _sprites is { } sprites && keeperLook >= 0
            ? sprites.FolkLooks[keeperLook].Sex != "female" : (_region & 1) != 0;
        void Put(string piece, float x, float y, bool solid = true) => layout.Furniture.Add(new Furnishing("f_" + piece, new Vector2(x, RoomWall + y), solid));
        // The cushion centre is 3.8 behind its sprite foot. Place the
        // boots 1.2 ahead of that centre, just as in SeatLayers.
        void Stool(Vector2 feet) => layout.Furniture.Add(new Furnishing("f_stool", StoolFoot(feet), false));
        void Sit(float x, float y, Vector2? toward = null, string? role = null, bool seated = false)
        {
            int placeIndex = layout.Patrons.Count;
            int dye = RoomPatronSeed(placeIndex, place);
            string? trade = role ?? (venue == "market" && placeIndex == 0 ? "market" : null);
            int look = RoomPatronLook(culture, femaleFirst ^ (placeIndex % 2 == 1), dye, trade, outfits);
            var seat = new Vector2(x, y);
            Vector2 heading = toward is { } landmark ? landmark - seat : new Vector2(placeIndex % 2 == 1 ? -1 : 1, 0.35f);
            Vector2 feet = seat + new Vector2(0, RoomWall);
            if (seated) Stool(feet);
            layout.Patrons.Add(new RoomPatron(feet, heading, look, dye, trade, seated));
        }
        float mid = RoomWidth / 2f;
        switch (venue)
        {
            case "home":
                // The quilt is the destination of the same reach and path
                // queries as a counter. There is no invisible shopkeeper.
                layout.Keeper = new Vector2(mid - 39f, RoomWall + 73f);
                Put("hearth", 48, 18);
                Put("jars", 93, 12);
                Put("shelf", RoomWidth - 51, 12);
                Put("lantern", mid, 7, solid: false);
                Put("table", mid + 48, 79);
                Put("lantern", mid + 92, 71, solid: false);
                break;
            case "tavern":
                Put("shelf", 40, 10);
                Put(_sheets?.Piece("f_tea_counter") is null ? "counter" : "tea_counter", 40, 40);
                layout.Keeper = new Vector2(46, RoomWall + 26);
                Put("hearth", RoomWidth - 40, 12);
                Put("jars", 80, 14);
                // Keep both seats free for the worker and their guest.
                // The three regulars use the same seats when we return.
                Put("table", 130, 66);
                Stool(InnGuestAisle.Steps[^1]);
                Stool(LunchSeat);
                foreach ((float x, float y) in new[] { (200f, 66f), (250f, 104f), (150f, 116f) })
                {
                    Put("table", x, y);
                    Sit(x - 16, y + 3, new Vector2(x, y), seated: true);
                    Stool(new Vector2(x + 16, RoomWall + y + 3));
                }

                Put("lantern", 110, 4, solid: false);
                Put("lantern", 230, 4, solid: false);
                break;
            case "market":
                string counter = "counter";
                if (_sheets?.Piece("f_spice_counter") is not null)
                {
                    counter = "spice_counter";
                }
                else if (_sheets?.Piece("f_fish_counter") is not null)
                {
                    counter = "fish_counter";
                }
                else if (_sheets?.Piece("f_herb_counter") is not null)
                {
                    counter = "herb_counter";
                }

                Put(counter, 64, 40);
                Put("counter", RoomWidth - 64, 40);
                layout.Keeper = new Vector2(64, RoomWall + 26);
                Put("shelf", 30, 10);
                Put("shelf", RoomWidth - 30, 10);
                string shopLamp = _sheets?.Piece("f_cloudtower_market_lamp") is null ? "lantern" : "cloudtower_market_lamp";
                Put(shopLamp, 91, 9, solid: false);
                Put(shopLamp, RoomWidth - 91, 9, solid: false);
                Put("crates", 120, 100);
                Put("jars", 200, 96);
                Put("crates", 260, 110);
                if (culture.Name == "misttower")
                {
                    Sit(RoomWidth - 64, 26, new Vector2(RoomWidth - 65, 40));
                    layout.SecondKeeper = layout.Patrons[0].Feet;
                }
                else
                {
                    Sit(150, 80, new Vector2(64, 40));
                }
                Sit(220, 70, new Vector2(RoomWidth - 64, 40));
                Sit(110, 120);
                break;
            case "smithy":
                Put("forge", mid, 22);
                Put("anvil", mid, 60);
                layout.Keeper = new Vector2(mid - 18, RoomWall + 60);
                Put("rack", 40, 30);
                Put("rack", RoomWidth - 40, 30);
                Put("crates", 60, 110);
                Put("chest", RoomWidth - 60, 104);
                Sit(240, 80, new Vector2(mid, 60));
                break;
            case "temple":
                Put("idol", mid, 26);
                Put("altar", mid, 46);
                layout.Keeper = new Vector2(mid + 26, RoomWall + 50);
                Put("banner", 50, 4, solid: false);
                Put("banner", RoomWidth - 50, 4, solid: false);
                Put("lantern", mid - 50, 6, solid: false);
                Put("lantern", mid + 50, 6, solid: false);
                var altar = new Vector2(mid, 46);
                Sit(mid - 30, 92, altar);
                Sit(mid + 10, 100, altar);
                Sit(mid + 44, 92, altar);
                break;
            case "school":
                Put("scrolls", 36, 14);
                Put("scrolls", RoomWidth - 36, 14);
                Put("desk", mid, 40);
                layout.Keeper = new Vector2(mid, RoomWall + 28);
                for (int row = 0; row < 2; row++)
                {
                    for (int col = 0; col < 4; col++)
                    {
                        float x = 70 + col * 60;
                        float y = 80 + row * 34;
                        Put("desk", x, y);
                        Sit(x, y + 6, new Vector2(x, y));
                    }
                }

                break;
            case "yard":
                Put(_sheets?.Piece("f_hanmoe_training_rack") is null ? "rack" : "hanmoe_training_rack", 34, 30);
                Put("rack", 64, 30);
                layout.Keeper = new Vector2(mid, RoomWall + 40);
                // Keep the approach to the instructor clear in both the wide and conversation views.
                foreach (float x in new[] { 110f, 190f, 230f, 270f })
                {
                    Put("dummy", x, 84);
                }

                if (culture.Name == "hanmoe")
                {
                    Sit(124, 102, new Vector2(153, 110), RoomPractice);
                    Sit(204, 106, new Vector2(168, 76), RoomPractice);
                }
                else
                {
                    Sit(130, 96);
                    Sit(200, 110);
                }
                break;
            case "office":
                Put("maptable", mid, 50);
                Put("desk", mid, 24);
                layout.Keeper = new Vector2(mid, RoomWall + 14);
                Put("banner", mid - 40, 2, solid: false);
                Put("banner", mid + 40, 2, solid: false);
                Put("chest", 40, 30);
                Put("scrolls", RoomWidth - 40, 14);
                Sit(mid - 40, 70);
                Sit(mid + 40, 76);
                break;
            case "barracks":
                foreach (float x in new[] { 40f, 90f, 230f, 280f })
                {
                    Put("bed", x, 24);
                }

                Put("rack", mid, 30);
                Put("chest", mid - 40, 30);
                Put("banner", mid + 34, 2, solid: false);
                layout.Keeper = new Vector2(mid, RoomWall + 56);
                Put("table", 82, 115);
                Sit(66, 117, new Vector2(82, 115), seated: true);
                Sit(242, 115);
                break;
            case "harbour":
                Put("counter", 60, 40);
                layout.Keeper = new Vector2(60, RoomWall + 26);
                bool hasChart = _run?.World.RegionData(_region).Port == true && _sheets?.Piece(HarbourChartPiece) is not null;
                Put(hasChart ? "haein_chart" : "maptable", RoomWidth - 70, 50);
                Put("crates", 140, 100);
                Put("crates", 200, 112);
                Put("jars", 250, 100);
                Put("shelf", 30, 10);
                Sit(220, 70);
                Sit(110, 110);
                break;
            default:
                // The back alley's den: dice on the tables, a lamp low over them, jars of rough drink.
                Put("dice", 110, 64);
                Put("dice", 220, 64);
                Put("jars", 40, 14);
                Put("crates", RoomWidth - 40, 20);
                Put("lantern", 110, 30, solid: false);
                Put("lantern", 220, 30, solid: false);
                layout.Keeper = new Vector2(mid, RoomWall + 40);
                Sit(90, 72);
                Sit(130, 72);
                Sit(200, 74);
                Sit(240, 70);
                break;
        }

        layout.Furniture.Sort((a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
    }

    private void MoveInside(float delta)
    {
        float elapsed = delta;
        Vector2 keys = WalkDirection(ref delta);
        Vector2 move = WalkStep(keys);
        // The last step can settle the hero on the quilt during Arrive.
        if (_settled.HasValue) return;
        // With a slightly turned camera, a sideways key has a small
        // outward component. Let the player cross the step without exiting.
        if (keys != Vector2.Zero && _hero.Y >= RoomHeight && move.Y is > 0f and < .3f)
            move = new Vector2(Mathf.Sign(move.X), 0f);
        _moving = move != Vector2.Zero;
        if (_moving)
        {
            Vector2 step = WalkOnTownFloor(move, HeroSpeed, delta, heldDirection: keys != Vector2.Zero, inside: true);
            float distance = step.Length();
            _moving = distance > 0.01f;
            if (_moving)
            {
                FaceHero(step);
                _benchGuest = null;
                _shownMeal = null;
                AdvanceTownStride(distance);
            }
        }

        // Entry starts on the last tread. Only an outward step can return
        // to the street, even when an overlay pauses the walk on this frame.
        float edge = RoomHeight + (_spatialDetails == null ? 0f : TownSpatialView.RoomStreetEdge);
        if (move.Y > 0f && _hero.Y > edge - 2f && Math.Abs(_hero.X - RoomWidth / 2f) < Tile)
        {
            var dispatch = _outboundRoad;
            var home = _homeWalk;
            DoorTurn turn = _exitCrossing;
            LeaveInterior(walkedOut: keys.Y >= .3f);
            if (home is { } walk) WalkHomeOnStreet(walk);
            else if (dispatch is { Guided: true }) BeginDeparture(dispatch);
            else TurnOntoStreet(_crossingDirection, turn);
            return;
        }

        _nearKeeperFeet = KeeperInReach(_keeper) ? _keeper
            : _secondKeeper is { } second && KeeperInReach(second) ? second : null;
        if (_pendingKeeper is { } target && _nearKeeperFeet == target)
        {
            // A counter can stand between the visitor and the keeper's exact click destination.
            ClearWalk();
            TalkToKeeper();
        }

        FindFixture();
        HandleMarketLoad(elapsed);
    }

    private void UpdateRoomActionCaption()
    {
        if (ShowShiftWalk() || ShowMissionWalk() || ShowBench()) return;
        if (InnOpen || _steppingIn)
        {
            _townActionCaption!.Hide();
        }
        else if (_pausedSortie is { Sortie: not null } paused)
        {
            ShowHaltedCompany(paused);
        }
        else if (_pendingKeeper.HasValue)
        {
            ShowKeeperWalk(_inside?.Venue, walking: true);
        }
        else if (_nearKeeperFeet is { } counter)
        {
            if (InsideHome)
            {
                PlaceTownAction(Loc.IsEnglish ? "Rest at home" : "집에서 쉬기",
                    ToView(counter) - Vector2.Down * 21f, keyed: true, below: false);
                return;
            }
            // Leave the keeper's reply legible. The talk key and pointer stay
            // active at the visitor's feet until the speech bubble clears.
            if (_callingHand != null || _clerkLine != null && _time < _clerkUntil)
            {
                PlaceTownAction(Loc.T("대화"), ToView(_hero) + Vector2.Down * 8f, keyed: true, below: true);
                return;
            }
            var head = CameraView is { } room
                ? KeeperCaptionTip(room, counter)
                : ToView(counter) - Vector2.Down * SpriteSize * _zoom;
            PlaceTownAction(Loc.T("대화"), head - Vector2.Down * 2f, keyed: true, below: false);
        }
        else if (_fixture >= 0)
        {
            ShowTownAction(FixturePrompt(), ToView(_furniture[_fixture].Feet) - new Vector2(0f, 28f));
        }
        else if (RoomExitInReach && !_moving)
        {
            Vector2 exit = ToView(RoomExitPoint);
            bool above = false;
            if (CameraView is { } view)
            {
                exit = view.GroundToView(RoomExitPoint + Vector2.Down * TownSpatialView.RoomStreetEdge);
                above = view.FieldDirection(Vector2.Down).Y < 0f;
                if (above)
                    exit.Y = Mathf.Min(exit.Y, view.ProjectRoomSpeech(_hero, TownActorAtlasSize * RoomPersonScale).Y);
                // At either edge a clamped caption could cover the walker.
                if (above ? exit.Y < 34f : exit.Y > Height - 34f)
                    exit.X += exit.X > Width / 2 ? -62f : 62f;
            }
            PlaceTownAction(Loc.T("거리로 나가기"), exit + Vector2.Down * (above ? -4f : 4f), keyed: true, below: !above);
        }
        else if (OfferedHand is { } hand)
        {
            ShowTownAction(RoomHandAction(hand), ToView(_hero) + Vector2.Down * 10f, below: true);
        }
        else if (ShouldOfferRoomKeeper)
        {
            string action = KeeperWalkAction(_inside?.Venue);
            // The counter can be on either side of the walker. Use the
            // projected head while there is space above the keeper, leaving
            // the work surface and the path to the speaker open to clicks.
            if (CameraView is { } lens && !InsideHome && _roomHands.Count == 0)
            {
                var tip = KeeperCaptionTip(lens, _keeper);
                PlaceTownAction(action, tip - Vector2.Down * 4f, keyed: true, below: false, aboveKeeper: true);
                if (TownActionBounds() is { } box && box.End.Y <= tip.Y + 1f
                    && !box.Intersects(CaptionClock?.CaptionBoundsIn(this) ?? default)
                    && !CoversPatron(lens, box)) return;
            }
            // Keep the bench and the workers' faces clear for direct clicks.
            var anchor = _roomHands.Count == 0 ? _keeper : _hero;
            PlaceTownAction(action, ToView(anchor) + Vector2.Down * 10f, keyed: true, below: true);
        }
        else
        {
            _townActionCaption!.Hide();
        }
    }

    private bool CoversPatron(TownSpatialView lens, Rect2 box)
    {
        foreach (var patron in _patrons)
        {
            Vector2 feet = ToView(patron.Feet);
            Vector2 top = lens.ProjectRoomSpeech(patron.Feet, TownActorAtlasSize * RoomPersonScale);
            float halfWidth = Mathf.Max(1f, (feet.Y - top.Y) * .36f);
            if (box.Intersects(new Rect2(top.X - halfWidth, top.Y, 2f * halfWidth, feet.Y - top.Y))) return true;
        }
        return false;
    }

    private bool RoomBlocked(Vector2 feet, float clearance = 0f)
    {
        bool doorway = Math.Abs(feet.X - RoomWidth / 2f) < Tile - clearance;
        if (feet.X < 8f + clearance || feet.X > RoomWidth - 8f - clearance || feet.Y < RoomWall + 6f + clearance
            || (feet.Y > RoomHeight - 3f - clearance && !doorway))
        {
            return true;
        }

        // Include the occupied stool in the same path and floor queries.
        float stoolGap = 8f + clearance;
        if (TableSeated && feet.DistanceSquaredTo(TableSeat) < stoolGap * stoolGap) return true;
        if (LunchTableInUse)
        {
            var seat = InnGuestAisle.Steps[^1];
            float next = feet.DistanceSquaredTo(seat);
            // Reserve the stool on the walk in, but let someone already
            // crossing it keep moving out rather than trapping them there.
            if (next < stoolGap * stoolGap && next <= _hero.DistanceSquaredTo(seat)) return true;
        }
        // Occupied seats are part of the room layout. Use the same gap for
        // route finding and direct steering, leaving the empty stools free.
        foreach (RoomPatron seated in _patrons)
            if (feet.DistanceSquaredTo(seated.Feet) < stoolGap * stoolGap) return true;

        float keeperClearance = 6f + clearance;
        if (feet.DistanceSquaredTo(_keeper) < keeperClearance * keeperClearance
            || (_secondKeeper is { } other && feet.DistanceSquaredTo(other) < keeperClearance * keeperClearance))
        {
            return true;
        }

        foreach (Furnishing thing in _furniture)
        {
            if (thing.Solid && _sheets?.Piece(thing.Piece) is { } sprite)
            {
                var foot = new Rect2(thing.Feet.X - sprite.Width / 2f + 1, thing.Feet.Y - Math.Min(10, sprite.Height * 0.5f), sprite.Width - 2, Math.Min(10, sprite.Height * 0.5f));
                if (foot.Grow(clearance).HasPoint(feet))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void InteractInside()
    {
        if (OfferedHand is { } hand)
        {
            CallRoomHand(hand);
            return;
        }
        if (_pendingKeeper.HasValue)
        {
            ClearWalk();
            return;
        }
        if (_steppingIn || (!NearKeeper && _fixture < 0 && !RoomExitInReach))
        {
            WalkToRoomKeeper();
            return;
        }
        if (RoomExitInReach)
        {
            ClearWalk();
            WalkDownSteps();
            return;
        }

        TalkToKeeper();
    }

    private void TalkToKeeper()
    {
        if (!NearKeeper && UseFixture())
        {
            return;
        }

        if (InsideHome && NearKeeper)
        {
            FaceHero(_keeper - _hero);
            Card.Open(HomeDoorChoices);
            return;
        }
        if (_nearKeeperFeet is not { } feet || _inside?.Venue is not { } venue)
        {
            return;
        }

        FaceHero(feet - _hero);
        if (venue == "tavern")
        {
            OpenInn();
            return;
        }

        GameAudio.Play("select_001", -12f, 150);
        VenueEntered?.Invoke(venue);
    }

    private void PaintInterior(Node2D canvas)
    {
        if (_sheets is null || _run is null)
        {
            return;
        }

        canvas.DrawRect(new Rect2(-400, -300, RoomWidth + 800, RoomHeight + 600), new Color("#120e14"));
        _flatRoomFloor ??= ImageTexture.CreateFromImage(InteriorFloor());
        canvas.DrawTexture(_flatRoomFloor, new Vector2(0f, RoomWall));

        // A worn path from the door to the middle of the room, and the room's rugs.
        canvas.DrawRect(new Rect2(RoomWidth / 2f - 12, RoomHeight - 34, 24, 34), new Color(0.6f, 0.2f, 0.2f, 0.25f));
        StreetProps props = StreetProps.Load();
        PaintRugs(canvas, props);
        for (int x = 0; x < RoomCols; x++)
        {
            string piece = RoomWallPiece(x);
            if (_sheets.Piece(piece) is { } wall)
            {
                canvas.DrawTextureRectRegion(wall.Sheet, new Rect2(x * Tile, 0, Tile, RoomWall), wall.Source);
            }
        }

        // Daylight falling through the windows onto the floor.
        float hour = Hour;
        float day = TownSpatialView.RoomDaylight(hour);
        if (day > 0.02f)
        {
            Rect2 bounds = new(0f, RoomWall, RoomWidth, RoomHeight - RoomWall);
            foreach (float fraction in TownSpatialView.RoomWindowFractions)
            {
                var (nearLeft, nearRight, farLeft, farRight) = TownSpatialView.RoomWindowProjection(bounds, fraction);
                canvas.DrawColoredPolygon([nearLeft, nearRight, farRight, farLeft], new Color(1f, 0.91f, 0.72f, 0.14f * day));
            }
        }

        PaintRoomFootsteps(canvas);
        var order = new List<(float Y, Action Draw)>();
        foreach (Furnishing thing in _furniture)
        {
            if (_sheets.Piece(thing.Piece) is not { } sprite)
            {
                continue;
            }

            Furnishing t = thing;
            // Paint the pad behind the sitter's knees in the flat room.
            order.Add((t.Feet.Y - (t.Piece == "f_stool" ? 3.8f : 0f), () =>
            {
                var at = new Vector2(Mathf.Round(t.Feet.X - sprite.Width / 2f), Mathf.Round(t.Feet.Y - sprite.Height));
                if (t.Solid)
                {
                    canvas.DrawRect(new Rect2(at.X + 2, t.Feet.Y - 2, sprite.Width - 4, 3), Shadow);
                }

                TownSprite pose = t.Piece == "f_forge" && !UiFx.Still && _time % 2.8f > 2.2f
                    ? _sheets.Piece("f_forge_ember") ?? sprite
                    : sprite;
                canvas.DrawTextureRectRegion(pose.Sheet, new Rect2(at, pose.Source.Size), pose.Source);
            }));
        }

        QueueAdornments(canvas, props, order);
        QueueShiftPartner(canvas, order);
        QueueRoomHands(canvas, order);
        MusterHall(null, Colors.White, canvas, order);
        ContentId culture = _run.World.RegionData(_region).Culture;
        int keeperLook = RoomLook(_region, _inside!.Lot?.Id ?? 0, 7);
        string? trade = _inside!.Venue;
        int workPose = RoomKeeperWorkPose(culture, trade);
        bool keeperLeft = RoomKeeperHeading(trade).X < 0;
        order.Add((_keeper.Y, () => DrawPerson(canvas, culture, _keeper, faceLeft: keeperLeft,
            0, moving: false, look: keeperLook, trade: trade, workPose: workPose)));
        if (TableGuest != null)
            order.Add((TableFeet.Y, () => StageTableGuest(null, canvas, Colors.White, SupperSetting())));
        foreach (RoomPatron patron in _patrons)
        {
            if (TableGuest != null && patron.Feet == GuestBench) continue;
            order.Add((patron.Feet.Y, () => StageRoomPatron(null, canvas, culture, patron, Colors.White)));
        }

        Character? hero = _run.Hero;
        if (hero is not null)
        {
            if (AtGuestBench || AtLunchSeat) order.Add((_hero.Y + .1f, () => StageTableHero(null, canvas, Colors.White)));
            else order.Add((_hero.Y + 0.1f, () => DrawPerson(canvas, hero.Culture, _hero, _faceLeft, _walked, _moving, ring: true, person: hero, rear: _faceRear)));
        }

        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }

        // The front wall, cut away, with the doorway open in the middle.
        var band = new Color("#2a2028");
        canvas.DrawRect(new Rect2(0, RoomHeight - 2, RoomWidth / 2f - Tile, 6), band);
        canvas.DrawRect(new Rect2(RoomWidth / 2f + Tile, RoomHeight - 2, RoomWidth / 2f - Tile, 6), band);
        canvas.DrawRect(new Rect2(-4, 0, 4, RoomHeight + 4), band);
        canvas.DrawRect(new Rect2(RoomWidth, 0, 4, RoomHeight + 4), band);
        if ((_pendingKeeper ?? _nearKeeperFeet) is { } counter)
        {
            float pulse = UiFx.Still ? 0.65f : 0.5f + 0.3f * Mathf.Sin(_time * 5f);
            canvas.DrawArc(counter - new Vector2(0, 1), 8f * PersonScale, 0, Mathf.Tau, 16, new Color(1f, 0.85f, 0.4f, pulse), 1f);
        }
        PaintShiftGreeting(canvas);
        PaintKeeperSpeech(canvas);
        DrawTableReply(canvas);
    }

    private void PaintInteriorGlow(Node2D canvas)
    {
        _glowTexture ??= MakeGlow();
        float hour = Hour;
        float strength = Mathf.Lerp(1f, 0.4f, TownSpatialView.RoomDaylight(hour));
        foreach (Furnishing thing in _furniture)
        {
            if (_sheets?.Piece(thing.Piece) is not { } sprite)
            {
                continue;
            }

            DrawLights(thing.Feet, sprite);
        }

        foreach (Adornment adornment in _adornments)
        {
            if (!adornment.Flat && _sheets?.Piece(adornment.Piece) is { Lights.Count: > 0 } sprite)
            {
                DrawLights(adornment.Feet, sprite);
            }
        }

        void DrawLights(Vector2 feet, TownSprite sprite)
        {
            var at = new Vector2(feet.X - sprite.Width / 2f, feet.Y - sprite.Height);
            foreach (Vector3 light in sprite.Lights)
            {
                Vector2 p = at + new Vector2(light.X, light.Y);
                if (CameraView is { } camera)
                {
                    Vector2 projected = camera.ProjectHeight(feet, sprite.Height - light.Y);
                    p = (projected - canvas.Position) / _zoom + new Vector2(light.X - sprite.Width / 2f, 0f);
                }
                float r = (8f + light.Z * 7f) * (UiFx.Still ? 1f : 1f + 0.07f * Mathf.Sin(_time * (4f + light.Z) + p.X));
                canvas.DrawTextureRect(_glowTexture, new Rect2(p - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, new Color(1f, 0.7f, 0.35f, 0.35f * strength));
            }
        }
    }

    /// <summary>A piece of furniture standing in a room, by where its feet are.</summary>
    private readonly record struct Furnishing(string Piece, Vector2 Feet, bool Solid);
}
