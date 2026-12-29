using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// A snapshot lives for one crossing. Both directions use street coordinates
// so an altered layout can reject the whole snapshot before placing anybody.
internal sealed record GateParty(GateSurvey Gate, int Hero, float Phase, bool Moving)
{
    internal readonly record struct Step(Vector2 Feet, float Walked, bool Moving);
    internal (int Key, Step Pose)? Searcher;
    internal readonly Dictionary<int, Step> Companions = new();
}

public partial class FieldView
{
    // Once the town owns the journey, its recorded step is the only source
    // of truth. Viewing the lane from outside must never advance the job.
    private (int Id, Vector2 Feet, Vector2 Heading)? SearcherInsideGate()
    {
        if (_searchLead != null || _searchWalker != null || !SpatialActive || _spatialDirty || OnWay
            || !_hasTown || JourneyHeader || Peek || _sea || InCustody || _postcardFrame
            || _spatial!.SurveyedGate is not { } gate || _run is not { Autoplay: false } run) return null;
        int id = run.ReturnedSearcher(_region);
        if (id == -1 || run.SearchWatchWalk(_region, id) is not { } step || !AvailableSearcher(run.World, _region, id)
            || id >= 0 && TownView.ResidentForStop(run.World, id) == null
            || _gateGuide?.Person.Id == id || _stranded?.Person.Id == id || _traveller?.Id == id
            || _waitingHost?.Id == id && _waitingFeet.HasValue || _stagedFieldActors.Contains(id)) return null;

        const int tile = TownGround.Tile;
        var street = new Vector2(step.X16, step.Y16);
        int x = step.X16 / tile, y = step.Y16 / tile;
        if (!gate.Plan.InBounds(x, y) || gate.Plan[x, y] is TownTile.Wall or TownTile.Tower or TownTile.Water
            || gate.Occupancy[y * gate.Plan.Width + x] != 0 || gate.NearGatePost(street, 9f)) return null;
        var feet = gate.ToField(street);
        // Match the bearer's last field step and first saved town step.
        // At a south gate TileCentre puts the feet four units past the beam.
        var sill = gate.ToField(gate.Landing + (Vector2)gate.Inward * tile);
        bool opening = feet.Y >= gate.GateWard.End.Y - 3f && feet.Y <= sill.Y + 1f
            && Mathf.Abs(feet.X - gate.Front.X) < gate.Span * .5f;
        if (!(opening || gate.InGateWard(street, 3f)) || feet.DistanceSquaredTo(_hero) < 10 * 10
            || !InView(feet, 36f) || !_spatial.OpenGateFoot(feet)) return null;
        var stop = new Vector2((step.ToX + .5f) * tile, (step.ToY + .5f) * tile + 4f);
        return (id, feet, feet.DirectionTo(gate.ToField(stop)));
    }

    private int? PointedStreetSearcher(Vector2 at)
    {
        if (_searchLead != null || _searchWalker != null || _shownSearchLead is not { } shown
            || !TownWalkAllowed || !HitsSearchFigure(at, shown) || PointedSign(at) != null
            || SearcherInsideGate() is not { } worker || worker.Id != shown.Id || worker.Feet != shown.Feet)
            return null;
        return worker.Id;
    }

    private GateParty? PartyEnteringStreet(GateSurvey gate)
    {
        if (_run is not { Autoplay: false, Hero: { Army: < 0, TravelTo: < 0 } hero }
            || _spatialDirty || Peek || _postcardFrame || _sea) return null;
        var party = new GateParty(gate, hero.Id, _walked, _moving);
        if (_searchLead is { Homeward: true } lead && _shownSearchLead?.Id == lead.Id)
            party.Searcher = (lead.Id, new(gate.ToTown(lead.Feet), lead.Walked, lead.Moving));
        for (int i = 0; i < _visualFollowers.Count; ++i)
        {
            int id = _visualFollowers[i].Id;
            var (at, _, gait) = _followerMotion[i + 1];
            if (gait.Person != id || !_stagedFieldActors.Contains(id)) continue;
            party.Companions[id] = new(gate.ToTown(at), gait.Phase, gait.Moving);
        }
        return party;
    }

    private GateParty? ReturningParty(GateFrame frame) =>
        frame is { Exit: not null, Party: { } party } && !_spatialDirty && !OnWay && !Peek && !_sea
        && _run is { Autoplay: false, HeroInCustody: false, Hero: { Army: < 0, TravelTo: < 0 } hero }
        && hero.Id == party.Hero && ReferenceEquals(_spatial?.SurveyedGate, party.Gate)
            ? party : null;

    // The field has already cleared its old trail on Resume. Let the normal
    // joining walker cover the distance from the last visible street step.
    private Vector2? LeavingCompanionFoot(int id)
    {
        if (IncomingGate is not { } frame || ReturningParty(frame) is not { } party
            || !party.Companions.TryGetValue(id, out var step)) return null;
        Vector2 foot = party.Gate.ToField(step.Feet);
        float distance = foot.DistanceSquaredTo(_hero);
        if (distance < 12 * 12 || distance > 60 * 60 || !Walkable(foot) || IsWater(foot)
            || NearGatePost(foot) || CrowdsEscort(foot) || !CanWalkStraight(_hero, foot)
            || _waitingFeet?.DistanceSquaredTo(foot) < 12 * 12 || _watchFeet.Any(p => p?.DistanceSquaredTo(foot) < 12 * 12)
            || _townLights.Exists(p => p.Feet.DistanceSquaredTo(foot) < 10 * 10)) return null;
        return foot;
    }
}

internal sealed partial class TownSpatialView
{
    // A compressed back row can sit over a real lane. Test the actual
    // projected buildings as well as the unscaled street occupancy.
    internal bool OpenGateFoot(Vector2 feet)
    {
        Vector3 basePoint = GroundActorSpatial(feet);
        Vector3 head = basePoint + Vector3.Up * 17f;
        for (int i = 0; i < _gateBuildings.Count; i++)
            if (_gateRoofs[i].Box.IntersectsSegment(basePoint, head)) return false;
        foreach (var box in _gateFurnitureBoxes)
            if (box.IntersectsSegment(basePoint, head)) return false;
        return true;
    }
}

public partial class TownView
{
    private GateParty? PartyLeavingStreet(GateSurvey gate)
    {
        if (_run is not { Autoplay: false, Hero: { Army: < 0, TravelTo: < 0 } hero }) return null;
        var party = new GateParty(gate, hero.Id, _walked, _moving);
        foreach (var npc in _npcs)
            if (!npc.Indoors && npc.Position.DistanceSquaredTo(_hero) <= 60 * 60 && JoinsStreetWalk(npc))
                party.Companions[npc.Id] = new(npc.Position, npc.Walked, npc.Moving);
        return party;
    }

    private void MeetPartyAtGate(GateParty party)
    {
        var gate = party.Gate;
        if (!_arrivalPending || !ReferenceEquals(gate, _streetSurvey) || Inside || _hero != gate.Landing
            || _run?.HeroId != party.Hero) return;
        _walked = party.Phase;
        _moving = party.Moving && _walkPath.Count != 0 && !UiFx.Still;

        // The searcher's stop belongs to the saved work route. Do not move
        // them back to the threshold on a second visit or advance the job.
        if (party.Searcher is { } bearer && _searchShift is { } shift && shift.Key == bearer.Key
            && shift.Person.Position.DistanceSquaredTo(bearer.Pose.Feet) < Tile * Tile)
        {
            shift.Person.Walked = bearer.Pose.Walked;
            shift.Person.Moving = bearer.Pose.Moving && !UiFx.Still;
        }

        foreach (var (id, step) in party.Companions)
        {
            if (_npcs.Find(n => n.Id == id) is not { Indoors: false } npc || !JoinsStreetWalk(npc)) continue;
            Vector2 at = step.Feet;
            float gap = _hero.DistanceSquaredTo(at);
            if (gap < 12 * 12 || gap > 60 * 60 || !IsLocalStop(TileOf(at)) || !ClearPost(at)
                || !OpenHostLane(_hero, at, stayInside: true) || gate.NearGatePost(at, 11f)
                || gate.GateStands.Any(s => (s.Feet + Vector2.Up * 9f).DistanceSquaredTo(at) < 12 * 12)
                || _npcs.Exists(n => n != npc && !n.Indoors && n.Position.DistanceSquaredTo(at) < 12 * 12)) continue;
            npc.Position = at;
            npc.Walked = step.Walked;
            npc.Moving = step.Moving && !UiFx.Still;
            npc.FaceAlong(_hero - at);
        }
    }
}
