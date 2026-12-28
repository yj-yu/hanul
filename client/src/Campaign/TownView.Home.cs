using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly List<Placed> _townDoors = new();
    private Placed? _homeDoor;
    private bool _hasHomeHere;
    private string? _homeSign;

    private string? TownDoorName(Placed placed) => placed == _homeDoor ? _homeSign : placed.Name;

    private bool HeroHasHomeHere() => _run?.Hero is { } hero && _run.World.HomeOf(hero) == _region;

    private void RefreshHomeDoor(bool layoutChanged = false)
    {
        bool own = HeroHasHomeHere();
        if (!layoutChanged && own == _hasHomeHere)
        {
            return;
        }

        _hasHomeHere = own;
        _homeDoor = null;
        if (!own)
        {
            RefreshTownDoors();
            return;
        }

        _homeSign = Loc.T("내 집");
        foreach (Placed placed in _placed)
        {
            if (placed.Lot is not { } lot || placed.Venue is not null || placed.Door is not { } door
                || _defs[lot.Structure].Shape is not (StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion)
                || !_plan!.InBounds(door.X, door.Y) || !_street[door.Y * _plan.Width + door.X])
            {
                continue;
            }

            if (_homeDoor?.Lot is not { } selected || lot.Id < selected.Id)
            {
                _homeDoor = placed;
            }
        }
        RefreshTownDoors();
    }

    private void RefreshTownDoors()
    {
        _townDoors.Clear();
        foreach (Placed placed in _placed)
        {
            if (placed.Door is not null && (placed.Venue is not null || placed == _homeDoor))
            {
                _townDoors.Add(placed);
            }
        }
    }

    private bool InsideHome => _inside is { Venue: null };

    private void OpenHomeDoor(Placed home)
    {
        ClearWalk();
        if (_spatialDetails is not null) EnterInterior(home);
        else Card.Open(HomeDoorChoices);
    }

    private (string Title, string Body, IReadOnlyList<DoorChoice> Choices) HomeDoorChoices()
    {
        string title = Loc.T("내 집");
        if (_run?.Hero is not { } hero || !HeroHasHomeHere() || _run.World.LocationOf(hero) != _region)
        {
            return (title, Loc.T("지금 이곳에서는 집을 쓸 수 없다."), Array.Empty<DoorChoice>());
        }

        CampaignWorld world = _run.World;
        Span<int> guests = stackalloc int[2];
        int count = world.FamilyAtHome(hero, guests);
        string family = count switch
        {
            0 => Loc.T("지금 함께 저녁을 보낼 식구는 없다."),
            1 => Loc.F("함께 저녁을 보낼 식구, {0}", _run.PersonName(guests[0])),
            2 => Loc.F("함께 저녁을 보낼 식구, {0}, {1}", _run.PersonName(guests[0]), _run.PersonName(guests[1])),
            _ => Loc.F("함께 저녁을 보낼 식구, {0}, {1} 외 {2}명", _run.PersonName(guests[0]), _run.PersonName(guests[1]), count - 2),
        };

        string body = Loc.F("{0}\n잠자리는 무료다. 식구와 함께 쉬면 사이가 가까워지고 시름이 줄어든다.", family);
        var terms = _run.QuoteInn(hero, _region);
        string? obstacle = _run.InnObstacle(hero, _region, InnOrder.Sleep);
        var rest = new DoorChoice(Loc.F("집에서 쉰다, {0}시간", CampaignWorld.NightHours),
            obstacle is null ? null : LifeText.Obstacle(obstacle), () => OrderFromKeeper(InnOrder.Sleep, terms),
            family, KeepOpen: true);
        if (InsideHome) body = Loc.IsEnglish ? "You can sleep here for free." : "집에서는 방값 없이 쉴 수 있다.";
        return (title, body, new[] { rest });
    }
}
