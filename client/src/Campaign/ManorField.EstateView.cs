using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class ManorField
{
    private TownSpatialView? _estateView;
    private bool _estateSpatialSupported;
    private ulong _estateGeometry;
    private bool EstateSpatial => _estateView is { Visible: true };

    public override void _Input(InputEvent @event)
    {
        if (EstateSpatial && _estateView is { OrbitDragging: true } view
            && view.HandleCameraPointer(@event, inView: false, fieldZoom: false))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    internal bool HandleEstateKey(InputEventKey key) => EstateSpatial && _estateView is { } view
        && (view.HandleOrbitKey(key) || view.HandleFieldZoomKey(key));

    private void EnsureEstateGround(CampaignWorld world, Manor manor, int usable)
    {
        ulong signature = GroundSignature(world, manor, usable);
        if (_ground is null || signature != _groundFor)
        {
            _groundFor = signature;
            _ground = ManorGround.Compose(world, manor, _groundArt, world.Seed * 131 + (ulong)manor.Region);
        }
    }

    private void UpdateEstateView()
    {
        if (!_estateSpatialSupported || Run is not { } run || Manor is not { } manor)
        {
            return;
        }

        if (_estateView is null)
        {
            _estateView = new TownSpatialView { EstateView = true, ShowBehindParent = true, Visible = false };
            AddChild(_estateView);
            _estateGeometry = 0;
        }

        CampaignWorld world = run.World;
        int usable = world.UsableWidth(manor);
        EnsureEstateGround(world, manor, usable);
        ulong signature = _groundFor;
        foreach (ManorBuilding site in manor.Buildings)
        {
            signature = (signature ^ (ulong)Math.Max(0, site.BuildDays)) * 1099511628211UL;
        }
        if (_estateGeometry != signature && _ground is { } ground)
        {
            _estateGeometry = signature;
            string biome = world.RegionData(manor.Region).Terrain.ToString().ToLowerInvariant();
            _estateView.PresentEstate(world, manor, ground, _groundArt?.Tile(biome));
        }
        _estateView.SetActive(true);
        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        _estateView.SetSkyMoon(world.MoonCycleDay, hour);
        _estateView.BeginEstateFrame(hour, Daylight.Tint(hour));
        AddWalkers(world, manor, order: null);
        _estateView.EndFrame();
    }

    private void StageEstateWalker(ImageTexture? sheet, Rect2 source, Vector2 feet, bool left, Color clothing,
        bool marked, float hour)
    {
        if (_estateView is not { } view || sheet is null)
        {
            return;
        }
        view.AddContact(feet);
        view.AddSprite(sheet, source, feet, new Vector2(0f, 2f - source.Size.Y / 2f),
            clothing * Daylight.Tint(hour), left, markOcclusion: marked);
    }

    private void DrawLotMark(Rect2 rect, Color color, bool fill = false)
    {
        if (!EstateSpatial || _estateView is not { } view)
        {
            if (fill)
            {
                DrawRect(rect, color);
            }
            else
            {
                DrawRect(rect, color, false, 1f);
            }
            return;
        }

        Vector2 a = view.GroundToView(rect.Position);
        Vector2 b = view.GroundToView(new Vector2(rect.End.X, rect.Position.Y));
        Vector2 c = view.GroundToView(rect.End);
        Vector2 d = view.GroundToView(new Vector2(rect.Position.X, rect.End.Y));
        if (fill)
        {
            DrawColoredPolygon(new[] { a, b, c, d }, color);
        }
        else
        {
            DrawPolyline(new[] { a, b, c, d, a }, color, 1f);
        }
    }

    private Vector2 EstateOverlayPoint(Vector2 world) => EstateSpatial
        ? _estateView!.GroundToView(world)
        : world;

    private void DrawEstatePlacement(Rect2 footprint, int usableWidth)
    {
        var boundary = new Rect2(0f, 0f, usableWidth * Tile, Height);
        DrawLotMark(boundary, new Color(UiPalette.CreamLo, 0.55f));
        Color outline = GhostFits ? UiPalette.Jade : UiPalette.Vermilion;
        DrawLotMark(footprint, new Color(outline, 0.3f), fill: true);
        DrawLotMark(footprint, outline);

        // Measure from the same projected footprint that resolves the world-space order.
        for (float x = footprint.Position.X + Tile; x < footprint.End.X; x += Tile)
        {
            DrawLine(EstateOverlayPoint(new Vector2(x, footprint.Position.Y)),
                EstateOverlayPoint(new Vector2(x, footprint.End.Y)), new Color(outline, 0.48f));
        }
        for (float y = footprint.Position.Y + Tile; y < footprint.End.Y; y += Tile)
        {
            DrawLine(EstateOverlayPoint(new Vector2(footprint.Position.X, y)),
                EstateOverlayPoint(new Vector2(footprint.End.X, y)), new Color(outline, 0.48f));
        }
    }
}
