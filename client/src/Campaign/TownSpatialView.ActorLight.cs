using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Retain the bytes used to upload this floor once. Each room or street
    // owns its map for as long as the corresponding geometry is reused.
    private sealed record ActorLightGrid(byte[] Pixels, int Width, int Height, int Channels, Rect2 Bounds)
    {
        // Match filter_linear, repeat_disable at texel centres.
        internal float Sample(Vector2 uv, int channel)
        {
            float x = Mathf.Clamp(uv.X * Width - .5f, 0f, Width - 1f);
            float y = Mathf.Clamp(uv.Y * Height - .5f, 0f, Height - 1f);
            int col = (int)x, row = (int)y;
            int a = (row * Width + col) * Channels + channel;
            int b = col + 1 < Width ? a + Channels : a;
            int down = row + 1 < Height ? Width * Channels : 0;
            float top = Mathf.Lerp(Pixels[a], Pixels[b], x - col);
            float bottom = Mathf.Lerp(Pixels[a + down], Pixels[b + down], x - col);
            return Mathf.Lerp(top, bottom, y - row) / 255f;
        }
    }

    private ActorLightGrid? _actorLightGrid;
    private float _streetMoon;

    // The lamp map is fixed in the town. Project the light gradient onto the
    // actor's shoulders once, regardless of which way their sheet faces.
    private Vector2 _shoulderStep;
    private float _skySide;
    internal Vector4 PersonLight(Vector2 feet)
    {
        if (_shoulderStep == Vector2.Zero)
        {
            Vector3 right = _camera.GlobalTransform.Basis.X;
            _shoulderStep = GroundOffset(right) * 5f;
            _skySide = _sun.GlobalTransform.Basis.Z.Dot(right);
        }
        float day = RoomView ? RoomDaylight(_roomLightHour) : 1f - _streetMoon;
        float lamp = ActorLampAt(feet);
        float pane = ActorWindowAt(feet);
        float side = _skySide;
        if (lamp > 0f || pane > 0f)
        {
            Vector2 left = feet - _shoulderStep, right = feet + _shoulderStep;
            float gradient = ActorLampAt(right) - ActorLampAt(left) + ActorWindowAt(right) - ActorWindowAt(left);
            side = Mathf.Lerp(side, Mathf.Clamp(gradient * 3.5f, -1f, 1f), Mathf.SmoothStep(0f, .25f, lamp + pane));
        }
        return new(Mathf.Sqrt(lamp), pane, side, day);
    }

    // Use the existing, depth-tested sprite and atlas. UV already carries
    // the walked frame and its mirror. No halo quad or extra depth pass.
    private const string PersonShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled;

        uniform sampler2D costume : source_color, filter_nearest, repeat_disable;
        uniform vec4 sky_dye : source_color;
        uniform vec4 lighting;
        varying vec2 local;

        void vertex() {
            local = VERTEX.xy;
            MODELVIEW_MATRIX = mat4(vec4(1.0, 0.0, 0.0, 0.0), vec4(0.0, 1.0, 0.0, 0.0),
                vec4(0.0, 0.0, 1.0, 0.0), VIEW_MATRIX * MODEL_MATRIX[3]);
        }

        void fragment() {
            vec4 pixel = texture(costume, UV);
            vec2 step_uv = vec2(sign(dFdx(UV.x)), 1.0) / vec2(textureSize(costume, 0));
            if (pixel.a < 0.4) discard;

            float heat = lighting.x;
            float pane = lighting.y;
            float side = lighting.z;
            float day = lighting.w;
            float shoulder = smoothstep(0.0, 14.0, local.y);
            float facing = clamp(side * local.x * .19, -.75, .75);
            float key = (.75 + .25 * shoulder) * (1.0 + .44 * facing);

            // Keep cool cloth blue under a warm light. Lift dark pigment a
            // little and leave a narrow highlight on hair and shoulder ink.
            vec3 flame = vec3(1.0, .60, .26);
            vec3 sky = mix(vec3(.42, .70, 1.0), vec3(1.0, .84, .57), day);
            vec3 dye = sky_dye.rgb;
            vec3 base = pixel.rgb * dye;
            vec3 headroom = max(vec3(0.0), 1.0 - base);
            vec3 lit = base * (.96 + .05 * shoulder + .04 * facing);
            lit += (pixel.rgb + vec3(.065)) * (flame * heat * .54 + sky * pane * .40) * key * headroom;

            float top = 1.0 - texture(costume, UV - vec2(0.0, step_uv.y)).a;
            float edge = 1.0 - texture(costume, UV + vec2(sign(side) * step_uv.x, 0.0)).a;
            float glint = max(top * .85, edge * abs(side)) * shoulder;
            vec3 rim = sky * (.12 + .12 * pane) + flame * (.24 * heat);
            lit += rim * glint * headroom;
            ALBEDO = min(lit, vec3(1.0));
        }
        """;

    private static Shader? _personShader;
    private static readonly StringName CostumeParam = "costume";
    private static readonly StringName SkyDyeParam = "sky_dye";
    private static readonly StringName LightingParam = "lighting";

    // This pool also stages furniture and carried goods. Restore the plain
    // sprite when a slot changes owners, including after a camera turn.
    private static void DressBillboard(BillboardSlot slot, Texture2D sheet, Color tint, Vector4? lighting)
    {
        if (lighting is not { } sky)
        {
            if (slot.Dressed) slot.Sprite.MaterialOverride = null;
            slot.Dressed = false;
            return;
        }
        bool fresh = !slot.Dressed;
        var material = slot.Costume ??= new ShaderMaterial
        {
            Shader = _personShader ??= new Shader { Code = PersonShader },
        };
        if (fresh || !ReferenceEquals(sheet, slot.Sheet)) material.SetShaderParameter(CostumeParam, sheet);
        if (fresh || tint != slot.CostumeTint)
        {
            material.SetShaderParameter(SkyDyeParam, tint);
            slot.CostumeTint = tint;
        }
        if (fresh || sky != slot.Light)
        {
            material.SetShaderParameter(LightingParam, sky);
            slot.Light = sky;
        }
        if (fresh) slot.Sprite.MaterialOverride = material;
        slot.Dressed = true;
    }

    // Both probes take the feet used by AddSprite, before camera projection.
    // Lamp strength includes the floor's day curve. The window channel is
    // its spatial weight only, so it can carry moonlight as well as sunlight.
    internal float ActorLampAt(Vector2 feet)
    {
        if (_actorLightGrid is not { } grid || !feet.IsFinite() || !grid.Bounds.HasPoint(feet)
            || EstateView || PreviewSize != Vector2I.Zero || _fieldRelief != null) return 0f;

        if (!RoomView)
        {
            // Construction and cancellation unpublish the street. Returning
            // through a different gate can reuse the same permanent floor.
            if (_lampMapLit != true || grid.Channels != 2 || _townGround == null
                || _builtStreet is not { } street || !ReferenceEquals(street.Shape, _seasonGroundShape)) return 0f;
            return grid.Sample(feet / grid.Bounds.Size, 0) * _streetMoon;
        }

        if (grid.Channels != 3 || _floorLight == null || _roomLightHour < 0f) return 0f;
        Vector2 uv = (feet - grid.Bounds.Position) / grid.Bounds.Size;
        float lamp = grid.Sample(uv, 1);
        if (_supperLight.Z > 0f)
        {
            Vector2 offset = (uv - new Vector2(_supperLight.X, _supperLight.Y)) * new Vector2(8f, 6f);
            float table = Mathf.Max(0f, 1f - offset.LengthSquared());
            lamp += _supperLight.Z * table * table;
        }
        return Mathf.Min(1f, lamp * (1f - .78f * RoomDaylight(_roomLightHour))) * RoomLightAtSill(feet);
    }

    internal float ActorWindowAt(Vector2 feet)
    {
        if (!RoomView || _actorLightGrid is not { Channels: 3 } grid || _floorLight == null
            || _roomLightHour < 0f || !feet.IsFinite() || !grid.Bounds.HasPoint(feet)) return 0f;
        return grid.Sample((feet - grid.Bounds.Position) / grid.Bounds.Size, 2) * RoomLightAtSill(feet);
    }

    // Let the street tint take over at the open edge. Never extend the
    // clamped last row of indoor light onto the steps or outside walkers.
    private float RoomLightAtSill(Vector2 feet) => Mathf.SmoothStep(0f, 6f, _roomBounds.End.Y - feet.Y);
}
