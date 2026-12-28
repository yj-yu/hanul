using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const string TownGuideCommand = "hero.town_guide";
    private const int TownGuidePageSize = DoorCard.MaxChoices - 2;
    private Button? _townGuideButton;
    private int _townGuidePage;
    private bool _walkingToPlaza;

    internal bool CanOpenTownGuide => Active && !Inside && !Building && !InnOpen && !Chatting && !RestingInTown;

    private void BuildTownGuide()
    {
        string title = Loc.T("마을 길잡이");
        float width = Mathf.Ceil(PixelFont.Bold.GetStringSize(title, fontSize: PixelFont.SmallSize).X) + 16f;
        _townGuideButton = Widgets.Button(title, Vector2.Zero, new Vector2(width, HeaderHeight), small: true, padding: 2);
        _townGuideButton.TooltipText = $"{title}  [{Hotkeys.Caption(TownGuideCommand)}]\n" +
            Loc.T("Alt를 누르고 있으면 건물 이름과 거리의 제안이 보인다.");
        _townGuideButton.Pressed += () => HotkeyButtons.Press(TownGuideCommand);
        _townGuideButton.Hide();
        _townHeader!.AddChild(_townGuideButton);
    }

    private void PlaceTownGuide()
    {
        if (_townGuideButton is not { } guide)
        {
            return;
        }

        bool show = CanOpenTownGuide;
        Vector2 position = new(Mathf.Floor(_headerRight * Scale.X) - guide.Size.X - 5f, 1f);
        if (guide.Visible != show || guide.Position != position)
        {
            guide.Visible = show;
            guide.Position = position;
            FitTownHeader();
        }
    }

    private bool HandleTownGuideKey(InputEventKey key)
    {
        if (!CanOpenTownGuide || Hotkeys.Match(key, HotkeyScope.HeroMap) != TownGuideCommand)
        {
            return false;
        }
        OpenTownGuide();
        return true;
    }

    internal void OpenTownGuide()
    {
        ClearWalk();
        _townGuidePage = 0;
        Card.Open(TownGuideChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) TownGuideChoices()
    {
        string title = Loc.T("마을 길잡이");
        var destinations = new List<DoorChoice>();
        if (_run?.CurrentMissionTrail() is { } trail && trail.From == _region)
            destinations.Add(ResumeMission(trail));
        if (_plan is { } plan)
        {
            destinations.Add(new DoorChoice(Loc.T("마을 광장"), null, WalkToPlaza));
            if (WatchCall() is { } watch) destinations.Add(watch);

            var east = new Vector2I(plan.Width - 2, -1);
            for (int y = 1; y < plan.Height - 1; y++)
            {
                var point = new Vector2I(east.X, y);
                if (IsTownExit(point) && !BlockedAt(TileCentre(point))
                    && (east.Y < 0 || Math.Abs(y - plan.CenterY) < Math.Abs(east.Y - plan.CenterY)))
                {
                    east = point;
                }
            }
            if (east.Y >= 0)
            {
                destinations.Add(new DoorChoice(Loc.T("동쪽 마을길"), null, () => WalkToGuidedPoint(east)));
            }
        }
        if (_cityWorkNotice is not null && _cityWorkSite is not null)
        {
            destinations.Add(new DoorChoice(Loc.T("공사 현장"), null, WalkToGuidedWork));
        }
        foreach (Placed venue in _townDoors.Where(place => place.Venue is not null)
            .OrderBy(place => _hero.DistanceSquaredTo(VenueDoor(place)))
            .GroupBy(place => place.Venue)
            .Select(group => group.First()))
        {
            destinations.Add(new DoorChoice(venue.Name ?? LifeText.Venue(venue.Venue!), null, () => WalkToGuidedDoor(venue)));
        }
        var home = _homeDoor is { } door && HeroHasHomeHere() && _townDoors.Contains(door) ? door : null;
        if (destinations.Count == 0 && home == null)
        {
            return (title, Loc.T("안내할 마을 시설이 없다."), Array.Empty<DoorChoice>());
        }

        int pages = Math.Max(1, (destinations.Count + TownGuidePageSize - 1) / TownGuidePageSize);
        _townGuidePage = Math.Clamp(_townGuidePage, 0, pages - 1);
        string town = _run!.RegionName(_region);
        string body = pages == 1 ? town : $"{town}, {_townGuidePage + 1}/{pages}";
        int first = _townGuidePage * TownGuidePageSize;
        var choices = destinations.GetRange(first, Math.Min(TownGuidePageSize, destinations.Count - first));
        if (_townGuidePage > 0)
        {
            choices.Add(new DoorChoice(Loc.T("이전 쪽"), null, () => _townGuidePage--, KeepOpen: true));
        }
        if (_townGuidePage + 1 < pages)
        {
            choices.Add(new DoorChoice(Loc.T("다음 쪽"), null, () => _townGuidePage++, KeepOpen: true));
        }
        // The first page has no Previous button. Its spare slot lets us go
        // home without another page or renumbering any existing shortcuts.
        if (_townGuidePage == 0 && home != null)
            choices.Add(new DoorChoice(Loc.T("내 집"), null, () => WalkToGuidedDoor(home)));
        return (title, body, choices);
    }

    private static Vector2 VenueDoor(Placed place)
    {
        var door = place.Door!.Value;
        return TileCentre(new Vector2I(door.X, door.Y));
    }

    // A surveyed roof identifies one door even in a street with two inns.
    // A rebuilt or blocked door falls back to the ordinary venue guide.
    private bool WalkInFromGate(string venue, bool meetKeeper)
    {
        if (!CanOpenTownGuide) return false;
        if (venue == "market" && GateField?.GateDestinationWorker is int hand && WalkToGrainCrew(hand))
            return true;
        if (GateField?.GateDestinationLot is { } lot
            && _townDoors.Find(place => place.Venue == venue && ReferenceEquals(place.Lot, lot)) is { } selected
            && TryGuidedDoor(selected, useFoodStall: false)) return true;
        foreach (Placed place in _townDoors)
        {
            if (place.Venue != venue || !TryGuidedDoor(place)) continue;
            _meetInstructor = meetKeeper && venue is "yard" or "school";
            return true;
        }
        return false;
    }

    private void WalkToGuidedDoor(Placed venue, bool useFoodStall = true)
    {
        if (!CanOpenTownGuide || !_placed.Contains(venue)) return;
        bool keeper = (_pendingDoor == venue && _meetInstructor) || (_detour == venue && _detourKeeper);
        bool sameDoor = _pendingDoor == venue || _detour == venue;
        var post = sameDoor ? _barracksWalk : null;
        int? speaker = sameDoor && _newsDoor == venue ? _newsSpeaker : null;
        if (!TryGuidedDoor(venue, useFoodStall: useFoodStall && speaker == null)) ReportGuideWalkFailure();
        else
        {
            _barracksWalk = post;
            if (speaker != null) { _newsDoor = venue; _newsSpeaker = speaker; }
            _meetInstructor = keeper && _pendingDoor == venue;
        }
    }

    private bool TryGuidedDoor(Placed venue, bool useFoodStall = true)
    {
        ClearWalk();
        if (useFoodStall && venue == _stallHall && WalkToFoodStall()) return true;
        if (!PlanDoorWalk(venue)) return false;
        _pendingDoor = venue;
        _walkingToPlaza = true;
        LightStreetWalk();
        if (venue.Venue == "barracks") CallGateGuide(venue);
        return true;
    }

    private void WalkToPlaza()
    {
        if (_plan is not { } plan || !CanOpenTownGuide) return;
        ClearWalk();
        var centre = new Vector2I(plan.CenterX, plan.CenterY);
        if (_blocked[Index(centre)]) centre = NearestStreet(centre);
        if (TileOf(_hero) == centre) return;
        var street = PathTo(TileOf(_hero), centre);
        if (street.Count == 0 || street.Any(tile => _blocked[Index(tile)])) WalkTo(TileCentre(centre));
        else foreach (var tile in street) _walkPath.Add(TileCentre(tile));
        _walkingToPlaza = _walkPath.Count > 0;
        if (_walkingToPlaza) LightStreetWalk();
        if (!_walkingToPlaza && _run!.WalkThroughGate == null) ReportGuideWalkFailure();
    }

    private void WalkToGuidedPoint(Vector2I tile)
    {
        if (!CanOpenTownGuide)
        {
            return;
        }

        ClearWalk();
        WalkTo(TileCentre(tile));
        ReportGuideWalkFailure();
    }

    private void WalkToGuidedWork()
    {
        if (!CanOpenTownGuide)
        {
            return;
        }

        bool nearby = NearbyCityWork() is not null;
        ClearWalk();
        WalkToCityWork();
        if (!nearby)
        {
            ReportGuideWalkFailure();
        }
    }

    private void ReportGuideWalkFailure()
    {
        if (_walkPath.Count == 0)
        {
            Card.Open(TownGuideChoices);
            Card.Notice(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
        }
    }
}
