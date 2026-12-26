using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int SortieActionSize = 11;
    private (Army Army, int Tick, string Language)? _postedSortie;

    private Army? ReadySortie => ChoosingSortie && AtCrossroads && _guide == null && !_onTownRoad
        && _rallyWalk == null && GateCompany is { Raiding: false, Pursuing: < 0, Path.Count: 0 } army
        && !_run!.World.IsDazed(army) && _run.PendingArmyManeuver(army.Id) == null ? army : null;

    // A neighbouring town can still be reached faster via a different gate.
    // Only promise the branch that March will actually take, on a visible land leg.
    private bool DirectSortie(Exit exit, MarchTable routes)
    {
        var run = _run!;
        int to = exit.Region;
        return !exit.ToSea && routes.Previous[to] == _region
            && run.Explorer?.Regions[to] != RegionKnowledge.Unknown
            && run.World.WayBetween(_region, to) >= 0
            && ExitObstacle(run, run.Hero!, to) == null;
    }

    private void CheckSortieRoads()
    {
        if (ReadySortie is not { } army)
        {
            ClearCrossroads();
            return;
        }

        var key = (army, _run!.World.Tick, Loc.Language);
        if (_postedSortie != key)
        {
            if (_postedSortie?.Army != army || _postedSortie?.Language != Loc.Language) ClearCrossroads();
            _postedSortie = key;
            var routes = _run.World.MarchTable(army, _region);
            int from = ArmyRoad.ReturnFrom(_run.World, army);
            var previous = ReturnSign;
            ReturnSign = null;
            int count = 0;
            for (int i = 0; i < _exits.Count; i++)
            {
                Exit exit = _exits[i];
                if (!DirectSortie(exit, routes)) continue;
                // The camera reads the last painted bounds before the next
                // draw. Keep them while the same road owns the same shortcut.
                int slot = ++count;
                bool returning = exit.Region == from;
                var quarry = returning ? KnownPursuit(army, from) : null;
                string? report = SortieReport(exit.Region);
                if (slot <= _roadSigns.Count && _roadSigns[slot - 1] is { } old && old.Exit == exit
                    && returning == (old == previous) && old.Quarry == quarry && old.Report == report)
                {
                    if (returning) ReturnSign = old;
                    continue;
                }
                string title = _run.RegionName(exit.Region);
                string action = (slot <= 9 ? $"Alt+{slot}  " : "") + (Loc.IsEnglish ? "March" : "행군");
                float width = Mathf.Max(PixelFont.Title.GetStringSize(title, fontSize: UiTheme.JourneyPlaceSize).X,
                    PixelFont.Small.GetStringSize(action, fontSize: SortieActionSize).X);
                if (report != null)
                    width = Mathf.Max(width, PixelFont.Small.GetStringSize(report, fontSize: SortieActionSize).X);
                var sign = new RoadSign(exit, BranchLane(i))
                {
                    Title = title, Fare = action, Report = report, Size = new Vector2(16f + Mathf.Ceil(width), 35f),
                };
                if (returning)
                {
                    ReturnSign = sign;
                    SetReturnSign(sign, quarry);
                }
                if (report != null) sign.Size.Y += 14f;
                if (slot <= _roadSigns.Count) _roadSigns[slot - 1] = sign;
                else _roadSigns.Add(sign);
            }
            if (count < _roadSigns.Count) _roadSigns.RemoveRange(count, _roadSigns.Count - count);
        }
        _surveyRoads = _roadSigns.Count > 0;
        _pointedRoad = PointedSign(GetLocalMousePosition());
    }

    private RoadSign? FirstSortieSign => _postedSortie == null ? null
        : ReturnSign ?? MusterRoad ?? (_sortieCompany is { Faction: < 0, Employer: < 0, Outlaw: false }
            ? null : _roadSigns.Find(static sign => sign.Bounds.HasArea()));

    // A short branch can be entirely behind the clock or beyond the camera.
    // Keep the same board and shortcut near its bearing, without inventing
    // a post on the shared approach or on a different visible road.
    private void LocateSortieAtEdge(RoadSign sign, Vector2 hero, Rect2 notice)
    {
        var size = sign.Size / Scale;
        var start = new Vector2(6, FieldHeaderHeight + 4);
        var end = new Vector2(Width - 6, Height - 12) - size;
        var bearing = FieldScreenDirection((sign.Exit.Point - _gate).Normalized()).Normalized();
        var preferred = (hero + bearing * Width - size * .5f).Clamp(start, end);
        float best = float.PositiveInfinity;
        Rect2 chosen = default;
        for (float y = start.Y; y <= end.Y; y += 9f)
        for (float x = start.X; x <= end.X; x += 12f)
        {
            var position = new Vector2(x, y);
            float distance = preferred.DistanceSquaredTo(position);
            if (distance >= best) continue;
            var rect = new Rect2((position * Scale).Round() / Scale, size);
            var safe = rect.Grow(5f);
            if (safe.Grow(18f).HasPoint(hero) || FieldActionOverlaps(safe)
                || _captionClockBounds.Intersects(safe) || notice.Intersects(safe)
                || LandmarkLabelCrowded(safe) || _rallyHit.Intersects(safe)
                || CrowdsAnotherSign(safe, Vector2.Zero) || SwallowOverlaps(safe)) continue;
            best = distance;
            chosen = rect;
        }
        sign.AtEdge = true;
        sign.Foot = Vector2.Zero;
        sign.Bounds = chosen;
    }

    // The same lane carries the departing files and the lights on the ground.
    private Vector2[]? DepartingLane()
    {
        if (_departingFlag is not { } flag || _gateLane is not { } lane || !AtCrossroads
            || _guide != null || _rallyWalk != null || _postcardFrame || OnContact
            || _departureSample?.Road != _roads.FirstOrDefault()
            || (uint)lane.Branch >= (uint)_exits.Count || _exits[lane.Branch].Region != flag.Army.EdgeTo
            || flag.Army.EdgeFrom != _region || flag.Army.State != ArmyState.Marching
            || _run is not { } run || run.Explorer?.Regions[flag.Army.EdgeTo] == RegionKnowledge.Unknown
            || GateCompany is not { Raiding: false } own || !run.Commands(own)) return null;
        if (run.PendingArmyManeuver(own.Id) is { } order)
            return order.Kind == SavedArmyManeuverKind.Pursue && order.Target == flag.Army.Id ? lane.Lane : null;
        return own.Pursuing == flag.Army.Id || own.Pursuing < 0 && own.Path.Count == 0 ? lane.Lane : null;
    }

    private void TakeSortieRoad(Army posted, RoadSign sign)
    {
        if (ReadySortie != posted || !sign.Bounds.HasArea() || !_exits.Contains(sign.Exit)
            || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)) return;
        if (!DirectSortie(sign.Exit, _run!.World.MarchTable(posted, _region)))
        {
            ClearCrossroads();
            Toast(Loc.T("선택한 부대는 지금 행군할 수 없습니다."));
            return;
        }
        ClearCrossroads();
        MarchFromGate(posted, sign.Exit.Region);
    }

    private bool ProtectRoadCompany => _postedSortie != null || _departingFlag != null
        || _guide is { Returning: true, Directions.Sortie: { } id } && _musterFlag is { } flag
            && id == flag.Army.Id && _gateFileSample is { HomeFrom: not null };

    // Protect both the soldiers and the existing clickable barracks standard.
    // The camera can turn or zoom while the order is being chosen.
    private void ReserveSortieRanks()
    {
        void Reserve(Vector2 feet, Vector2 offset, Vector2 size)
        {
            var corner = offset - size / 2;
            if (SpatialActive)
            {
                var top = _spatial!.StandardCentre(feet, corner);
                _regionalPlaques.Add(new Rect2(top, _spatial.StandardCentre(feet, corner + size) - top));
            }
            else _regionalPlaques.Add(new Rect2(feet - _camera + corner, size));
        }

        void Soldier(Vector2 feet) => Reserve(feet, PersonSpriteOffset * PersonScale, Vector2.One * PersonSize);
        Soldier(_hero);
        if (_musterFlag is { } flag) Reserve(flag.Feet, FlagOffset(flag.Side), new Vector2(23, 26));
        // The sign stands beside the turning guard. Reserve their actual
        // feet instead of the empty places at the other end of the road.
        if (_gateFileSample is { HomeFrom: not null } sample && sample.Path == _guide?.Lane)
        {
            int guards = 0;
            for (int i = 0; i < _musterFeet.Count && guards < SignEscort; ++i)
            {
                if ((sample.Present & (1 << i)) == 0) continue;
                Soldier(_gateFiles[i].Feet);
                ++guards;
            }
            if (_postedSortie == null && _departingFlag == null) return;
        }
        Soldier(_gate + new Vector2(-16, 20));
        Soldier(_gate + new Vector2(16, 20));
        foreach (Vector2 foot in _musterFeet) Soldier(foot);
        if (_departingFlag is { } leaving)
        {
            Reserve(leaving.Feet, FlagOffset(leaving.Side), new Vector2(23, 26));
            foreach (var file in _leavingFiles) Soldier(file.Feet);
        }
        if (!_postKey.OnWay && _postKey.Region == _region && _run is { ViewFaction: >= 0 } run
            && run.World.Regions[_region].Owner == run.ViewFaction)
            foreach (var post in _posts)
                if (post?.Fire is { } pit) Reserve(pit, Vector2.Up * 9f, new Vector2(16, 24));
        Rect2 rack = RackSignBounds();
        if (rack.HasArea()) _regionalPlaques.Add(rack);
    }

    private bool SortiePostCrowded(Vector2 anchor, Rect2 notice)
    {
        var post = new Rect2(anchor - Vector2.One * 5, Vector2.One * 10);
        return _captionClockBounds.Intersects(post) || FieldActionOverlaps(post)
            || notice.Intersects(post) || LandmarkLabelCrowded(post);
    }

    // Fan out below the lane, away from the roofline. The small arrow stays
    // on the actual road and shares the board's order.
    private static Vector2 SortieShoulder(int option, Vector2 size)
    {
        int column = option % 3;
        int step = (column + 1) / 2 * (column % 2 == 0 ? 1 : -1);
        return new Vector2(step * 32f - size.X / 2, 16f + option / 3 * 14f);
    }

    private bool ClearSortieStem(Vector2 anchor, Rect2 board, Rect2 notice)
    {
        Vector2 stem = anchor.Clamp(board.Position, board.End);
        int steps = Mathf.CeilToInt(anchor.DistanceTo(stem) / 4f);
        for (int i = 1; i < steps; i++)
        {
            Vector2 point = anchor.Lerp(stem, i / (float)steps);
            var line = new Rect2(point - Vector2.One * 2, Vector2.One * 4);
            if (FieldActionOverlaps(line) || notice.Intersects(line) || LandmarkLabelCrowded(line)
                || _captionClockBounds.Intersects(line) || CrowdsAnotherSign(line, point)) return false;
        }
        return true;
    }

    // Two hand-stepped arrowheads cover all eight directions without
    // rotating the individual pixels off the grid.
    private void DrawSortieArrow(Vector2 anchor, Vector2 outward, Color brass)
    {
        int octant = Mathf.RoundToInt(outward.Angle() * 4f / Mathf.Pi) & 7;
        DrawSetTransform(anchor.Round(), (octant / 2) * Mathf.Pi / 2f, Vector2.One);
        DrawCircle(Vector2.Zero, 5.2f, UiPalette.Void);
        if ((octant & 1) == 0)
        {
            DrawRect(new Rect2(-3, -1, 6, 2), brass);
            for (int i = 0; i < 4; i++)
            {
                DrawRect(new Rect2(i - 1, i - 4, 2, 1), brass);
                DrawRect(new Rect2(i - 1, 3 - i, 2, 1), brass);
            }
        }
        else
        {
            DrawRect(new Rect2(-2, 1, 5, 2), brass);
            DrawRect(new Rect2(1, -2, 2, 5), brass);
            for (int i = -3; i < 1; i++) DrawRect(new Rect2(i, i, 2, 2), brass);
        }
        DrawSetTransform(Vector2.Zero);
    }
}
