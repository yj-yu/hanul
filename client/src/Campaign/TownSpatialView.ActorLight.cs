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
    private Vector2? _handLight;

    // Prepare before staging any neighbours. The spill follows the lit hand,
    // not the order in which the people happen to enter the sprite batch.
    internal Vector2 SetHandLight(Vector2 feet, float offset)
    {
        var point = feet + GroundOffset(_camera.GlobalTransform.Basis.X) * offset;
        _handLight = point;
        return point;
    }

    // The lamp map is fixed in the town. Project the light gradient onto the
    // actor's shoulders once, regardless of which way their sheet faces.
    private Vector2 _shoulderStep;
    private Vector3 _shadowAcross;
    private float _skySide;
    internal Vector4 PersonLight(Vector2 feet)
    {
        if (_shoulderStep == Vector2.Zero)
        {
            Vector3 right = _camera.GlobalTransform.Basis.X;
            _shoulderStep = GroundOffset(right) * 5f;
            Basis sun = _sun.GlobalTransform.Basis;
            _skySide = sun.Z.Dot(right);
            if (RoomView) _shadowAcross = sun.X - right;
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

    // Use the same costume pass on either side of a gate. In the field there
    // is no baked lamp map. Sample the nearest post at the traveller's feet.
    internal Vector4 TravellerLight(Vector2 feet)
    {
        if (RoomView) return PersonLight(feet);
        var light = _fieldRelief == null ? PersonLight(feet) : new Vector4(0f, 0f, .8f, 1f - _nightStrength);
        if (_nightStrength <= 0f) return light;
        if (_fieldRelief != null && _gateLights.Count != 0)
        {
            Vector3 foot = GroundActorSpatial(feet);
            float reach = GatePoolRadius * 1.65f;
            float best = reach * reach;
            Vector3 toLight = default;
            foreach (var post in _gateLights)
            {
                Vector3 ray = post.Origin - foot;
                if (ray.LengthSquared() >= best) continue;
                best = ray.LengthSquared();
                toLight = ray;
            }
            if (best < reach * reach)
            {
                light.X = _nightStrength * (1f - best / (reach * reach));
                light.Z = Mathf.Clamp(toLight.Dot(_camera.GlobalTransform.Basis.X) / 8f, -1f, 1f);
            }
        }
        // Read a cool shoulder against the road even beyond the last lamp.
        light.X = Mathf.Max(light.X, .38f * _nightStrength);
        light.Y = Mathf.Max(light.Y, .58f * _nightStrength);
        return light;
    }

    // Use the existing, depth-tested sprite and atlas. UV already carries
    // the walked frame and its mirror. No halo quad or extra depth pass.
    private const string PersonShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled;

        uniform sampler2D costume : source_color, filter_nearest, repeat_disable;
        uniform vec4 sky_dye : source_color;
        uniform vec4 lighting;
        uniform vec4 room_cast = vec4(0.0);
        varying vec2 local;

        void vertex() {
            local = VERTEX.xy;
            MODELVIEW_MATRIX = mat4(vec4(1.0, 0.0, 0.0, 0.0), vec4(0.0, 1.0, 0.0, 0.0),
                vec4(0.0, 0.0, 1.0, 0.0), VIEW_MATRIX * MODEL_MATRIX[3]);
            // Face the viewer in colour. In the light's depth pass stand
            // upright on the boards, without the cushion's camera offsets.
            if (IN_SHADOW_PASS && room_cast.w > 0.0) {
                MODELVIEW_MATRIX[1] = mix(MODELVIEW_MATRIX[1], VIEW_MATRIX[1], room_cast.w);
                MODELVIEW_MATRIX[3] = VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz - room_cast.xyz * room_cast.w, 1.0);
            }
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
    private static readonly StringName RoomCastParam = "room_cast";

    // The three seated strips occupy separate depths for picking and
    // occlusion. Cast them from a common foot. Preserve the lateral boot
    // offset along the viewer's right axis instead of turning it with the sun.
    private Vector4 RoomCast(Vector3 at, Vector3 seatLayer, float across)
    {
        if (!RoomView) return default;
        Vector2 feet = FieldLocal(at - seatLayer);
        if (!_roomBounds.HasPoint(feet)) return default;
        Vector3 shift = seatLayer + _shadowAcross * across;
        // The floor is at y=0 here. Fade with the window light at the
        // threshold before the first stair changes elevation.
        return new(shift.X, at.Y, shift.Z, RoomLightAtSill(feet));
    }

    // This pool also stages furniture and carried goods. Restore the plain
    // sprite when a slot changes owners, including after a camera turn.
    private static void DressBillboard(BillboardSlot slot, Texture2D sheet, Color tint, Vector4? lighting, Vector4 cast)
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
        if (cast != slot.RoomCast)
        {
            material.SetShaderParameter(RoomCastParam, cast);
            slot.RoomCast = cast;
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
            float fixedLight = grid.Sample(feet / grid.Bounds.Size, 0);
            if (_sillBeam is { } beam)
            {
                // Match TownGroundShader. The final moon factor below
                // already fades the cloth at dawn and dusk.
                Vector2 gap = feet - beam.Foot;
                float reach = gap.Dot(beam.Along);
                if (reach > -2f && reach < 30f && !TryTownBridgeHeight(feet, out _))
                {
                    float side = Mathf.Abs(gap.Dot(beam.Across));
                    float span = beam.HalfWidth + .18f * reach;
                    float edge = 1f - Mathf.SmoothStep(span - 1f, span + 4f + .24f * reach, side);
                    float fade = Mathf.SmoothStep(-2f, 0f, reach) * (1f - Mathf.SmoothStep(2f, 30f, reach));
                    fixedLight += (1f - fixedLight) * (.88f * edge * fade);
                }
            }
            if (_handLight is { } flame)
            {
                float near = Mathf.Max(0f, 1f - feet.DistanceSquaredTo(flame) / (28f * 28f));
                fixedLight += (1f - fixedLight) * (.58f * near * near);
            }
            return fixedLight * _streetMoon;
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
