using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class ManorField
{
    private Button? _estateToggle;
    private TownSpatialView? _estateView;
    private bool _preferEstate3D = true;
    private ulong _estateGeometry;
    private bool EstateSpatial => Ghost < 0 && _estateView is { Visible: true };

    private void SetUpEstateView()
    {
        if (!TownSpatialView.ExplorationEnabled)
        {
            return;
        }

        _estateToggle = Widgets.Button("3D", new Vector2(Width - 34f, 4f), new Vector2(30f, 18f), small: true);
        _estateToggle.TooltipText = Loc.T("휠 드래그 시점 · 휠 확대 · Home 기본 시점");
        _estateToggle.Pressed += () =>
        {
            _preferEstate3D = !_preferEstate3D;
            SetHover(new Vector2I(-1, -1));
            UpdateEstateView();
            QueueRedraw();
        };
        AddChild(_estateToggle);
    }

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
        if (_estateToggle is null || Run is not { } run || Manor is not { } manor)
        {
            return;
        }

        _estateToggle.Visible = !GameOptions.LowGraphics && Ghost < 0;
        _estateToggle.Text = _preferEstate3D ? "3D" : "2D";
        if (!_estateToggle.Visible || !_preferEstate3D)
        {
            _estateView?.SetActive(false);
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
        _estateView.BeginEstateFrame(hour, Daylight.Tint(hour));
        AddWalkers(world, manor, order: null);
        _estateView.EndFrame();
    }

    private void StageEstateWalker(ImageTexture? sheet, Vector2 feet, bool moving, bool left, Commoner person,
        bool marked, float hour)
    {
        if (_estateView is not { } view || sheet is null || Sprites is null)
        {
            return;
        }
        int frame = moving ? 1 + (int)(_time * 8f + person.Id) % 4 : 0;
        Rect2 source = Sprites.FrameRect(frame);
        Color clothing = person.Job == CommonerJob.Soldier ? Colors.White : new Color(0.92f, 0.90f, 0.86f);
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
}
