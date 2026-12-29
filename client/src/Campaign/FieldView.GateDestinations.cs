using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private bool HasGateVenue(string venue)
    {
        CampaignWorld world = _run!.World;
        foreach (TownLot lot in world.TownPlanOf(_region).Lots)
        {
            var def = world.StructureList[lot.Structure];
            if (!def.Decor && def.Venue == venue) return true;
        }
        return false;
    }

    private string? LessonVenue(DojoCourse? course)
    {
        if (course == null || course.Region != _region || _run is not { } run || run.HeroId != course.Hero
            || run.World.DojoIndexOf(course.Dojo) is not (>= 0 and var hall)) return null;
        string venue = CampaignWorld.DojoAbility(run.World.DojoDefs[hall]) is Ability.Valour or Ability.Command ? "yard" : "school";
        return HasGateVenue(venue) ? venue : null;
    }

    private DojoCourse? CurrentLesson => _run is { Hero: { Army: < 0 } hero } run
        ? run.World.CourseOf(hero.Id) : null;

    internal TownLot? GateDestinationLot { get; private set; }
    internal int? GateDestinationWorker { get; private set; }

    private TownSpatialView.GateTarget? PointedTown(Vector2 point)
    {
        if (!TownWalkAllowed || _postcardFrame || _spatialDirty && SpatialActive
            || point.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(point)
            || PointedSign(point) != null || FieldActionOverlaps(new Rect2(point, Vector2.One))) return null;
        if (SpatialActive) return PointedFieldModel(point).Roof;
        for (int i = _townPieces.Count - 1; i >= 0; i--)
        {
            var (feet, piece) = _townPieces[i];
            TownPiece tile = _town!.Get(piece);
            Vector2 size = tile.Source.Size;
            float depth = tile.Feet;
            if (_fieldArchitecture.TryGetValue(piece, out var flat))
            {
                size = (flat.Art.Source.Size * flat.Scale).Round();
                depth = flat.Art.Feet * flat.Scale;
            }
            if (new Rect2(TownArtOrigin(feet - _camera, size.X, depth), size).HasPoint(point))
                return new TownSpatialView.GateTarget(piece);
        }
        return null;
    }

    private string? GateVenue(TownSpatialView.GateTarget target)
    {
        if (target.Lot is { } lot)
        {
            var world = _run!.World;
            var def = world.StructureList[lot.Structure];
            return !def.Decor && def.Venue == target.Piece && world.TownPlanOf(_region).Lots.Contains(lot)
                ? def.Venue : null;
        }
        return target.Piece switch
        {
            "office" or "temple" or "tavern" or "market" or "smithy" when HasGateVenue(target.Piece) => target.Piece,
            _ => null,
        };
    }

    private bool FollowTownRoof(Vector2 point)
    {
        if (PointedTown(point) is not { } target) return false;
        string? venue = GateVenue(target);
        WalkToTownGate(square: true, venue: venue, lot: venue == null ? null : target.Lot);
        return true;
    }

    private void ShowTownRoof()
    {
        if (_walkTo != null || _moving || _postcardFrame) return;
        Vector2 point = GetLocalMousePosition();
        if (_rallyHit.HasPoint(point) || _travellerHint.HasPoint(point) || ShowReachHint(point)) return;
        if (PointsAtCompany(point))
        {
            if (!_musterHint.HasArea())
                BirdCaption(point + Vector2.Up * 22f, Loc.IsEnglish ? "Walk to barracks" : "군영까지 걷기");
            return;
        }
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)
            || _foxHint.HasPoint(point) || SwallowOverlaps(new Rect2(point, Vector2.One))) return;
        var centre = point + Vector2.Up * 19f;
        if (centre.Y < FieldHeaderHeight + 12f || _captionClockBounds.Grow(24).HasPoint(centre))
            centre = point + Vector2.Down * 23f;
        if ((PointedStreetSearcher(point) ?? PointedStreetHost(point)) is { } worker)
        {
            string name = SearchName(worker);
            BirdCaption(centre, Loc.IsEnglish ? $"Follow {name}" : $"{name} 따라가기");
            return;
        }
        if (_eavesStop is { Venue: { } inn } stop && HostEavesAt(point))
        {
            string name = _run!.PersonName(stop.Person);
            string place = LifeText.Venue(inn);
            BirdCaption(centre, Loc.IsEnglish ? $"Alt+E  Meet {name} at {place}" : $"Alt+E  {place}에서 {name} 만나기");
            return;
        }
        if (PointedTown(point) is not { } target || target.Piece == "gate" && _nearGate) return;
        string title = GateVenue(target) is { } venue ? LifeText.Venue(venue)
            : target.Piece == "gate" ? _run!.RegionName(_region) : Loc.T("마을 광장");
        BirdCaption(centre, Loc.IsEnglish ? $"Walk to {title}" : $"{title}까지 걷기");
    }
}
