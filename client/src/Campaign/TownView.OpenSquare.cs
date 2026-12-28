using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Vector2? _courtBoard;
    private bool _openSquare;
    private float _courtAngle;
    private readonly List<(Vector2 At, Vector2 Ahead)> _toBoard = new(), _toStall = new();

    // Only a deliberate click through a doorway starts this kind of walk.
    // Leave work shifts, hauling and ordinary street errands untouched.
    private enum SquareStop { None, Board, Stall }
    private SquareStop _streetSquare;
    private SquareStop SquareWalk => !Inside ? _streetSquare : _exitCrossing.Board
        ? SquareStop.Board : _exitCrossing.Stall ? SquareStop.Stall : SquareStop.None;

    private Vector2? SquareDestination(SquareStop stop) => stop switch
    {
        SquareStop.Board when !Inside || _courtBoard.HasValue => _board,
        SquareStop.Stall when !Inside || _laneStall.HasValue => _stall,
        _ => null
    };

    private void WalkOnSquare(SquareStop stop)
    {
        if (!CanOpenTownGuide || SquareDestination(stop) is not { } at) return;
        if (stop == SquareStop.Board) WalkToBoard(at);
        else if (!WalkToFoodStall()) return;
        if (_walkPath.Count > 0) _streetSquare = stop;
    }

    private static string SquareName(SquareStop stop) => stop == SquareStop.Board
        ? Loc.IsEnglish ? "Notice board" : "방(榜)"
        : Loc.IsEnglish ? "Food stall" : "먹거리 노점";

    private void ShowSquareWalk()
    {
        string name = SquareName(SquareWalk);
        ShowTownAction(Loc.IsEnglish ? $"E Stop  ·  {name}" : $"E 멈춤  ·  {name}",
            ToView(_hero) + Vector2.Down * 10f, below: true);
    }

    // The first three rows in front of an open door belong to the same
    // square. Keep people and their work on the same side of one another.
    // Leave the market hall's dedicated porter route alone.
    private void SurveySquare(Placed host, Vector2I door, Vector2 normal)
    {
        _courtAngle = Mathf.Atan2(normal.X, normal.Y);
        _toBoard.Clear();
        _toStall.Clear();
        if (host == _stallHall) return;
        if (_board is { } board && ProjectSquare(board, out var post)
            && NearRoute(board + Vector2.Down * 6f, _toBoard)) _courtBoard = post;
        if (_stall is { } stall && ProjectSquare(stall, out var booth)
            && NearRoute(_stallStep, _toStall)) _laneStall = booth;
        _openSquare = _courtBoard.HasValue || _laneStall.HasValue;

        bool NearRoute(Vector2 destination, List<(Vector2 At, Vector2 Ahead)> paving)
        {
            Vector2I tile = TileOf(destination);
            var path = PathTo(door, tile, streetsOnly: false);
            if (path.Count == 0 && tile != door || path.Count > 9 || path.Exists(IsTownExit)) return false;

            // Match TraceWalk. Never lead the player through a hidden wall
            // or advertise a turn that would leave the visible yard.
            var points = new Vector2[path.Count + 1];
            points[0] = TownSpatialView.ProjectCourt(RoomExitPoint, 0, 0, normal.X != 0);
            for (int i = 0; i < path.Count; i++)
            {
                var offset = (i == path.Count - 1 ? destination : TileCentre(path[i])) - TileCentre(door);
                float x = offset.Dot(normal.Orthogonal()), y = offset.Dot(normal);
                if (y < 0f || y > 5f * Tile || Mathf.Abs(x) > Tile * 6f) return false;
                points[i + 1] = TownSpatialView.ProjectCourt(RoomExitPoint, x, y, normal.X != 0);
            }
            TownSpatialView.PlacePavers(points, paving);
            return true;
        }
    }

    private bool ProjectSquare(Vector2 outside, out Vector2 inRoom)
    {
        inRoom = default;
        if (_inside is not { Door: { } door } host) return false;
        var forward = DoorOutward(host);
        Vector2 offset = outside - TileCentre(door);
        float x = offset.Dot(forward.Orthogonal());
        float y = offset.Dot(forward);
        if (y < 0 || y > Tile * 3.8f || Mathf.Abs(x) > Tile * 5.5f) return false;
        // The centre of the landing is reserved for the visitor. It is
        // also where a returning worker enters or drops a bowl.
        if (Mathf.Abs(x) < Tile && y < Tile * 1.5f) return false;
        inRoom = TownSpatialView.ProjectCourt(RoomExitPoint, x, y, forward.X != 0);
        return true;
    }

    private void ShowSquareThroughDoor(TownSpatialView view)
    {
        if (_laneStall.HasValue) RefreshStallStock();
        view.ShowFoodStall(_laneStall, _basket.Filled, _basket.Shortage, cargo: MarketDisplay,
            raised: _openSquare && _watchTrail is { Report: { Won: true, Grain: > 0 } });
        if (_courtBoard.HasValue) ShowBoard(view, view.BeyondDoor.Moon);
        else view.ShowStreetBoard(null, false, 0f);
        if (_openSquare) view.FaceSquare(_courtAngle, _spatial);
    }
}
