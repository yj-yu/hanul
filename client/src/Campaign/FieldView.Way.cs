using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The wild way between two towns, walked in pixels: when the hero sets out from a town's country the field turns into
/// the long strip of open country to the next town (a meadow road, hunting grounds, a marsh, a desert track, a mountain
/// pass ...), the hero walking it at the pace of the journey. Any step off the road stops the journey; then the hero may
/// stalk the beasts of the way, gather what grows there, pick over a battle's leavings or meet a spirit beast, and walk
/// on again (R). The road's width shows how worn the way is, the game how wild.
/// </summary>
public partial class FieldView
{
    private const int WayWidth = 1500;
    private const int WayHeight = 420;
    private const float BeastReach = 26f;
    private static readonly Vector2[] TexturedEllipseOutline = EllipseDirections(28);
    private readonly Vector2[] _texturedEllipsePoints = new Vector2[TexturedEllipseOutline.Length];
    private readonly Vector2[] _texturedEllipseUv = new Vector2[TexturedEllipseOutline.Length];
    private readonly Color[] _texturedEllipseColors = new Color[TexturedEllipseOutline.Length];

    private readonly List<WayBeast> _beasts = new();
    private readonly List<WayNode> _nodes = new();
    private readonly List<(Vector2 Centre, Vector2 Radii)> _mud = new();
    private readonly List<Vector2> _leavings = new();
    private Vector2[] _wayRoad = Array.Empty<Vector2>();
    private float[] _roadDistance = Array.Empty<float>();
    private float _columnMargin;
    private bool _fastRoadTrailRecorded;
    private int _way = -1;
    private int _wayFrom = -1;
    private int _wayTo = -1;
    private int _wayTotal = 1;
    private bool _wayCliffs;
    private bool _wayCliffDetour;
    private bool _waySea;
    private bool _wayRiver;
    private bool _reverseFord;
    private int _pendingHaltTick = -1;
    private bool _wayPeatPonds;
    private (int Tick, bool Halted, bool Busy, int? RestUntil, bool Held, bool Ready, bool Returning, bool AtRoadPaused, bool Paused, string Language)? _wayHeaderStamp;
    private Label? _wayOriginLabel;
    private Label? _wayDestinationLabel;
    private Control? _wayProgressHint;
    private Vector2 _journeyTrackBounds;
    private float _journeyTrackProgress;
    private (int Percent, string Language, bool Map)? _journeyProgressHintStamp;
    private readonly Vector2[] _journeyMarker = new Vector2[4];
    private bool _resuming;
    private HBoxContainer? _roadActionRow;
    private Button? _roadReturnButton;
    private bool _namesNearbyBeast;
    private WayBeast? _nearBeast;
    private WayNode? _nearNode;
    private WayBeast? _cardBeast;
    private WayNode? _cardNode;
    private WayBeast? _pendingBeast;
    private WayNode? _pendingNode;
    private WildArt? _wildArt;
    private bool _screenshotCard;
    private int _screenshotRoad;


    private int FieldWidth => _way >= 0 ? WayWidth : 960;

    private int FieldHeight => _way >= 0 ? WayHeight : 600;

    /// <summary>Whether the field shows a wild way between towns rather than a town's country.</summary>
    public bool OnWay => _way >= 0;

    private bool WayCardOpen => CardOpen && (_cardBeast is not null || _cardNode is not null);

    /// <summary>Screenshot tooling: the hero sets out from where they stand along a way out of it (of the named kind when one leads there).</summary>
    public void SetOutForScreenshot(string kind, bool card = false, int road = 0)
    {
        _screenshotCard = card;
        _screenshotRoad = road;
        if (_run?.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int best = -1;
        foreach (int n in world.LinksOf(hero.Region))
        {
            int w = world.WayBetween(hero.Region, n);
            if (w >= 0 && (best < 0 || world.WildOf(world.Ways[w]).Id.Name == kind))
            {
                best = n;
            }
        }

        if (best >= 0)
        {
            if (road >= 2 && world.WayBetween(hero.Region, best) is int barred and >= 0)
            {
                world.Ways[barred].Camp = 7;
                world.Ways[barred].Loot = 64;
            }

            _run.Travel(best);
        }
    }

    // ---------------------------------------------------------------- layout

    private void LayOutWay(int way, int from, int to)
    {
        CampaignWorld world = _run!.World;
        _spatialDirty = true;
        _flatChannelBank = null;
        _flatChannelWater = null;
        Array.Clear(_flatChannelReeds);
        _stillChannelReeds = null;
        CancelFieldWalk();
        _way = way;
        _tideFork = null;
        _sortieCompany = null;
        _wayHeaderStamp = null;
        _wayFrom = from;
        _wayTo = to;
        ClearFieldPlaces();
        _waterfallSites.Clear();
        _decor.Clear();
        _flatDecorationDrawers = Array.Empty<Action>();
        _seas.Clear();
        _flatPeatPools = null;
        _bridges.Clear();
        _solid.Clear();
        _townPieces.Clear();
        _roads.Clear();
        ClearGateApproach();
        _flatRoadSurfaces.Clear();
        _flatPaving = null;
        _roadIsHighway.Clear();
        _beasts.Clear();
        ClearSearchTrail();
        _workedNode = null;
        _nodes.Clear();
        _mud.Clear();
        _flatMudBeds = null;
        _leavings.Clear();
        CloseRoadCard();
        _hasTown = false;
        _sea = false;
        _river = false;
        _resuming = false;
        _wildArt ??= WildArt.Load();
        Way data = world.Ways[way];
        WildDef kind = world.WildOf(data);
        var rng = new Random(unchecked((int)(world.Seed * 2654435761UL) ^ (way * 104729 + 31)));
        Character hero = _run.Hero!;
        _wayCliffDetour = world.IsFollowingCliffDetour(hero);
        string ground = _wayCliffDetour ? "mountain" : kind.Ground;
        _flatJungleGround = ground == "jungle";
        _tile = _ground?.Tile(ground);
        _waterTile = _ground?.Tile("water");
        _waySea = kind.Sea && !_wayCliffDetour;
        _flatFordWater = null;
        _pendingHaltTick = -1;
        _fordRod = null;
        _fordWalk = null;
        _ford = null;
        _wayRiver = kind.Id.Name == "river_ford";
        // On turning back the rider reverses direction, not the landscape.
        _reverseFord = _wayRiver || MarchArmy != null ? FordRunsLeft(world, from, to)
            : world.IsReturningOnRoad(hero);
        _wayCliffs = ground == "mountain";
        _wayPeatPonds = ground == "marsh";
        _wayTotal = Math.Max(1, hero.ArriveTick - world.Tick);

        // Geometry always runs left to right. A ferry road keeps its banks and
        // landmarks in the same place when approached from the opposite end.
        var road = new Vector2[_wayCliffs ? 121 : 48];
        float phase = (float)rng.NextDouble() * Mathf.Tau;
        for (int i = 0; i < road.Length; i++)
        {
            float t = i / (road.Length - 1f);
            float x = 34 + t * (WayWidth - 68);
            float y = WayHeight / 2f + Mathf.Sin(t * 5.2f + phase) * 46f + Mathf.Sin(t * 13f + phase * 2) * 10f;
            if (_waySea)
            {
                y -= 40;
            }

            road[i] = new Vector2(x, y);
        }

        if (_wayRiver) _ford = new FieldFord(road, WayWidth);
        _wayRoad = road;
        _roadDistance = new float[road.Length];
        for (int i = 1; i < road.Length; i++)
        {
            _roadDistance[i] = _roadDistance[i - 1] + road[i - 1].DistanceTo(road[i]);
        }
        // Make space on the road for the files which have already left the
        // square. Use the same space at either end so a turn keeps its footing.
        _columnMargin = 0f;
        if (MarchArmy is { } company)
        {
            int files = ColumnPlaces(company.FullStrength);
            int longest = Math.Max(ScoutCount(files), files - ScoutCount(files));
            if (longest > 0) _columnMargin = (FileGap(longest - 1) + 5f) / (WayWidth - 68f);
        }
        Array.Clear(_roadWalkSamples);
        _firstRoadDistance = RoadDistance(FirstRoadPoint);
        _lastRoadDistance = RoadDistance(LastRoadPoint);
        _mountainRelief = null;
        _flatMountainScenery = null;
        _flatShore = null;
        _flatShoreWater = null;
        _flatSeaMist = null;
        _seaMist = 0f;
        if (_wayCliffs)
        {
            MapPoint a = world.RegionData(_reverseFord ? to : from).Position;
            MapPoint b = world.RegionData(_reverseFord ? from : to).Position;
            _mountainRelief = new FieldRelief(Terrain.Mountain, road,
                TownSpatialView.CliffValleySide(new Vector2(b.X - a.X, b.Y - a.Y)));
            foreach (FieldRelief.Cairn cairn in _mountainRelief.Cairns)
            {
                _solid.Add(cairn.Footprint);
            }
        }
        _roads.Add(road);
        _roadIsHighway.Add(CampaignWorld.IsTrodden(data));
        _exits.Add(new Exit(_reverseFord ? to : from, road[0] - new Vector2(14, 0), false, true));
        _exits.Add(new Exit(_reverseFord ? from : to, road[^1] + new Vector2(14, 0), false, true));

        // The sea along the shore, the cliffs of a pass, the ponds and mires of wet ground.
        if (_waySea)
        {
            _seas.Add((new Vector2(WayWidth / 2f, WayHeight + 29), new Vector2(WayWidth * 0.9f, 183)));
        }

        if (_wayCliffs)
        {
            _solid.Add(new Rect2(0, 0, WayWidth, 53));
            _solid.Add(new Rect2(0, WayHeight - 22, WayWidth, 22));
        }

        if (_wayRiver)
        {
            _seas.Add(_ford!.Basin);
        }

        if (kind.Wet)
        {
            for (int i = 0; i < 14; i++)
            {
                var c = new Vector2(rng.Next(80, WayWidth - 80), rng.Next(40, WayHeight - 40));
                if (NearRoad(c, 50) || _ford?.BankDistance(c) < 70f)
                {
                    continue;
                }

                if (i % 2 == 0)
                {
                    _seas.Add((c, new Vector2(rng.Next(24, 60), rng.Next(12, 26))));
                }
                else
                {
                    _mud.Add((c, new Vector2(rng.Next(30, 70), rng.Next(14, 30))));
                }
            }
        }

        // Growth, thick where the kind is wooded and sparse in sand and grass; a wild way grows over its edges.
        IReadOnlyList<string> pieces = _ground?.OpenPieces(ground) ?? Array.Empty<string>();
        int count = ground switch
        {
            "forest" or "jungle" => 260,
            "desert" or "steppe" => 70,
            "mountain" or "hills" => 150,
            _ => 120,
        };
        float roadClear = CampaignWorld.IsWild(data) ? 10 : 18;
        for (int i = 0; i < count && pieces.Count > 0 && _ground is not null; i++)
        {
            var feet = new Vector2(rng.Next(8, WayWidth - 8), rng.Next(18, WayHeight - 6));
            if ((_mountainRelief is not null && !_mountainRelief.OnLedge(feet)) || IsWater(feet) ||
                NearRoad(feet, roadClear) || CrowdsFord(feet) || feet.X < 60 || feet.X > WayWidth - 60)
            {
                continue;
            }

            if (_ground.Piece(pieces[rng.Next(pieces.Count)], feet) is { } piece)
            {
                _decor.Add(piece);
            }
        }

        if (kind.Wet)
        {
            foreach ((Vector2 centre, Vector2 radii) in _seas)
            {
                for (int k = 0; k < 4 && _ground is not null; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.Tau;
                    Vector2 feet = centre + new Vector2(Mathf.Cos(a) * (radii.X + 4), Mathf.Sin(a) * (radii.Y + 3));
                    if (!CrowdsFord(feet) && _ground.Piece(k % 3 == 0 ? "lily" : "reeds", feet) is { } reed)
                    {
                        _decor.Add(reed);
                    }
                }
            }
        }

        if (_wayCliffs && _ground is not null)
        {
            for (int x = 6; x < WayWidth; x += 18)
            {
                if (_ground.Piece(rng.Next(3) == 0 ? "ice_rock" : "boulder", new Vector2(x + rng.Next(-4, 5), 26 + rng.Next(0, 6))) is { } top)
                {
                    _decor.Add(top);
                }

                if (_ground.Piece(rng.Next(2) == 0 ? "scree" : "boulder", new Vector2(x + rng.Next(-4, 5), WayHeight - 4)) is { } bottom)
                {
                    _decor.Add(bottom);
                }
            }
        }

        if (_waySea && MarchArmy == null && world.IsTidalCrossing(hero))
        {
            var fork = _tideFork = BuildTideFork();
            _decor.RemoveAll(piece => fork.NearStones(piece.Feet, 22f));
        }
        _decor.Sort(static (a, b) => a.Feet.Y.CompareTo(b.Feet.Y));

        // A battle's leavings strewn about the middle of the way.
        Vector2? shoulder = !_waySea && !_wayCliffDetour && _march == null
            && kind.Remains != null && RecentLoss(world) ? WreckShoulder() : null;
        // Reserve both working positions after scattering scenery. A spent cart
        // no longer has a gather model to clear the canopy on a later visit.
        // Leave the same opening in both views without changing the RNG stream.
        if (shoulder is { } clearing)
        {
            var bearer = clearing + new Vector2(-23, -6);
            var approach = clearing + Vector2.Down * 14;
            _decor.RemoveAll(piece => piece.Feet.DistanceSquaredTo(clearing) < 31 * 31
                || piece.Feet.DistanceSquaredTo(bearer) < 24 * 24
                || piece.Feet.DistanceSquaredTo(approach) < 24 * 24);
        }
        if (data.Remains < CampaignWorld.SpentStock) _spentWreck = shoulder;
        if (!_wayCliffDetour && data.Remains >= CampaignWorld.SpentStock)
        {
            int strewn = 6 + data.Remains / 100;
            for (int i = 0; i < strewn; i++)
            {
                Vector2 at = RoadPoint(0.35f + (float)rng.NextDouble() * 0.3f) + new Vector2(rng.Next(-60, 61), rng.Next(-50, 51));
                if (_ford is null || (DryWayGround(at) && !CrowdsFord(at)))
                {
                    _leavings.Add(at);
                }
            }

            if (kind.Remains is not null)
            {
                Vector2 usual = RoadPoint(0.5f) + new Vector2(18, 22);
                Vector2? spot = DryWayGround(usual) ? usual : OpenSpot(rng, 0.2f, 0.8f, 20);
                if ((shoulder ?? spot) is { } dry)
                {
                    var site = new WayNode(-1, dry, "remains");
                    _nodes.Add(site);
                    MarkSearchTrail(world, site);
                }
            }
        }

        if (!_wayCliffDetour)
        {
            LayBeasts(world, way, kind, rng);
            LayNodes(world, way, kind, rng);
        }
        LayMarchForks(world);
    }

    private bool CrowdsFord(Vector2 feet)
    {
        if (_ford is not { } ford) return false;
        // Keep both landings below the bridge open when fishing shifts banks.
        float downstream = feet.Y - ford.Deck.End.Y;
        float clearance = downstream is > 0f and < 46f ? 27f : 10f;
        return ford.BankDistance(feet) < clearance || ford.Deck.Grow(10f).HasPoint(feet);
    }

    private void LayBeasts(CampaignWorld world, int way, WildDef kind, Random rng)
    {
        Way data = world.Ways[way];
        var about = new List<int>();
        for (int b = 0; b < kind.Creatures.Count; b++)
        {
            if (!kind.Creatures[b].Spirit && world.BeastAbout(way, b))
            {
                about.Add(b);
            }
        }

        int count = about.Count == 0 ? 0 : Math.Clamp(data.Game / 80, data.Game >= CampaignWorld.SpentStock ? 1 : 0, 12);
        for (int i = 0; i < count; i++)
        {
            // Spread along the whole way so every stretch of the walk has something moving in it.
            int b = about[rng.Next(about.Count)];
            float at = 0.06f + (i + (float)rng.NextDouble()) / count * 0.88f;
            Vector2? home = OpenSpot(rng, Math.Max(0.04f, at - 0.04f), Math.Min(0.96f, at + 0.04f), 40);
            float phase = (float)rng.NextDouble() * 10f;
            if (home is { } feet)
            {
                _beasts.Add(new WayBeast(b, feet, kind.Creatures[b].Temper == "fierce", false, phase));
            }
        }

        for (int b = 0; b < kind.Creatures.Count; b++)
        {
            if (kind.Creatures[b].Spirit && world.BeastAbout(way, b))
            {
                if (OpenSpot(rng, 0.55f, 0.85f, 90) is { } home)
                {
                    _beasts.Add(new WayBeast(b, home, false, true, 0f));
                }
                break;
            }
        }
    }

    private void LayNodes(CampaignWorld world, int way, WildDef kind, Random rng)
    {
        Way data = world.Ways[way];
        var here = new List<int>();
        for (int g = 0; g < kind.Gathers.Count; g++)
        {
            WildGatherDef def = kind.Gathers[g];
            bool season = def.Seasons.Count == 0 || (world.CurrentSeason is { } s && Contains(def.Seasons, s.Id));
            if (season && (!def.Rare || CampaignWorld.IsWild(data)))
            {
                here.Add(g);
            }
        }

        int count = here.Count == 0 ? 0 : Math.Clamp(data.Bounty / 160, 0, 6);
        for (int i = 0; i < count; i++)
        {
            int g = here[i % here.Count];
            if (OpenSpot(rng, 0.08f, 0.94f, 30) is { } spot)
            {
                string look = kind.Gathers[g].Look;
                bool atFord = look == "fish" && i == 0 && _ford is not null;
                WaterGatherBank? bank = atFord ? FordLanding(world, data)
                    : look is "fish" or "trap" or "shell" ? FindWaterGatherBank(spot) : null;
                var node = new WayNode(g, bank?.Feet ?? spot, look, bank?.Water);
                if (atFord) _fordRod = node;
                _nodes.Add(node);
            }
        }
    }

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Prefer a dry spot off the road, but never place an encounter on impassable ground.</summary>
    private Vector2? OpenSpot(Random rng, float from, float to, float offRoad)
    {
        return RoadsidePlacement.TryChoose(Candidates(), DryWayGround,
            p => !NearRoad(p, offRoad), out Vector2 spot) ? spot : null;

        IEnumerable<Vector2> Candidates()
        {
            for (int tries = 0; tries < 30; tries++)
            {
                yield return new Vector2(WayWidth * (from + (float)rng.NextDouble() * (to - from)),
                    rng.Next(40, WayHeight - 30));
            }

            // A narrow pass may not have room for the desired clearance. Sample both shoulders and the
            // road itself, staying inside this stretch and consuming no extra random numbers.
            float side = _mountainRelief?.ValleySide ?? 1f;
            float[] offsets = { offRoad, -offRoad, 44f, -44f, 24f, -24f, 0f };
            for (int i = 0; i <= 4; i++)
            {
                Vector2 road = RoadPoint(Mathf.Lerp(from, to, i / 4f));
                foreach (float offset in offsets)
                {
                    yield return road + new Vector2(0f, offset * side);
                }
            }
        }
    }

    private static bool FordRunsLeft(CampaignWorld world, int from, int to)
    {
        MapPoint a = world.RegionData(from).Position;
        MapPoint b = world.RegionData(to).Position;
        // West is left. Use north first on vertical links and keep coincident
        // map pins stable even if a content pack uses the same coordinates.
        return a.X != b.X ? a.X > b.X : a.Y != b.Y ? a.Y > b.Y : from > to;
    }

    private void FaceFord()
    {
        // A restored camp also uses the road tangent to place its fire and bedding.
        float progress = WayProgress();
        FaceTravel(WalkingPoint(progress + 0.01f) - WalkingPoint(progress - 0.01f));
    }

    // All travellers share this projection. The middle of the road, including
    // the ford, stays fixed. Orders and the progress strip use simulation time.
    private float RoadStation(float progress)
    {
        float t = Mathf.Clamp(_reverseFord ? 1f - progress : progress, 0f, 1f);
        if (_columnMargin <= 0f || _march is not { } leg) return t;
        // Keep the actual junction and the enemy flag within reach of the
        // pursuit camera. Everyone uses the commander's nearest end, even
        // when sampling positions on the far side of a bend.
        bool inbound = leg.Progress > .5f;
        if (OnContact || !ClearGateMarch(leg, inbound ? leg.To : leg.From, inbound ? leg.From : leg.To)) return t;
        float inset = _columnMargin * (1f - Mathf.SmoothStep(0f, .4f, Mathf.Min(t, 1f - t)));
        return t < .5f ? t + inset : t - inset;
    }

    private Vector2 RoadAt(float progress) => RoadPoint(RoadStation(progress));

    /// <summary>Position in the fixed left-to-right coordinate system of the terrain.</summary>
    private Vector2 RoadPoint(float t)
    {
        if (_wayRoad.Length == 0)
        {
            return Vector2.Zero;
        }

        float f = Mathf.Clamp(t, 0f, 1f) * (_wayRoad.Length - 1);
        int i = Math.Min((int)f, _wayRoad.Length - 2);
        return _wayRoad[i].Lerp(_wayRoad[i + 1], f - i);
    }

    private float RoadDistance(float t)
    {
        if (_roadDistance.Length < 2)
        {
            return 0f;
        }

        float f = RoadStation(t) * (_roadDistance.Length - 1);
        int i = Math.Min((int)f, _roadDistance.Length - 2);
        float distance = Mathf.Lerp(_roadDistance[i], _roadDistance[i + 1], f - i);
        return _reverseFord ? _roadDistance[^1] - distance : distance;
    }

    private bool InMud(Vector2 p)
    {
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            if (((p - centre) / radii).LengthSquared() < 1f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How fast the hero walks here: mud and mire halve it.</summary>
    private float Footing(Vector2 p) => _way >= 0 && InMud(p) ? 0.5f : 1f;

    /// <summary>How far along the way the journey is, 0 at the town left behind and 1 at the next.</summary>
    private float WayProgress()
    {
        if (_march is { } leg) return leg.Progress;
        if (_run?.Hero is not { TravelTo: >= 0 } hero)
        {
            return 1f;
        }

        if (_run.World.RecordedRoadProgress(hero) is int progress)
        {
            return progress / 1000f;
        }

        int left = Math.Max(0, hero.ArriveTick - _run.World.Tick);
        return Mathf.Clamp(1f - left / (float)_wayTotal, 0f, 1f);
    }

    // A reversal swaps the simulation endpoints. The terrain, foraging sites
    // and the animals already walking on it still occupy the same coordinates.
    // Keep the live mesh only for an uninterrupted personal land journey.
    private bool TurnOnCurrentGround(CampaignWorld world, Character hero, int way)
    {
        if (way != _way || _waySea || _wayRiver || _wayCliffDetour || _reverseFord
            || hero.Region != _wayTo || hero.TravelTo != _wayFrom || _roadDistance.Length < 2
            || !world.IsReturningOnRoad(hero) || world.IsFollowingCliffDetour(hero))
            return false;

        CancelFieldWalk();
        CloseRoadCard();
        ClearSearchTrail();
        _workedNode = null;
        _resuming = false;
        _pendingHaltTick = -1;
        _wayHeaderStamp = null;
        (_wayFrom, _wayTo) = (_wayTo, _wayFrom);
        _wayTotal = Math.Max(1, hero.ArriveTick - world.Tick);
        _reverseFord = true;
        Array.Clear(_roadWalkSamples);
        _firstRoadDistance = RoadDistance(FirstRoadPoint);
        _lastRoadDistance = RoadDistance(LastRoadPoint);
        _spatial?.RefreshFieldPicture();
        return true;
    }

    // ---------------------------------------------------------------- the frame

    private bool HaltedOnWay(CampaignWorld world, Character hero) =>
        world.IsHalted(hero) || _pendingHaltTick == world.Tick;

    /// <summary>Steps the way: switches the field in and out of way mode with the journey, walks the hero along or lets them roam, and moves the beasts.</summary>
    private bool ProcessWay(float delta, Character hero)
    {
        _fastRoadTrailRecorded = false;
        CampaignWorld world = _run!.World;
        if (HoldRoadEncounter(world)) return true;
        ContactEnemy = null;
        if (ArmyRoad.Current(_run) is { } leg)
        {
            FollowMarch(leg, delta);
            return true;
        }
        var previousArmy = _march?.Army;
        bool leftColumn = previousArmy != null;
        int previousWay = _march?.Way ?? _way;
        _march = null;
        int travelWay = world.WayOfTraveller(hero);
        if (travelWay >= 0 && (leftColumn || travelWay != _way || hero.Region != _wayFrom || hero.TravelTo != _wayTo
            || world.IsFollowingCliffDetour(hero) != _wayCliffDetour))
        {
            // A tap belongs to the ground that was visible at key-down.
            _moveTap = default;
            HideTrailMeal();
            _reportedRoadRetreatButton?.Hide();
            HideRoadCamp();
            HideRoadWake();
            if (leftColumn || !TurnOnCurrentGround(world, hero, travelWay))
            {
                MatchRoadFoot(!leftColumn && !_sea && !_waySea);
                LayOutWay(travelWay, hero.Region, hero.TravelTo);
            }
            if (_wayCliffDetour)
            {
                _fieldReceipt = Loc.F("{0} 방면 절벽길로 우회한다. 약 {1}시간 남았다.",
                    _run.RegionName(hero.TravelTo), world.TravelHoursLeft(hero));
            }
            _hero = RestoreRoadFooting(WayProgress());
            FaceFord();
            ResetFieldTrail();
            _walkTo = null;
            _card!.Visible = false;
        }
        else if (travelWay < 0 && previousWay >= 0)
        {
            _moveTap = default;
            CloseRoadCard();
            HideTrailMeal();
            _reportedRoadRetreatButton?.Hide();
            HideRoadCamp();
            HideRoadWake();
            _roadReturnButton?.Hide();
            _turnButton?.Hide();
            MatchRoadFoot(!leftColumn && !_waySea);
            int back = previousWay;
            int from = _wayFrom;
            _way = -1;
            int at = world.LocationOf(hero);
            if (at < 0)
            {
                Leave();
                return false;
            }
            LayOut(at);
            Exit? exit = _exits.Find(e => e.Region == (at == from ? world.Ways[back].Other(from) : from));
            // The column has already marched the last stretch. A commander
            // arrives with the garrison, while a traveller enters by the road.
            var arrived = leftColumn ? GateArmy() : null;
            _hero = RegionalArrival(arrived != null ? null : exit);
            if (arrived is { State: ArmyState.Idle } && arrived == previousArmy) _sortieCompany = arrived;
            ResetFieldTrail();
            _walkTo = null;
            return false;
        }

        if (_way < 0)
        {
            return false;
        }

        // The simulation consumes halt commands on its next tick. Free walking
        // continues while paused. Hold position after reaching the bank, even
        // if the clock is still stopped and the player has released the keys.
        bool halted = HaltedOnWay(world, hero);
        bool busy = world.IsBusy(hero);
        if (SearchingAtWreck(world, hero))
            FaceTravel((_roadWreckFoot ?? _workedNode!.Feet) - _hero);
        int? restUntil = world.RoadRestUntil(hero);
        _road!.Hide();
        bool tapped = _moveTap.Pending;
        if (tapped && (busy || restUntil != null || !CanUseRoadControls || _archive != null))
        {
            _moveTap = default;
            tapped = false;
        }
        bool keys = tapped || !InteractionOpen && ManualDirection() != Vector2.Zero;
        UpdateWorkReturn(hero, keys);
        if (restUntil is null && !halted && !_resuming && (keys || _walkTo is not null))
        {
            _run.HaltOnWay(true);
            _pendingHaltTick = world.Tick;
            halted = true;
        }

        if (!halted && !_resuming && (restUntil is not null || !_run.Time.Running))
        {
            // A frame may advance several ticks before a pause or bedtime. Place the
            // rider at the saved position before pitching camp, without a walking sound.
            Vector2 at = WalkingPoint(WayProgress());
            bool moved = _hero != at;
            if (moved)
            {
                _fastRoadTrailRecorded = TryRecordFastRoadStep(_hero, at);
                _hero = at;
            }
            if (moved || restUntil is int wake && _sleepCamp?.Wake != wake) FaceFord();
            _moving = false;
        }
        else if (restUntil is not null || busy || TrailMealOpen || RoadCampOpen)
        {
            _moving = false;
        }
        else if (halted || _resuming)
        {
            MoveHero(delta, travelling: false);
            if (_resuming && _walkTo is null)
            {
                if (_hero.DistanceSquaredTo(WalkingPoint(WayProgress())) >= 4f * 4f)
                {
                    _resuming = false;
                    _turnAtRoad = null;
                    CancelWorkReturn();
                }
                else if (_turnAtRoad is { } turn)
                {
                    _turnAtRoad = null;
                    _resuming = false;
                    CancelWorkReturn();
                    _run.TurnForHome(turn);
                }
                else if (_run.Time.Running && world.WayfarerOf(hero.Id) is not { Held: true })
                {
                    _resuming = false;
                    _run.HaltOnWay(false);
                }
            }
        }
        else
        {
            Vector2 target = WalkingPoint(WayProgress());
            // Keep the usual smoothing at normal speed. During fast-forward the road follows
            // the simulated progress so a short journey cannot end while the figure is far behind.
            bool fast = _run.Time.LocalWalkMultiplier > 1;
            Vector2 visualPosition = fast ? target : _hero.MoveToward(target, HeroSpeed * 3f * delta);
            Vector2 previous = _hero;
            Vector2 step = visualPosition - _hero;
            _hero += step;
            _moving = step.LengthSquared() > 0.0004f;
            if (_moving)
            {
                FaceTravel(step);
            }
            AdvanceFieldStride(step.Length());
            _fastRoadTrailRecorded = fast && TryRecordFastRoadStep(previous, _hero);
            if (!_fastRoadTrailRecorded && _trail.Count == 0 && step.LengthSquared() > 0.000001f)
            {
                _trail.Add(previous);
            }
            if (!_fastRoadTrailRecorded && _trail.Count > 0 && _trail[0].DistanceTo(_hero) > 6)
            {
                FieldFollowerMotion.PushFootprint(_trail, _hero);
            }
        }

        if (_screenshotCard && _beasts.Count > 0)
        {
            // Screenshot tooling: stop beside the most striking beast of the way and look at it.
            _screenshotCard = false;
            WayBeast pick = _beasts.Find(b => b.Spirit) ?? _beasts[0];
            _run.HaltOnWay(true);
            _hero = pick.Pos + new Vector2(-22, 4);
            pick.Home = pick.Pos;
        }

        if (_screenshotRoad != 0)
        {
            ScreenshotRoad(world);
        }

        AdvanceFordKeeper(delta);
        SyncRoadCampFire(restUntil);
        MoveBeasts(delta);
        UpdateRoad(world, hero);
        UpdateNearWay(busy, restUntil.HasValue);
        UpdateWayHeader(world, hero, halted, busy, restUntil);
        UpdateRoadWakePanel(hero, restUntil);
        UpdateRoadReturnButton(hero);
        UpdateTrailMealButton(hero);
        UpdateRoadCampButton(hero);
        UpdateReportedRoadRetreatButton(hero);
        LayoutRoadActionRow();
        return true;
    }

    // The generated road is monotonic in X. Only reconstruct a step whose two endpoints
    // are on that road; a snap back from free exploration must not invent road history.
    private bool TryRecordFastRoadStep(Vector2 from, Vector2 to)
    {
        if (_wayRoad.Length < 2)
        {
            return false;
        }

        float width = _wayRoad[^1].X - _wayRoad[0].X;
        float fromT = Mathf.Clamp((from.X - _wayRoad[0].X) / width, 0f, 1f);
        float toT = Mathf.Clamp((to.X - _wayRoad[0].X) / width, 0f, 1f);
        if (from.DistanceSquaredTo(RoadPoint(fromT)) > 0.0001f ||
            to.DistanceSquaredTo(RoadPoint(toT)) > 0.0001f)
        {
            return false;
        }

        FieldFollowerMotion.RecordRoadStep(_trail, _wayRoad, fromT * (_wayRoad.Length - 1),
            toT * (_wayRoad.Length - 1), from, to, static (a, b) => a.DistanceTo(b));
        return true;
    }

    private string WayMood(Way way) =>
        CampaignWorld.IsTrodden(way) ? Loc.T("다져진 큰길: 빠르고 안전하지만 짐승이 드물다")
        : CampaignWorld.IsWild(way) ? Loc.T("사람 발길이 끊긴 길: 느리고 험하지만 짐승과 귀한 것이 많다")
        : Loc.T("오가는 이가 더러 있는 길");

    private bool DryWayGround(Vector2 point) => Walkable(point) && !IsWater(point) && !InMud(point);

    private Vector2 BeastStep(WayBeast beast, Vector2 stride)
    {
        Vector2 at = beast.Pos;
        if (DryWayGround(at + stride))
        {
            return at + stride;
        }

        Vector2 first = Math.Abs(stride.X) >= Math.Abs(stride.Y) ? new Vector2(stride.X, 0) : new Vector2(0, stride.Y);
        Vector2 second = stride - first;
        if (!first.IsZeroApprox() && DryWayGround(at + first))
        {
            return at + first;
        }

        if (!second.IsZeroApprox() && DryWayGround(at + second))
        {
            return at + second;
        }

        if (beast.Fleeing)
        {
            // Run along the obstruction when the direct escape is blocked. Each beast keeps its preferred side.
            Vector2 around = new Vector2(-stride.Y, stride.X) * (beast.Seed < 5f ? 1f : -1f);
            if (DryWayGround(at + around))
            {
                return at + around;
            }

            if (DryWayGround(at - around))
            {
                return at - around;
            }
        }

        return at;
    }

    private void MoveBeasts(float delta)
    {
        foreach (WayBeast beast in _beasts)
        {
            if (beast.Gone)
            {
                continue;
            }

            beast.Phase += delta;
            float d = beast.Pos.DistanceTo(_hero);
            Vector2 want;
            float speed;
            if (beast.Fleeing)
            {
                want = (beast.Pos - _hero).Normalized();
                speed = 120f;
                if (d > 420)
                {
                    beast.Gone = true;
                    continue;
                }
            }
            else if (beast.Spirit)
            {
                want = d < 40 ? (beast.Pos - _hero).Normalized() * 0.4f : (beast.Home - beast.Pos) * 0.02f;
                speed = 30f;
            }
            else if (beast.Fierce && MarchArmy == null && d < 80 && _cardBeast != beast)
            {
                // A fierce beast squares up to the walker and circles just out of reach.
                Vector2 to = _hero - beast.Pos;
                want = d > 26 ? to.Normalized() : new Vector2(-to.Y, to.X).Normalized() * 0.6f;
                speed = 40f;
            }
            else if ((!beast.Fierce || MarchArmy != null) && d < 64 && _cardBeast != beast)
            {
                want = (beast.Pos - _hero).Normalized();
                speed = 95f;
                Vector2 shelter = beast.Pos + want * 60;
                if (DryWayGround(shelter))
                {
                    beast.Home = shelter;
                }
            }
            else
            {
                // Grazing: amble about home, pausing now and then.
                float wander = Mathf.Sin(beast.Phase * 0.7f + beast.Seed);
                want = wander > 0.3f ? (beast.Home + new Vector2(Mathf.Cos(beast.Phase * 0.3f + beast.Seed) * 30, Mathf.Sin(beast.Phase * 0.4f) * 14) - beast.Pos).Normalized() : Vector2.Zero;
                speed = 14f;
            }

            Vector2 next = want.LengthSquared() > 0.01f ? BeastStep(beast, want * speed * delta) : beast.Pos;
            Vector2 moved = next - beast.Pos;
            beast.Moving = !moved.IsZeroApprox();
            if (Math.Abs(moved.X) > 0.05f)
            {
                beast.FaceLeft = moved.X < 0;
            }

            beast.Pos = next;
        }
    }

    private void UpdateNearWay(bool busy, bool resting)
    {
        _roadActionRider = null;
        _namesNearbyBeast = false;
        _nearBeast = null;
        _nearNode = null;
        _nearExit = null;
        _nearSite = null;
        _nearGate = false;
        if (resting || _resuming)
        {
            SetFieldAction(null);
            return;
        }
        float best = BeastReach;
        foreach (WayBeast beast in _beasts)
        {
            float d = beast.Pos.DistanceTo(_hero);
            if (beast.CanApproach && d < best)
            {
                best = d;
                _nearBeast = beast;
            }
        }

        if (_nearBeast is null)
        {
            best = 20f;
            foreach (WayNode node in _nodes)
            {
                float d = node.Feet.DistanceTo(_hero);
                if (!node.Used && d < best)
                {
                    best = d;
                    _nearNode = node;
                }
            }
        }

        string? text = null;
        CampaignWorld world = _run!.World;
        WildDef kind = world.WildOf(world.Ways[_way]);
        if (world.WayfarerOf(_run.Hero!.Id) is { Held: true })
        {
            text = Loc.T("E 산적과 마주한다");
        }
        else if (busy)
        {
            text = Loc.F("일하는 중… {0}시간", world.BusyHoursLeft(_run.Hero!));
            if (_run.Time.PlayerPaused) text += Loc.IsEnglish ? "    3 Resume" : "    3 시간 재개";
        }
        else if (CanChooseStones)
        {
            text = world.FloodAhead(_run.Hero!)
                ? Loc.IsEnglish ? "B Beat the tide  High path" : "B 밀물을 피해 돌길로"
                : Loc.IsEnglish ? "B Take the stone path" : "B 돌길로 걷기";
        }
        else if (FollowingLights)
        {
            text = Loc.IsEnglish ? "E Stop following" : "E 따라가기 멈추기";
        }
        else if (_searchSite is { Used: false } site && site.Feet.DistanceSquaredTo(_hero) < 20 * 20
            && CanFollowLights)
        {
            _nearNode = site;
            _nearBeast = null;
            text = SearchAction(world, _run.Hero!);
        }
        else if (_nearBeast is { } beast)
        {
            text = Loc.F("E {0} 쫓는다", PeopleText.Object(kind.Creatures[beast.Def].Names.Local()));
            _namesNearbyBeast = true;
        }
        else if (_nearNode is { } node)
        {
            string subject = node.Def < 0 ? kind.Remains?.Names.Local() ?? string.Empty : kind.Gathers[node.Def].Names.Local();
            text = $"E {subject}";
        }
        else if (RoadPrompt(world, _run.Hero!, out _roadActionRider) is { } talk)
        {
            text = talk;
        }
        else if (_searchPartyOut && CanFollowLights && _walkTo == null)
        {
            text = _searchWalker is { } bearer
                ? Loc.IsEnglish ? $"E Follow {SearchName(bearer.Id)}’s lantern" : $"E {SearchName(bearer.Id)}의 등불 따라가기"
                : Loc.IsEnglish ? "E Follow the search lights" : "E 수색대 등불 따라가기";
        }

        SetFieldAction(InteractionOpen ? null : text);
    }

    private void UpdateWayHeader(CampaignWorld world, Character hero, bool halted, bool busy, int? restUntil)
    {
        Wayfarer? wayfarer = world.WayfarerOf(hero.Id);
        bool held = wayfarer is { Held: true };
        bool ready = _run!.ReadyAfterRoadWake;
        bool atRoadPaused = _resuming && _walkTo is null && _run.Time.PlayerPaused;
        var stamp = (world.Tick, halted, busy, restUntil, held, ready, _resuming, atRoadPaused, _run.Time.PlayerPaused, Loc.Language);
        if (_wayHeaderStamp == stamp)
        {
            return;
        }
        bool newJourney = _wayHeaderStamp == null;
        _wayHeaderStamp = stamp;
        string origin = _run!.RegionName(_wayFrom);
        string destination = _run.RegionName(_wayTo);
        if (_directions?.News is { } news && news.Destination != _wayTo && _run.StillNews(news))
            origin = Loc.IsEnglish ? $"{origin}  toward {_run.RegionName(news.Destination)}" : $"{origin}  {_run.RegionName(news.Destination)} 방면";
        if (_wayOriginLabel!.Text != origin || _wayDestinationLabel!.Text != destination || newJourney)
        {
            _wayOriginLabel.Text = origin;
            _wayDestinationLabel!.Text = destination;
            FitWayProgress();
        }
        float progress = WayProgress();
        if (_journeyTrackProgress != progress)
        {
            _journeyTrackProgress = progress;
            _headerPlate!.QueueRedraw();
        }

        var hintStamp = (Percent: Mathf.RoundToInt(progress * 100f), Language: Loc.Language, Map: CanGlanceAtMap);
        if (_journeyProgressHintStamp != hintStamp)
        {
            _journeyProgressHintStamp = hintStamp;
            string hint = Loc.F("여행 진행 {0}%", hintStamp.Percent);
            if (hintStamp.Map)
                hint += $"   {KeyMap.Hotkeys.Caption("hero.fields")}  {(Loc.IsEnglish ? "Map" : "지도")}";
            _wayProgressHint!.MouseDefaultCursorShape = hintStamp.Map ? CursorShape.PointingHand : CursorShape.Arrow;
            _wayProgressHint.TooltipText = hint;
            _wayProgressHint.AccessibilityName = hint;
        }

        if (MarchArmy is { } army)
        {
            SetMarchHeader(army);
            return;
        }

        Way way = world.Ways[_way];
        WildDef kind = world.WildOf(way);
        bool moving = !held && restUntil is null && !busy && !halted && !ready;
        int ridingHours = world.TravelHoursLeft(hero);
        RoadCampForecast? nextCamp = moving ? world.ForecastRoadCamp(hero) : null;
        string state = held ? Loc.T("산적과 대치")
            : restUntil is not null ? Loc.T("야영 중")
            : world.IsAfloat(hero) && !halted ? TimeText.Sailing(world, hero)
            : busy ? Loc.F("일하는 중 {0}시간", world.BusyHoursLeft(hero))
            : ready ? Loc.T("기상 후 출발 대기")
            : atRoadPaused ? Loc.T("시간을 재개하면 출발")
            : _resuming && _turnAtRoad != null ? Loc.IsEnglish ? $"Back to {origin}" : $"{origin} 복귀 중"
            : _resuming ? Loc.T("본길로 돌아가는 중")
            : halted ? Loc.T("길에서 멈춤")
            : world.RoadCampDeferred(hero) ? Loc.F("야영 미룸, 이동 {0}시간 남음", ridingHours)
            : nextCamp is { } camp ? RoadCampHeader(world, ridingHours, camp)
            : RideRemaining(world, hero);
        if (moving && !_resuming && _run.Time.PlayerPaused && !InteractionOpen)
            state = Loc.IsEnglish ? "3  Ride    " + state : "3  이동    " + state;
        var facts = new List<string>(8);
        if (world.OnFoxRoad(hero)) facts.Add(Loc.IsEnglish ? "Moon fox" : "달여우길");
        if (_waySea && _run!.SeaFogOn(_way, hero) > 0f &&
            kind.Hazards.FirstOrDefault(h => h.Key == CampaignRun.SeaFogHazard) is { } fog)
        {
            facts.Add(fog.Names.Local());
        }
        if (way.Camp > 0)
        {
            facts.Add(Loc.T("산적 소굴"));
        }
        if (world.HasActiveToll(way))
        {
            facts.Add(Loc.F("관문 통행세 {0}", way.Toll * 3));
        }
        if (!_wayCliffDetour && TideNote(world, kind) is { } tide)
        {
            facts.Add(tide);
        }
        if (way.Reward > 0)
        {
            facts.Add(Loc.F("현상금 은 {0}", way.Reward));
        }
        if (way.Paved || way.OldRoad)
        {
            facts.Add(way.Paved ? Loc.T("큰길") : Loc.T("옛길"));
        }
        facts.Add(Loc.F("발길 {0}/4", WayLevel(way.Worn)));
        if (!_wayCliffDetour)
        {
            facts.Add(Loc.F("짐승 {0}/4", WayLevel(way.Game)));
        }
        facts.Add(Loc.F("망태 {0}/{1}", wayfarer?.Carried ?? 0, Wayfarer.SatchelSize));
        if (wayfarer is { } w && w.BlessedUntil > world.Day)
        {
            facts.Add(Loc.F("영물의 가호 {0}일", w.BlessedUntil - world.Day));
        }

        string? stateHint = moving ? Loc.T("길을 벗어나면 멈춘다.") : null;
        if (nextCamp is { } overnight)
        {
            stateHint = Loc.F("{0}에 야영하고 {1}에 다시 출발할 예정이다.", _run.Clock(overnight.Bedtime),
                _run.Clock(overnight.Wake)) + "\n" + stateHint;
        }
        SetFieldHeader(_wayCliffDetour ? Loc.T("절벽길 우회") : kind.Names.Local(), state, string.Join(UiTheme.JourneyFactSeparator, facts),
            held ? UiPalette.Vermilion.Lightened(0.22f) : moving && nextCamp is null ? UiPalette.Cream : UiPalette.Gold,
            stateHint, WayMood(way));
    }

    private static string RoadCampHeader(CampaignWorld world, int ridingHours, RoadCampForecast camp)
    {
        int hour = camp.Bedtime % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        return camp.Bedtime / CampaignWorld.TicksPerDay == world.Day
            ? Loc.F("이동 {0}시간, {1}시 야영 예정", ridingHours, hour)
            : Loc.F("이동 {0}시간, 내일 {1}시 야영 예정", ridingHours, hour);
    }

    private static int WayLevel(int permille) => permille switch
    {
        >= 800 => 4,
        >= 550 => 3,
        >= 300 => 2,
        >= 100 => 1,
        _ => 0,
    };

    // ---------------------------------------------------------------- input

    private bool HandleWayKey(InputEventKey key)
    {
        if (FollowingLights && CanFollowLights && key.Keycode is Key.E or Key.Enter or Key.KpEnter or Key.Escape)
        {
            if (!key.Echo) CancelFieldWalk();
            return true;
        }

        if (!WayCardOpen && (StoneKey(key) || HandleRoadKey(key)))
        {
            return true;
        }

        if (WayCardOpen)
        {
            switch (key.Keycode)
            {
                case Key.Key1 or Key.E or Key.Enter or Key.KpEnter:
                    WayPress(spare: false);
                    return true;
                case Key.Key2:
                    WayPress(spare: true);
                    return true;
                case Key.Escape:
                    CloseCard();
                    return true;
                default:
                    return key.Keycode is Key.W or Key.A or Key.S or Key.D;
            }
        }

        switch (key.Keycode)
        {
            case Key.Escape when WorkReturnActive:
                if (!key.Echo) CancelWorkReturn();
                return true;
            case Key.Escape:
                Leave();
                return true;
            case Key.E or Key.Enter or Key.KpEnter:
                if (_nearBeast is { } beast)
                {
                    OpenBeastCard(beast);
                }
                else if (_nearNode is { } node)
                {
                    if (node != _searchSite) OpenNodeCard(node);
                    else if (!key.Echo) SearchAtFeet();
                }
                else if (!key.Echo && _searchPartyOut && _walkTo == null)
                {
                    FollowLights();
                }

                return true;
            case Key.Backspace when !key.AltPressed && !key.MetaPressed && !key.CtrlPressed && !key.ShiftPressed:
                if (!key.Echo) WalkHome();
                return true;
            case Key.R when _run!.ReadyAfterRoadWake:
            case Key.Space when _run!.ReadyAfterRoadWake && _run.Hero is { } waking && _run.World.IsHalted(waking):
                ContinueWakeJourney(_run);
                return true;
            case Key.R or Key.Space:
                if (_run!.Hero is { } hero && CanReturnToWay(hero))
                {
                    ReturnToWay();
                    return true;
                }

                return key.Keycode == Key.R;
            case Key.U:
                JournalWanted?.Invoke();
                return true;
            default:
                if (CanUseRoadControls && _archive == null)
                    _moveTap.Remember(key, GetViewport().GuiGetFocusOwner() is not HSlider);
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    private bool CanReturnToWay(Character hero) => CanUseRoadControls && !_resuming && !_run!.ReadyAfterRoadWake
        && hero.IsAlive && _run.World.WayOfTraveller(hero) == _way
        && (_run.World.WayfarerOf(hero.Id) is { Halted: true, Held: false }
            || _pendingHaltTick == _run.World.Tick && _run.World.WayfarerOf(hero.Id) is not { Held: true })
        && !_run.World.IsBusy(hero) && _run.World.RoadRestUntil(hero) is null;

    private void UpdateRoadReturnButton(Character hero)
    {
        if (ShowWorkReturn(hero)) return;
        if (!CanReturnToWay(hero))
        {
            _roadReturnButton?.Hide();
            _turnButton?.Hide();
            return;
        }

        if (_roadReturnButton is null)
        {
            var button = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(0, 16), primary: true, small: true);
            button.Name = "RoadReturnButton";
            button.Pressed += () =>
            {
                if (_run?.Hero is { } current && CanReturnToWay(current))
                {
                    ReturnToWay();
                }
            };
            RoadActionRow().AddChild(button);
            _roadReturnButton = button;
        }

        UpdateTurnButton(hero);
        Button action = _roadReturnButton;
        string caption = _turnButton is { Visible: true }
            ? Loc.IsEnglish ? $"On to {_run!.RegionName(_wayTo)}" : $"{_run!.RegionName(_wayTo)} 계속"
            : Loc.T("길로 돌아가기");
        if (action.Text != caption)
        {
            action.Text = caption;
            action.TooltipText = caption + "  [R]";
        }
        action.Show();
    }

    private HBoxContainer RoadActionRow()
    {
        if (_roadActionRow is null)
        {
            _roadActionRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
            _roadActionRow.AddThemeConstantOverride("separation", 7);
            AddChild(_roadActionRow);
        }
        return _roadActionRow;
    }

    private void LayoutRoadActionRow()
    {
        if (_roadActionRow is not { } row)
        {
            return;
        }

        row.Visible = _turnButton is { Visible: true } || _marchMapButton is { Visible: true } || _roadReturnButton is { Visible: true } || _trailMealButton is { Visible: true } || _roadCampButton is { Visible: true }
            || _reportedRoadRetreatButton is { Visible: true };
        if (row.Visible)
        {
            float right = _roadWakePanel is { Visible: true } camp ? camp.Position.X : Width;
            row.Size = row.GetCombinedMinimumSize();
            row.Scale = Vector2.One / Scale;
            row.Position = new Vector2(right, Height) - (row.Size + new Vector2(7, 7)) / Scale;
        }
    }

    private bool ReturnToWay() => _resuming = WalkToFieldPoint(WalkingPoint(WayProgress()));

    private void WayClick(Vector2 at, Vector2 viewPoint)
    {
        if (ClickFordFlag(viewPoint) || ClickRoadRider(viewPoint) || RoadClick(at) || ClickSearchTrail(at, viewPoint))
        {
            return;
        }

        TownSpatialView? view = SpatialActive ? _spatial : null;
        WildDef? kind = view is null ? null : _run!.World.WildOf(_run.World.Ways[_way]);
        WayBeast? target = FindGroundBeast(at, kind);
        if (target is null)
        {
            foreach (WayNode node in _nodes)
            {
                if (!node.Used && node.Feet.DistanceTo(at) < 16)
                {
                    if (WalkToFieldPoint(node.Feet + new Vector2(0, 6), approach: true))
                    {
                        _pendingNode = node;
                    }
                    return;
                }
            }

            if (view is not null && kind is not null)
            {
                target = FindSpatialBeast(view, kind, viewPoint);
            }
        }

        Vector2 walkTo = target is null ? at : target.Pos + (_hero - target.Pos).Normalized() * 14f;
        if (WalkToFieldPoint(walkTo, approach: target is not null))
        {
            _pendingBeast = target;
        }
    }

    private WayBeast? FindGroundBeast(Vector2 at, WildDef? spatialKind)
    {
        foreach (WayBeast beast in _beasts)
        {
            if (beast.CanApproach && beast.Pos.DistanceSquaredTo(at) < 18f * 18f &&
                (spatialKind is null || _wildArt?.Has(spatialKind.Creatures[beast.Def].Key) != true && InView(beast.Pos, 30f)))
            {
                return beast;
            }
        }

        return null;
    }

    private WayBeast? FindSpatialBeast(TownSpatialView view, WildDef kind, Vector2 pointer)
    {
        if (_wildArt is not { } art)
        {
            return null;
        }

        WayBeast? target = null;
        float nearest = float.PositiveInfinity;
        foreach (WayBeast beast in _beasts)
        {
            if (beast.CanApproach && TrySpatialBeastPiece(art, kind, beast, out TownPiece piece) &&
                view.TrySpritePixel(pointer, beast.Pos, piece.Source.Size, BeastSpriteOffset(beast, piece), out Vector2 pixel, out float depth) &&
                depth < nearest && art.IsOpaque(piece, pixel, beast.FaceLeft != art.FacesLeft))
            {
                target = beast;
                nearest = depth;
            }
        }

        return target;
    }

    private bool TrySpatialBeastPiece(WildArt art, WildDef kind, WayBeast beast, out TownPiece piece) =>
        art.TryGet(kind.Creatures[beast.Def].Key, out piece) && !beast.Gone && InView(beast.Pos, 45f);

    private static Vector2 BeastSpriteOffset(WayBeast beast, TownPiece piece) =>
        new(0f, piece.Source.Size.Y * 0.5f - piece.Feet - BeastHop(beast));

    /// <summary>The hero reached where they were clicked to walk on the way: open what they walked to.</summary>
    private bool ArrivedOnWay()
    {
        if (_way < 0)
        {
            return false;
        }

        if (_pendingBeast is { CanApproach: true } beast && _beasts.Contains(beast)
            && beast.Pos.DistanceSquaredTo(_hero) < 25f * 25f)
        {
            OpenBeastCard(beast);
        }
        else if (_pendingNode is { Used: false } node && _nodes.Contains(node)
            && node.Feet.DistanceSquaredTo(_hero) < Reach * Reach)
        {
            if (node != _searchSite) OpenNodeCard(node);
        }

        _pendingBeast = null;
        _pendingNode = null;
        return true;
    }

    // ---------------------------------------------------------------- the hunt and gather card

    private void OpenBeastCard(WayBeast beast)
    {
        if (_resuming)
        {
            CancelFieldWalk();
        }
        _cardBeast = beast;
        _cardNode = null;
        _cardSite = null;
        _card!.Visible = true;
        UiFx.PopIn(_card);
        GameAudio.Play("bookOpen", -10f, 100);
        RefreshWayCard();
    }

    private void OpenNodeCard(WayNode node)
    {
        if (_resuming)
        {
            CancelFieldWalk();
        }
        _cardNode = node;
        _cardBeast = null;
        _cardSite = null;
        _card!.Visible = true;
        UiFx.PopIn(_card);
        GameAudio.Play("bookOpen", -10f, 100);
        RefreshWayCard();
    }

    private void RefreshWayCard()
    {
        if (_run?.Hero is not { } hero || _way < 0)
        {
            return;
        }

        if (_cardSurvey is { Visible: true } || _cardDetour is { Visible: true })
        {
            _cardSurvey?.Hide();
            _cardDetour?.Hide();
            _cardDetourTradeoff?.Hide();
            RefitSiteCard(cave: false);
        }
        _cardPress!.TooltipText = string.Empty;

        CampaignWorld world = _run.World;
        WildDef kind = world.WildOf(world.Ways[_way]);
        if (_cardBeast is { } beast)
        {
            WildCreatureDef def = kind.Creatures[beast.Def];
            _cardTitle!.Text = def.Names.Local();
            _cardSub!.Text = Loc.F("{0}, 위험 {1}, {2}시간", def.Spirit ? Loc.T("영물") : def.Temper == "fierce" ? Loc.T("사나운 짐승") : Loc.T("겁 많은 짐승"), Danger(def.Danger), def.Hours);
            string yield = WildText.Yield(world, def.Commodity, def.Units) + (def.Extra is { } extra ? ", " + WildText.Yield(world, extra, def.ExtraUnits) : string.Empty);
            _cardBody!.Text = def.Spirit
                ? Loc.F("이 길의 영물이다. 잡으면 {0}에 이름까지 얻지만 길의 짐승이 한 해 동안 사라진다. 살려 보내면 그 기운이 {1}일 동안 길의 모든 위험에서 지켜 준다.", yield, CampaignWorld.BlessingDays)
                : Loc.F("잡으면: {0}", yield);
            _cardState!.Text = def.Spirit
                ? Loc.F("잡을 확률 {0}%, 살려 보낼 확률 {1}%", world.HuntOdds(hero, _way, beast.Def), world.HuntOdds(hero, _way, beast.Def, spare: true))
                : Loc.F("잡을 확률 {0}%, 놓치면 {1}", world.HuntOdds(hero, _way, beast.Def), def.Danger > 0 ? Loc.T("다칠 수 있다") : Loc.T("달아날 뿐"));
            string? why = world.HuntObstacle(hero, _way, beast.Def);
            _cardWhy!.Text = why is null ? string.Empty : WildText.Obstacle(why);
            _cardPress!.Text = Loc.T("사냥한다 (1)");
            _cardPress.Disabled = why is not null;
            _cardLeave!.Visible = def.Spirit;
            _cardLeave.Text = Loc.T("살려 보낸다 (2)");
        }
        else if (_cardNode is { } node)
        {
            if (node.Def < 0)
            {
                WildRemainsDef remains = kind.Remains!;
                _cardTitle!.Text = remains.Names.Local();
                _cardSub!.Text = Loc.F("싸움이 휩쓴 자리, {0}시간", remains.Hours);
                _cardBody!.Text = Loc.F("부러진 창과 버려진 깃발 사이에 아직 쓸 만한 것이 남아 있다. 얻을 것: {0}", WildText.Yield(world, remains.Commodity, remains.Units));
            }
            else
            {
                WildGatherDef def = kind.Gathers[node.Def];
                _cardTitle!.Text = def.Names.Local();
                _cardSub!.Text = Loc.F("{0}{1}, {2}시간", node.Look == "fish" ? Loc.T("낚시") : Loc.T("채집"),
                    def.Rare ? Loc.T(", 귀한 것") : string.Empty, def.Hours);
                string yield = WildText.Yield(world, def.Commodity, def.Units);
                _cardBody!.Text = node.Look == "fish"
                    ? Loc.F("잔물이 도는 가장자리에 낚싯줄을 던진다. 얻을 것: 약 {0}", yield)
                    : Loc.F("얻을 것: 약 {0}", yield);
            }

            _cardState!.Text = Loc.F("망태 {0}/{1}", world.WayfarerOf(hero.Id)?.Carried ?? 0, Wayfarer.SatchelSize);
            string? why = world.GatherObstacle(hero, _way, node.Def);
            _cardWhy!.Text = why is null ? string.Empty : WildText.Obstacle(why);
            _cardPress!.Text = node.Look == "fish" ? Loc.T("낚싯줄 던지기 (1)") : Loc.T("거둔다 (1)");
            _cardPress.Disabled = why is not null;
            _cardLeave!.Visible = false;
        }
    }

    private static string Danger(int danger) => danger switch
    {
        >= 3 => "●●●",
        2 => "●●○",
        1 => "●○○",
        _ => "○○○",
    };

    private void WayPress(bool spare)
    {
        if (_run?.Hero is not { } hero || _way < 0)
        {
            return;
        }

        CampaignWorld world = _run.World;
        if (_cardBeast is { } beast)
        {
            WildCreatureDef def = world.WildOf(world.Ways[_way]).Creatures[beast.Def];
            if (spare && !def.Spirit)
            {
                return;
            }

            if (world.HuntObstacle(hero, _way, beast.Def, spare) is { } why)
            {
                Toast(WildText.Obstacle(why));
                return;
            }

            _run.HuntWild(_way, beast.Def, spare);
            beast.Hunted = true;
            Toast(spare ? Loc.F("{0}에게 조용히 다가간다…", def.Names.Local()) : Loc.F("{0} 쫓는다… {1}시간", PeopleText.Object(def.Names.Local()), def.Hours));
            GameAudio.Play(spare ? "bookFlip1" : "chop", -8f, 100);
        }
        else if (_cardNode is { } node)
        {
            if (node.Used || !_nodes.Contains(node))
            {
                CloseCard();
                return;
            }
            if (world.GatherObstacle(hero, _way, node.Def) is { } why)
            {
                Toast(WildText.Obstacle(why));
                return;
            }

            _run.GatherWild(_way, node.Def);
            node.Used = true;
            if (_spatialGatherModels.TryGetValue(node, out Node3D? model))
            {
                model.Hide();
            }
            if (node.Look == "fish")
            {
                if (SpatialActive && node.Water is { } water)
                {
                    bool mainChannel = _wayRiver && ((water - _seas[0].Centre) / _seas[0].Radii).LengthSquared() <= 1f;
                    _spatial!.ShowFishingCast(water, mainChannel);
                }
                Toast(Loc.T("찌가 물결에 가볍게 흔들린다…"));
                GameAudio.Play("drop_001", -15f, 130, 0.08f);
            }
            else
            {
                Toast(Loc.T("허리를 굽혀 거둔다…"));
            }
        }

        CloseCard();
    }

    private void OnWayEvent(CampaignEvent e)
    {
        OnRoadEvent(e);
        if (_run is null || _way < 0 || e.CharacterA != _run.HeroId || e.Value != _way)
        {
            return;
        }

        CampaignWorld world = _run.World;
        WildDef kind = world.WildOf(world.Ways[_way]);
        WayBeast? hunted = _beasts.Find(b => b.Hunted && !b.Gone && b.Def == e.Amount);
        switch (e.Kind)
        {
            case CampaignEventKind.WildHunted:
                if (hunted is not null)
                {
                    hunted.Gone = true;
                }

                Toast(Loc.F("{0} 잡았다! 망태에 넣었다", PeopleText.Object(kind.Creatures[e.Amount].Names.Local())));
                GameAudio.PlayOneOf("handleCoins", 2, -6f, 300);
                break;
            case CampaignEventKind.WildHuntFailed:
                if (hunted is not null)
                {
                    hunted.Fleeing = true;
                    hunted.Hunted = false;
                }

                Toast(Loc.F("{0} 놓쳤다", PeopleText.Object(kind.Creatures[e.Amount].Names.Local())));
                break;
            case CampaignEventKind.WildSpiritSpared:
                if (hunted is not null)
                {
                    hunted.Fleeing = true;
                }

                Toast(Loc.F("{0} 고개를 숙이고 사라졌다. 영물의 기운이 곁에 머문다", PeopleText.Subject(kind.Creatures[e.Amount].Names.Local())));
                GameAudio.Play("confirmation_002", -6f, 300);
                break;
            case CampaignEventKind.WildSpiritFled:
                if (hunted is not null)
                {
                    hunted.Fleeing = true;
                }

                Toast(Loc.F("{0} 안개처럼 흩어졌다", PeopleText.Subject(kind.Creatures[e.Amount].Names.Local())));
                break;
            case CampaignEventKind.WildGathered:
                if (_nodes.Find(node => node.Def == e.Amount && node.Feet.DistanceSquaredTo(_hero) < Reach * Reach) is { } picked)
                {
                    MarkWorked(picked);
                    _nearNode = null;
                }
                MoveFordSignal(world, e.Amount);
                Toast(Loc.T("망태가 묵직해졌다"));
                break;
            case CampaignEventKind.TrailMealCooked:
                LightMealFire(e.Tick);
                Toast(e.CharacterB >= 0
                    ? Loc.F("{0}와 끼니를 나눴다, {1} {2}개 사용", _run!.PersonName(e.CharacterB),
                        world.CommodityList[e.Amount].Names.Local(), CampaignWorld.SharedTrailMealPortions)
                    : Loc.F("끼니를 지었다, {0} 하나 사용", world.CommodityList[e.Amount].Names.Local()));
                break;
            case CampaignEventKind.WildDanger when e.Amount >= 0 && e.Amount < kind.Hazards.Count:
                Toast(Loc.F("{0}: {1}", kind.Hazards[e.Amount].Names.Local(), kind.Hazards[e.Amount].Text.Local()));
                GameAudio.Play("drop_002", -8f, 200);
                break;
            case CampaignEventKind.WildDangerWarded when e.Amount >= 0 && e.Amount < kind.Hazards.Count:
                Toast(Loc.F("{0}의 기미를 알아채고 피했다", kind.Hazards[e.Amount].Names.Local()));
                break;
            default:
                break;
        }
    }

    // ---------------------------------------------------------------- drawing

    private void DrawWay()
    {
        _roadsideLabels.Clear();
        Vector2 o = -_camera;
        _roadsideHero = FieldPoint(_hero, o);
        CampaignWorld world = _run!.World;
        Way way = world.Ways[_way];
        if (!SpatialActive)
        {
            DrawFlatWay(o, world, way);
            if (WorkReturnActive) DrawWorkTrail(o);
        }

        if (MarchArmy == null) DrawExitMarkers(o);
        var order = _drawOrder;
        order.Clear();
        OrderFlatDecorations(order, o);
        OrderFlatSearchLights(order);
        OrderFlatWorkBundle(order);
        if (!SpatialActive) StageMarketBearer(null, Colors.White, order);
        OrderSearchParty(order);
        OrderMoonFox(order);
        OrderFlatCairns(order, o);
        OrderFlatShoreArches(order, o);
        OrderFlatFordRail(order);
        OrderColumn(order);
        OrderFlatKeeper(order, world);
        if (!SpatialActive && RoadBeddingAt(world) is { } bedding)
        {
            order.Add((FieldDepth(bedding), () => DrawFlatRoadBedding(FieldPoint(bedding, o))));
        }

        // The fire itself is a ground prop; only its light belongs above the night tint.
        Vector2? trailFire = !SpatialActive ? TrailFireAt(world) : null;
        if (trailFire is { } fire)
        {
            order.Add((FieldDepth(fire), () => DrawFlatMealFire(FieldPoint(fire, o))));
        }

        foreach (Vector2 leaving in _leavings)
        {
            if (InView(leaving, 20))
            {
                Vector2 l = leaving;
                order.Add((FieldDepth(l), () => DrawLeaving(FieldPoint(l, o))));
            }
        }

        foreach (WayNode node in _nodes)
        {
            if (!node.Used && InView(node.Feet, 30))
            {
                WayNode n = node;
                order.Add((FieldDepth(n.Feet), () => DrawNode(n, o)));
            }
        }

        WildDef kind = world.WildOf(way);
        foreach (WayBeast beast in _beasts)
        {
            if (!beast.Gone && InView(beast.Pos, 30))
            {
                WayBeast b = beast;
                order.Add((FieldDepth(b.Pos), () => DrawBeast(kind.Creatures[b.Def], b, o)));
            }
        }

        if (_run.Hero is { } hero)
        {
            OrderFieldCompany(order, o, hero);
            if (!SleepingByFire(world))
                order.Add((FieldDepth(_hero) + 0.1f, () =>
                {
                    DrawPerson(hero.Culture, FieldPoint(_hero, o), _faceLeft, _walked, _moving, ring: true, person: hero);
                    if (!SpatialActive && SearchingAtWreck(world, hero)) ShowSearchProbe(null, _hero, _faceLeft);
                }));
        }

        AddRoadDrawables(order, o, world);
        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }
        order.Clear();

        if (!SpatialActive)
        {
            DrawFlatSeaMist(o);
        }

        if (_leavings.Count > 0)
        {
            DrawCrows(o);
        }

        if (_walkTo is { } target)
        {
            float pulse = 3f + Mathf.Sin(_time * 6f);
            DrawArc(FieldPoint(target, o), pulse + 2, 0, Mathf.Tau, 12, new Color(1f, 0.9f, 0.5f, 0.7f), 1f);
        }

        DrawSeabirds(world, o);
        if (!SpatialActive) DrawJourneyWing(o);
        DrawNight(o);
        DrawFlatFordLight(o);
        if (trailFire is { } light)
        {
            DrawFlatMealFireGlow(FieldPoint(light, o));
        }
        DrawSpiritGlow(o);
        if (MarchArmy == null) StageNearbyRiderCaption(o, world);
        if (MarchArmy == null) DrawExitTags(o);
        DrawRoadsideCaptions();
    }

    private void DrawFlatWay(Vector2 offset, CampaignWorld world, Way way)
    {
        var field = new Rect2(offset, new Vector2(WayWidth, WayHeight));
        if (FlatGroundTile() is { } tile)
        {
            DrawTextureRect(tile, field, tile: true);
        }
        else
        {
            DrawRect(field, new Color("#6a9450"));
        }

        if (_mountainRelief is { } relief)
        {
            DrawFlatMountain(offset, relief);
        }
        DrawMud(offset);
        DrawWayWater(offset, world);
        DrawFlatFordWater(offset);
        DrawWayRoad(offset, way);
        if (_tideFork is { } fork) DrawFlatTideFork(fork, offset, world.Tide);
        DrawFlatFordBridge(offset);
    }

    private sealed record MudBedVisual(ArrayMesh Rim, ArrayMesh Floor);
    private MudBedVisual?[]? _flatMudBeds;

    private void DrawMud(Vector2 o)
    {
        if (_mud.Count == 0)
        {
            return;
        }

        Texture2D? marsh = _ground?.Tile("marsh");
        _flatMudBeds ??= new MudBedVisual?[_mud.Count];
        var transform = new Transform2D(0f, o);
        for (int i = 0; i < _mud.Count; i++)
        {
            (Vector2 centre, Vector2 radii) = _mud[i];
            if (!InView(centre, radii.X + 10))
            {
                continue;
            }

            MudBedVisual bed = _flatMudBeds[i] ??= new MudBedVisual(
                BakeMudEllipse(centre, radii + new Vector2(4f, 3f), new Color("#4a3f2a"), texture: null),
                BakeMudEllipse(centre, radii, marsh is null ? new Color("#5c4e33") : new Color(0.85f, 0.8f, 0.7f), marsh));
            DrawMesh(bed.Rim, texture: null, transform: transform);
            DrawMesh(bed.Floor, marsh, transform);

            float bubble = (_time * 0.8f + centre.X) % 3f;
            if (bubble < 0.4f)
            {
                DrawCircle(centre + o + new Vector2(Mathf.Sin(centre.Y) * radii.X * 0.5f, 0), 1.5f + bubble * 3, new Color(0.8f, 0.75f, 0.6f, 0.5f - bubble));
            }
        }
    }

    private static ArrayMesh BakeMudEllipse(Vector2 centre, Vector2 radii, Color tint, Texture2D? texture)
    {
        Vector2[] outline = texture is null ? EllipseOutline : TexturedEllipseOutline;
        var points = new Vector2[outline.Length];
        var colors = new Color[outline.Length];
        Vector2[]? uv = texture is null ? null : new Vector2[outline.Length];
        Vector2 textureSize = texture?.GetSize() ?? Vector2.One;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = centre + outline[i] * radii;
            colors[i] = tint;
            if (uv is not null)
            {
                uv[i] = points[i] / textureSize;
            }
        }
        return ShoreMesh(points, colors, Geometry2D.TriangulatePolygon(points), uv);
    }

    private void DrawTexturedEllipse(Vector2 centre, Vector2 radii, Texture2D texture, Color tint)
    {
        Vector2 size = texture.GetSize();
        for (int i = 0; i < _texturedEllipsePoints.Length; i++)
        {
            _texturedEllipsePoints[i] = centre + TexturedEllipseOutline[i] * radii;
            _texturedEllipseUv[i] = (_texturedEllipsePoints[i] + _camera) / size;
            _texturedEllipseColors[i] = tint;
        }

        DrawPolygon(_texturedEllipsePoints, _texturedEllipseColors, _texturedEllipseUv, texture);
    }

    private void DrawWayWater(Vector2 o, CampaignWorld world)
    {
        if (_wayPeatPonds)
        {
            DrawFlatPeatPools(o);
            return;
        }

        // The tide on a shore path breathes with the hour: in at the flood, out at the ebb.
        float tide = _waySea ? (FieldClock(world).Tide - 500) / 500f * 22f : 0f;

        for (int i = 0; i < _seas.Count; i++)
        {
            (Vector2 centre, Vector2 radii) = _seas[i];
            Vector2 c = centre + new Vector2(0, -tide);
            if (!InView(c, radii.X + 20) && !_waySea)
            {
                continue;
            }

            if (_waySea && i == 0)
            {
                DrawFlatShore(c, radii, o);
                continue;
            }

            if (_wayRiver && i == 0)
            {
                DrawFlatChannel(c, radii, o);
                continue;
            }

            if (i > 0 && UnderMainChannel(centre, radii)) continue;
            DrawEllipse(c + o, radii + new Vector2(8, 6), Sand);
            if (_waterTile is not null)
            {
                DrawTexturedEllipse(c + o, radii, _waterTile, Colors.White);
            }
            else
            {
                DrawEllipse(c + o, radii, WaterColor);
            }

            const int waves = 4;
            for (int waveIndex = 0; waveIndex < waves; waveIndex++)
            {
                float a = waveIndex / (float)waves * Mathf.Tau + _time * 0.05f;
                Vector2 at = c + new Vector2(Mathf.Cos(a) * radii.X * 0.8f, Mathf.Sin(a) * radii.Y * 0.6f);
                float wave = Mathf.Sin(_time * 1.5f + waveIndex) * 3f;
                DrawLine(at + o + new Vector2(-4 + wave, 0), at + o + new Vector2(4 + wave, 0), WaterHi, 1f);
            }
        }
    }

    private static readonly Vector2[] PeatOutline = EllipseDirections(36);
    private const float PeatBankReach = 11f;
    private PeatPoolVisual?[]? _flatPeatPools;
    private sealed record PeatPoolVisual(Rect2 Bounds, ArrayMesh Bed, (Vector2 Position, float Angle)[] Ripples);

    private void DrawFlatPeatPools(Vector2 offset)
    {
        _flatPeatPools ??= new PeatPoolVisual?[_seas.Count];
        var visible = new Rect2(-offset, new Vector2(Width, Height)).Grow(1f);
        var transform = new Transform2D(0f, offset);
        for (int i = 0; i < _seas.Count; i++)
        {
            if (_flatPeatPools[i] is not { } pool)
            {
                (Vector2 centre, Vector2 radii) = _seas[i];
                var bounds = new Rect2(centre - radii, radii * 2f).Grow(PeatBankReach);
                if (!bounds.Intersects(visible))
                {
                    continue;
                }
                _flatPeatPools[i] = pool = BakePeatPool(centre, radii);
            }
            if (!pool.Bounds.Intersects(visible))
            {
                continue;
            }

            DrawMesh(pool.Bed, texture: null, transform: transform);
            foreach ((Vector2 position, float angle) in pool.Ripples)
            {
                Vector2 ripple = position + offset;
                float motion = Mathf.Sin(_time * 0.82f + angle);
                float length = 3.5f + 1.2f * motion;
                DrawLine(ripple - new Vector2(length, 0), ripple + new Vector2(length, 0),
                    new Color(FieldMarshStyle.Ripple, 0.20f + 0.11f * motion), 1f);
            }
        }
    }

    private static PeatPoolVisual BakePeatPool(Vector2 centre, Vector2 radii)
    {
        float phase = FieldMarshStyle.Phase(centre);
        int sides = PeatOutline.Length;
        const int rings = 3;
        int bottom = sides * rings;
        var points = new Vector2[bottom + 1];
        var colors = new Color[points.Length];
        var indices = new List<int>(sides * ((rings - 1) * 6 + 3));
        points[bottom] = centre;
        colors[bottom] = FieldMarshStyle.Peat.Darkened(0.08f);
        var bounds = new Rect2(centre, Vector2.Zero);
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float deposit = FieldMarshStyle.SiltAt(angle, phase);
            float seam = FieldMarshStyle.EdgeAt(angle, phase);
            Color silt = FieldMarshStyle.Shelf.Lerp(FieldMarshStyle.Silt, 0.24f + deposit * 0.56f);
            RingPoint(0, 5f + 5.3f * deposit + seam, new Color(silt, 0f));
            RingPoint(1, 0.9f + 2f * deposit + seam * 0.55f, new Color(silt, 0.69f + deposit * 0.24f));
            RingPoint(2, -2.4f - 4.8f * deposit + seam * 0.4f, FieldMarshStyle.Peat.Lerp(FieldMarshStyle.Shelf, 0.13f + deposit * 0.22f));
            bounds = bounds.Expand(points[i]);
            int next = (i + 1) % sides;
            for (int ring = 0; ring < rings - 1; ring++)
            {
                int a = ring * sides + i;
                int b = ring * sides + next;
                indices.Add(a);
                indices.Add(b);
                indices.Add(a + sides);
                indices.Add(b);
                indices.Add(b + sides);
                indices.Add(a + sides);
            }
            indices.Add((rings - 1) * sides + i);
            indices.Add((rings - 1) * sides + next);
            indices.Add(bottom);

            void RingPoint(int ring, float distance, Color color)
            {
                int index = ring * sides + i;
                points[index] = centre + PeatOutline[i] * (radii + Vector2.One * distance);
                colors[index] = color;
            }
        }

        var ripples = new (Vector2 Position, float Angle)[4];
        for (int i = 0; i < ripples.Length; i++)
        {
            float angle = phase + i * Mathf.Tau / 4f;
            ripples[i] = (centre + Vector2.FromAngle(angle) * radii * new Vector2(0.42f, 0.34f), angle);
        }
        return new PeatPoolVisual(bounds, ShoreMesh(points, colors, indices.ToArray()), ripples);
    }

    private void DrawWayRoad(Vector2 o, Way way)
    {
        // Keep minor daily wear changes inside one mesh step.
        float wear = Mathf.Round(way.Worn / 25f) / 40f;
        float width = 4f + wear * 9f;
        // The open sand of a shore path reads through the coastal grass texture, with the same feathered edges.
        float cover = _waySea ? 0.88f + wear * 0.12f : 0.72f + wear * 0.25f;
        bool lightSoil = _waySea || _wayRiver;
        foreach (var fork in _marchForks.Values)
            DrawRoadSurface(fork, o, 9f, .82f, tracks: true);
        DrawRoadSurface(_wayRoad, o, width + (lightSoil ? 4f : 0f), _wayRiver ? 1f : cover,
            CampaignWorld.IsTrodden(way), sandy: lightSoil);
        DrawPaving(_wayRoad, o, way, width);
    }

    private void FitWayProgress()
    {
        Label origin = _wayOriginLabel!;
        Label destination = _wayDestinationLabel!;
        Control trackHint = _wayProgressHint!;
        origin.Visible = destination.Visible = trackHint.Visible = JourneyHeader;
        if (!JourneyHeader)
        {
            return;
        }

        const float inset = UiTheme.JourneyInset;
        float panelX = _headerPlate!.Position.X;
        float right = Mathf.Max(inset, panelX + _headerPlate.Size.X - inset);
        float room = right - inset;
        float gap = Mathf.Min(10f, room * 0.08f);
        float labelBudget = room - Mathf.Min(78f, room * 0.25f) - 2f * gap;

        int originSize = UiTheme.JourneyPlaceSize;
        int destinationSize = UiTheme.JourneyDisplaySize;
        float originalOrigin = FieldLabelWidth(origin, originSize);
        float originalDestination = FieldLabelWidth(destination, destinationSize);
        if (originalOrigin + originalDestination > labelBudget)
        {
            const int compact = UiTheme.JourneyPlaceCompactSize;
            float compactOrigin = FieldLabelWidth(origin, compact);
            float compactDestination = FieldLabelWidth(destination, compact);
            if (compactOrigin + compactDestination <= labelBudget)
            {
                originSize = destinationSize = compact;
                originalOrigin = compactOrigin;
                originalDestination = compactDestination;
            }
        }

        // A short endpoint leaves more room for its partner, while the track keeps a quarter of a narrow row.
        float originWidth = Mathf.Min(originalOrigin, Mathf.Max(labelBudget / 2f, labelBudget - originalDestination));
        float destinationWidth = Mathf.Min(originalDestination, labelBudget - originWidth);
        origin.HorizontalAlignment = ReverseTrack ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        destination.HorizontalAlignment = ReverseTrack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        PlaceEndpoint(origin, originSize, originalOrigin, originWidth, ReverseTrack ? right - originWidth : inset);
        PlaceEndpoint(destination, destinationSize, originalDestination, destinationWidth,
            ReverseTrack ? inset : right - destinationWidth);

        float trackStart = inset + (ReverseTrack ? destinationWidth : originWidth) + gap;
        float trackEnd = right - (ReverseTrack ? originWidth : destinationWidth) - gap;
        _journeyTrackBounds = new Vector2(trackStart - panelX, trackEnd - panelX);
        trackHint.Position = new Vector2(trackStart, 1f);
        trackHint.Size = new Vector2(Mathf.Max(0f, trackEnd - trackStart), FieldHeaderHeight - 1f);
        _headerPlate.QueueRedraw();

        static void PlaceEndpoint(Label label, int fontSize, float textWidth, float width, float x)
        {
            label.AddThemeFontSizeOverride("font_size", fontSize);
            label.Position = new Vector2(x, 1f);
            label.SetDeferred(Control.PropertyName.Size, new Vector2(width, FieldHeaderHeight - 1f));
            label.TooltipText = width < textWidth ? label.Text : string.Empty;
        }
    }

    private void DrawWayProgress()
    {
        if (!JourneyHeader || _journeyTrackBounds.Y <= _journeyTrackBounds.X)
        {
            return;
        }

        Panel plate = _headerPlate!;
        float right = plate.Size.X - 6f;
        plate.DrawLine(new Vector2(7f, FieldHeaderHeight - 1f), new Vector2(right, FieldHeaderHeight - 1f), UiTheme.CampaignDivider);
        const float trackY = (FieldHeaderHeight - 1f) / 2f;
        var start = new Vector2(ReverseTrack ? _journeyTrackBounds.Y : _journeyTrackBounds.X, trackY);
        var end = new Vector2(ReverseTrack ? _journeyTrackBounds.X : _journeyTrackBounds.Y, trackY);
        Vector2 current = start.Lerp(end, _journeyTrackProgress);
        plate.DrawLine(start, end, UiTheme.HairlineStrong, 1f, antialiased: true);
        if (_journeyTrackProgress > 0f)
        {
            plate.DrawLine(start, current, new Color(UiPalette.GoldHi, 0.75f), 1f, antialiased: true);
        }
        plate.DrawCircle(start, 1.5f, UiTheme.JourneyBrass, antialiased: true);
        plate.DrawCircle(end, 1.5f, UiTheme.JourneyBrass, antialiased: true);
        const float diamondRadius = 2f;
        _journeyMarker[0] = current + Vector2.Up * diamondRadius;
        _journeyMarker[1] = current + Vector2.Right * diamondRadius;
        _journeyMarker[2] = current + Vector2.Down * diamondRadius;
        _journeyMarker[3] = current + Vector2.Left * diamondRadius;
        plate.DrawColoredPolygon(_journeyMarker, UiPalette.GoldHi);
    }

    private void DrawBeast(WildCreatureDef def, WayBeast beast, Vector2 o)
    {
        Vector2 feet = FieldPoint(beast.Pos, o);
        bool night = _run!.World.IsNight;
        if (_wildArt is not null && _wildArt.Has(def.Key))
        {
            if (!SpatialActive)
            {
                TownPiece piece = _wildArt.Get(def.Key);
                Vector2 size = piece.Source.Size;
                float hop = BeastHop(beast);
                DrawRect(new Rect2(feet.X - size.X * 0.35f, feet.Y - 2, size.X * 0.7f, 3), Shadow);
                Rect2 src = piece.Source;
                if (beast.FaceLeft != _wildArt.FacesLeft)
                {
                    src = MirrorFrame.Horizontal(src);
                }

                DrawTextureRectRegion(_wildArt.Sheet,
                    new Rect2(new Vector2(Mathf.Round(feet.X - size.X / 2), Mathf.Round(feet.Y - piece.Feet - hop)), size),
                    src, BeastTint(beast));
            }
        }
        else
        {
            WildText.DrawFallbackBeast(this, def, feet, beast.FaceLeft, beast.Moving ? beast.Phase : 0f);
        }

        bool namedInAction = _namesNearbyBeast && beast == _nearBeast && _fieldActionCaption is { Visible: true };
        if (!_postcardFrame && !namedInAction && (beast == _nearBeast || beast.Pos.DistanceSquaredTo(_hero) < 70f * 70f))
        {
            Color tint = def.Spirit ? new Color("#bfe8ff") : def.Temper == "fierce" ? UiPalette.Vermilion : UiPalette.Cream;
            StageRoadsideCaption(def.Names.Local(), feet - new Vector2(0f, 23f), tint, RoadsideCaptionPriority.Wildlife);
        }

        if (night && !beast.Spirit)
        {
            // Eyeshine in the dark.
            float x = beast.FaceLeft ? -5 : 5;
            DrawRect(new Rect2(feet + new Vector2(x, -9), new Vector2(1, 1)), new Color(1f, 0.95f, 0.6f, 0.9f));
        }
    }

    private static float BeastHop(WayBeast beast) =>
        beast.Moving ? Mathf.Abs(Mathf.Sin(beast.Phase * (beast.Fleeing ? 16f : 9f))) * 2f : 0f;

    private Color BeastTint(WayBeast beast) =>
        beast.Spirit ? new Color(1f, 1f, 1f, 0.75f + 0.2f * Mathf.Sin(_time * 2f)) : Colors.White;

    private void DrawSpiritGlow(Vector2 o)
    {
        foreach (WayBeast beast in _beasts)
        {
            if (beast.Spirit && !beast.Gone && InView(beast.Pos, 40))
            {
                float pulse = 0.18f + 0.1f * Mathf.Sin(_time * 2.2f);
                DrawCircle(FieldPoint(beast.Pos, o) - new Vector2(0, 8), 22f, new Color(0.7f, 0.9f, 1f, pulse));
                for (int i = 0; i < 5; i++)
                {
                    float a = _time * 0.8f + i * 1.25f;
                    Vector2 mote = FieldPoint(beast.Pos, o) + new Vector2(Mathf.Cos(a) * 16, -10 + Mathf.Sin(a * 1.3f) * 10 - ((_time * 6 + i * 7) % 18));
                    DrawRect(new Rect2(mote, new Vector2(1, 1)), new Color(0.9f, 1f, 1f, 0.8f));
                }
            }
        }
    }

    private void StageFieldWayNodes(TownSpatialView spatial)
    {
        foreach (WayNode node in _spatialGatherSprites)
        {
            if (!node.Used && InView(node.Feet, 30f) && WayNodeArt(node) is { } sprite)
            {
                spatial.AddSprite(GroundedDecoration(sprite.Sheet), sprite.Source, node.Feet,
                    new Vector2(0f, sprite.Source.Size.Y * 0.5f - sprite.Feet), Colors.White);
            }
        }
    }

    private (Texture2D Sheet, Rect2 Source, float Feet)? WayNodeArt(WayNode node)
    {
        if (!node.ArtResolved)
        {
            node.Art = ResolveWayNodeArt(node);
            node.ArtResolved = true;
        }

        return node.Art;
    }

    private (Texture2D Sheet, Rect2 Source, float Feet)? ResolveWayNodeArt(WayNode node)
    {
        string art = "node_" + node.Look;
        if (_wildArt is not null && _wildArt.Has(art))
        {
            TownPiece piece = _wildArt.Get(art);
            return (_wildArt.Sheet, piece.Source, piece.Feet);
        }

        string? decor = node.Look switch
        {
            "herb" => "flowers",
            "mushroom" => "mushrooms",
            "log" => "mossy_log",
            "ore" => "crystal",
            "stone" => "scree",
            "reeds" => "reeds",
            "ginseng" => "berry_bush",
            "tea" => "bush",
            "vine" => "giant_fern",
            "resin" => "dead_tree",
            "hive" => "dead_tree",
            "remains" => "skull",
            _ => null,
        };
        if (decor is not null && _ground?.Piece(decor, node.Feet) is { } groundPiece)
        {
            return (_ground.SheetOf(groundPiece), groundPiece.Source, groundPiece.Feet.Y - groundPiece.Destination.Position.Y);
        }
        return null;
    }

    private void DrawNode(WayNode node, Vector2 o)
    {
        Vector2 feet = FieldPoint(node.Feet, o);
        if (SpatialActive && _spatialGatherModels.ContainsKey(node))
        {
            DrawGatherGlint(feet, node);
            return;
        }
        DrawFlatFishingLine(node, o);
        if (node == _fordRod && !SpatialActive) DrawFlatFordFlag(feet);
        if (WayNodeArt(node) is { } sprite)
        {
            if (!SpatialActive)
            {
                Vector2 size = sprite.Source.Size;
                Vector2 topLeft = new Vector2(feet.X - size.X * 0.5f, feet.Y - sprite.Feet).Round();
                Texture2D sheet = GroundedDecoration(sprite.Sheet);
                if (node.Water is null && !IsWater(node.Feet))
                {
                    DrawDecorationContact(feet, size.X);
                }
                DrawTextureRectRegion(sheet, new Rect2(topLeft, size), sprite.Source);
            }
        }
        else
        {
            WildText.DrawFallbackNode(this, node.Look, feet);
        }

        DrawGatherGlint(feet, node);
    }

    private void DrawGatherGlint(Vector2 feet, WayNode node)
    {
        // The pickup stays readable beside its prompt, while distant resources blend into the roadside.
        bool close = _nearNode == node || node.Feet.DistanceSquaredTo(_hero) < 54f * 54f;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float glow = still ? 0.8f : 0.8f + 0.2f * Mathf.Sin(_time * 2.1f + node.Feet.X * 0.17f);
        Color glint = new(1f, 0.89f, 0.58f, glow * (close ? 0.96f : 0.44f));
        DrawRect(new Rect2(feet + new Vector2(5, -14), new Vector2(1, 3)), glint);
        DrawRect(new Rect2(feet + new Vector2(4, -13), new Vector2(3, 1)), glint);
    }

    private void DrawLeaving(Vector2 at)
    {
        int kind = (int)Math.Abs(at.X * 7 + at.Y * 3) % 4;
        Color wood = new("#6b4a2e");
        Color iron = new("#9aa3ad");
        switch (kind)
        {
            case 0:
                // A broken spear stuck in the ground.
                DrawLine(at, at + new Vector2(5, -14), wood, 1f);
                DrawLine(at + new Vector2(5, -14), at + new Vector2(6, -17), iron, 1f);
                break;
            case 1:
                // A torn banner on a leaning pole.
                DrawLine(at, at + new Vector2(-3, -18), wood, 1f);
                DrawColoredPolygon(new[] { at + new Vector2(-3, -18), at + new Vector2(6, -16), at + new Vector2(4, -12), at + new Vector2(-2, -12) }, new Color("#8a2f2a"));
                break;
            case 2:
                // A dented helmet.
                DrawCircle(at + new Vector2(0, -2), 3f, iron);
                DrawRect(new Rect2(at + new Vector2(-3, -1), new Vector2(6, 1)), new Color("#5c636b"));
                break;
            default:
                // A shield face down.
                DrawEllipse(at + new Vector2(0, -1), new Vector2(5, 2.5f), new Color("#7a5a36"));
                DrawRect(new Rect2(at + new Vector2(-1, -2), new Vector2(2, 2)), iron);
                break;
        }
    }

    private void DrawCrows(Vector2 o)
    {
        Vector2 centre = FieldPoint(RoadPoint(0.5f), o) + new Vector2(0, -60);
        for (int i = 0; i < 5; i++)
        {
            float a = _time * (0.6f + i * 0.07f) + i * 1.3f;
            Vector2 at = centre + new Vector2(Mathf.Cos(a) * (50 + i * 9), Mathf.Sin(a) * 18);
            float flap = Mathf.Sin(_time * 9f + i) > 0 ? -2 : 1;
            Color black = new(0.08f, 0.07f, 0.1f, 0.9f);
            DrawLine(at, at + new Vector2(-4, flap), black, 1f);
            DrawLine(at, at + new Vector2(4, flap), black, 1f);
        }
    }

    /// <summary>A beast of the way, moved by the client: it grazes about its home, shy ones run from the walker, fierce ones square up.</summary>
    private sealed class WayBeast
    {
        public WayBeast(int def, Vector2 home, bool fierce, bool spirit, float seed)
        {
            Def = def;
            Home = home;
            Pos = home;
            Fierce = fierce;
            Spirit = spirit;
            Seed = seed;
        }

        public int Def { get; }

        public Vector2 Home { get; set; }

        public Vector2 Pos { get; set; }

        public bool Fierce { get; }

        public bool Spirit { get; }

        public float Seed { get; }

        public float Phase { get; set; }

        public bool Moving { get; set; }

        public bool FaceLeft { get; set; }

        public bool Fleeing { get; set; }

        public bool Hunted { get; set; }

        public bool Gone { get; set; }

        public bool CanApproach => !Gone && !Fleeing;
    }

    /// <summary>Something to gather lying on the way (-1: the leavings of a battle).</summary>
    private sealed class WayNode
    {
        public WayNode(int def, Vector2 feet, string look, Vector2? water = null)
        {
            Def = def;
            Feet = feet;
            Look = look;
            Water = water;
        }

        public int Def { get; }

        public Vector2 Feet { get; }

        public string Look { get; }

        public Vector2? Water { get; }

        public bool Used { get; set; }

        public bool ArtResolved { get; set; }

        public (Texture2D Sheet, Rect2 Source, float Feet)? Art { get; set; }
    }
}
