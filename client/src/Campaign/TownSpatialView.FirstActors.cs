using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The temporary layout has its own pathfinding buffers. Follow the
    // public street used by WalkToPlaza without issuing a walk command.
    private Vector2[]? FirstPlazaLane(Vector2 feet)
    {
        if (_plan is not { } plan) return null;
        var tiles = PathTo(TileOf(feet), new Vector2I(plan.CenterX, plan.CenterY));
        if (tiles.Count == 0 || tiles.Exists(tile => _blocked[Index(tile)])) return null;
        var lane = new Vector2[tiles.Count + 1];
        lane[0] = feet;
        for (int i = 0; i < tiles.Count; ++i) lane[i + 1] = TileCentre(tiles[i]);
        return lane;
    }
}

internal sealed partial class TownSpatialView
{
    private List<GeometryInstance3D>? _firstStreetPieces;
    internal bool PreparingStreetActors => _firstStreetPieces != null;
    private (MeshInstance3D Node, float Margin)? _firstYard;
    private bool _firstVisitor;

    // A cutaway has its own lights and depth buffer. The first visitor must
    // exercise the same sprite, footprint and silhouette passes as the stairs.
    // Borrow only textures and immutable geometry, never a live street node.
    private void PrepareFirstVisitor(TownSpatialView? street, Vector2 feet)
    {
        if (street == null || !street._heroSilhouetteShown ||
            street._heroSilhouetteAtlas is not { } sheet || !street._heroSilhouetteFrame.HasArea()) return;
        _firstVisitor = true;
        bool fresh = _fortifications.GetChildCount() == _staticRoomChildren;
        ShowRoomFootsteps([], feet, false);
        UpdateWayfinder(feet, Vector2.Zero, BeyondDoor.Moon, building: false);
        // These two reusable slots now belong to the room shell. They are
        // hidden at the end of the preview and repositioned on every frame.
        if (fresh) _staticRoomChildren = _fortifications.GetChildCount();
        AddContact(feet, scale: TownView.RoomPersonScale);
        AddSprite(sheet, street._heroSilhouetteFrame, feet, street._heroSilhouetteOffset, Colors.White,
            street._heroSilhouetteFlipped, markOcclusion: true, pixelSize: TownView.RoomPersonScale, light: PersonLight(feet));
        if (street._workBundle is { Visible: true, Mesh: ArrayMesh bag })
            PlaceWorkBundle(bag, new Transform3D(Basis.Identity, GroundActorSpatial(feet, 6f)));
    }

    // The street uses a different occlusion shader from the field. Submit it
    // and the street-only effects to the same material slices as the walls.
    internal void PrepareFirstActors(Vector2 feet, Vector2[]? lane, float hour, float moon,
        IReadOnlyList<Chimney> chimneys, Vector2? market)
    {
        if (Visible || !HasDisplay || !IsNodeReady() || _firstView != null || _firstStreetPieces != null
            || _viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled
            || _builtStreet is not { } street || _townGround == null || _heroSilhouetteShown) return;

        int start = _fortifications.GetChildCount();
        var pieces = new List<GeometryInstance3D>(5);
        _firstStreetPieces = pieces;
        bool ready = false;
        try
        {
            UpdateWayfinder(feet, lane == null ? Vector2.Zero : lane[1] - feet, moon, building: false);
            if (lane != null) ShowRoadRibbon(lane, 0f, streetProgress: 0f);
            PresentTownChimneys(chimneys);
            SetTownSmokeHour(hour);
            // Compile the cloth and lamp with the actual shuttered counter.
            // Leave the stall tile, inventory and pick targets to the visit.
            if (market is { } door)
            {
                _fortifications.AddChild(new MeshInstance3D
                {
                    Mesh = MarketFrame(raised: false),
                    MaterialOverride = MarketDye(),
                    Position = GroundActorSpatial(door),
                    ExtraCullMargin = door.DistanceTo(feet),
                });
            }
            // The player can turn at the arch and see a yard that the
            // initial camera missed. Submit just one real training floor.
            if (_yardShader != null)
            {
                foreach (var node in street.Walls)
                {
                    if (node is not MeshInstance3D { Mesh: PlaneMesh { Material: ShaderMaterial paint } } yard
                        || !ReferenceEquals(paint.Shader, _yardShader) || !yard.IsVisibleInTree()) continue;
                    _firstYard = (yard, yard.ExtraCullMargin);
                    yard.ExtraCullMargin += yard.Position.DistanceTo(Spatial(feet));
                    break;
                }
            }
            // An empty atlas frame discards every pixel. Bind a resident
            // texture for the sampler without staging a character or a hit.
            ShowOccludedHero(street.Ground, default, SpriteOrigin(feet), Vector2.Zero, false, 3f, Colors.White);
            ready = true;
        }
        finally
        {
            // Capture only the nodes just appended, never the cached masonry.
            for (int i = start; i < _fortifications.GetChildCount(); ++i)
            {
                if (_fortifications.GetChild(i) is not GeometryInstance3D piece) continue;
                pieces.Add(piece);
                // A kitchen can be outside the gate camera's narrow frustum.
                if (piece is MeshInstance3D { Mesh: ArrayMesh mesh } && mesh != _coveredMarketFrame
                    && piece != _roadRibbon && chimneys.Count > 0)
                    piece.ExtraCullMargin += Spatial(chimneys[0].Feet - feet).Length();
            }
            if (!ready) EndFirstActors();
        }
    }

    private void EndFirstActors()
    {
        if (_firstVisitor)
        {
            _firstVisitor = false;
            BeginActorFrame();
            EndFrame();
            HideWorkBundle();
            _wayfinder?.Hide();
            ShowRoomFootsteps([], null, false);
        }
        if (_firstStreetPieces is not { } pieces) return;
        _firstStreetPieces = null;
        // The optional street walker occupies the same pool as live residents.
        // Keep the slots, but never expose the preview pose to a real visit.
        BeginActorFrame();
        EndFrame();
        if (_firstYard is { } yard && GodotObject.IsInstanceValid(yard.Node))
            yard.Node.ExtraCullMargin = yard.Margin;
        _firstYard = null;
        foreach (var piece in pieces)
        {
            if (!GodotObject.IsInstanceValid(piece) || piece.IsQueuedForDeletion()) continue;
            piece.Hide();
            piece.QueueFree();
        }
        _roadRibbon = null;
        _ribbonLane = null;
        _wayfinder = null;
        _townSmoke = null;
        _smokeHour = -1;
        // Keep the actual quad and its compiled material in the existing
        // hero slot. The first real pose supplies its own sheet and frame.
        _heroSilhouetteUsed = _heroSilhouetteShown = false;
        _heroSilhouette?.Hide();
        _heroSilhouetteMaterial?.SetShaderParameter("hero_atlas", default);
        _heroSilhouetteAtlas = null;
    }
}
