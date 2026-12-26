using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Npc? _hearthNeighbour;
    private Commoner? _hearthResident;
    private int _hearthSpeaker = -1;

    // A manor household has a local id, not a campaign character id. Promotion and flight remove it.
    private (HearthJourney Trip, Manor Manor, Commoner Person)? ReturnedResident(CampaignRun run)
    {
        if (!run.HeroMode || run.World.HearthFor(run.HeroId) is not { Stage: HearthStage.Lit, Household: >= 0, Returned: 1 } trip
            || trip.Home != _region || run.World.ManorAt(_region) is not { } manor
            || run.World.HearthResident(trip) is not { } person)
            return null;
        return (trip, manor, person);
    }

    private void RefreshHearthNeighbour(CampaignRun run)
    {
        var home = ReturnedResident(run);
        if (_hearthNeighbour is { } old)
        {
            if (home?.Person == _hearthResident && _npcs.Contains(old))
                return;
            if (_chatNpc == old)
                EndChat();
            if (_nearNpc == old)
                _nearNpc = null;
            if (_hoverNpc == old)
                _hoverNpc = null;
            if (_pendingNpc == old)
                ClearWalk();
            _barks.RemoveAll(b => b.Npc == old);
            _npcs.Remove(old);
            _hearthNeighbour = null;
            _hearthResident = null;
        }
        if (home is not { } family || _sprites is not { } sprites)
            return;

        var person = family.Person;
        string role = person.Sex == Sex.Female ? "farmwife"
            : person.AgeAt(run.World.Day, run.World.DaysPerYear) >= 55 ? "elder" : "youth";
        int look = 0;
        while (look < sprites.FolkLooks.Count && sprites.FolkLooks[look].Id != role)
            look++;
        if (look >= sprites.FolkLooks.Count || NeighbourStreet() is not { } street)
            return;

        _hearthResident = person;
        _hearthSpeaker = family.Trip.Guest;
        _hearthNeighbour = new Npc(-1, run.World.RegionData(_region).Culture, look)
        {
            Name = run.HearthFamily(family.Trip),
            Position = TileCentre(street),
            BringingNews = true,
        };
        _hearthNeighbour.FaceAlong(_hero - _hearthNeighbour.Position);
        _npcs.Add(_hearthNeighbour);
    }

    // Start on an open stretch of the same street, several tiles from the player.
    private Vector2I? NeighbourStreet()
    {
        Vector2I centre = NearestStreet(TileOf(_hero));
        for (int radius = 3; radius <= 5; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int x = radius - Math.Abs(y);
                for (int side = -1; side <= 1; side += 2)
                {
                    var tile = centre + new Vector2I(side * x, y);
                    if (!_plan!.InBounds(tile.X, tile.Y) || !_street[Index(tile)])
                        continue;
                    Vector2 foot = TileCentre(tile);
                    if (_npcs.Exists(n => !n.Indoors && n.Position.DistanceSquaredTo(foot) < 100f))
                        continue;
                    if (PathTo(tile, centre).Count is > 0 and <= 6)
                        return tile;
                }
            }
        }
        return null;
    }

    private bool WaitingForIntroduction(Npc neighbour)
    {
        if (!neighbour.BringingNews || neighbour.Talked > 0)
            return false;
        if (Chatting || InnOpen || Building || !AcceptsWorldInput)
            return true;
        var guide = _npcs.Find(n => n.Id == _hearthSpeaker);
        // Someone already on a market shift, or a traveller who missed the hero, won't come to the gate.
        if (guide is { PaidMarketShift: false, Talked: 0 } && (guide.BringingNews || guide.CarriesNewsLight)
            && IsPassGuest(guide.Id))
            return true;

        neighbour.BringingNews = false;
        neighbour.Path = PathTo(TileOf(neighbour.Position), NearestStreet(TileOf(_hero)));
        neighbour.OnNewsRoute = neighbour.Path.Count > 0;
        if (neighbour.OnNewsRoute && guide is not null)
            neighbour.Jitter = LaneShoulder(neighbour, guide);
        return false;
    }

    // Pick a side of the last tile before the walk. Separate silhouettes in the current projection,
    // without moving either speaker after they stop or changing a path when the camera turns.
    private Vector2 LaneShoulder(Npc walker, Npc? guide)
    {
        if (walker.Path.Count == 0)
            return Vector2.Zero;
        Vector2 last = walker.Path.Count > 1 ? TileCentre(walker.Path[^2]) : walker.Position;
        Vector2 end = TileCentre(walker.Path[^1]);
        Vector2 approach = (last - end).Normalized();
        float heroX = ToView(_hero).X;
        float otherX = guide is null ? heroX : ToView(guide.Position).X;
        Vector2 best = Vector2.Zero;
        float clearance = -1f;
        ReadOnlySpan<int> offsets = [6, -6, 3, -3, 0];
        foreach (int distance in offsets)
        {
            // TileCentre puts the feet four pixels below the middle of a sixteen-pixel street.
            Vector2 offset = approach.Orthogonal() * distance;
            offset.Y = Math.Min(3f, offset.Y);
            // The walker stops on the first step inside a 12 px conversation radius.
            float along = Mathf.Sqrt(11f * 11f - offset.LengthSquared());
            float x = ToView(end + approach * along + offset).X;
            float gap = Math.Min(Mathf.Abs(x - heroX), Mathf.Abs(x - otherX));
            if (gap > clearance)
            {
                clearance = gap;
                best = offset;
            }
        }
        return best;
    }

    private string? HearthNeighbourGreeting()
    {
        if (_run is not { } run || ReturnedResident(run) is not { } home || home.Person != _hearthResident)
            return null;
        if (home.Person.Job == CommonerJob.Worker && home.Manor.BuildingById(home.Person.Work) is { } work)
        {
            // The orchard knows the sale, not what happened down the road.
            if (run.World.FruitFor(run.HeroId) is { } sale && sale.Battle == home.Trip.Battle
                && sale.Guest == home.Trip.Guest && sale.Home == _region)
                return Loc.F("간병해 주신 분께 드린다고 {0} 님이 장원 과일을 사셨어요.", run.PersonName(sale.Guest));
            return Loc.F("그날 떡을 얻어먹고 돌아온 집이 저희예요. 요즘은 {0}에서 일합니다.",
                run.World.EstateList[work.Estate].Names.Local());
        }
        if (home.Person.Home < 0)
            return Loc.T("떡을 나눠 주시던 날 돌아왔어요. 다시 지낼 집을 찾고 있어요.");
        return Loc.T("그날 제 몫으로 남겨 둔 떡이 따뜻했어요. 아직 일자리는 없지만 이제 집에서 자요.");
    }
}
