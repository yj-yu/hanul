using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private TownDirections? _marketReturn;
    private Vector2? _stall;
    private Vector2 _stallStep;
    private Placed? _stallHall;
    private bool _walkingToStall, _serving, _offerShown;
    private (Npc Person, List<Vector2I> Route, string Line)? _shownStallCompanion;
    private float _receiptLeft;
    private string _stallReceipt = "";
    private (int Filled, bool Shortage) _basket;
    private int _stockTick = -1;

    // Reserve a shoulder of the square, never a gate, bridge or narrow street.
    // A continuous ring around the stand leaves every old approach connected.
    private void PlaceFoodStall()
    {
        _stall = null;
        _crewStamp = null;
        _marketHand = null;
        _handRoute = null;
        _postedShift = _requestedShift = null;
        _shiftPrompt = null;
        _porterOffer = null;
        _porterStamp = null;
        _serving = _offerShown = false;
        _shownStallCompanion = null;
        _receiptLeft = _parcelTime = 0;
        _stockTick = -1;
        _stallHall = _townDoors.Find(p => p.Venue == "market" && p.Door.HasValue);
        if (_stallHall?.Door is not { } door || _plan is not { } plan || !_run!.HeroMode
            || _run.World.CityAt(_region) == null) return;
        var entrance = new Vector2I(door.X, door.Y);
        var centre = new Vector2I(plan.CenterX, plan.CenterY);
        var start = TileOf(StartPoint());
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        int best = int.MaxValue;
        Vector2I? chosen = null;
        for (int y = -8; y <= 8; ++y)
        for (int x = -8; x <= 8; ++x)
        {
            var at = entrance + new Vector2I(x, y);
            if (!Free(at) || at == centre || at == start || plan[at.X,at.Y] is not (TownTile.Open or TownTile.Plaza)
                || inside != null && !inside[Index(at)]) continue;
            var front = at + Vector2I.Down;
            if (!_street[Index(front)] || !ClearAround(at)) continue;
            Vector2 spot = TileCentre(at);
            if (_townDoors.Any(p => VenueDoor(p).DistanceTo(spot) < 31f)
                || _board?.DistanceTo(spot) < 28f || _reliefSite?.DistanceTo(spot) < 38f
                || _cityWorkSite?.DistanceTo(spot) < 36f || _tideStaff?.Foot.DistanceTo(spot) < 30f
                || _placed.Any(p => p.SpatialTree && BillboardFeet(p).DistanceTo(spot) < 29f)) continue;
            int cost = Math.Abs(x) + Math.Abs(y) + (at - centre).LengthSquared() / 12;
            // Prefer the open side towards the lens over the far side of a roof.
            for (int i = 2; i <= 4; ++i)
                if (!Free(at + new Vector2I(i - 1, i))) cost += 5;
            if (cost >= best || PathTo(entrance, front, streetsOnly: false).Count == 0) continue;
            chosen = at;
            best = cost;
        }
        if (chosen is not { } tile) return;
        _stall = TileCentre(tile);
        _stallStep = TileCentre(tile + Vector2I.Down);
        _blocked[Index(tile)] = true;
        _street[Index(tile)] = false;

        bool Free(Vector2I t) => t.X > 0 && t.Y > 0 && t.X < plan.Width - 1 && t.Y < plan.Height - 1
            && !_blocked[Index(t)] && _occupancy[Index(t)] == 0
            && plan[t.X,t.Y] is TownTile.Plaza or TownTile.Open or TownTile.Lane or TownTile.Road;

        bool ClearAround(Vector2I t)
        {
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
                if (!Free(t + new Vector2I(i, j))) return false;
            return true;
        }
    }

    private bool AtFoodStall => _serving && _stall.HasValue && CanOpenTownGuide
        && _walkPath.Count == 0 && _hero.DistanceSquaredTo(_atMeasure && _rice != null ? _rice.Stop : _stallStep) <= 64;

    private void FollowStallCompanion()
    {
        // A new errand can belong to the same person. Only accept the
        // walk advertised at the last draw, even on a slow frame.
        if (_shownStallCompanion is not { } shown || shown.Person.Path != shown.Route) return;
        if (!_atMeasure)
        {
            JoinStallCompanion(shown.Person);
            return;
        }
        // Ask once the grain has changed hands. The resident still chooses
        // a reachable door, just as when leaving without the traveller.
        if (!AcceptsWorldInput || !AtFoodStall || shown.Person != ReadyReceiver) return;
        if (!TryLeaveMeeting(shown.Person, rice: true))
        {
            _stallReceipt = Loc.IsEnglish ? "I need to wait here." : "여기서 좀 기다려야겠어요.";
            _receiptLeft = 1.4f;
            return;
        }
        TryFollowResident(shown.Person);
    }

    private Npc? ReadyReceiver => _atMeasure && !_watchStopped && WatchSpeaker is { Path.Count: 0 }
        && _rice is { Served: true, Neighbour: { Path.Count: 0 } neighbour } && neighbour.Position.DistanceTo(_hero) <= ChatReach
        && _receiptLeft <= 0f && _gateHost == null && _hostTrip is not { Path.Count: > 0 }
        && !BusyAtStop(neighbour) && CanWaitForVisitor(neighbour) && CanGiveLocalLead(neighbour)
        && (neighbour.Id < 0 ? IsRicePorter(neighbour) : CanAccompany(neighbour)) ? neighbour : null;

    private string MarketHallAction => _atMeasure
        ? Loc.IsEnglish ? "Shift+E  Food stall" : "Shift+E  먹거리 좌판"
        : Loc.IsEnglish ? "Shift+E  Market hall" : "Shift+E  장터 안으로";
    private static float StallWidth(string text) => PixelFont.Bold.GetStringSize(text, fontSize: UiTheme.JourneyDetailSize).X;

    private string? StallErrand(Npc person)
    {
        bool en = Loc.IsEnglish;
        if (CarriesRice(person)) return en ? "Rice" : "쌀 한 되";
        if (CarriesDishes(person))
        {
            if (BowlsGiven(person) == 2) return null;
            return en ? "Bowls" : _hostTrip?.Venue == null ? "그릇" : "배식";
        }
        if (person == _searchShift?.Person) return en ? "Searcher" : "수색꾼";
        if (person != RememberedWalker) return null;
        if (person.AfterWorkVenue == person.Trade) return en ? "Work" : "일터 복귀";
        if (Hour is >= 12f and < 13f) return en ? "Lunch" : "점심길";
        return en ? "Off duty" : "퇴근길";
    }

    private string StallCompanionLine(Npc guide)
    {
        string name = guide.Id < 0 ? FolkName(guide) : _run!.PersonName(guide.Id);
        string? errand = StallErrand(guide);
        string goal = StopPlace(guide, compact: true) is { } place ? $" → {place}" : "";
        string prefix = MarketHallAction + "    Ctrl+E  ";
        string WithName(string who) => prefix + (errand == null ? who : $"{who} · {errand}") + goal;
        string line = WithName(name);
        // Keep both choices on the same row as the rice walk. A long
        // romanised name must not push the destination onto the job below.
        if (StallWidth(line) <= 214f) return line;
        if (guide.Id >= 0 && _run!.World.CharacterById(guide.Id) is { } person)
        {
            line = WithName(LocalFolkName(person.GivenName, person.Culture));
            if (StallWidth(line) <= 214f) return line;
        }
        return prefix + (errand ?? (Loc.IsEnglish ? "Meet" : "만나기")) + goal;
    }

    private void RefreshStallStock()
    {
        if (_stall != null && _stockTick != _run!.World.Tick)
        {
            _stockTick = _run.World.Tick;
            _basket = StallFoodState();
        }
    }

    private void UpdateFoodStall(float delta)
    {
        ResolvePorterShift();
        RefreshStallStock();
        if (_serving && !AtFoodStall) _serving = _offerShown = false;
        if (_receiptLeft > 0) _receiptLeft -= delta;
        if (_parcelTime > 0) _parcelTime -= delta;
        UpdateStallQueue(_stall, _basket.Shortage, delta);
    }

    private bool WalkToFoodStall(bool withPorters = false)
    {
        if (_stall == null || !CanOpenTownGuide) return false;
        ClearWalk();
        WalkTo(withPorters && _rice != null ? _rice.Stop : _stallStep);
        if (_walkPath.Count == 0) return false;
        _walkingToStall = _walkingToPlaza = true;
        LightStreetWalk();
        return true;
    }

    private void FaceFoodStall(bool receiving = false)
    {
        _atMeasure = receiving && _rice != null;
        if (_stall is not { } at || _hero.DistanceSquaredTo(_atMeasure ? _rice!.Stop : _stallStep) > 64) return;
        if (_atMeasure) at = _rice!.Place;
        FaceHero(at - _hero);
        _serving = true;
        _offerShown = false;
        _shownStallCompanion = null;
        _receiptLeft = _parcelTime = 0;
    }

    private bool HitsStall(Vector2 screen) => _stall is { } at && CanOpenTownGuide &&
        (HitShiftSign(screen) || PorterPromptAt(screen) || AtFoodStall && TownActionBounds()?.HasPoint(screen) == true ||
            (SpatialActive ? _spatial!.HitsFoodStall(screen)
                : new Rect2(at - new Vector2(16, 23), new Vector2(32, 26)).HasPoint(ToWorld(screen))));

    private bool ClickStall(Vector2 screen)
    {
        if (!HitsStall(screen)) return false;
        if (!AtFoodStall)
        {
            if (PorterPromptAt(screen) && (_atDoor == _stallHall || _nearNpc != null) && _townActionCaption is { } box
                && screen.Y < box.Position.Y + box.Size.Y * box.Scale.Y * .5f)
                ActivateStreetAction(enter: false);
            else if (!WalkToFoodStall()) ReportGuideWalkFailure();
            return true;
        }
        if (TownActionBounds()?.HasPoint(screen) == true && _townActionCaption is { } panel && _townActionText is { } label)
        {
            // A receipt can wrap. Read the actual line under the pointer and
            // ignore the padding between actions, especially above the job.
            float y = (screen.Y - panel.Position.Y) / panel.Scale.Y - label.Position.Y;
            if (y < 0 || y >= label.Size.Y) return true;
            int line = label.GetLineCount() - 1;
            float edge = label.Size.Y;
            while (line >= 0)
            {
                edge -= label.GetLineHeight(line);
                if (y >= edge) break;
                edge -= label.GetThemeConstant("line_spacing");
                if (y >= edge) return true;
                --line;
            }
            if (line < 0) return true;
            int hallLine = label.GetLineCount() - (_porterOffer.HasValue ? 2 : 1);
            if (line > hallLine) AcceptPorterShift();
            else if (line == hallLine)
            {
                float x = (screen.X - panel.Position.X) / panel.Scale.X - label.Position.X;
                if ((!_atMeasure && _marketReturn != null) || (x >= 0 && x < StallWidth(MarketHallAction)))
                    OpenStallDestination();
                else if (_shownStallCompanion is { } shown && x >= StallWidth(MarketHallAction + "    ")
                    && x < StallWidth(shown.Line)) FollowStallCompanion();
            }
            else if (_atMeasure) MeetReceiver();
            else ServeFood();
        }
        else if (_atMeasure) OpenStallDestination();
        return true;
    }

    private void OpenStallDestination()
    {
        if (!_atMeasure) WalkIntoMarketHall();
        else if (_hero.DistanceSquaredTo(_stallStep) <= 64) FaceFoodStall();
        else WalkToFoodStall();
    }

    private void MeetReceiver()
    {
        if (_rice is not { } share || !AtFoodStall) return;
        var person = share.Neighbour;
        if (person.Position.DistanceTo(_hero) > ChatReach || person.Indoors) return;
        ClearWalk();
        SpeakToResident(person);
    }

    private float _marketFrame;

    private bool OnMarketWalk => AtFoodStall || MeasureFocus.HasValue
        || _walkingToPlaza && _walkPath.Count > 0 && (_walkingToStall || _joinedWatch && CarryGrain || _carryingToHall)
        || _hostTrip is { Rice: true, Walker: var host } && (StreetPartner == host
            || _nearNpc == host && !_moving && _walkPath.Count == 0 && WithinMeetingGap(host));

    // Keep the street bearing and the player's lens. Ease the coastal
    // panorama back towards the walkers, leaving space below the counter
    // for the same action that will open the conversation.
    private void FrameStreetMarket(TownSpatialView view, float delta)
    {
        if (_framedSpeaker != null)
        {
            _marketFrame = 0f;
            return;
        }
        bool follow = !Building && !_manualFocus && !view.CrossingThreshold && !TownSpatialView.SteadyCamera;
        bool market = OnMarketWalk;
        if (_marketFrame <= 0f && !(follow && market)) return;
        _marketFrame = follow ? Mathf.MoveToward(_marketFrame, market ? 1f : 0f, delta * 2.4f) : 0f;
        Vector2 centre = _camera + new Vector2(Width, Height) / (2f * _zoom);
        if (MeasureFocus is { } hands && _watchTrail?.Depot is { } depot && hands.DistanceTo(depot) < 54f)
            centre = centre.Lerp(depot, .23f);
        view.SetScreenAnchor(centre, new Vector2(Width * .5f, Height * .47f),
            Mathf.SmoothStep(0f, 1f, _marketFrame), continuous: true);
    }

    private void ShowFoodOffer()
    {
        string text;
        if (_receiptLeft > 0)
        {
            text = _stallReceipt;
            _offerShown = false;
        }
        else if (_atMeasure && _rice is { } share)
        {
            _offerShown = false;
            var person = share.Neighbour;
            text = person.Position.DistanceTo(_hero) <= ChatReach
                ? "E " + (person.Id < 0 ? FolkLabel(person) : _run!.PersonName(person.Id))
                : Loc.IsEnglish ? "Unloading grain" : "쌀 내리는 중";
        }
        else
        {
            text = StallOfferText();
            _offerShown = StallCanTrade;
            if (_offerShown) text = "E " + text;
        }
        string hall = MarketHallAction;
        _shownStallCompanion = null;
        if (_atMeasure)
        {
            if (ReadyReceiver is { } neighbour)
            {
                hall += Loc.IsEnglish ? "    Ctrl+E  Walk together" : "    Ctrl+E  함께 걷기";
                _shownStallCompanion = (neighbour, neighbour.Path, hall);
            }
        }
        else if (_marketReturn is { } back)
        {
            string goal = _run!.RegionName(back.To);
            hall = Loc.IsEnglish ? $"Shift+E  Back to the {goal} sign" : $"Shift+E  {goal} 이정표로 돌아가기";
        }
        else if (StallCompanion is { } guide)
        {
            hall = StallCompanionLine(guide);
            _shownStallCompanion = (guide, guide.Path, hall);
        }
        PlaceTownAction(text + "\n" + hall + PorterShiftLine(), ToView(_hero) + Vector2.Down * 10f, keyed: false, below: true);
    }

    private void ServeFood()
    {
        if (!_offerShown || _receiptLeft > 0 || !AtFoodStall) return;
        _offerShown = false;
        _stallReceipt = TakeStallOffer();
        _receiptLeft = 1.4f;
        _stockTick = -1;
    }

    private bool StallKey(InputEventKey key)
    {
        if (!key.Pressed || key.AltPressed || key.MetaPressed || key.CtrlPressed) return false;
        if (!AtFoodStall)
        {
            if (key.Keycode != Key.F || key.ShiftPressed || !AcceptsWorldInput || !CanOpenTownGuide
                || _walkPath.Count != 0 || !HasShiftOffer()) return false;
            if (!key.Echo && !WalkToFoodStall()) ReportGuideWalkFailure();
            return true;
        }
        if (key.Keycode == Key.Escape)
        {
            if (!key.Echo) ClearWalk();
            return true;
        }
        if (key.Keycode == Key.F && !key.ShiftPressed && _porterOffer.HasValue)
        {
            if (!key.Echo) AcceptPorterShift();
            return true;
        }
        if (key.Keycode is not (Key.Enter or Key.KpEnter or Key.E)) return false;
        if (key.Echo) return true;
        if (key.ShiftPressed) OpenStallDestination();
        else if (_atMeasure) MeetReceiver();
        else ServeFood();
        return true;
    }

    private void WalkIntoMarketHall(bool allowRoad = true)
    {
        if (allowRoad && _marketReturn is { } back)
        {
            if (!WalkOutToRoad(back)) { _marketReturn = null; ReportGuideWalkFailure(); }
            return;
        }
        if (_stallHall is not { } market) return;
        ClearWalk();
        _pendingDoor = market;
        WalkTo(VenueDoor(market));
        _walkingToPlaza = _walkPath.Count > 0;
        LightStreetWalk();
    }

    private void DrawFlatStall(Node2D canvas)
    {
        if (_stall is not { } feet) return;
        void Bar(float x, float y, int width, int height, string color) =>
            canvas.DrawRect(new Rect2(feet + new Vector2(x,y), new Vector2(width,height)), new Color(color));
        Bar(-14,-20,28,21,"#533028");
        Bar(-12,-15,24,10,"#2e2030");
        Bar(-15,-4,30,4,"#ac582a");
        Bar(-15,-4,30,1,"#f3c061");
        for (int i=0; i<6; i++)
        {
            if (i < _basket.Filled) Bar(-14 + i*5,-8,4,3,i%2 == 0 ? "#ffd87a" : "#dc6532");
            Bar(-14 + i*5,-6,4,2,"#bf8144");
        }
        Bar(-16,-20,32,5,"#156e72");
        for (int i=0; i<8; i++) Bar(-16+i*4,-17,4,4,i%2==0 ? "#2aa394" : "#198781");
        Bar(-15,-21,30,1,"#e8b96b");
        if (_basket.Shortage) Bar(-15,-14,3,9,"#ff4b25");
    }
}
