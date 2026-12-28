using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float HeroSilhouetteDepthBias = 0.08f;

    private const string OccludedHeroShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, depth_test_inverted, blend_mix;

        uniform sampler2D hero_atlas : source_color, repeat_disable, filter_nearest;
        uniform vec4 frame;
        uniform bool facing_left;
        uniform vec4 street_tint : source_color;
        #ifndef STREET_VIEW
        uniform float at_gate = 0.0;
        uniform sampler2D world_depth : hint_depth_texture, repeat_disable, filter_nearest;
        uniform vec4 rim_color : source_color = vec4(0.91, 0.87, 0.74, 1.0);
        uniform vec4 fill_color : source_color = vec4(0.14, 0.21, 0.30, 1.0);
        #endif

        void vertex() {
            // Same camera-facing plane as the opaque character sprite.
            MODELVIEW_MATRIX = mat4(vec4(1.0, 0.0, 0.0, 0.0), vec4(0.0, 1.0, 0.0, 0.0),
                vec4(0.0, 0.0, 1.0, 0.0), VIEW_MATRIX * MODEL_MATRIX[3]);
        }

        vec4 hero_at(vec2 pixel) {
            if (any(lessThan(pixel, vec2(0.0))) || any(greaterThanEqual(pixel, frame.zw))) {
                return vec4(0.0);
            }
            vec2 sample_uv = (frame.xy + pixel + 0.5) / vec2(textureSize(hero_atlas, 0));
            return texture(hero_atlas, sample_uv);
        }

        float solid_at(vec2 pixel) {
            return step(0.40, hero_at(pixel).a);
        }

        void fragment() {
            vec2 uv = vec2(facing_left ? 1.0 - UV.x : UV.x, UV.y);
            vec2 pixel = floor(uv * (frame.zw + 2.0)) - 1.0;
            vec4 pigment = hero_at(pixel);
            #ifdef STREET_VIEW
            // A lantern or a cart can still cross the opening in the trees.
            // Recover only the obscured costume pixels, with a trace of the prop in front.
            if (pigment.a < 0.40) discard;
            ALBEDO = pigment.rgb * street_tint.rgb;
            ALPHA = 0.94;
            #else
            float body = step(0.40, pigment.a);
            float left = solid_at(pixel - vec2(1.0, 0.0));
            float right = solid_at(pixel + vec2(1.0, 0.0));
            float up = solid_at(pixel - vec2(0.0, 1.0));
            float down = solid_at(pixel + vec2(0.0, 1.0));
            float cover = max(body, max(max(left, right), max(up, down)));
            if (cover == 0.0) {
                discard;
            }
            float inner = body * left * right * up * down;
            float outside = cover - body;
            float border = max(outside, (body - inner) * 0.32);
            vec3 shaded_costume = mix(fill_color.rgb, pigment.rgb * vec3(0.67, 0.80, 0.94), 0.56);
            ALBEDO = mix(shaded_costume, rim_color.rgb, border);

            // Use the same opaque depth buffer as the painted horizon. A nearby post leaves a clearer mark
            // than a wall across the street, and the regular sprite already covers the visible fragments.
            float depth = textureLod(world_depth, SCREEN_UV, 0.0).r;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
            vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
            #else
            vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
            #endif
            vec4 obstacle = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
            float separation = max(0.0, obstacle.z / obstacle.w - VERTEX.z);
            float distant = smoothstep(16.0, 65.0, separation);
            ALPHA = (body * 0.39 + outside * 0.58) * mix(1.0, 0.63, distant);
            // At the sill recover the same costume pixels as on the street.
            // Keep the ordinary outline through distant walls and hills.
            float reveal = at_gate * (1.0 - smoothstep(46.0, 71.0, separation));
            ALBEDO = mix(ALBEDO, pigment.rgb * street_tint.rgb, reveal * body);
            ALPHA = mix(ALPHA, body * 0.94 + outside * 0.18, reveal);
            #endif
        }
        """;

    private MeshInstance3D? _heroSilhouette;
    private QuadMesh? _heroSilhouetteQuad;
    private ShaderMaterial? _heroSilhouetteMaterial;
    private Texture2D? _heroSilhouetteAtlas;
    private Color _heroSilhouetteTint;
    private float _heroGateSight;
    private Rect2 _heroSilhouetteFrame;
    private Vector2 _heroSilhouetteOffset;
    private float _heroSilhouettePixelSize;
    private bool _heroSilhouetteFlipped;
    private Vector3 _heroSilhouettePosition;
    private bool _heroSilhouetteUsed;
    private bool _heroSilhouetteShown;

    private void ShowOccludedHero(Texture2D sheet, Rect2 source, Vector3 position, Vector2 offset, bool flip, float pixelSize, Color tint)
    {
        _heroSilhouetteUsed = true;
        bool needsInitialState = _heroSilhouette is null;
        if (needsInitialState)
        {
            _heroSilhouetteMaterial = new ShaderMaterial
            {
                Shader = new Shader { Code = _townGround is null ? OccludedHeroShader : "#define STREET_VIEW\n" + OccludedHeroShader },
                RenderPriority = 8,
            };
            _heroSilhouetteQuad = new QuadMesh { Material = _heroSilhouetteMaterial };
            _heroSilhouette = new MeshInstance3D
            {
                Mesh = _heroSilhouetteQuad,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _viewport.AddChild(_heroSilhouette);
            _heroSilhouetteShown = true;
        }

        QuadMesh quad = _heroSilhouetteQuad!;
        bool sizeChanged = _heroSilhouettePixelSize != pixelSize;
        // Leave one pixel outside the frame to outline the part hidden behind the scene.
        if (needsInitialState || sizeChanged || _heroSilhouetteFrame.Size != source.Size)
        {
            quad.Size = (source.Size + Vector2.One * 2f) * pixelSize;
        }
        if (needsInitialState || sizeChanged || _heroSilhouetteOffset != offset)
        {
            quad.CenterOffset = new Vector3(offset.X, -offset.Y, 0f) * pixelSize;
            _heroSilhouetteOffset = offset;
        }
        _heroSilhouettePixelSize = pixelSize;

        ShaderMaterial material = _heroSilhouetteMaterial!;
        if (_townGround is null)
        {
            float reach = _fieldGateArms == null ? 0f
                : 1f - Mathf.SmoothStep(25f, 52f, position.DistanceTo(_fieldGateCentre));
            if (_heroGateSight != reach) material.SetShaderParameter("at_gate", reach);
            _heroGateSight = reach;
        }
        if ((_townGround != null || _heroGateSight > 0f) && (needsInitialState || _heroSilhouetteTint != tint))
        {
            material.SetShaderParameter("street_tint", tint);
            _heroSilhouetteTint = tint;
        }
        if (needsInitialState || !ReferenceEquals(_heroSilhouetteAtlas, sheet))
        {
            material.SetShaderParameter("hero_atlas", sheet);
            _heroSilhouetteAtlas = sheet;
        }
        if (needsInitialState || _heroSilhouetteFrame != source)
        {
            material.SetShaderParameter("frame", new Vector4(source.Position.X, source.Position.Y, source.Size.X, source.Size.Y));
            _heroSilhouetteFrame = source;
        }
        if (needsInitialState || _heroSilhouetteFlipped != flip)
        {
            material.SetShaderParameter("facing_left", flip);
            _heroSilhouetteFlipped = flip;
        }

        MeshInstance3D silhouette = _heroSilhouette!;
        // Keep the inverted test off the sprite's own depth without missing nearby foliage or posts.
        Vector3 rimPosition = position + _camera.Basis.Z * HeroSilhouetteDepthBias;
        if (needsInitialState || _heroSilhouettePosition != rimPosition)
        {
            silhouette.Position = rimPosition;
            _heroSilhouettePosition = rimPosition;
        }
        if (!_heroSilhouetteShown)
        {
            silhouette.Show();
            _heroSilhouetteShown = true;
        }
    }
}
