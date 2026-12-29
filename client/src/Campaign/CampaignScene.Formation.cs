using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private (CampaignWorld World, int Tick, int Count, Vector2[] Regions, Vector2 Camera, float Zoom)? _marchMarkerStamp;
    private int _gateLayoutVersion;
    private int _formationLeader = -1;
    private bool _formationFigures;
    private (int From, int To, Vector2 Feet)? _personalLeg;
    private readonly List<Rect2> _formationBoxes = new();
    private readonly List<Rect2> _settlementObstacles = new();
    private bool _formationAtlas;
    private int _standingRegion = -1;
    private int _reservedGateCount;

    // ArmyTokens puts the cloth behind the general. Reserve that side only,
    // including the finial and the strength plaque, for both armies and names.
    private Rect2 FormationBounds(Army army, Vector2 feet)
    {
        if (!ShowArmyBanners) return new Rect2(feet.X - 6, feet.Y - 6, 12, 12);
        if (!ShowStrength(army)) return ArmyBadge(feet).Grow(1);
        Rect2 plaque = ArmyPlaque(feet, army.Strength, out _).Grow(1);
        if (!ShowArmyFigures) return ArmyBadge(feet).Grow(1).Merge(plaque);
        if (ArmyAfloat(army)) return new Rect2(feet.X - 25, feet.Y - 44, 50, 58).Merge(plaque);
        if (ArmyTokens.ShortStandard(army)) return new Rect2(feet.X - 23, feet.Y - 23, 35, 26).Merge(plaque);
        if (army.Militia) return new Rect2(feet.X - 13, feet.Y - 22, 26, 36).Merge(plaque);
        if (_run?.Hero is { IsAlive: true } hero && hero.Army == army.Id && army.General == hero.Id
            && army.Node < 0 && army.State == ArmyState.Marching && MapKnowsRegion(army.EdgeFrom) && MapKnowsRegion(army.EdgeTo))
            return new Rect2(feet.X - (ColumnDirection(army).X < 0 ? 12 : 26), feet.Y - 41, 38, 55).Merge(plaque);
        float left = ArmyHeading(army).X < 0 ? 12 : 25;
        return new Rect2(feet.X - left, feet.Y - 41, 37, 55).Merge(plaque);
    }

    // PlaceArmies makes room between garrisons, but a column on its last
    // stretch can be drawn exactly over the defenders. Resolve on the same
    // feet used for drawing and picking. Never displace the actual road.
    private void ResolveMarchMarkers()
    {
        if (_run is null) return;
        // A departure or turn can also change the active leg while paused.
        (int From, int To, Vector2 Feet)? personal = null;
        if (_selectedArmy < 0 && ShowArmyBanners && OnPersonalJourney() && _run.Hero is { } traveller)
        {
            int from = World.LocationOf(traveller), to = traveller.TravelTo;
            if ((uint)from < (uint)_regionPixels.Length && (uint)to < (uint)_regionPixels.Length
                && MapKnowsRegion(from) && MapKnowsRegion(to))
                personal = (from, to, Screen(MapTravelPoint(from, to, HeroLinkProgress(traveller, from))));
        }
        // A paused ship can land or a hero can leave a unit at the same tick.
        int standing = _run is { HeroMode: true, Autoplay: false,
            Hero: { Army: < 0, IsAlive: true, TravelTo: < 0 } walker } ? _run.StationaryTownOf(walker) : -1;
        // Selection can change while the clock and camera are still.
        // Rebuild from original unshifted feet, never from a previous slide.
        if (_formationAtlas != _atlasActive || _formationFigures != ShowArmyFigures
            || _formationLeader != _selectedArmy || _gateLayoutVersion != _run.GateLayoutVersion
            || _standingRegion != standing
            || _personalLeg != personal && _marchMarkerStamp == _armyPlacementStamp)
        {
            _formationAtlas = _atlasActive;
            _standingRegion = standing;
            _formationFigures = ShowArmyFigures;
            _gateLayoutVersion = _run.GateLayoutVersion;
            _formationLeader = _selectedArmy;
            _armyPlacementStamp = _marchMarkerStamp = null;
        }
        _personalLeg = personal;
        PlaceArmies();
        if (_marchMarkerStamp == _armyPlacementStamp) return;
        _marchMarkerStamp = _armyPlacementStamp;
        // Draw and pick the same set. Remote garrisons used to float over
        // the fog where their town mesh and its roads were not yet known.
        if (_run.Explorer != null)
        {
            _armyDrawOrder.RemoveAll(entry =>
            {
                Army army = entry.Army;
                if (_run.Commands(army)) return false;
                // A marching flag gives away the bearing of its next
                // town. Require the same revealed link as the chase sign.
                // Keep an existing road battle at the known end visible.
                bool known = army.Node >= 0 ? MapKnowsRegion(army.Node)
                    : army.State == ArmyState.InBattle ? MapKnowsRegion(army.EdgeFrom) || MapKnowsRegion(army.EdgeTo)
                    : MapKnowsRegion(army.EdgeFrom) && MapKnowsRegion(army.EdgeTo);
                if (known) return false;
                _armyPixels.Remove(army.Id);
                _armyGuideFeet.Remove(army.Id);
                return true;
            });
        }
        if (_tokens != null)
        {
            _tokens.Column = null;
            _tokens.Files.Clear();
        }
        ProjectRegions();
        _formationBoxes.Clear();
        _settlementObstacles.Clear();
        foreach (int r in _regionsInView)
        {
            Vector2 centre = _projectedRegions[r];
            Rect2 walls = SettlementBounds(r, centre);
            if (walls.HasArea()) _settlementObstacles.Add(walls);
            Rect2 flag = SettlementBannerBounds(r, centre);
            if (flag.HasArea()) _settlementObstacles.Add(flag);
        }

        bool figures = ShowArmyFigures;
        Rect2 view = MapFrame.Grow(figures ? 144 : 81);
        float size = Atlas.TownScale(_fitScale * _zoom);
        int frontGate = -1, backGate = -1;
        if (figures && _selectedArmy >= 0 && World.ArmyById(_selectedArmy) is { IsAlive: true, AtSea: false } led
            && _run.Commands(led))
        {
            // Keep army flags, riders and strength plaques clear of both
            // gates, including when a relief column turns on the same road.
            frontGate = MarchOrigin(led);
            backGate = led.Node < 0 ? led.EdgeFrom : -1;
            ReserveGate(frontGate);
            ReserveGate(backGate);
        }
        else if (personal is { } leg)
        {
            ReserveGate(leg.From);
            ReserveGate(leg.To);
        }
        void ReserveGate(int r)
        {
            if ((uint)r >= (uint)_regionPixels.Length || !MapKnowsRegion(r) || World.IsSea(r)) return;
            Vector2 town = Screen(_regionPixels[r]);
            if (!view.HasPoint(town)) return;
            _formationBoxes.Add(GateBounds(r, town));
        }
        _reservedGateCount = _formationBoxes.Count;
        _gateWalker = PlaceGateWalker(standing);
        // The road's click box also includes the small sign above the halo.
        Rect2? walkerClearance = _gateWalker?.Clearance;
        if (personal is { } rider) _formationBoxes.Add(RoadHeroBounds(rider.Feet));
        else if (_gateWalker is { } atGate) _formationBoxes.Add(atGate.Clearance);
        else if (_run is { HeroMode: true, Hero: { IsAlive: true, Army: < 0 } hero }
            && World.LocationOf(hero) is var here && (uint)here < (uint)_projectedRegions.Length)
        {
            Vector2 feet = (uint)hero.TravelTo < (uint)_projectedRegions.Length
                ? Screen(MapTravelPoint(here, hero.TravelTo, HeroLinkProgress(hero, here)))
                : StandingFeet(_projectedRegions[here]);
            var body = ShowArmyBanners ? new Rect2(feet.X - 14, feet.Y - 22, 28, 28)
                : new Rect2(feet.X - 6, feet.Y - 6, 12, 12);
            if (!ShowArmyBanners) walkerClearance = body;
            _formationBoxes.Add(body);
        }
        _regionLabels.ReserveWalker(walkerClearance);
        if (!ShowArmyBanners)
        {
            // Keep distant pins individually addressable without testing
            // every army against every other army on the whole continent.
            _stationaryArmyLayout.Reset(Vector2.One * 9);
            foreach (Rect2 body in _formationBoxes) _stationaryArmyLayout.Place(body.GetCenter());
            // A 5 x 5 pin must intersect the frame before it can compete for
            // a slot. Keep its full selection ring inside after the slide.
            Rect2 visible = MapFrame.Grow(2), limits = MapFrame.Grow(-6);
            int shown = 0;
            for (int i = 0; i < _armyDrawOrder.Count; i++)
            {
                Army army = _armyDrawOrder[i].Army;
                Vector2 foot = _armyPixels[army.Id];
                if (!visible.HasPoint(foot)) continue;
                Vector2 pin = _stationaryArmyLayout.Place(foot, limits);
                _armyPixels[army.Id] = pin;
                _armyDrawOrder[shown++] = (army, pin.Y);
                _formationBoxes.Add(FormationBounds(army, pin));
            }
            // ArmyAt reads this same list. Retain off-screen coordinates in
            // _armyPixels so cycling through armies can still pan to them.
            _armyDrawOrder.RemoveRange(shown, _armyDrawOrder.Count - shown);
            return;
        }

        foreach (var (army, _) in _armyDrawOrder)
        {
            if (army.Node < 0) continue;
            var feet = _armyPixels[army.Id];
            if (!view.HasPoint(feet)) continue;
            Vector2 town = Screen(_regionPixels[army.Node]);
            bool sea = World.IsSea(army.Node);
            if (!sea)
            {
                feet.X += figures ? 10 : 6;
                feet.Y -= RoofClearance(army.Node, size, 0);
                feet = GarrisonFoot(army, town, feet);
            }
            Vector2 placed = MarchFoot(army, feet, town, Vector2.Zero);
            if (!sea || placed != feet) _armyGuideFeet[army.Id] = town;
            _armyPixels[army.Id] = placed;
        }

        // Stable army order for opposing columns crossing the same point.
        // The link's actual curve replaces the old stack-by-link offsets.
        foreach (Army army in World.Armies)
        {
            if (!army.IsAlive || army.Node >= 0 || !_armyPixels.ContainsKey(army.Id)) continue;
            int from = army.EdgeFrom, to = army.EdgeTo;
            float t = ArmyLinkProgress(army);
            Vector2 fit = MapTravelPoint(from, to, t);
            Vector2 point = Screen(fit);
            if (!view.HasPoint(point)) continue;

            // At either gate the marker belongs on the road side of the
            // junction. Look *ahead* on departure and *back* on approach.
            // Use the same bend and progress as the road, even on a U-turn.
            int gate = t < .5f ? from : to;
            float distance = fit.DistanceTo(_regionPixels[gate]) * _zoom;
            float sample = Mathf.MoveToward(t, .5f, .12f);
            Vector2 inward = (MapTravelPoint(from, to, sample) - fit).Normalized();
            // Ease out of the gate offset without ever running past the
            // midpoint on a short road or holding the rider still on it.
            float middle = fit.DistanceTo(MapTravelPoint(from, to, .5f)) * _zoom;
            Vector2 preferred;
            bool ground = figures && army.State == ArmyState.Marching && !ArmyAfloat(army)
                && MapKnowsRegion(from) && MapKnowsRegion(to);
            if (ground)
            {
                // A fixed lift above the roof puts a southbound column on
                // the *north* road. Slide down the actual bend instead.
                Vector2 town = Screen(_regionPixels[gate]);
                Rect2 roof = gate == frontGate || gate == backGate ? GateBounds(gate, town)
                    : new Rect2(town.X - 11 * size, town.Y - 16 * size, 22 * size, 24 * size);
                float clearance = ExitDistance(FormationBounds(army, town), roof, inward);
                float fraction = middle < 1 ? 0 : Mathf.Clamp((clearance - .6f * distance) / middle, 0, .72f);
                preferred = fraction == 0 ? point : Screen(MapTravelPoint(from, to, Mathf.Lerp(t, .5f, fraction)));
            }
            else
            {
                float lead = Mathf.Min(.55f * middle, Mathf.Max(0f, (figures ? 15 : 9) - .5f * distance));
                preferred = point + inward * lead;
                preferred.Y -= 13 + RoofClearance(gate, size, distance + lead);
            }
            _armyPixels[army.Id] = MarchFoot(army, preferred.Round(), point, inward, ground);
            _armyGuideFeet[army.Id] = point;
        }

        // The leader lines are drawn on top of the terrain and its actors.
        // Stop at the edge of the gate, leaving the road and the hit point intact.
        for (int i = 0; i < _armyDrawOrder.Count; i++)
        {
            var army = _armyDrawOrder[i].Army;
            var feet = _armyPixels[army.Id];
            _armyDrawOrder[i] = (army, feet.Y);
            if (!_armyGuideFeet.TryGetValue(army.Id, out var origin)) continue;
            for (int j = 0; j < _reservedGateCount; j++)
            {
                Rect2 gate = _formationBoxes[j];
                if (!gate.HasPoint(origin)) continue;
                Vector2 forward = origin.DirectionTo(feet);
                float trim = ExitDistance(new Rect2(origin, Vector2.Zero), gate, forward);
                if (origin.DistanceTo(feet) <= trim + 2) _armyGuideFeet.Remove(army.Id);
                else _armyGuideFeet[army.Id] = origin + forward * trim;
                break;
            }
        }
        if (figures)
        {
            PlaceMarchingFiles();
            if (_tokens != null)
                foreach (var file in _tokens.Files) _formationBoxes.Add(file.Bounds);
        }
        _armyDrawOrder.Sort(static (a, b) =>
        {
            int depth = a.Y.CompareTo(b.Y);
            return depth != 0 ? depth : a.Army.Id.CompareTo(b.Army.Id);
        });
    }

    private bool AtSettlement(Vector2 point)
    {
        foreach (Rect2 obstacle in _settlementObstacles)
            if (obstacle.HasPoint(point)) return true;
        return false;
    }

    // Try slots around this roof before sliding along the crowded front.
    // Flags, walls and neighbouring roofs are soft constraints. A company
    // must never cover another company, the player's figure or a watched gate.
    private Vector2 GarrisonFoot(Army army, Vector2 town, Vector2 fallback)
    {
        if (!MapFrame.HasPoint(town)) return fallback;
        Rect2 roof = SettlementBounds(army.Node, town);
        if (!roof.HasArea()) return fallback;
        for (int i = 0; i < _reservedGateCount; i++)
            if (_formationBoxes[i].HasPoint(town)) roof = roof.Merge(_formationBoxes[i]);
        Rect2 shape = FormationBounds(army, Vector2.Zero);
        float left = Mathf.Floor(roof.Position.X - shape.End.X - 2);
        float right = Mathf.Ceil(roof.End.X - shape.Position.X + 2);
        float top = Mathf.Floor(roof.Position.Y - shape.End.Y - 2);
        float bottom = Mathf.Ceil(roof.End.Y - shape.Position.Y + 2);
        Vector2 best = fallback;
        float cost = float.MaxValue;
        Try(town.X, top);
        Try(left, town.Y);
        Try(right, town.Y);
        Try(town.X, bottom);
        Try(left, top);
        Try(right, top);
        Try(left, bottom);
        Try(right, bottom);
        if (cost >= 10000f)
        {
            // A harbour often has only a narrow bank on the landward side.
            // Search that bank before accepting a marker out at sea.
            for (int step = -2; step <= 2; step++)
            {
                Try(left - 8, town.Y + step * 9);
                Try(right + 8, town.Y + step * 9);
                Try(town.X + step * 8, top - 8);
                Try(town.X + step * 8, bottom + 8);
            }
        }
        return best;

        void Try(float x, float y)
        {
            var feet = new Vector2(x, y);
            var box = new Rect2(feet + shape.Position, shape.Size);
            float score = feet.DistanceSquaredTo(town) + GarrisonWaterCost(feet);
            if (score >= cost || !MapFrame.Encloses(box) || FindOverlap(box, -1, out _)) return;
            foreach (Rect2 obstacle in _settlementObstacles)
            {
                if (!box.Intersects(obstacle)) continue;
                Vector2 overlap = box.Intersection(obstacle).Size;
                score += overlap.X * overlap.Y * 18;
                if (score >= cost) return;
            }
            (best, cost) = (feet, score);
        }
    }

    private Rect2 GateBounds(int region, Vector2 town) => _run?.LastGateClash(region) != null
        ? new(town.X - 57, town.Y - 29, 114, 59)
        : new(town.X - 29, town.Y - 25, 58, 50);

    // Both rectangles overlap. Advance only until the first separating
    // axis clears, including the flag above and the plaque below the rider.
    private static float ExitDistance(Rect2 marker, Rect2 obstacle, Vector2 direction)
    {
        if (direction == Vector2.Zero) return 0;
        // Round escape distances outwards. A subpixel overlap must clear
        // one edge even after the eventual step is rounded to pixels.
        Vector2 back = (obstacle.Position - marker.End).Floor();
        Vector2 forward = (obstacle.End - marker.Position).Ceil();
        float x = direction.X == 0 ? float.PositiveInfinity : (direction.X < 0 ? back.X : forward.X) / direction.X;
        float y = direction.Y == 0 ? float.PositiveInfinity : (direction.Y < 0 ? back.Y : forward.Y) / direction.Y;
        return Mathf.Min(x, y);
    }

    // Match the capped town models. Once clear of a roof, let the plaque
    // travel just above its road contact instead of floating at town height.
    private float RoofClearance(int gate, float size, float distance)
    {
        if (!ShowArmyFigures || World.IsSea(gate)) return 4;
        bool seat = World.RegionData(gate).Capital || _seats.Contains(gate);
        return Mathf.Max(6, Mathf.Ceil((seat ? 19 : 15) * size - distance * .5f));
    }

    private Vector2 MarchFoot(Army army, Vector2 preferred, Vector2 contact, Vector2 inward, bool ground = false)
    {
        Rect2 box = FormationBounds(army, preferred);
        float footOffset = ground ? preferred.X - box.Position.X : -1;
        Rect2 frame = ground ? MapFrame.Grow(-3) : MapFrame;
        bool visible = MapFrame.HasPoint(contact);
        if (visible)
        {
            Vector2 clamped = box.Position.Clamp(frame.Position, frame.End - box.Size);
            preferred += clamped - box.Position;
            box.Position = clamped;
        }
        Vector2 best = Vector2.Zero;
        float cost = float.MaxValue;
        bool foundInside = false;
        if (FindOverlap(box, footOffset, out _))
        {
            // Slide to the first free edge along the leg or either axis.
            // A slightly longer slide beats crossing to the wrong street.
            if (inward != Vector2.Zero) TrySlide(inward);
            TrySlide(Vector2.Left);
            TrySlide(Vector2.Right);
            TrySlide(Vector2.Up);
            TrySlide(Vector2.Down);
        }
        _formationBoxes.Add(new Rect2(box.Position + best, box.Size));
        return preferred + best;

        void TrySlide(Vector2 direction)
        {
            Rect2 trial = box;
            while (FindOverlap(trial, footOffset, out Rect2 occupied))
            {
                trial.Position += (direction * ExitDistance(trial, occupied, direction)).Round();
                if (foundInside && trial.Position.DistanceSquaredTo(box.Position) >= cost) return;
            }
            bool inside = !visible || frame.Encloses(trial);
            if (foundInside && !inside) return;
            Vector2 delta = trial.Position - box.Position;
            float backwards = Mathf.Max(0, -delta.Dot(inward));
            float score = delta.LengthSquared() + 5 * backwards * backwards;
            if (inside != foundInside || score < cost)
                (foundInside, cost, best) = (inside, score, delta);
        }
    }

    private bool FindOverlap(Rect2 box, float footOffset, out Rect2 occupied)
    {
        for (int i = 0; i < _formationBoxes.Count; i++)
        {
            Rect2 other = _formationBoxes[i];
            if (i < _reservedGateCount && footOffset >= 0 && box.End.Y <= other.Position.Y + 8)
            {
                // Only the plaque can touch the narrow roof ridge. Leave
                // half a gate (ridge + plaque) either side of the foot,
                // without pushing the whole flag onto an adjacent street.
                other.Position += Vector2.Right * (box.Size.X - footOffset);
                other.Size -= Vector2.Right * box.Size.X;
            }
            if (!box.Intersects(other)) continue;
            occupied = other;
            return true;
        }
        occupied = default;
        return false;
    }
}
