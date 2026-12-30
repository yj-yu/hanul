using System.Runtime.InteropServices;
using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private const int TroopStride = 20;
    private const float WallTroopBand = 112f;
    internal enum TroopMark { None, Ally, Foe, Companion, Hero }
    private const string AtlasVaryings = """
        uniform sampler2D atlas : source_color, filter_nearest, repeat_disable;
        varying vec4 frame;
        varying vec4 tint;
        """;

    private const string TroopShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled;

        """ + AtlasVaryings + """

        // The nearest quarter of the opaque instance alpha is the livery.
        // The fraction below it carries twilight, even on an 8-bit buffer.
        varying vec4 braid;
        void vertex() {
            frame = INSTANCE_CUSTOM;
            tint = COLOR;
            float role = round(COLOR.a * 4.0);
            tint.a = clamp((role - COLOR.a * 4.0) * 3.0, 0.0, 1.0);
            braid = vec4(0.0);
            if (role == 1.0) braid = vec4(0.44, 0.86, 1.0, 0.52);
            if (role == 2.0) braid = vec4(1.0, 0.54, 0.29, 0.52);
            if (role == 3.0) braid = vec4(0.67, 1.0, 0.88, 0.42);
            if (role == 4.0) braid = vec4(1.0, 0.87, 0.48, 0.34);
        }

        void fragment() {
            vec4 pixel = texture(atlas, frame.xy + UV * frame.zw);
            if (pixel.a < 0.4) {
                discard;
            }
            // Catch the light on existing midtones. The darkest ink still
            // separates one helmet from the next in a crowded rank.
            vec3 direct = pixel.rgb * tint.rgb;
            float value = max(max(pixel.r, pixel.g), pixel.b);
            float night = tint.a;
            float paint = smoothstep(0.08, 0.29 - 0.10 * night, value) * (1.0 - smoothstep(0.65, 0.96, value));
            float shoulder = abs(UV.x - 0.5);
            float seam = abs(UV.y + shoulder * 0.32 - 0.61);
            // Keep a second bright row in the collar at overview scale.
            float trim = (1.0 - smoothstep(0.016, 0.045, seam - 0.024 * night))
                * (1.0 - smoothstep(0.13, 0.21, shoulder));
            float sky = (1.0 - smoothstep(0.27, 0.71, UV.y)) * (0.28 + 0.32 * night);
            vec3 room = max(vec3(0.), 1.0 - direct);
            direct += room * braid.rgb * (braid.a * paint * (.93 * trim + sky));
            if (braid.a > .0 && UV.y < .68) {
                // Sample one source texel above the helmet, clamped to its own pose.
                // Concealed, fallen and unmarked units keep their original ink.
                vec2 texel = 1.0 / vec2(textureSize(atlas, 0));
                vec2 above = frame.xy + max(UV * frame.zw - vec2(0.,texel.y), texel * .5);
                float rim = 1.0 - texture(atlas, above).a;
                vec3 edge = mix(vec3(1., .88, .62), vec3(.56,.76,1.), night);
                direct += room * (edge * (.20 * rim + .047 * paint) + braid.rgb * (.12 * rim));
            }
            float boot = smoothstep(0.76, 1.0, UV.y);
            ALBEDO = direct * (1.0 - 0.13 * boot) + vec3(0.015, 0.032, 0.038) * boot;
        }
        """;

    private const string FootMarkShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;

        """ + AtlasVaryings + """

        void vertex() {
            frame = INSTANCE_CUSTOM;
            tint = COLOR;
        }

        void fragment() {
            vec4 pixel = texture(atlas, frame.xy + UV * frame.zw);
            ALBEDO = pixel.rgb * tint.rgb;
            ALPHA = pixel.a * tint.a;
        }
        """;

    private readonly record struct WallFooting(float Front, float Inside, float Deck, float Elevation, Vector3 Rise);

    private WallFooting[] _wallFooting = [];
    private readonly Dictionary<Texture2D, TerrainTroopBatch> _terrainTroops = [];
    private Shader? _terrainTroopShader;
    private Shader? _terrainFootMarkShader;
    private QuadMesh? _terrainTroopQuad;

    private void SetWallFooting(BattleWorld world)
    {
        _wallFooting = world.IsSiege && HasSiegeWalls ? new WallFooting[world.Field.Size] : [];
        const int tile = BattleScene.PixelsPerTile;
        for (int row = 0; row < _wallFooting.Length; row++)
        {
            int face = world.WallFaceX(row);
            int inside = world.WallInsideX(row);
            if (face < 0 || inside <= face)
            {
                continue;
            }

            float front = face * tile;
            float back = inside * tile;
            bool gate = world.Field.At(face, row) == Ground.Gate;
            bool palisade = inside - face == 1 && world.Field.Terrain is Terrain.Forest or Terrain.Jungle;
            float deck = gate ? 0f : palisade ? 8.4f : SiegeWallHeight(world.Field.Terrain, inside - face) + 0.75f;
            float elevation = HeightAt(new Vector2((front + back) * 0.5f, (row + 0.5f) * tile));
            _wallFooting[row] = new WallFooting(front, back, deck, elevation, palisade ? Vector3.Up : SiegeWallRise);
        }
    }

    private WallFooting FootingAt(Vector2 point)
    {
        int row = Mathf.FloorToInt(point.Y / BattleScene.PixelsPerTile);
        return (uint)row < (uint)_wallFooting.Length ? _wallFooting[row] : default;
    }

    internal bool NearSiegeWall(Vector2 at)
    {
        WallFooting wall = FootingAt(at);
        return wall.Inside > wall.Front && at.X >= wall.Front - WallTroopBand && at.X <= wall.Inside + WallTroopBand;
    }

    // The same displacement is used for the rendered sprite and the command overlay.
    private Vector3 WallDeckOffset(Vector2 feet, float terrain)
    {
        WallFooting wall = FootingAt(feet);
        float edge = Mathf.Min(feet.X - wall.Front, wall.Inside - feet.X);
        if (edge <= 0f || wall.Deck == 0f)
        {
            return Vector3.Zero;
        }

        float climb = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(edge / 5f, 0f, 1f));
        Vector3 deck = _sceneryProjection * wall.Rise * wall.Deck;
        deck += GroundPosition(feet, wall.Elevation) - GroundPosition(feet, terrain);
        return deck * climb;
    }

    internal Vector2 ProjectBattleFoot(Vector2 feet)
    {
        if (_wallFooting.Length == 0)
        {
            return ProjectGroundFoot(feet);
        }

        float height = HeightAt(feet);
        Vector3 deck = WallDeckOffset(feet, height);
        if (deck == Vector3.Zero || !_visibleWorld.HasArea())
        {
            return ProjectGroundFoot(feet, height);
        }
        Vector2 pixel = _camera.UnprojectPosition(GroundPosition(feet, height) + deck);
        Vector2 offset = (pixel / (Vector2)_viewport.Size - Vector2.One * 0.5f) * _visibleWorld.Size;
        return _projectionCentre + _groundRight * offset.X + _groundDepth * offset.Y;
    }

    internal void BeginTerrainTroops()
    {
        foreach (TerrainTroopBatch batch in _terrainTroops.Values)
        {
            batch.Count = 0;
        }
    }

    internal void AddTerrainTroop(Texture2D sheet, Rect2 region, Vector2 feet, bool faceRight, Color tint,
        float scale, bool fallen, bool vanguard = false, TroopMark mark = TroopMark.None)
    {
        float ground = HeightAt(feet);
        Basis camera = _camera.Basis;
        if (HasPerspective && !fallen)
        {
            // Preserve an opaque silhouette when fewer than eight framebuffer pixels cover a distant atlas cell.
            scale = Mathf.Max(scale, 8f / (region.Size.X * TerrainPixelsPerUnit(feet, ground)));
        }
        // Preserve the foot row and the native aspect, including the tall
        // cart pennant. Frame width is not a reliable measure of height.
        Vector2 size = region.Size * scale;
        Vector3 centre = GroundPosition(feet, ground) + WallDeckOffset(feet, ground)
            + camera.Y * (size.Y * 0.5f - scale) + camera.Z * (fallen ? 0.14f : 0.34f);
        if (vanguard && !fallen)
        {
            // Give the leader priority over the nearest ranks. Sliding the billboard along its
            // viewing ray and scaling it equally keeps the exact same projected size and footing.
            float bias = 2.5f * BattleScene.PixelsPerTile * _depthTowardCamera;
            if (HasPerspective)
            {
                Vector3 ray = centre - _camera.Position;
                float depth = -ray.Dot(camera.Z);
                float ratio = 1f - Math.Min(0.32f, bias / Math.Max(1f, depth));
                centre = _camera.Position + ray * ratio;
                size *= ratio;
            }
            else
            {
                centre += camera.Z * bias;
            }
        }
        tint *= _troopLight;
        // Preserve the previous rout/concealment dimming before packing.
        if (tint.A != 1f) tint *= Mathf.Lerp(.64f, 1f, tint.A);
        tint.A = fallen || mark == TroopMark.None ? 0f
            : (float)mark * .25f - (_lighting?.Night ?? 0f) / 12f;
        TerrainTroopBatch batch = TerrainBatch(sheet, _terrainTroopShader ??= new Shader { Code = TroopShaderCode });
        batch.Add(camera.X * (faceRight ? size.X : -size.X), camera.Y * size.Y, camera.Z, centre, tint, region);
    }

    private Color _troopLight = Colors.White;

    internal void CastTroopShadow(FootLayer.SunShadow shade, Vector2 feet, float scale, float opacity)
    {
        // The deck may end halfway across a cast. Keep just the foot mark near the parapet.
        if (_wallFooting.Length > 0 && NearSiegeWall(feet)) return;
        float ground = HeightAt(feet, out Vector2 rise);
        if (HasPerspective && TerrainPixelsPerUnit(feet, ground) < 0.35f) return;
        Vector2 slope = rise / BattleScene.PixelsPerTile;
        Vector3 across = GroundPosition(shade.Across, slope.Dot(shade.Across)) * scale;
        Vector3 reach = GroundPosition(shade.Reach, slope.Dot(shade.Reach)) * scale;
        Vector3 centre = GroundPosition(feet, ground) + Vector3.Up * 0.38f + reach * 0.5f;
        Color ink = new(shade.Ink, shade.Ink.A * opacity);
        TerrainTroopBatch batch = TerrainBatch(shade.Mask, _terrainFootMarkShader ??= new Shader { Code = FootMarkShaderCode });
        batch.Add(across, reach, Vector3.Up, centre, ink, new Rect2(Vector2.Zero, shade.Mask.GetSize()));
    }

    internal void AddTerrainFootMark(Texture2D texture, Vector2 anchor, Vector2 feet, Color tint, bool alignToSlope = false)
    {
        float ground = HeightAt(feet, out Vector2 tileRise);
        // At this distance the contact shadow is less than a framebuffer pixel.
        if (HasPerspective && TerrainPixelsPerUnit(feet, ground) < 0.30f)
        {
            return;
        }
        Vector2 size = texture.GetSize();
        Vector2 offset = size * 0.5f - anchor;
        Vector3 centre = GroundPosition(feet, ground) + WallDeckOffset(feet, ground)
            + new Vector3(offset.X, 0.52f, offset.Y * _groundStretch);
        TerrainTroopBatch batch = TerrainBatch(texture, _terrainFootMarkShader ??= new Shader { Code = FootMarkShaderCode });
        Vector3 across = Vector3.Right * size.X;
        Vector3 up = Vector3.Forward * (size.Y * _groundStretch);
        if ((alignToSlope || tileRise != Vector2.Zero) && (_wallFooting.Length == 0 || !NearSiegeWall(feet)))
        {
            Vector3 lift = new(0f, 1f, _heightOffset * _groundStretch);
            if (alignToSlope)
            {
                // Broad rings may straddle several triangles. Keep the
                // existing slope between their opposite edges.
                Vector2 right = _groundRight * (size.X * 0.5f), front = _groundDepth * (size.Y * 0.5f);
                across += lift * (HeightAt(feet + right) - HeightAt(feet - right));
                up += lift * (HeightAt(feet - front) - HeightAt(feet + front));
            }
            else
            {
                Vector2 slope = tileRise * (1f / BattleScene.PixelsPerTile);
                float right = slope.Dot(_groundRight), front = slope.Dot(_groundDepth);
                across += lift * (right * size.X);
                up -= lift * (front * size.Y);
                centre += lift * (right * offset.X + front * offset.Y);
            }
        }
        batch.Add(across, up, Vector3.Up, centre, tint, new Rect2(Vector2.Zero, size));
    }

    private float TerrainPixelsPerUnit(Vector2 feet, float height)
    {
        float depth = _groundDepth.Dot(feet - _projectionCentre);
        return _renderSize.Y * LensScale(depth, height) / _visibleWorld.Size.Y;
    }

    private TerrainTroopBatch TerrainBatch(Texture2D texture, Shader shader)
    {
        if (!_terrainTroops.TryGetValue(texture, out TerrainTroopBatch? batch))
        {
            _terrainTroopQuad ??= new QuadMesh();
            batch = new TerrainTroopBatch(_viewport, _terrainTroopQuad, shader, texture);
            _terrainTroops.Add(texture, batch);
        }
        return batch;
    }

    internal void CommitTerrainTroops()
    {
        bool changed = false;
        foreach (TerrainTroopBatch batch in _terrainTroops.Values)
        {
            changed |= batch.Commit();
        }
        if (changed)
        {
            RefreshTerrain();
        }
    }

    private sealed partial class TerrainTroopBatch
    {
        private readonly MultiMesh _mesh;
        private readonly Vector2 _atlasSize;
        private float[] _data = new float[64 * TroopStride];
        private float[] _uploaded = [];
        private int _visible;
        internal int Count;

        internal TerrainTroopBatch(Node parent, Mesh quad, Shader shader, Texture2D sheet)
        {
            _atlasSize = sheet.GetSize();
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("atlas", sheet);
            _mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = quad,
                InstanceCount = 64,
                VisibleInstanceCount = 0,
            };
            parent.AddChild(new MultiMeshInstance3D
            {
                Multimesh = _mesh,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        internal void Add(Vector3 x, Vector3 y, Vector3 z, Vector3 at, Color tint, Rect2 region)
        {
            if (Count == _mesh.InstanceCount)
            {
                _mesh.InstanceCount *= 2;
                Array.Resize(ref _data, _mesh.InstanceCount * TroopStride);
            }

            int i = Count++ * TroopStride;
            _data[i] = x.X;
            _data[i + 1] = y.X;
            _data[i + 2] = z.X;
            _data[i + 3] = at.X;
            _data[i + 4] = x.Y;
            _data[i + 5] = y.Y;
            _data[i + 6] = z.Y;
            _data[i + 7] = at.Y;
            _data[i + 8] = x.Z;
            _data[i + 9] = y.Z;
            _data[i + 10] = z.Z;
            _data[i + 11] = at.Z;
            _data[i + 12] = tint.R;
            _data[i + 13] = tint.G;
            _data[i + 14] = tint.B;
            _data[i + 15] = tint.A;
            _data[i + 16] = region.Position.X / _atlasSize.X;
            _data[i + 17] = region.Position.Y / _atlasSize.Y;
            _data[i + 18] = region.Size.X / _atlasSize.X;
            _data[i + 19] = region.Size.Y / _atlasSize.Y;
        }

        internal bool Commit()
        {
            int used = Count * TroopStride;
            ReadOnlySpan<float> data = _data.AsSpan(0, used);
            if (Count == _visible
                && MemoryMarshal.AsBytes(data).SequenceEqual(MemoryMarshal.AsBytes(_uploaded.AsSpan(0, used))))
            {
                return false;
            }

            if (used > 0)
            {
                _mesh.Buffer = _data;
                if (_uploaded.Length < used)
                {
                    _uploaded = new float[_data.Length];
                }
                data.CopyTo(_uploaded);
            }
            _mesh.VisibleInstanceCount = Count;
            _visible = Count;
            return true;
        }
    }
}
