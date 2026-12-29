using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A replacement may already have joined. Only the living occupy the
    // numbered conversation slots. The whole file retains battle order.
    private const int MaxCompanyPlaces = MaxVisualFollowers * 2;
    private readonly List<(int Slot, Character Person, CompanionBattle? Loss)> _companyFile = new(MaxCompanyPlaces);

    private void ArrangeFieldCompany(CampaignWorld world, Character hero)
    {
        _companyFile.Clear();
        for (int i = 0; i < _visualFollowers.Count; i++)
            _companyFile.Add((i + 1, _visualFollowers[i], null));
        if (Peek || !hero.IsAlive || _run == null || OnWay || MarchArmy != null) return;

        var reports = _run.CompanyBattle;
        int slot = MaxVisualFollowers;
        for (int i = 0; i < reports.Count && slot < MaxCompanyPlaces; i++)
        {
            var report = reports[i];
            if (report.Refuge != _region || report.Hero != hero.Id || report.Tick > world.Tick || report.Fallen == report.Captive
                || world.CharacterById(report.Person) is not { } person
                || (report.Fallen ? person.IsAlive
                    : !person.IsAlive || person.Post != CharacterPost.Prisoner || person.HeldBy < 0)) continue;
            int rank = 0;
            while (rank < _companyFile.Count && _companyFile[rank].Person.Id < person.Id) rank++;
            if (rank < _companyFile.Count && _companyFile[rank].Person.Id == person.Id) continue;
            _companyFile.Insert(rank, (++slot, person, report));
        }
    }

    // A marching army does not record a personal walking trail. Reconstruct
    // the two shoulders from the same arc as the files, even on a paused load.
    private (Vector2 Feet, Vector2 Heading)? MarchCompanion(int rank, float station)
    {
        float back = 10f + rank / 2 * 19f + rank % 2 * 4f;
        float side = rank % 2 == 0 ? -1f : 1f;
        Vector2 centre, heading;
        if (ReturnLane is { } lane)
        {
            centre = ApproachLane(lane, ReturnArc + back, out heading);
            heading = -heading;
        }
        else if (OnGateMarch)
        {
            float gap = back * GateFileScale(station);
            centre = GatePoint(station + (GateInbound ? gap : -gap), out heading);
            if (GateInbound) heading = -heading;
        }
        else
        {
            centre = RoadCentre(Mathf.Max(0f, station - back), out heading);
            if (_reverseFord) heading = -heading;
        }

        // Keep the watch and the centre file free. When the tail has not
        // emerged yet, open alongside the commander in the gate square.
        Vector2 across = heading.Orthogonal() * side;
        Vector2 leader = FieldCommanderPose.Feet;
        ReadOnlySpan<int> shoulders = [18, 12, 7, 0];
        foreach (int offset in shoulders)
        {
            Vector2 foot = centre + across * offset;
            if (!Clear(foot)) continue;
            if ((_ford != null || _river || _mountainRelief != null) && !CanWalkStraight(centre, foot)) continue;
            return (foot, heading);
        }

        // At a gate or the lip of a narrow bridge try the closest clear
        // step on this bank. Never move someone across an impassable gap.
        for (int radius = 16; radius <= 48; radius += 16)
        for (int step = 0; step < 8; step++)
        {
            Vector2 foot = leader + across.Rotated(step * Mathf.Pi / 4f) * radius;
            if (Clear(foot) && CanWalkStraight(leader, foot)) return (foot, heading);
        }
        return null;

        bool Clear(Vector2 foot)
        {
            if (foot.DistanceSquaredTo(leader) < 12 * 12 || !Walkable(foot)) return false;
            if (OnGateMarch && NearGatePost(foot)) return false;
            for (int j = 0; j < rank; j++)
            {
                var previous = _followerMotion[_companyFile[j].Slot];
                if (previous.Gait.Person.HasValue && previous.Feet.DistanceSquaredTo(foot) < 11 * 11) return false;
            }
            return true;
        }
    }

    private bool NearGatePost(Vector2 foot, bool keepRackClear = true) =>
        (foot - _gate).Abs().DistanceSquaredTo(new Vector2(16, 20)) < 11 * 11
        || keepRackClear && _rackFeet?.DistanceSquaredTo(foot) < 18 * 18;

    private static readonly Vector2 TokenSize = new(19, 21);
    private static readonly Vector2 TokenOffset = new(0, -9);
    private static Rect2 TokenBounds(Vector2 feet) => new((feet + TokenOffset - TokenSize / 2).Round(), TokenSize);
    private static ImageTexture? _mourningBundle, _brokenRope;

    private void DrawCompanyLosses(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        foreach (var (slot, person, loss) in _companyFile)
        {
            if (loss == null || _followerMotion[slot].Gait.Person != person.Id) continue;
            Vector2 feet = _followerMotion[slot].Feet;
            var art = loss.Fallen ? (_mourningBundle ??= MakeLossToken(true)) : (_brokenRope ??= MakeLossToken(false));
            if (view != null)
                view.AddSprite(art, new Rect2(Vector2.Zero, TokenSize), feet, TokenOffset, tint);
            else
                order!.Add((FieldDepth(feet), () => DrawTextureRect(art, TokenBounds(feet - _camera), false)));
        }
    }

    // A black ribbon around white linen, or two frayed ends of a binding.
    // The silhouettes stay distinct at night and in the flat renderer.
    private static ImageTexture MakeLossToken(bool fallen)
    {
        // The lost traveller's scarf marks the top of a short roadside staff.
        string[] rows = fallen ?
        [
            ".....###...........",
            "....#www#..........",
            "....#ws#...........",
            ".....#g######......",
            ".....#o#wwwss###...",
            ".....#o###wwwws#...",
            ".....#o#..####ww#..",
            ".....#o#......###..",
            ".....#o#...........",
            ".....#o#...........",
            ".....##...##.......",
            "....#ww#.#ww#......",
            ".....##www##.......",
            "......#####........",
            ".....#ww##w#.......",
            "....#www##ww#......",
            "...#wwww##wws#.....",
            "...###########.....",
            "...#wwss##sss#.....",
            "....#########......",
            "...................",
        ] :
        [
            ".....###...........",
            "....#ggg#..........",
            "....#go#...........",
            ".....#g#######.....",
            ".....#o#gggggo#....",
            ".....#o#orrrr#.....",
            ".....#g#rrrooo#....",
            ".....#o#######.....",
            ".....#o#...........",
            ".....#o####........",
            "....####ggg#.......",
            "...#ggg#o#og##.....",
            "..#go#og#.###g#....",
            "..#g#.#o#.o..og#...",
            "..#o#.#g#....#o#...",
            "...#og#o#..o.#g#...",
            "....###o#..#go#....",
            ".....#o#..#.##.....",
            "....##o##..........",
            "...#######.........",
            "...................",
        ];
        using var image = Image.CreateEmpty((int)TokenSize.X, (int)TokenSize.Y, false, Image.Format.Rgba8);
        Color ink = new("1e1828"), linen = new("fff3da"), shade = new("c1af99");
        Color glint = new("ffde7e"), rope = new("df7935");
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
        {
            char dot = rows[y][x];
            if (dot == '.') continue;
            image.SetPixel(x, y, dot switch { 'w' => linen, 's' => shade, 'g' => glint, 'o' => rope, 'r' => new Color("c13d29"), _ => ink });
        }
        return ImageTexture.CreateFromImage(image);
    }
}
