using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int ColumnLimit = 18;
    private readonly (bool Left, bool Rear)[] _columnFacing = new (bool, bool)[ColumnLimit];
    private static ImageTexture? _columnPole;
    private (Army Army, int General, int Day, ImageTexture Cloth)? _columnColours;
    private (int Faction, int Employer, bool Outlaw) _columnService, _opposingService;

    // At night the files walk by lamplight. Keep the warm tones of dawn and
    // dusk intact instead of applying a constant white boost to every coat.
    private static Color ColumnLight(Color tint) =>
        tint.Lerp(new Color(1.13f, 1.04f, .97f), Mathf.SmoothStep(.01f, .14f, tint.B - tint.R));

    private void StageColumn(TownSpatialView spatial, Color tint) => DrawColumn(spatial, tint, null);

    private void OrderColumn(List<(float Y, Action Draw)> order)
    {
        if (!SpatialActive) DrawColumn(null, Colors.White, order);
    }

    // Keep the same places from the square on to the road. A larger road
    // company may show extra files when the full detail budget is available.
    private static int ColumnPlaces(int full) =>
        Math.Min(full, Math.Clamp((full + 11) / 12, GatePlaces, GameOptions.LowGraphics ? GatePlaces : ColumnLimit));

    private static int ColumnCount(Army army) =>
        CompanyRanks.Fill(army, stackalloc int[ColumnPlaces(army.FullStrength)]);

    private static int ScoutCount(int count) => Math.Min(4, (count + 2) / 3);

    private static int ForwardScouts(float gap) =>
        Math.Clamp(1 + Mathf.FloorToInt((gap - ScoutOffset - 28f) / FileSpacing), 0, 4);

    private void DrawColumn(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        bool marching = OnWay;
        bool filing = OnGateMarch;
        _musterFlag = null;
        _departingFlag = null;
        DrawGateWatch(view, tint, order);
        var army = marching || filing ? MarchArmy : GateArmy();
        if (_rankLines != null && view != null) _rankLines.Visible = !marching && army is { Strength: > 0 };
        if (army is null || _run is null || _sprites is null
            || marching && (army.AtSea || _sea || _roadDistance.Length < 2)) return;

        // Sample the surviving roster in muster order, including hired troops. No
        // per-soldier objects are created in the world. Both views use the same feet.
        int strength = army.Strength;
        if (strength <= 0) return;
        int places = marching ? ColumnPlaces(army.FullStrength) : PlaceMuster(army.FullStrength);
        Span<int> ranks = stackalloc int[places];
        int present = CompanyRanks.Fill(army, ranks);
        if (present == 0) return;
        int count = marching ? present : places;
        if (!marching)
        {
            if (view == null) DrawFlatMusterLines(count);
            else if (_rankLines == null || count != _lineCount)
            {
                _rankLines?.QueueFree();
                _rankLines = view.AddMusterLines(_musterFeet, count);
                _lineCount = count;
            }
        }
        int van = ScoutCount(present);
        float travelled = marching ? RoadDistance(MarchProgress) : filing ? GateDistance : 0f;
        Color light = ColumnLight(tint);
        if (filing)
        {
            Army? quarry = _march is { } leg ? GateQuarry(leg) : null;
            float front = quarry != null ? GateQuarryDistance(quarry, out _) : 0f;
            if (quarry != null)
            {
                // Leave room for the same standard the road column will follow.
                float gap = (front - travelled) / GateFileScale(travelled);
                van = Math.Min(van, ForwardScouts(gap));
            }
            if (ReturnEscort && ReturnLane is { } lane) RejoinGateFiles(ranks, van, travelled, lane);
            else PlaceGateFiles(ranks, van, travelled);
            if (quarry != null && PlaceQuarryFiles(quarry, front, van, ranks))
                DrawRoster(quarry, quarry.Strength, _leavingFiles.Count, 0, DepartureDistance(quarry),
                    light, view, order, opposing: true, departing: true);
        }
        else if (marching && ContactEnemy is { IsAlive: true } rival)
        {
            int enemyStrength = rival.Strength;
            var meeting = MeetingFiles(van, travelled, enemyStrength);
            van = meeting.Scouts;
            if (meeting.Count > 0)
                DrawRoster(rival, enemyStrength, meeting.Count, 0, meeting.First, light, view, order, opposing: true);
        }
        else if (marching && NearbyColumn() is { } ahead)
        {
            van = Math.Min(van, ahead.Scouts);
            if (ahead.Separating)
            {
                float room = travelled - ahead.Front - (ahead.Files - 1) * FileSpacing;
                while (count > van && FileGap(count - van - 1) + MeetingGap > room) count--;
            }
            if (ahead.Behind) count = Math.Min(count, van + RearFiles);
            // Oncoming files keep the contact formation and its standard bearer.
            DrawRoster(ahead.Company, ahead.Company.Strength, ahead.Files, 0, ahead.Front,
                light, view, order, opposing: true, leading: !ahead.Approaching && !ahead.Separating, column: ahead);
        }
        else if (!marching && GateOpposition(army) is { } besieger)
        {
            int facing = Math.Min(besieger.Strength, Math.Min(_siegeFeet.Count, GameOptions.LowGraphics ? 4 : OpposingLimit));
            if (facing > 0)
                DrawRoster(besieger, besieger.Strength, facing, 0, 0, light, view, order, opposing: true);
        }
        else if (DepartingColumn(army) is { } leaving)
        {
            DrawRoster(leaving, leaving.Strength, _leavingFiles.Count, 0, DepartureDistance(leaving),
                light, view, order, opposing: true, departing: true);
        }
        bool escort = !marching && !filing && SortieProgress == null && GateContact == null
            && _guide is { Lane.Length: > 1, Directions.Sortie: { } id } && id == army.Id;
        if (escort)
        {
            var lane = _guide!.Lane;
            travelled = LaneStation(lane, _hero, out float post);
            // A stop leaves the bird and guard on this road. A detour to
            // the archive or a different company uses the regular ranks.
            bool home = _guide is { Returning: true, Watcher: < 0, ReturnCourse: null }
                && army.State == ArmyState.Idle && _run.Commands(army)
                && _run.PendingArmyManeuver(army.Id) == null
                && _hero.DistanceSquaredTo(ApproachLane(lane, travelled, out _)) <= Reach * Reach;
            PlaceGateFiles(ranks, 0, travelled, lane, home ? post : null);
        }
        DrawRoster(army, strength, count, van, travelled, light, view, order, opposing: false, ranks: ranks, escort: escort);
    }

    private void DrawRoster(Army army, int strength, int count, int van, float travelled,
        Color light, TownSpatialView? view, List<(float Y, Action Draw)>? order, bool opposing, bool leading = false,
        bool departing = false, ReadOnlySpan<int> ranks = default, RoadColumn column = default, bool escort = false)
    {
        if (count <= 0 || _run == null || _sprites == null) return;
        bool marching = OnWay;
        bool filing = OnGateMarch && !opposing;
        // Hold each distance-driven pose between world ticks, even at walking speed.
        bool approachingGate = !marching && opposing && army.Node < 0 && army.State == ArmyState.Marching;
        bool walking = (marching || filing || approachingGate) && _run.Time.Running && !UiFx.Still && ContactEnemy == null;
        // The meeting gap can hold the two fronts apart. Keep the gait tied
        // to distance travelled from the oncoming army's own end of the road.
        float walked = travelled;
        if (walking && !departing && approachingGate)
            walked = (float)army.Progress.ToDouble() * GateMarchScale;
        else if (walking && !departing && opposing)
        {
            float progress = ArmyRoad.LinkProgress(_run.World, army);
            walked = leading ? RoadDistance(progress) : _roadDistance[^1] - RoadDistance(1f - progress);
        }
        var facings = opposing ? _opposingFacing : _columnFacing;
        // Preserve the holes in the home ranks. A moving column still
        // closes up on the road and uses its actual surviving order.
        bool mustering = !marching && !opposing;
        float? entering = (mustering || filing) && !opposing && _sortieSpan > 0f && FromBarracks ? SortieProgress : null;
        int slot = 0;
        Vector2 bearer = marching ? _hero : _musterFeet[0];
        Vector2 forward = marching ? RoadAt(MarchProgress + .01f) - RoadAt(MarchProgress - .01f) : _gate - bearer;
        bool hasBearer = !opposing && marching;
        int block = 0, through = army.Squads[0].Count;
        for (int i = 0; i < count; i++)
        {
            if (!opposing)
            {
                if (marching)
                    while (slot < ranks.Length && ranks[slot] < 0) slot++;
                if (slot >= ranks.Length) break;
                block = ranks[slot++];
                if (block < 0) continue;
            }
            else
            {
                int rank = (int)((2 * i + 1) * (long)strength / (2 * count));
                while (rank >= through) through += army.Squads[++block].Count;
            }
            var unit = army.Squads[block].Unit;

            Vector2 feet, heading;
            if (entering is float progress)
            {
                if (!SortieStep(i, progress, out feet, out heading, out walked)) continue;
            }
            else if (filing || escort)
            {
                var file = _gateFiles[i];
                feet = file.Feet;
                bool reverse = escort ? _guide!.Returning : GateInbound && !file.Returning;
                heading = reverse && file.Walked > 0f ? -file.Heading : file.Heading;
                walked = file.Walked;
                if (GateInbound && !file.Returning && walked > 0f) walked = GateSpan * 4f - walked;
            }
            else if (departing)
            {
                (feet, heading) = _leavingFiles[i];
            }
            else if (opposing && !marching)
            {
                feet = _siegeFeet[i];
                heading = _gate - feet;
            }
            else if (leading)
            {
                if (!ColumnPosition(travelled - i * FileSpacing, i, out feet, out heading, column.Lane(i))) continue;
            }
            else if (opposing)
            {
                if (!OpposingStep(i, travelled, column.Lane(i), out feet, out heading)) continue;
            }
            else if (marching)
            {
                if (!ColumnStep(i, count, van, travelled, out feet, out heading)) continue;
            }
            else
            {
                feet = _musterFeet[i];
                heading = new Vector2(Mathf.Sign(_gate.X - feet.X), .4f);
            }

            var direction = FieldScreenDirection(heading);
            ref var facing = ref facings[i];
            facing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, facing.Left, facing.Rear);
            var directional = _sprites.ForDirectionalUnit(unit, facing.Rear);
            var sheet = directional ?? _sprites.ForUnit(unit);
            if (sheet is null) continue;
            bool first = !hasBearer;
            // On a fork the scout can already be outside the camera while the
            // next soldier is still in reach. Keep the standard one file back.
            if (first || opposing && marching && !leading && !column.Separating && i == 1)
            {
                bearer = feet;
                // Keep the silk outside the file as the bearer turns to face the gate.
                forward = entering.HasValue ? _gate - feet : heading;
                hasBearer = true;
                if (filing)
                {
                    // One pole changes hands as the first surviving scout
                    // passes the commander. A recall reverses the exchange.
                    float handoff = _gateFiles[i].Handoff;
                    // Even without an escort the commander may still be
                    // approaching the moving files from the milestone.
                    if (ReturningOrder) handoff *= 1f - ReturnBlend;
                    bearer = feet.Lerp(ReturningOrder ? ReturnFoot : _hero, handoff);
                    if (handoff >= .5f) forward = ReturningOrder ? ReturnHeading : _fieldHeading;
                }
            }
            bool striding = escort ? _moving && !UiFx.Still && walked > 0f : entering.HasValue ? walked > 0f
                : filing ? walked > 0f && (walking || _gateFiles[i].Returning && !UiFx.Still) : walking;
            int pose = striding
                ? UnitSprites.WalkFrame(walked, directional != null, phaseOffset: i % 4) : 0;
            Rect2 frame = _sprites.FrameRect(pose, sheet, i);
            bool lamp = _run.World.IsNight && (first || i == 0 ||
                !opposing && (marching ? i >= van && (i - van) % 6 == 3 : filing ? _gateFiles[i].Lamp : i == 1));
            DrawFileSoldier(view, order, sheet, frame, feet, light, facing.Left, lamp);
        }

        if (!hasBearer) return;
        // Separate caches keep the two standards from overwriting one another.
        bool royal = !opposing && HasRoyalStandard(army);
        ref var colours = ref (opposing ? ref _opposingColours : ref _columnColours);
        ref var service = ref (opposing ? ref _opposingService : ref _columnService);
        var current = (army.Faction, army.Employer, army.Outlaw);
        if (colours is not { } cache || cache.Army != army || cache.General != army.General || cache.Day != _run.World.Day
            || service != current || !opposing && royal != _columnRoyal)
        {
            var banner = _run.CompanyBanner(army, royal);
            colours = (army, army.General, _run.World.Day, banner);
            service = current;
            if (!opposing) _columnRoyal = royal;
        }
        var cloth = colours.Value.Cloth;
        bool toLeft = FieldScreenDirection(forward).X >= 0f;
        // Keep the passing banner on the outside of its file, clear of
        // the commander's face. Draw and pick the same side after orbiting.
        if (column.Passing > .05f)
        {
            var shoulder = (_reverseFord == leading ? -forward : forward).Orthogonal();
            toLeft = FieldScreenDirection(shoulder).X < 0f;
        }
        // A close escort can stand directly under the cloth after a
        // turn. Use their actual screen positions, including camera orbit.
        if (marching && !opposing && _visualFollowers.Count > 0)
        {
            Vector2 anchor = FieldPoint(bearer, -_camera);
            float crowd = 0;
            for (int i = 0; i < _visualFollowers.Count; i++)
            {
                ref var rider = ref _followerMotion[i + 1];
                if (rider.Gait.Person != _visualFollowers[i].Id) continue;
                Vector2 delta = FieldPoint(rider.Feet, -_camera) - anchor;
                if (delta.Y is > -34f and < 5f && Mathf.Abs(delta.X) < 35f) crowd += delta.X;
            }
            if (Mathf.Abs(crowd) > 4f) toLeft = crowd > 0;
        }
        float side = toLeft ? -1f : 1f;
        if (mustering && !filing) _musterFlag = (army, bearer, side);
        // The first surviving file carries the very same standard on the
        // town branch. Both the road signs and picking use its final feet.
        if (departing || column.Separating || leading && army.EdgeFrom == _wayFrom) _departingFlag = (army, bearer, side);
        if (royal)
        {
            DrawRoyalStandard(view, order, cloth, bearer, side, light);
        }
        else if (view != null)
        {
            _columnPole ??= ColumnPole();
            view.AddSprite(_columnPole, new Rect2(0, 0, 3, 29), bearer, new Vector2(side * 7f, -20f), light);
            view.AddSprite(cloth, CampaignRun.CompanyCloth(army), bearer, FlagOffset(side), light, toLeft);
        }
        else
        {
            OrderColumnBanner(order!, cloth, bearer, side);
        }
    }

    private static float FileGap(int file) => ScoutOffset + FileSpacing * file + 7f * (file / 6);

    private static (float Along, float Side) FileStation(int i, int van)
    {
        int file = i < van ? van - 1 - i : i - van;
        return (i < van ? FileGap(file) : -FileGap(file), file % 2 == 0 ? 4f : -4f);
    }

    private bool ColumnStep(int i, int count, int van, float travelled, out Vector2 feet, out Vector2 heading)
    {
        var (along, side) = FileStation(i, van);
        // The gate is measured outwards, the road mesh from left to right.
        // Coming home, the rear goes through the gate first. Let files pass
        // the standard on the shoulder instead of jumping across it at the cut.
        float weight = _marchView.Weight;
        int posted = Math.Min(count, GatePlaces);
        if (weight > 0f && i < posted)
        {
            bool inbound = _marchView.Inbound;
            var gate = FileStation(inbound ? posted - 1 - i : i, van);
            if (inbound) along = Mathf.Lerp(along, -gate.Along, weight);
            float shoulder = _reverseFord == inbound ? gate.Side : -gate.Side;
            float pass = 1f - Mathf.SmoothStep(6f, ScoutOffset, Mathf.Abs(along));
            side = Mathf.Lerp(Mathf.Lerp(side, shoulder, weight), Mathf.Sign(shoulder) * 14f, pass);
        }
        return ColumnPosition(travelled + along, i, out feet, out heading, side);
    }

    // Distance runs from the traveller's end even when the terrain runs the other way.
    private Vector2 RoadCentre(float distance, out Vector2 tangent)
    {
        float arc = _reverseFord ? _roadDistance[^1] - distance : distance;
        int end = Array.BinarySearch(_roadDistance, arc);
        end = Math.Clamp(end < 0 ? ~end : end, 1, _roadDistance.Length - 1);
        Vector2 a = _wayRoad[end - 1], b = _wayRoad[end];
        tangent = (b - a).Normalized();
        return a + tangent * (arc - _roadDistance[end - 1]);
    }

    private bool ColumnPosition(float distance, int file, out Vector2 feet, out Vector2 heading, float? shoulder = null)
    {
        feet = heading = default;
        if (distance < 0 || distance > _roadDistance[^1]) return false;

        Vector2 centre = RoadCentre(distance, out var tangent);
        feet = centre + tangent.Orthogonal() * (shoulder ?? (file % 2 == 0 ? 4f : -4f));
        if (!Walkable(feet))
        {
            if (!Walkable(centre)) return false;
            feet = centre;
        }

        heading = _reverseFord ? -tangent : tangent;
        return true;
    }

    // Capture draw actions only in the flat renderer. The spatial pass streams
    // directly into the same reusable billboard slots as the commander.
    private void DrawFileSoldier(TownSpatialView? view, List<(float Y, Action Draw)>? order,
        Texture2D sheet, Rect2 frame, Vector2 feet, Color light, bool left, bool lamp)
    {
        if (view != null)
        {
            view.AddContact(feet, field: true, scale: PersonScale);
            view.AddSprite(sheet, frame, feet, PersonSpriteOffset, light, left, pixelSize: PersonScale);
            if (lamp)
            {
                var silk = TownSpatialView.PorterTexture(false, false);
                view.AddSprite(silk, new Rect2(Vector2.Zero, silk.GetSize()), feet,
                    new Vector2(left ? -11 : 11, -14), Colors.White, left, pixelSize: .65f);
            }
        }
        else
        {
            OrderColumnSoldier(order!, sheet, frame, feet, left, lamp);
        }
    }

    private void OrderColumnSoldier(List<(float Y, Action Draw)> order, Texture2D sheet, Rect2 frame, Vector2 feet, bool left, bool lamp)
    {
        if (left) frame = new Rect2(frame.End.X, frame.Position.Y, -frame.Size.X, frame.Size.Y);
        order.Add((FieldDepth(feet), () =>
        {
            Vector2 at = feet - _camera;
            WorldContactShadow.Draw(this, at, PersonScale);
            DrawTextureRectRegion(sheet, PersonDestination(at), frame);
            if (lamp)
            {
                var silk = TownSpatialView.PorterTexture(false, false);
                Vector2 size = silk.GetSize() * .65f;
                Vector2 hand = at + new Vector2(left ? -7f : 7f, -9f);
                DrawTextureRect(silk, new Rect2((hand - size / 2f).Round(), new Vector2(left ? -size.X : size.X, size.Y)), false);
            }
        }));
    }

    private void OrderColumnBanner(List<(float Y, Action Draw)> order, Texture2D cloth, Vector2 bearer, float side)
    {
        order.Add((FieldDepth(bearer), () =>
        {
            Vector2 foot = (bearer - _camera + new Vector2(side * 7f, -6f)).Round();
            Heraldry.DrawPole(this, foot, 25);
            Heraldry.DrawFlying(this, cloth, foot + new Vector2(side, -24), UiFx.Still ? 0 : _time, 1f, side < 0);
        }));
    }

    private static ImageTexture ColumnPole()
    {
        using var pole = Image.CreateEmpty(3, 29, false, Image.Format.Rgba8);
        pole.FillRect(new Rect2I(0, 4, 2, 25), new Color("#241d32"));
        pole.FillRect(new Rect2I(1, 4, 1, 25), new Color("#ae7342"));
        pole.FillRect(new Rect2I(0, 2, 3, 2), new Color("#edac50"));
        pole.FillRect(new Rect2I(1, 0, 1, 3), new Color("#ffe188"));
        return ImageTexture.CreateFromImage(pole);
    }
}
