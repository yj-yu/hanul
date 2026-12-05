using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private TownLayer? _spatialDetails;
    private readonly Dictionary<int, TownSpatialView.Building> _spatialBuildings = new();
    private readonly List<TownBillboard> _townBillboards = new();
    private readonly record struct TownBillboard(TownSprite Sprite, Rect2 Bounds, Vector2 Feet, Vector2 Offset);
    private bool _townSpatialDirty;
    private bool SpatialActive => Active && !Inside && _spatial is { Visible: true };

    internal bool HasPostcardViewport => _spatial is { Visible: true };
    internal Image? PostcardImage() => HasPostcardViewport ? _spatial!.PostcardImage() : null;

    private static Vector2 BillboardFeet(Placed placed) => new(placed.Position.X + placed.Sprite.Width / 2f, placed.FeetY);

    private bool IsSpatialMesh(Placed placed) => placed.Fortification || placed.SpatialTree || placed.SpatialProp is not null
        || (placed.Lot is { } lot && _spatialBuildings.ContainsKey(lot.Id));

    // Both overlay canvases retain the original translation and scale; project positions before drawing.
    private Vector2 VisualPoint(Vector2 feet, Vector2 offset = default) =>
        (SpatialActive ? (_spatial!.GroundToView(feet) - _world!.Position) / _zoom : feet) + offset;

    private Vector2 PlacedVisualPoint(Placed placed, Vector2 point)
    {
        Vector2 feet = BillboardFeet(placed);
        if (SpatialActive && placed.Lot is { } lot && _spatialBuildings.TryGetValue(lot.Id, out var building))
        {
            return (_spatial!.ProjectHeight(building.Bounds.GetCenter(), building.RoofHeight) - _world!.Position) / _zoom;
        }
        return VisualPoint(feet, point - feet);
    }

    private Placed? VenueAtView(Vector2 screen)
    {
        Vector2 ground = ToWorld(screen);
        Placed? nearest = null;
        float bestDepth = float.MinValue;
        foreach (Placed placed in _townDoors)
        {
            var door = placed.Door!.Value;
            if (!SpatialActive)
            {
                if (new Rect2(placed.Position, placed.Sprite.Source.Size).HasPoint(ground))
                {
                    return placed;
                }
                continue;
            }

            Vector2 feet = BillboardFeet(placed);
            Vector2 projected = ToView(feet);
            bool hit;
            if (placed.Lot is { } lot && _spatialBuildings.TryGetValue(lot.Id, out var building))
            {
                projected = ToView(new Vector2(building.Bounds.GetCenter().X, building.Bounds.End.Y));
                hit = building.Bounds.HasPoint(ground)
                    || building.Bounds.HasPoint(_spatial!.ViewToGround(screen, building.Eave))
                    || building.Bounds.HasPoint(_spatial!.ViewToGround(screen, building.RoofHeight))
                    || ToView(TileCentre(door)).DistanceTo(screen) <= 10f * _zoom;
            }
            else if (placed.Flat && placed.SpatialProp is not null && placed.Lot is { } flatLot)
            {
                Rect2 bounds = SpatialLotBounds(flatLot);
                projected = ToView(bounds.GetCenter());
                hit = bounds.HasPoint(ground) || ToView(TileCentre(door)).DistanceTo(screen) <= 10f * _zoom;
            }
            else
            {
                hit = new Rect2(projected + (placed.Position - feet) * _zoom, placed.Sprite.Source.Size * _zoom).HasPoint(screen);
            }
            if (hit && projected.Y > bestDepth)
            {
                nearest = placed;
                bestDepth = projected.Y;
            }
        }
        return nearest;
    }

    private Npc? NpcAtView(Vector2 screen)
    {
        if (!SpatialActive)
        {
            return NpcAt(ToWorld(screen));
        }
        Npc? best = null;
        float bestDistance = 13f * _zoom;
        foreach (Npc npc in _npcs)
        {
            float distance = (ToView(npc.Position) - new Vector2(0f, 7f * _zoom)).DistanceTo(screen);
            if (!npc.Indoors && distance < bestDistance)
            {
                best = npc;
                bestDistance = distance;
            }
        }
        return best;
    }

    private IEnumerable<TownSpatialView.Prop> SpatialProps() => _placed
        .Where(placed => placed.SpatialProp is not null && !placed.SpatialTree)
        .Select(placed =>
        {
            if (placed.Lot is not { } lot)
            {
                return new TownSpatialView.Prop(placed.SpatialProp!, BillboardFeet(placed));
            }
            Rect2 bounds = SpatialLotBounds(lot);
            return new TownSpatialView.Prop(placed.SpatialProp!, new Vector2(bounds.GetCenter().X, bounds.End.Y - 2f), bounds);
        });

    private Rect2 SpatialLotBounds(Hanul.Sim.Campaign.TownLot lot)
    {
        StructureDef def = _defs[lot.Structure];
        (int width, int depth) = Hanul.Sim.Campaign.TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
        return new Rect2(lot.X * Tile, lot.Y * Tile, width * Tile, depth * Tile);
    }

    private IReadOnlyList<TownSpatialView.Building> SpatialBuildings(string roofStyle)
    {
        _spatialBuildings.Clear();
        var buildings = new List<TownSpatialView.Building>();
        foreach (Placed placed in _placed)
        {
            if (placed.SpatialTree)
            {
                Vector2 feet = BillboardFeet(placed);
                buildings.Add(new TownSpatialView.Building(new Rect2(feet, Vector2.Zero), StructureShape.Tree,
                    Hanul.Sim.Campaign.Facing.South, roofStyle));
                continue;
            }
            if (placed.Lot is not { } lot || placed.SpatialProp is not null)
            {
                continue;
            }
            StructureDef def = _defs[lot.Structure];
            if ((def.Decor || placed.Flat) && def.Shape is not (StructureShape.Tree or StructureShape.Garden or StructureShape.Pavilion))
            {
                continue;
            }
            var building = new TownSpatialView.Building(SpatialLotBounds(lot), def.Shape, lot.Facing, roofStyle);
            _spatialBuildings.Add(lot.Id, building);
            buildings.Add(building);
        }
        return buildings;
    }

    private IReadOnlyList<TownSpatialView.Chimney> SpatialChimneys()
    {
        var sources = new List<TownSpatialView.Chimney>();
        foreach (Placed placed in _placed)
        {
            if (placed.Lot is not { } lot || !_spatialBuildings.TryGetValue(lot.Id, out var building) ||
                building.Open || building.Civic || building.RoofStyle is "felt" or "palm")
            {
                continue;
            }

            TownSpatialView.ChimneyKind? kind = placed.Venue switch
            {
                "smithy" => TownSpatialView.ChimneyKind.Forge,
                "tavern" => TownSpatialView.ChimneyKind.Kitchen,
                _ when building.Shape is
                    StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion => TownSpatialView.ChimneyKind.Home,
                _ => null,
            };
            if (kind is { } sourceKind)
            {
                sources.Add(new TownSpatialView.Chimney(building.Bounds.GetCenter(), building.RoofHeight, sourceKind));
            }
        }

        Vector2 plaza = new Vector2(_plan!.CenterX * Tile, _plan.CenterY * Tile);
        return sources.OrderByDescending(source => source.Kind != TownSpatialView.ChimneyKind.Home)
            .ThenBy(source => source.Feet.DistanceSquaredTo(plaza)).Take(8).ToArray();
    }

    private float _headerRight = Width - 1f;

    internal void PlaceHeader(float right)
    {
        _headerRight = right;
        DockBuilderNote();
        PlaceTownGuide();
        FitTownHeader();
    }

    private void PresentSpatialTown(TownSpatialView view)
    {
        CampaignWorld world = _run!.World;
        Region region = world.RegionData(_region);
        TownStyleDef? style = world.Content.TownStyleOf(region.Culture);
        view.Present(_plan!, _ground!, Tile, SpatialBuildings(style?.Roof ?? "curved_tile"), SpatialProps(),
            _groundArt?.Tile(region.Terrain.ToString().ToLowerInvariant()), style, _light, region.Terrain, _region);
        view.ShowTownFloodPools(_floodPools);
        view.PresentTownChimneys(SpatialChimneys());
        view.PresentTideStaff(_tideStaff?.Foot);
        // Live work-yard and relief props have spatial meshes. The sprite-only set changes with the town layout.
        _townBillboards.Clear();
        foreach (Placed placed in _placed)
        {
            if (IsSpatialMesh(placed))
            {
                continue;
            }

            TownSprite sprite = placed.Sprite;
            Vector2 feet = BillboardFeet(placed);
            _townBillboards.Add(new TownBillboard(sprite, new Rect2(placed.Position, sprite.Source.Size), feet,
                new Vector2(0f, placed.Position.Y + sprite.Height / 2f - feet.Y)));
        }
        _townSpatialDirty = false;
    }

    private TownSpatialView CreateSpatialTown(TownLayer details)
    {
        var view = new TownSpatialView { Visible = false };
        AddChild(view);
        MoveChild(view, _roomSpatial?.GetIndex() ?? details.GetIndex());
        view.ShowCityWorkYard(_cityWorkNotice is null ? null : _cityWorkSite, _yardStage, _yardLacking < 0);
        view.ShowReliefCargo(_reliefSite, ReliefSceneCrisis);
        PresentSpatialGarlands(view);
        return view;
    }

    private void UpdateSpatialTown(Vector2 offset, float hour, float delta)
    {
        bool spatialEnabled = CanUseSpatialView;
        if (spatialEnabled && Inside && !_roomPreparationAttempted)
        {
            PrepareSpatialRoom();
            spatialEnabled = _roomPresented;
        }

        PlaceTownGuide();
        if (_spatialDetails is not { } details)
        {
            return;
        }

        bool active = spatialEnabled && !Inside;
        bool roomActive = spatialEnabled && Inside;
        if (active)
        {
            _spatial ??= CreateSpatialTown(details);
            if (_townSpatialDirty)
            {
                PresentSpatialTown(_spatial);
            }
        }
        _spatial?.SetActive(active);
        _roomSpatial?.SetActive(roomActive);
        _world!.Visible = !active && !roomActive;
        details.Visible = active || roomActive;
        if (roomActive)
        {
            DrawSpatialRoom(_roomSpatial!, hour);
            details.Position = offset;
            details.Scale = new Vector2(_zoom, _zoom);
            details.QueueRedraw();
            return;
        }
        if (!active || _spatial is not { } view)
        {
            return;
        }

        view.SetTownSeason(_snowGround, _snow, _wetness, _puddles);
        view.SetTownSmokeHour(hour);
        view.UpdateTideStaff(_run!.World.Tide);
        string? season = SeasonOverride ?? _run?.World.CurrentSeason?.Id;
        view.UpdateAutumnLeaves(season);
        view.SetRegionalBackdropSeason(season);
        Color tint = TownTint(hour) * _grade;
        float moon = TownSpatialView.OutdoorNightStrength(hour);
        Color pavingTint = TownSpatialView.OutdoorGroundMoonlight(tint, moon);
        Color actorTint = TownSpatialView.OutdoorActorMoonlight(tint, moon);
        view.SetOutdoorNightAmbient(moon);
        view.SetSkyMoon(_run!.World.MoonCycleDay, hour);
        if (view.BeginFrame(offset, _zoom, pavingTint, hour, delta, _wetness, stageOnIdle: _moving || Building))
        {
            StageSpatialStreet(view, tint, actorTint);
        }
        details.Position = offset;
        details.Scale = new Vector2(_zoom, _zoom);
        details.QueueRedraw();
    }

    private void StageSpatialStreet(TownSpatialView view, Color tint, Color actorTint)
    {
        Rect2 visible = view.VisibleGround(110f);
        StageTownBillboards(view, visible, tint);
        view.BeginMarketLoads();

        foreach (Npc npc in _npcs)
        {
            if (!npc.Indoors && visible.HasPoint(npc.Position))
            {
                if (npc.PaidMarketStand.HasValue)
                {
                    Npc? partner = MarketCoworker(npc);
                    if (partner is null || npc.Id < partner.Id || partner.Indoors || !visible.HasPoint(partner.Position))
                    {
                        Vector2 at = MarketLoadPosition(npc, partner, out Vector2 outward);
                        view.PlaceMarketLoad(at, outward, MarketSackLift(npc, partner));
                    }
                }

                (bool left, bool rear) = FacingAlong(view.FieldDirection(npc.Heading), npc.FaceLeft, rear: false);
                var (sheet, source) = SpatialStreetArt(npc, rear);
                StageSpatialPerson(view, sheet, source, npc.Position, left, actorTint);
            }
        }
        view.EndMarketLoads();
        if (!Building && _run!.Hero is { } hero)
        {
            AddSpatialHero(view, hero, actorTint);
        }
        view.EndFrame();
    }

    private void StageTownBillboards(TownSpatialView view, Rect2 visible, Color tint)
    {
        foreach (TownBillboard billboard in _townBillboards)
        {
            if (visible.Intersects(billboard.Bounds))
            {
                TownSprite sprite = billboard.Sprite;
                view.AddSprite(sprite.Sheet, sprite.Source, billboard.Feet, billboard.Offset, tint, sprite.Mirrored);
            }
        }
    }

    private void PaintSpatialDetails(Node2D canvas)
    {
        if (Inside)
        {
            PaintSpatialRoomDetails(canvas);
            return;
        }
        if (Building)
        {
            PaintBuilderUnder(canvas);
            PaintBuilderOver(canvas);
            return;
        }

        Rect2 visible = _spatial!.VisibleGround(36f);
        foreach (GateFlag flag in _gateFlags)
        {
            if (_spatialBuildings.TryGetValue(flag.Lot, out TownSpatialView.Building building))
            {
                Vector2 ridge = building.Bounds.GetCenter();
                if (visible.HasPoint(ridge))
                {
                    Vector2 foot = (_spatial!.ProjectHeight(ridge, building.RoofHeight) - canvas.Position) / _zoom;
                    DrawGateFlag(canvas, foot.Round(), flag.ToLeft);
                }
            }
            else if (flag.Roof is { } roof && visible.HasPoint(roof))
            {
                Vector2 foot = (_spatial!.ProjectRoof(roof) - canvas.Position) / _zoom;
                DrawGateFlag(canvas, foot.Round(), flag.ToLeft);
            }
            else if (flag.Roof is null && visible.HasPoint(flag.Foot))
            {
                Vector2 foot = VisualPoint(new Vector2(flag.Foot.X, flag.FeetY), new Vector2(0f, flag.Foot.Y - flag.FeetY));
                DrawGateFlag(canvas, foot.Round(), flag.ToLeft);
            }
        }

        foreach (Npc npc in _npcs)
        {
            if (npc.Role == NpcRole.Watch && !npc.Indoors && visible.HasPoint(npc.Position))
            {
                DrawWatchLantern(canvas, npc);
            }
        }

        PaintScheduleTalk(canvas);
        if (_walkPath.Count > 0 && !InnOpen)
        {
            float pulse = 3f + Mathf.Sin(_time * 6f) * 1.5f;
            canvas.DrawArc(VisualPoint(_walkPath[^1]), pulse, 0, Mathf.Tau, 12, new Color(Ui.UiPalette.GoldHi, 0.8f), 1f);
        }
    }

    private readonly record struct StreetArt(UnitSprites Sprites, string? Trade, ImageTexture? Sheet, Rect2 Idle);

    private (ImageTexture? Sheet, Rect2 Source) SpatialStreetArt(Npc npc, bool rear)
    {
        bool moving = npc.Wait <= 0f && npc.Path.Count > 0;
        int workPose = StreetMarketWorkPose(npc);
        int paletteSeed = npc.Id >= 0 ? npc.Id : npc.Serial;
        string? trade = npc.CostumeTrade;
        if (_sprites is not { } sprites || (uint)npc.Look >= (uint)sprites.FolkLooks.Count || trade == "watch")
        {
            Character? person = npc.Id >= 0 && npc.Look < 0 ? _run!.World.CharacterById(npc.Id) : null;
            return PersonArt(npc.Culture, person, npc.Look, rear, moving, npc.Walked, trade, workPose, paletteSeed);
        }

        // A resident's civilian palette is a row in a directional sheet. Only the column changes with motion.
        ref StreetArt? saved = ref (rear ? ref npc.RearStreetArt : ref npc.FrontStreetArt);
        if (saved is not { } art || !ReferenceEquals(art.Sprites, sprites) || art.Trade != trade)
        {
            var (sheet, idle) = PersonArt(npc.Culture, null, npc.Look, rear, moving: false, 0f, trade, paletteSeed: paletteSeed);
            art = new StreetArt(sprites, trade, sheet, idle);
            saved = art;
        }

        if (art.Sheet is null)
        {
            return default;
        }

        int frame = moving ? UnitSprites.WalkFrame(npc.Walked, directional: true) : workPose >= 0 ? 9 + workPose : 0;
        Rect2 source = art.Idle;
        source.Position += new Vector2(frame * source.Size.X, 0f);
        return (art.Sheet, source);
    }

    private void AddSpatialHero(TownSpatialView view, Character hero, Color tint)
    {
        (bool left, bool rear) = FacingAlong(view.FieldDirection(_heroHeading), _faceLeft, rear: false);
        AddSpatialPerson(view, hero.Culture, _hero, left, _walked, _moving, tint, -1, hero, rear, markOcclusion: true);
    }

    private void AddSpatialPerson(TownSpatialView view, ContentId culture, Vector2 feet, bool left, float walked,
        bool moving, Color tint, int look, Character? person, bool rear, string? trade = null, bool markOcclusion = false, int workPose = -1, int? paletteSeed = null)
    {
        var (sheet, source) = PersonArt(culture, person, look, rear, moving, walked, trade, workPose, paletteSeed);
        StageSpatialPerson(view, sheet, source, feet, left, tint, markOcclusion);
    }

    private void StageSpatialPerson(TownSpatialView view, ImageTexture? sheet, Rect2 source, Vector2 feet,
        bool left, Color tint, bool markOcclusion = false)
    {
        if (sheet is null)
        {
            return;
        }
        view.AddContact(feet, scale: PersonScale);
        view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, left, markOcclusion, pixelSize: PersonScale);
    }
}
