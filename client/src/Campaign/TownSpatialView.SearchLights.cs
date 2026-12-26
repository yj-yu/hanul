using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Each lamp stays planted when the camera orbits. Open just the foreground
    // pixels over the traveller and the much smaller pile of remains.
    private const string SearchLightShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform vec4 traveller;
        uniform vec4 remains;

        bool opening(vec3 point, vec4 focus) {
            if (focus.w <= 0.0 || point.z <= focus.z) return false;
            vec2 gap = point.xy * (focus.z / point.z) - focus.xy;
            return length(gap * vec2(1.0, 0.75)) < focus.w;
        }

        void fragment() {
            if (opening(VERTEX, traveller) || opening(VERTEX, remains)) discard;
            vec3 dye = COLOR.rgb;
            if (!OUTPUT_IS_SRGB) dye = pow(dye, vec3(2.2));
            ALBEDO = dye * mix(0.22, 1.0, COLOR.a);
            EMISSION = dye * mix(1.04, 0.19, COLOR.a);
        }
        """;

    private static readonly Lazy<DeliveryPart> SearchPost = new(() => MakeSearchLight(false));
    private static readonly Lazy<DeliveryPart> SearchStand = new(() => MakeSearchLight(true));
    private static readonly Lazy<ArrayMesh> SearchWreck = new(() => SearchModel(stand: true, spent: true));
    private sealed record SearchLamp(MeshInstance3D Post)
    {
        public MeshInstance3D? Halo;
    }
    private readonly List<SearchLamp> _searchPosts = [];
    private Node3D? _searchLights;
    private MeshInstance3D? _searchWreck;
    private ShaderMaterial? _searchDye;
    private QuadMesh? _searchHalo;
    private Vector4 _searchTraveller, _searchRemains;
    private int _searchUsed;

    private Basis SearchBearing => new(Vector3.Up, Mathf.DegToRad(_baseCameraYaw));
    internal (Vector2 Along, Vector2 Across) SearchAxes =>
        (GroundOffset(SearchBearing.X), GroundOffset(SearchBearing.Z));

    internal void ShowSearchLights(IReadOnlyList<Vector2> feet, Vector2? target, bool spent, Vector2? wreck)
    {
        if (_searchLights != null && !AttachedToField(_searchLights))
        {
            _searchLights = null;
            _searchWreck = null;
            _searchPosts.Clear();
            _searchUsed = 0;
        }
        int count = spent ? 0 : feet.Count;
        if (RoomView || (count == 0 && target == null) || (spent && wreck.HasValue))
        {
            if (_searchLights is { Visible: true }) _searchLights.Hide();
            return;
        }
        if (_searchLights == null)
        {
            _searchLights = new Node3D { Name = "SearchLights" };
            _fortifications.AddChild(_searchLights);
            _searchDye ??= new ShaderMaterial { Shader = new Shader { Code = SearchLightShader } };
        }
        if (!_searchLights.Visible) _searchLights.Show();
        if (_searchWreck is { Visible: true } && !spent) _searchWreck.Hide();

        var view = _camera.GlobalTransform.AffineInverse();
        Vector4 Focus(Vector3 point, float radius)
        {
            Vector3 p = view * point;
            return p.Z < -CameraNear ? new Vector4(p.X, p.Y, p.Z, radius) : Vector4.Zero;
        }
        var hero = _heroSilhouetteUsed
            ? Focus(_heroSilhouettePosition + _camera.Basis.Y * 8.5f, 8f) : Vector4.Zero;
        var pile = !spent && target is { } at ? Focus(GroundActorSpatial(at, 1.5f), 5.3f) : Vector4.Zero;
        if (_searchTraveller != hero) _searchDye!.SetShaderParameter("traveller", _searchTraveller = hero);
        if (_searchRemains != pile) _searchDye!.SetShaderParameter("remains", _searchRemains = pile);

        var bearing = SearchBearing;
        int used = 0;
        if (target is { } site)
        {
            // Leave the centre and approach clear. Sample the displaced foot
            // itself so the wheel does not hover over a raised road or bank.
            ReadOnlySpan<Vector2> offsets = [new(18, -5), new(16, 6), new(14, -11), new(12, 1), new(4, -16)];
            Vector2 span = GroundOffset(bearing.X * 6f);
            int side = wreck is { } cart && Spatial(cart - site).Dot(bearing.X) < 0 ? -1 : 1;
            // A narrow ledge may only have room on the known dry patch.
            Vector2 baseFoot = site;
            Basis baseAxes = bearing;
            foreach (Vector2 offset in offsets)
            {
                var stand = site + GroundOffset(bearing.X * (side * offset.X) + bearing.Z * offset.Y);
                if (_fieldRelief?.TravelBank?.IsFordWater(stand) == true
                    || _fieldRelief?.River is { } river && river.Carve(stand) <= FieldRiverChannel.WaterLevel
                    || Mathf.Abs(GroundActorSpatial(stand).Y - GroundActorSpatial(site).Y) > 5f) continue;
                float rise = GroundActorSpatial(stand + span).Y - GroundActorSpatial(stand - span).Y;
                if (Mathf.Abs(rise) > 5f) continue;
                baseFoot = stand;
                baseAxes *= new Basis(Vector3.Back, Mathf.Atan2(rise, 12));
                break;
            }
            Place(baseFoot, true, baseAxes);
        }
        for (int i = 0; i < count; i++) Place(feet[i], false, bearing);
        for (int i = used; i < _searchUsed; i++) _searchPosts[i].Post.Hide();
        _searchUsed = used;

        MeshInstance3D NewModel(string name)
        {
            var node = new MeshInstance3D
            {
                Name = name, MaterialOverride = _searchDye,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _searchLights.AddChild(node);
            return node;
        }

        void Place(Vector2 foot, bool stand, Basis axes)
        {
            float scale = stand ? 1.24f : 1f;
            var pose = new Transform3D(axes.ScaledLocal(Vector3.One * scale), GroundActorSpatial(foot));
            AddContact(foot, field: true, scale: stand ? 1.35f : .64f);
            // Keep the original footing without creating a post, halo or pick mesh.
            if (spent)
            {
                if (_searchWreck == null)
                {
                    _searchWreck = NewModel("SearchWreck");
                    _searchWreck.Mesh = SearchWreck.Value;
                }
                if (_searchWreck.Transform != pose) _searchWreck.Transform = pose;
                if (!_searchWreck.Visible) _searchWreck.Show();
                return;
            }
            if (used == _searchPosts.Count) _searchPosts.Add(new SearchLamp(NewModel($"SearchLamp{used}")));
            var slot = _searchPosts[used++];
            var post = slot.Post;
            // The tipped cart already owns its wheels and their pick shapes.
            var mesh = (stand && !wreck.HasValue ? SearchStand : SearchPost).Value.Mesh;
            if (post.Mesh != mesh) post.Mesh = mesh;
            if (post.Transform != pose) post.Transform = pose;
            if (!post.Visible) post.Show();

            bool glow = !GameOptions.LowGraphics;
            if (slot.Halo == null && glow)
            {
                _searchHalo ??= new QuadMesh
                {
                    Size = Vector2.One * 29f,
                    Material = WatchGlow(.34f, BaseMaterial3D.BillboardModeEnum.Enabled),
                };
                slot.Halo = new MeshInstance3D
                {
                    Mesh = _searchHalo, Position = new(3, 15, 0), ExtraCullMargin = 15,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                post.AddChild(slot.Halo);
            }
            if (slot.Halo is { } halo && halo.Visible != glow) halo.Visible = glow;
        }
    }

    internal bool HitsSearchLight(Vector2 screen)
    {
        if (!Visible || RoomView || !new Rect2(Vector2.Zero, RenderSize).HasPoint(screen)) return false;
        var (pixel, camera, ray) = StreetRay(screen);
        return SearchLightDepth(camera, ray, CameraFar) is { } depth
            && !FieldCartObscured(camera, ray, pixel, depth);
    }

    // A foreground lamp guides the walk even when the cart behind it is in reach.
    private float? SearchLightDepth(Transform3D camera, Vector3 ray, float far)
    {
        if (_searchUsed == 0 || !AttachedToField(_searchLights) || !_searchLights!.Visible) return null;
        // Start behind both cutaways. Neither the soft glow nor the contact
        // shadow belongs to the pick mesh, even through a gap in the spokes.
        float start = Mathf.Max(CameraNear, Mathf.Max(Opening(_searchTraveller), Opening(_searchRemains)));
        if (start >= far) return null;
        float nearest = far;
        for (int i = 0; i < _searchUsed; i++)
        {
            var post = _searchPosts[i].Post;
            var world = post.GlobalTransform;
            var local = world.AffineInverse();
            Vector3 a = local * (camera.Origin + ray * start);
            Vector3 b = local * (camera.Origin + ray * nearest);
            if (!post.GetAabb().IntersectsSegment(a, b)) continue;
            var part = SearchStand.IsValueCreated && post.Mesh == SearchStand.Value.Mesh ? SearchStand : SearchPost;
            using var hit = part.Value.Shape.IntersectSegment(a, b);
            if (hit.Count != 0) nearest = (camera.Origin - world * hit["position"].AsVector3()).Dot(camera.Basis.Z);
        }
        return nearest < far ? nearest : null;

        float Opening(Vector4 focus)
        {
            if (focus.W <= 0f) return 0f;
            Vector3 p = camera.Basis.Transposed() * ray * -focus.Z;
            return new Vector2(p.X - focus.X, (p.Y - focus.Y) * .75f).Length() < focus.W ? -focus.Z : 0f;
        }
    }

    private static DeliveryPart MakeSearchLight(bool stand)
    {
        var body = SearchModel(stand, spent: false);
        return new(body, body.GenerateTriangleMesh());
    }

    private static ArrayMesh SearchModel(bool stand, bool spent)
    {
        using var mesh = FieldSurface();
        Color ink = new("#3b2431"), cedar = new("#945034"), end = new("#d88c48");
        Color indigo = new("#1e4986"), blue = new("#2ea7d8"), thread = new("#94edf5");
        void Board(float x, float y, float w, float h, float d, Color tint, float tilt = 0, float z = 0) =>
            RackBox(mesh, new(x, y, z), new(w, h, d), tint, tilt);

        if (spent)
        {
            // The last strip of cloth stays knotted around the splintered stump.
            Color faded = new("#709bab"), fold = new("#42637c");
            Board(-4.7f, 2.6f, 1.75f, 8.5f, 1.8f, end, -.29f);
            Board(-3.7f, 6.9f, .8f, 1.7f, 1.3f, cedar, -.13f);
            Board(-3.9f, 5.9f, 2.7f, 1.7f, 2.6f, fold, -.29f);
            Board(-4.2f, 6.2f, 3.1f, .95f, 2.8f, faded, .12f);
            Board(-5.9f, 4.8f, 1.45f, 4.3f, .8f, faded, -.58f, 1.35f);
            Board(-4.9f, 4.5f, 1.25f, 2.8f, .8f, fold, .14f, 1.4f);
        }
        else
        {
            Board(-2.8f, 10.5f, 1.8f, 25, 1.8f, cedar);
            Board(-2.8f, 1, 2.3f, 4, 2.3f, ink);
            Board(.3f, 21.5f, 11.5f, 1.4f, 1.6f, end);
            Board(-2.8f, 21, 2.35f, 2.6f, 2.35f, indigo);
            Board(-2.8f, 21.4f, 2.6f, .8f, 2.6f, thread, -.25f);
            Board(3, 20, .8f, 3, .8f, ink);

            // A folded blue strip tied at the crossbar, torn unevenly below the knot.
            Board(-4, 17, 3, 6.6f, 1, blue, -.24f, 1);
            Board(-5.6f, 14.5f, 1.5f, 8.3f, .8f, indigo, -.38f, .85f);
            Board(-4.4f, 13, 1.55f, 5, .85f, blue, .1f, 1.15f);
            Board(-4.6f, 15.7f, 3.6f, .7f, 1.2f, thread, -.24f, 1);

            // Vertex alpha carries the paper's emission weight in this opaque pass.
            Color amber = new("#ffa22400"), gold = new("#ffcf4200"), core = new("#fff6ad00");
            for (int i = 0; i < 8; i++)
            {
                Vector3 Edge(int side, float y, float radius)
                {
                    float angle = (i + side + .5f) * Mathf.Pi / 4;
                    return new(3 + Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                }
                void Band(float y, float r, float top, float next, Color dye) =>
                    ColoredQuad(mesh, Edge(0, y, r), Edge(1, y, r), Edge(0, top, next), Edge(1, top, next), dye);
                Band(11.4f, 2, 12.6f, 3.25f, amber);
                Band(12.6f, 3.25f, 13.6f, 3.45f, gold);
                Band(13.6f, 3.45f, 16.4f, 3.45f, (i & 1) != 0 ? core : gold);
                Band(16.4f, 3.45f, 17.4f, 3.25f, gold);
                Band(17.4f, 3.25f, 18.6f, 2, amber);
            }
            Board(3, 18.8f, 4.2f, .9f, 4.2f, ink);
            Board(3, 11.2f, 4.2f, .9f, 4.2f, ink);
            Board(3, 9.7f, 1.5f, 2.3f, 1.5f, blue);
        }

        if (stand)
        {
            if (!spent)
            {
                Board(-6.7f, 12.7f, 2.3f, 7.7f, .8f, blue, -.27f, .6f);
                Board(-7.1f, 9.2f, 1.2f, 4.7f, .8f, indigo, .12f, .75f);
                Board(-7.7f, 10, 1.8f, 1, 1, thread, -.27f, .7f);
                Board(-4, 5.3f, 1.75f, 14, 1.8f, end, -.29f);
            }
            // The upper rim is gone, leaving a pale snapped spoke above the iron axle pin.
            Board(.5f, 2, 14, 2.35f, 2.3f, cedar, .1f);
            Board(1.4f, 4, 11.5f, 1.45f, 2.2f, end, -.21f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.Pi / 6;
                if (i is not (1 or 2 or 3))
                {
                    float mid = a + Mathf.Pi / 12;
                    Board(2 + 4.6f * Mathf.Cos(mid), 4.2f + 4.6f * Mathf.Sin(mid),
                        1.3f, 2.68f, 1.8f, i % 3 == 0 ? ink : cedar, mid, 2);
                }
                if ((i & 1) != 0) continue;
                float half = i == 2 ? 1.35f : 2.25f;
                Board(2 + half * Mathf.Cos(a), 4.2f + half * Mathf.Sin(a),
                    half * 2, .8f, 1.2f, end, a, 2);
            }
            Board(2, 4.2f, 2.65f, 2.65f, 3, ink, .3f, 2);
            Board(2, 4.2f, 1.2f, 1.2f, 3.6f, end, .3f, 2);
        }
        mesh.GenerateNormals();
        return mesh.Commit();
    }
}
