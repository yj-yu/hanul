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

    internal bool CanOpenTownGuide => Active && !Inside && !Building && !InnOpen && !Chatting;

    private void BuildTownGuide()
    {
        string title = Loc.T("마을 길잡이");
        float width = Mathf.Ceil(PixelFont.Bold.GetStringSize(title, fontSize: PixelFont.SmallSize).X) + 16f;
        _townGuideButton = Widgets.Button(title, Vector2.Zero, new Vector2(width, HeaderHeight), small: true, padding: 2);
        _townGuideButton.TooltipText = $"{title}  [{Hotkeys.Caption(TownGuideCommand)}]";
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
        if (_plan is { } plan)
        {
            destinations.Add(new DoorChoice(Loc.T("마을 광장"), null,
                () => WalkToGuidedPoint(new Vector2I(plan.CenterX, plan.CenterY))));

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
        if (destinations.Count == 0)
        {
            return (title, Loc.T("안내할 마을 시설이 없다."), Array.Empty<DoorChoice>());
        }

        int pages = (destinations.Count + TownGuidePageSize - 1) / TownGuidePageSize;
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
        return (title, body, choices);
    }

    private static Vector2 VenueDoor(Placed place)
    {
        var door = place.Door!.Value;
        return TileCentre(new Vector2I(door.X, door.Y));
    }

    private void WalkToGuidedDoor(Placed venue)
    {
        if (!CanOpenTownGuide || !_placed.Contains(venue))
        {
            return;
        }
        ClearWalk();
        _pendingDoor = venue;
        WalkTo(VenueDoor(venue));
        ReportGuideWalkFailure();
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
