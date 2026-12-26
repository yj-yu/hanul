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
    private (MeshInstance3D Node, float Margin)? _firstYard;

    // The street uses a different occlusion shader from the field. Submit it
    // and the street-only effects to the same material slices as the walls.
    internal void PrepareFirstActors(Vector2 feet, Vector2[]? lane, float hour, float moon,
        IReadOnlyList<Chimney> chimneys)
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
                if (piece is MeshInstance3D { Mesh: ArrayMesh } && piece != _roadRibbon && chimneys.Count > 0)
                    piece.ExtraCullMargin += Spatial(chimneys[0].Feet - feet).Length();
            }
            if (!ready) EndFirstActors();
        }
    }

    private void EndFirstActors()
    {
        if (_firstStreetPieces is not { } pieces) return;
        _firstStreetPieces = null;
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
