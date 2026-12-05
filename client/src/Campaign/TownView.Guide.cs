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
        Placed[] venues = _townDoors.Where(place => place.Venue is not null)
            .OrderBy(place => _hero.DistanceSquaredTo(VenueDoor(place)))
            .GroupBy(place => place.Venue)
            .Select(group => group.First())
            .ToArray();
        if (venues.Length == 0)
        {
            return (title, Loc.T("안내할 마을 시설이 없다."), Array.Empty<DoorChoice>());
        }

        int pages = (venues.Length + TownGuidePageSize - 1) / TownGuidePageSize;
        _townGuidePage = Math.Clamp(_townGuidePage, 0, pages - 1);
        string town = _run!.RegionName(_region);
        string body = pages == 1 ? town : $"{town}, {_townGuidePage + 1}/{pages}";
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        foreach (Placed venue in venues.Skip(_townGuidePage * TownGuidePageSize).Take(TownGuidePageSize))
        {
            choices.Add(new DoorChoice(venue.Name ?? LifeText.Venue(venue.Venue!), null, () => WalkToGuidedDoor(venue)));
        }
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
        if (_walkPath.Count == 0)
        {
            Card.Open(TownGuideChoices);
            Card.Notice(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
        }
    }
}
