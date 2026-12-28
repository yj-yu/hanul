using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private LetterStage? _shownLetter;
    private Vector2? _meetingSite;
    private Testimony? _shownTestimony;
    private (Vector2? Cargo, Vector2? Yard) _letterNeighbours;

    private void UpdateLetterTable(TownSpatialView view, bool layoutChanged)
    {
        Vector2? lane = _streetMeeting is { Decorate: true } pair ? TileCentre(pair.Lane) : null;
        Testimony? account = lane.HasValue ? _streetMeeting?.Pair.Account : null;
        bool ashore = _streetMeeting is { Pair.Ashore: true };
        Vector2? table = ashore || account.HasValue ? lane : null;
        view.ShowSpouseLanterns(table.HasValue ? null : lane, UiFx.Still || GameOptions.LowGraphics ? 0f : _time);
        LetterStage? scene = null;
        if (!table.HasValue && _run is { HeroMode: true } run && run.World.LetterFor(run.HeroId) is { } letter
            && letter.From == _region && run.World.Tick - letter.Tick < 2 * CampaignWorld.TicksPerDay
            && (letter.Stage == LetterStage.Served || letter is { Stage: LetterStage.Delivered, Reply: LetterReply.Help }))
        {
            scene = letter.Stage;
        }

        // Cargo or construction may move in during a visit. Their footprints are in _placed.
        var neighbours = (_reliefSite, _cityWorkNotice is null ? null : _cityWorkSite);
        if (table != _meetingSite || account != _shownTestimony || scene != _shownLetter
            || (scene.HasValue && (layoutChanged || _letterNeighbours != neighbours)))
        {
            _meetingSite = table;
            _shownTestimony = account;
            _shownLetter = scene;
            _letterNeighbours = neighbours;
            Vector2? site = scene.HasValue && _plan is { } plan ? PickCityWorkSite(plan, TileOf(StartPoint())) : null;
            view.ShowLetterTable(table ?? site, scene == LetterStage.Served, ashore, account);
        }
        if (scene.HasValue)
        {
            view.UpdateLetterSteam(UiFx.Still || GameOptions.LowGraphics ? 0f : _time);
        }
    }
}

internal sealed partial class TownSpatialView
{
    private Node3D? _letterTable;
    private MultiMesh? _letterSteam;
    private float _letterSteamTime;

    internal void ShowLetterTable(Vector2? site, bool served, bool ashore, Testimony? account)
    {
        if (_letterTable is { } old)
        {
            _viewport.RemoveChild(old);
            old.QueueFree();
            _letterTable = null;
            _letterSteam = null;
        }
        if (site is not { } centre)
        {
            return;
        }

        string scene = account.HasValue ? "FivePlaces" : ashore ? "MissedFerry" : "HearthLetter";
        var root = new Node3D { Name = scene, Position = Spatial(centre) };
        _viewport.AddChild(root);
        _letterTable = root;

        // Bake the whole still life in local 3D units. Only the fire and lantern use unlit paint.
        using var woodwork = FieldSurface();
        var fabric = FabricMaterial();
        if (ashore || account.HasValue)
            fabric.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        woodwork.SetMaterial(fabric);
        using var embers = FieldSurface();
        var glow = FabricMaterial();
        glow.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        embers.SetMaterial(glow);
        using var cube = new BoxMesh { Size = Vector3.One };
        Godot.Collections.Array arrays = cube.GetMeshArrays();
        Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();

        var timber = new Color("#74452f");
        var straw = new Color("#e4b670");
        var linen = new Color("#fff1cd");
        var ink = new Color("#312838");
        var seal = new Color("#c6382a");
        var jade = new Color("#81c6b8");

        if (account is { } testimony)
        {
            root.Rotation = new Vector3(0, Mathf.DegToRad(DefaultTownYaw), 0);
            BuildTestimonyTable(testimony, Box, Pot);
            woodwork.GenerateNormals();
            root.AddChild(new MeshInstance3D { Mesh = woodwork.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            return;
        }

        // At the home landing one bundle stays tied. The traveller has unpacked the other.
        // Keep both outside the actors' silhouettes and bake the whole scene into one mesh.
        if (ashore)
        {
            root.Rotation = new Vector3(0, 0.572f, 0);
            const float left = -25, right = 25;
            var silk = new Color("#1fa493");
            Pot(left, 0, -4, 5, 6.8f, 2.4f, new Color("#114756"));
            Pot(left, 2.4f, -4, 6.8f, 5.7f, 3.2f, new Color("#127572"));
            Pot(left, 5.6f, -4, 5.7f, 2, 2.7f, silk);
            Box(left, 4.2f, 2.4f, 1, 3.3f, 0.5f, straw);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 knot = new(left, 8.5f, -4);
                Vector3 tip = knot + new Vector3(side * 4.5f, 3, 0);
                ColoredQuad(woodwork, knot, knot + Vector3.Up * 1.8f,
                    tip - Vector3.Up * 2.5f, tip, jade);
            }
            Pot(left, 8, -4, 2, 1.4f, 1.9f, straw);

            Box(right, 0.25f, -4, 16, 0.5f, 12, seal);
            Box(right, 0.57f, -4, 14, 0.2f, 10, new Color("#ef5648"));
            Box(right, 0.73f, 0, 14, 0.16f, 0.8f, straw);
            Pot(right - 3, 0.7f, -3, 1.5f, 3.1f, 2.5f, jade);
            Pot(right - 3, 3.2f, -3, 3.1f, 2.6f, 0.6f, linen);
            Pot(right - 3, 3.8f, -3, 2.3f, 2.3f, 0.1f, new Color("#9c4933"));
            Box(right + 3, 1.4f, -6, 5.8f, 1.4f, 5.8f, ink);
            Pot(right + 3, 2.1f, -6, 2.6f, 2.6f, 5.4f, new Color("#ff9a30"));
            Pot(right + 3, 3.2f, -6, 2.7f, 2.7f, 3.2f, linen);
            Box(right + 3, 8, -6, 5.8f, 1, 5.8f, ink);
            foreach (int side in new[] { -1, 1 })
                Box(right + 3 + side * 1.7f, 10, -6, 0.8f, 3, 0.8f, timber);
            Box(right + 3, 11.5f, -6, 4.2f, 0.8f, 0.8f, straw);
            woodwork.GenerateNormals();
            root.AddChild(new MeshInstance3D { Mesh = woodwork.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            return;
        }

        // A household's folded reply, brush, little inkstone and cup of herbal tea.
        float x = served ? 5 : 0;
        float width = served ? 17f : 12f;
        Box(x, 0.18f, 0, width + 3f, 0.35f, 15, new Color("#965139"));
        Box(x, 0.4f, 0, width + 2f, 0.18f, 13.6f, straw);
        foreach (int side in new[] { -1, 1 })
        {
            Box(x + side * (width / 2 - 1), 2, 0, 1.5f, 3.6f, 7, timber);
        }
        Box(x, 4, 0, width, 1, 9, timber);
        Box(x, 4.57f, 0, width, 0.25f, 8.9f, new Color("#bd8050"));
        Box(x - 2, 4.8f, -1.4f, 5, 0.2f, 3.7f, linen);
        Box(x - 2, 4.95f, -1.4f, 0.5f, 0.16f, 3.7f, seal);
        Box(x - 2, 5.06f, -1, 1.1f, 0.18f, 1.1f, seal);
        if (!served)
        {
            Box(2.9f, 5.1f, -2, 2.7f, 0.9f, 2, ink);
            Box(-1, 4.94f, 2, 5.6f, 0.45f, 0.45f, straw);
            Box(2.2f, 4.94f, 2, 1, 0.48f, 0.48f, ink);
            Pot(3.7f, 4.7f, 1.5f, 1, 1.6f, 1.7f, jade);
            Pot(3.7f, 6.4f, 1.5f, 1.2f, 1.2f, 0.1f, new Color("#aa5826"));
        }
        else
        {
            // The serving side faces the street. Fold the indigo runner over the front edge.
            var indigo = new Color("#28606c");
            Box(10, 4.8f, 0, 5.3f, 0.2f, 9.2f, indigo);
            Box(10, 3, 4.6f, 5.3f, 3.8f, 0.3f, indigo);
            Box(10, 1.6f, 4.8f, 5.3f, 0.45f, 0.2f, straw);
            foreach (int bowl in new[] { -1, 4, 10 })
            {
                Pot(bowl, 4.9f, 2, 1.1f, 2, 1.8f, jade);
                Pot(bowl, 6.7f, 2, 1.8f, 1, 0.75f, linen);
            }
            Pot(10, 4.9f, -2, 1.3f, 1.8f, 2, linen);
            Pot(10, 6.9f, -2, 1.5f, 1.5f, 0.2f, seal);

            // Hearthstones, a bellied iron cauldron with lugs and a simmering golden broth.
            Pot(-9, 0, 1, 5.4f, 4.5f, 1.6f, new Color("#635451"));
            Pot(-9, 1.6f, 1, 4.2f, 3.1f, 2.1f, new Color("#ff7933"), true);
            foreach (int side in new[] { -1, 1 })
            {
                Box(-9 + side * 3.5f, 2.6f, 2, 1.65f, 3, 3, ink);
                Box(-9 + side * 5.2f, 7, 1, 2.1f, 1.1f, 2.3f, ink);
            }
            Pot(-9, 3.4f, 1, 3.8f, 5, 3.4f, ink);
            Pot(-9, 6.8f, 1, 5, 4.6f, 1.9f, new Color("#4b4951"));
            Pot(-9, 8.7f, 1, 5, 5, 0.8f, ink);
            Pot(-9, 9.5f, 1, 4.3f, 4.3f, 0.12f, new Color("#e9983c"));
            Box(-11, 9.8f, 1, 1.7f, 0.5f, 0.8f, linen);
            Box(-8, 9.8f, 2, 1.4f, 0.5f, 1.1f, jade);

            // Amber paper, dark ribs, red silk tassel.
            Box(-3, 9, -7, 1, 18, 1, timber);
            Box(-6, 17.5f, -7, 9, 0.8f, 1, timber);
            Box(-9, 16.5f, -7, 0.45f, 2, 0.45f, ink);
            Pot(-9, 11, -7, 2, 2, 4.6f, new Color("#ff783d"), true);
            Pot(-9, 12, -7, 2.4f, 2.4f, 2.4f, new Color("#ffcb6b"), true);
            Box(-9, 15.8f, -7, 3, 0.6f, 3, ink);
            Box(-9, 10.8f, -7, 3, 0.6f, 3, ink);
            Box(-9, 9.5f, -7, 0.85f, 2.2f, 0.85f, seal);
            embers.GenerateNormals();
            root.AddChild(new MeshInstance3D { Mesh = embers.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            var vapor = FieldMaterial(new Color(1, 0.97f, 0.89f, 0.55f));
            vapor.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            vapor.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            _letterSteam = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = new BoxMesh { Material = vapor }, InstanceCount = 6,
            };
            root.AddChild(new MultiMeshInstance3D { Multimesh = _letterSteam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _letterSteamTime = -1f;
        }

        woodwork.GenerateNormals();
        root.AddChild(new MeshInstance3D { Mesh = woodwork.Commit() });

        void Box(float px, float y, float z, float w, float h, float d, Color color)
        {
            var size = new Vector3(w, h, d);
            var at = new Vector3(px, y, z);
            woodwork.SetColor(color);
            foreach (int index in indices)
                woodwork.AddVertex(at + vertices[index] * size);
        }

        void Pot(float px, float y, float z, float bottom, float top, float height, Color color, bool lit = false)
        {
            SurfaceTool surface = lit ? embers : woodwork;
            var foot = new Vector3(px, y, z);
            var rim = foot + Vector3.Up * height;
            for (int i = 0; i < 8; i++)
            {
                var a = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 8);
                var b = Vector3.Right.Rotated(Vector3.Up, (i + 1) * Mathf.Tau / 8);
                ColoredQuad(surface, foot + b * bottom, foot + a * bottom, rim + b * top, rim + a * top, color);
                surface.AddVertex(rim);
                surface.AddVertex(rim + b * top);
                surface.AddVertex(rim + a * top);
            }
        }
    }

    internal void UpdateLetterSteam(float time)
    {
        if (_letterSteam is not { } steam || _letterSteamTime == time)
            return;

        _letterSteamTime = time;
        for (int i = 0; i < steam.InstanceCount; i++)
        {
            float t = (0.51f * time + i / 6f) % 1f;
            float wisp = 0.15f + 1.42f * Mathf.Sin(Mathf.Pi * t);
            var at = new Vector3(-9 + (i % 2 == 0 ? 1.6f : -1.6f) + 0.8f * Mathf.Sin(8 * t), 10 + 8 * t, 1);
            steam.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(wisp, 1.3f * wisp, wisp)), at));
        }
    }
}
