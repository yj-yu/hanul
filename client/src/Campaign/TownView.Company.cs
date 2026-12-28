using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int CompanyLimit = 9;
    private readonly List<Vector2> _companySteps = new(72);
    private readonly (Vector2 Feet, Vector2 Heading, ContentId Unit, int Slot)[] _companyFile =
        new (Vector2, Vector2, ContentId, int)[CompanyLimit];
    private readonly (bool Left, bool Rear)?[] _companyFacing = new (bool, bool)?[FieldView.GatePlaces];
    private Army? _streetArmy;
    private bool _companyDeparting;
    private bool _gateRoster;
    private float _gateTrailLeft;
    private bool _companyEntering => _gateTrailLeft > 0;
    private int _companySize;
    private float _companySilkSide = -1f;
    private float _shownSilkSide = -1f;
    private (Army Army, int General, int Day, int Faction, int Employer, bool Outlaw, ImageTexture Cloth)? _companyColours, _dutyColours;
    private static ImageTexture? _companyPole;

    // The field, street and barracks must all refer to the force actually here.
    private Army? TownCompany =>
        _run?.Hero is { IsAlive: true, Army: >= 0 } hero
        && _run.World.ArmyById(hero.Army) is { State: ArmyState.Idle, AtSea: false, IsAlive: true } army
        && army.General == hero.Id && army.Node == _region ? army : null;

    private Texture2D TownCompanyBanner(Army army, bool posted)
    {
        ref var colours = ref (posted ? ref _dutyColours : ref _companyColours);
        if (colours is { } cache && cache.Army == army && cache.General == army.General
            && cache.Day == _run!.World.Day && cache.Faction == army.Faction
            && cache.Employer == army.Employer && cache.Outlaw == army.Outlaw) return cache.Cloth;
        var cloth = _run!.CompanyBanner(army);
        colours = (army, army.General, _run.World.Day, army.Faction, army.Employer, army.Outlaw, cloth);
        return cloth;
    }

    // Make room for the standard underneath the gate. Do not move the gate
    // anchor itself: other systems use it to lay out stalls and exit routes.
    private Vector2 CompanyArrival(Vector2 gate)
    {
        if (_plan is not { Walled: true } plan || TownCompany == null) return gate;
        Vector2 feet = gate;
        for (int i = 0; i < 2; i++)
        {
            Vector2 next = feet + Vector2.Up * Tile;
            var tile = TileOf(next);
            if (!CompanyGround(next) || !TownPlan.IsStreet(plan[tile.X, tile.Y])) break;
            feet = next;
        }
        return feet;
    }

    private bool CompanyGround(Vector2 feet)
    {
        var tile = TileOf(feet);
        return _plan!.InBounds(tile.X, tile.Y) && !HeroBlocked(feet);
    }

    private void ResetCompanyTrail(Army? army)
    {
        _streetArmy = army;
        _fileDoor = null;
        _shoulderAtDoor = null;
        _fileCrossing = false;
        _companySilkSide = _shownSilkSide = -1f;
        _gateRoster = false;
        _gateTrailLeft = 0;
        _companySteps.Clear();
        Array.Clear(_companyFacing);
    }

    // The bearer and the first pair have already followed the commander
    // along the approach. Seed the trail through the opening, keeping the
    // commander's first paving stone and all the town's routes unchanged.
    private void BeginTownCompany(bool arrival)
    {
        ResetCompanyTrail(TownCompany);
        _companySize = 0;
        _companyDeparting = false;
        if (_streetArmy == null) return;

        _gateRoster = arrival;
        if (arrival) _gateTrailLeft = 6 * Tile;
        int depth = arrival ? 2 * Tile + 4 : 4 * Tile;
        for (int distance = 3; distance <= depth; distance += 3)
        {
            Vector2 at = _hero - (Vector2)EntryDirection * distance;
            var tile = TileOf(at);
            if (!CompanyLane(at) || !TownPlan.IsStreet(_plan![tile.X, tile.Y])) break;
            _companySteps.Add(at);
        }
        _companySteps.Reverse();
        _companySteps.Add(_hero);
    }

    // Walk the commander's actual route backwards by distance.
    private void UpdateTownCompany()
    {
        _companySize = 0;
        _fileCrossing = false;
        var sortie = SortieArmy;
        var army = sortie ?? TownCompany;
        bool departing = sortie != null;
        // Keep the file when turning back toward the sign. Departures
        // from the hall already seed their own trail at the doorway.
        if (army != _streetArmy) ResetCompanyTrail(army);
        _companyDeparting = departing;
        // Finish turning away from the facade on the same shoulder. The
        // two views can put the bearer on opposite sides of the screen.
        if (!departing || _shoulderAtDoor is { } door && _hero.DistanceSquaredTo(door) >= Tile * Tile)
            _shoulderAtDoor = null;
        if (_fileDoor is { } sill)
        {
            _fileDoor = null;
            if (departing && _hero == sill.Door && army is { Strength: > 0 })
                FormStreetFile(sill.Outward);
        }
        if (army is null || army.Strength <= 0) return;

        var steps = _companySteps;
        if (steps.Count == 0 || steps[^1].DistanceSquaredTo(_hero) > Tile * Tile * 4)
        {
            _gateTrailLeft = 0;
            steps.Clear();
            steps.Add(_hero);
        }
        else if (steps[^1].DistanceSquaredTo(_hero) >= 4f)
        {
            if (_companyEntering) _gateTrailLeft -= steps[^1].DistanceTo(_hero);
            steps.Add(_hero);
            if (steps.Count > 70) steps.RemoveAt(0);
        }

        // Lay out the whole escort first. Its footprint is independent of the
        // survivors, even on the very first frame inside the gate.
        int places = 0;
        Vector2 front = _hero;
        Vector2 leader = _hero;
        float next = departing ? Tile : 18f;
        for (int j = steps.Count - 1; j >= 0 && places < CompanyLimit; --j)
        {
            var delta = front - steps[j];
            float length = delta.Length();
            while (next <= length && places < CompanyLimit)
            {
                Vector2 heading = delta / length;
                Vector2 centre = front - heading * next;
                // Face the preceding row through a turn. A one-frame change
                // of heading must not swing the standard across the lane.
                float gapSquared = leader.DistanceSquaredTo(centre);
                if (gapSquared > 16f) heading = centre.DirectionTo(leader);
                // A right turn out of the doorway shortens a 16px stride to
                // 11.3px across the corner. Ease out by less than a pixel so
                // the 12px clearance check won't make the pole jump a lane.
                if (departing && places == 0 && gapSquared is >= 121f and < 144f)
                    centre = leader - heading * 12.01f;
                leader = centre;
                // Three abreast fit a two-tile avenue. Follow the open side
                // when the commander walks along its edge, single file on a bridge.
                Vector2 side = new(-heading.Y, heading.X);
                bool left = CompanyLane(centre - side * 13f);
                bool right = CompanyLane(centre + side * 13f);
                bool leading = places == 0;
                if (!leading && left != right) centre += side * (left ? -7f : 7f);
                float gap = leading || left == right ? 13f : 11f;
                Place(centre, heading);
                // If a passer-by crosses the route, first try a half-step
                // aside. Keep the standard near the line the hero walked.
                if (leading && places == 0)
                {
                    Place(centre - side * 6f, heading);
                    if (places == 0) Place(centre + side * 6f, heading);
                }
                // Give the standard its own row. The pair from the sign
                // falls in immediately behind it before the ranks widen.
                if ((left || right) && !((departing || _gateRoster) && leading && places > 0))
                {
                    bool pair = _gateRoster && places < FieldView.SignEscort;
                    Place(centre - side * gap, heading);
                    if (!pair || places < FieldView.SignEscort)
                        Place(centre + side * gap, heading);
                }
                next += Tile;
            }
            front = steps[j];
            next -= length;
        }

        if (places == 0) return;
        // Fix the roll at full file length. Filling just the
        // visible places would change the bearer's unit as each row emerges.
        Span<int> ranks = stackalloc int[_gateRoster ? FieldView.GatePlaces : CompanyLimit];
        CompanyRanks.Fill(army, ranks);
        for (int slot = 0; slot < ranks.Length; ++slot)
        {
            if (ranks[slot] < 0) continue;
            // Close the first surviving files up as they stood on the
            // road. Keep vacancies further back in their own ranks.
            int berth = _companySize < (_gateRoster ? FieldView.SignEscort : 1) ? _companySize : slot;
            if (berth >= places) break;
            var file = _companyFile[berth];
            _companyFile[_companySize++] = (file.Feet, file.Heading, army.Squads[ranks[slot]].Unit, slot);
        }

        void Place(Vector2 feet, Vector2 heading)
        {
            if (places >= CompanyLimit || !CompanyLane(feet) || feet.DistanceSquaredTo(_hero) < 144f) return;
            for (int i = 0; i < places; ++i)
                if (feet.DistanceSquaredTo(_companyFile[i].Feet) < 100f) return;
            if (!ClearOfResidents(feet)) return;
            _companyFile[places++] = (feet, heading, default, 0);
        }
    }

    private bool AtCompanyFlag(Vector2 screen) => _companyDeparting && PointsAtCompanyFlag(screen);

    private bool PointsAtCompanyFlag(Vector2 screen)
    {
        if (_companySize == 0 || _sprites == null || _streetArmy == null || _streetArmy != TownCompany) return false;
        return OverCompanyFlag(screen, _companyFile[0].Feet, _shownSilkSide);
    }

    private bool OverCompanyFlag(Vector2 screen, Vector2 feet, float side)
    {
        Vector2 offset = new(side * 14f, -24f);
        Vector2 size = new(19f, 21f);
        if (CameraView is { } view)
            return view.TrySpritePixel(screen, feet, size, offset, out _, out _);
        return new Rect2(feet + offset - size / 2f, size).HasPoint(ToWorld(screen));
    }

    private void OrderTownCompany(List<(float Y, int Kind, int Index)> order)
    {
        for (int i = 0; i < _companySize; ++i)
            order.Add((_companyFile[i].Feet.Y, 10, i));
        DrawStreetDuty(null, Colors.White, order);
    }

    private void DrawTownSoldier(int index, TownSpatialView? view, Node2D? canvas, Color tint)
    {
        if (index >= CompanyLimit + 2)
        {
            DrawFlatHearth(canvas!, index - CompanyLimit - 2);
            return;
        }
        if (index >= CompanyLimit)
        {
            DrawDutyPost(_flatPosts[index - CompanyLimit], view, canvas, tint);
            return;
        }
        if (_streetArmy is null || _sprites is null) return;
        var (feet, heading, unit, slot) = _companyFile[index];
        Vector2 direction = view?.FieldDirection(heading) ?? heading;
        var (left, rear) = ProjectedFacing(direction, false, ref _companyFacing[slot]);
        DrawCompanySprite(index == 0 ? _streetArmy : null, feet, unit, slot, left, rear, _moving || _fileCrossing, view, canvas, tint);
    }

    private readonly record struct DutyPost(Vector2 Feet, Vector2 Heading, int Side, ContentId? Unit, Army? Standard, float Walk = 0f);
    private readonly DutyPost[] _flatPosts = new DutyPost[2];

    // The barracks watch stays at the threshold when the escort leaves. Do
    // not include it in the trailing file used by the street camera.
    private void DrawStreetDuty(TownSpatialView? view, Color tint,
        List<(float Y, int Kind, int Index)>? order = null)
    {
        if (_run == null || _plan == null) return;
        var watch = _run.DutyAt(_region);
        int inside = StageGatePatrol(view, tint, order, watch);
        if (inside == 3 || _townDoors.Find(static p => p.Venue == "barracks" && p.Door.HasValue) is not { Lot: { } lot } hall)
            return;
        var door = VenueDoor(hall);
        Vector2 outward = lot.Facing switch
        {
            Facing.North => Vector2.Up,
            Facing.East => Vector2.Right,
            Facing.West => Vector2.Left,
            _ => Vector2.Down,
        };
        var flank = outward.X == 0 ? Vector2.Right : Vector2.Down;
        Army? standard = inside == 0 ? watch.Company : null;
        for (int side = -1; side <= 1; side += 2)
        {
            if (!watch.Posted(side) || (inside & (side < 0 ? 1 : 2)) != 0) continue;
            Vector2 feet = door + flank * (side * Tile);
            if (!ClearPost(feet))
            {
                feet += outward * Tile;
                if (!ClearPost(feet)) continue;
            }
            feet = YieldAtPost(feet, flank * side, outward);
            var post = new DutyPost(feet, outward * .6f - flank * side, side, watch.UnitAt(side), standard);
            standard = null;
            if (view != null) DrawDutyPost(post, view, null, tint);
            else
            {
                int index = side < 0 ? 0 : 1;
                _flatPosts[index] = post;
                order!.Add((feet.Y, 10, CompanyLimit + index));
            }
        }
    }

    private bool ClearPost(Vector2 feet)
    {
        var tile = TileOf(feet);
        return CompanyGround(feet) && !_dressed.Contains((tile.X, tile.Y))
            && _plan![tile.X, tile.Y] is not (TownTile.Gate or TownTile.Bridge)
            && !(_board?.DistanceSquaredTo(feet) < 225f || _stall?.DistanceSquaredTo(feet) < 400f);
    }

    // Keep a fixed berth as people pass. Ease sideways just far enough
    // for a file to go through without changing the bearing of the guard.
    private Vector2 YieldAtPost(Vector2 feet, Vector2 aside, Vector2 outward)
    {
        float gap = _hero.DistanceSquaredTo(feet);
        for (int i = 0; i < _companySize; ++i)
            gap = Mathf.Min(gap, _companyFile[i].Feet.DistanceSquaredTo(feet));
        foreach (var npc in _npcs)
            if (!npc.Indoors) gap = Mathf.Min(gap, npc.Position.DistanceSquaredTo(feet));
        if (gap >= Tile * Tile) return feet;
        if (!ClearPost(feet + aside * 12f))
        {
            if (!ClearPost(feet + outward * 12f)) return feet;
            aside = outward;
        }
        return feet + aside * (12f * (1f - Mathf.SmoothStep(3f, Tile, Mathf.Sqrt(gap))));
    }

    private void DrawDutyPost(DutyPost post, TownSpatialView? view, Node2D? canvas, Color tint)
    {
        var (left, rear) = FacingAlong(view?.FieldDirection(post.Heading) ?? post.Heading, post.Side > 0, false);
        int seed = post.Side + 1;
        if (post.Unit is { } unit)
            DrawCompanySprite(post.Standard, post.Feet, unit, seed, left, rear, post.Walk > 0, view, canvas, tint, posted: true, walked: post.Walk);
        else
        {
            var culture = _run!.World.RegionData(_region).Culture;
            if (view != null)
                AddSpatialPerson(view, culture, post.Feet, left, post.Walk, post.Walk > 0, tint, -1, null, rear, RoomPractice, paletteSeed: seed);
            else
                DrawPerson(canvas!, culture, post.Feet, left, post.Walk, post.Walk > 0, trade: RoomPractice, rear: rear, paletteSeed: seed);
        }
    }

    private void DrawCompanySprite(Army? standard, Vector2 feet, ContentId unit, int index,
        bool left, bool rear, bool moving, TownSpatialView? view, Node2D? canvas, Color tint, bool posted = false,
        float? walked = null, float? silkSide = null)
    {
        if (_sprites is null) return;
        var directional = _sprites.ForDirectionalUnit(unit, rear);
        var sheet = directional ?? _sprites.ForUnit(unit);
        if (sheet is null) return;
        int frame = moving && !UiFx.Still
            ? UnitSprites.WalkFrame(walked ?? _walked, directional != null, phaseOffset: index % 4) : 0;
        Rect2 source = _sprites.FrameRect(frame, sheet, index);
        if (view != null)
            StageSpatialPerson(view, sheet, source, feet, left, tint);
        else if (canvas != null)
        {
            WorldContactShadow.Draw(canvas, feet, PersonScale);
            Vector2 size = Vector2.One * SpriteSize;
            var dest = new Rect2((feet + PersonSpriteOffset * PersonScale - size * 0.5f).Round(), size);
            if (left) source = new Rect2(source.End.X, source.Position.Y, -source.Size.X, source.Size.Y);
            canvas.DrawTextureRectRegion(sheet, dest, source);
        }
        if (standard is null) return;
        var cloth = TownCompanyBanner(standard, posted);
        // Fly outwards from the file, away from the commander's face and
        // interaction prompt. Leave a dead zone when the camera turns.
        float side = silkSide ?? (left ? 1f : -1f);
        if (!Inside && !posted)
        {
            float gap = ToView(feet).X - ToView(_hero).X;
            if (_shoulderAtDoor == null && Mathf.Abs(gap) > 2f * _zoom) _companySilkSide = Mathf.Sign(gap);
            side = _companySilkSide;
            // At a bend the returning host may stand on the flag side
            // of the bearer. Keep the lantern clear when the file halts.
            if (!_moving && _gateHost is { } host && !_companyDeparting)
            {
                float toward = ToView(host.Position).X - ToView(feet).X;
                if (toward * side > 1f * _zoom && toward * side < 26f * _zoom
                    && Mathf.Abs(gap) < 9f * _zoom) side = -side;
            }
            // Hit-test the last cloth actually drawn, including the
            // lantern dodge. Preserve the normal shoulder for walking.
            _shownSilkSide = side;
        }
        float poleX = side * 7f;
        if (view != null)
        {
            _companyPole ??= TownStandardPole();
            view.AddSprite(_companyPole, new Rect2(0, 0, 3, 29), feet, new Vector2(poleX, -20f), tint);
            view.AddSprite(cloth, CampaignRun.CompanyCloth(standard), feet, new Vector2(poleX + side * 7f, -24f), tint, side < 0);
        }
        else if (canvas != null)
        {
            Vector2 foot = (feet + new Vector2(poleX, -6f)).Round();
            Heraldry.DrawPole(canvas, foot, 25);
            Heraldry.DrawFlying(canvas, cloth, foot + new Vector2(side, -24), UiFx.Still ? 0 : _time, 1f, side < 0);
        }
    }

    private static ImageTexture TownStandardPole()
    {
        using var pole = Image.CreateEmpty(3, 29, false, Image.Format.Rgba8);
        pole.FillRect(new Rect2I(0, 4, 2, 25), new Color("#241d32"));
        pole.FillRect(new Rect2I(1, 4, 1, 25), new Color("#ae7342"));
        pole.FillRect(new Rect2I(0, 2, 3, 2), new Color("#edac50"));
        pole.FillRect(new Rect2I(1, 0, 1, 3), new Color("#ffe188"));
        return ImageTexture.CreateFromImage(pole);
    }
}
